using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GuetDrcomGui
{
    internal static class ScheduledTaskManager
    {
        public static bool IsAutoTaskEnabled()
        {
            try
            {
                using (var hklm64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var key = hklm64.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Schedule\TaskCache\Tree\GUET_DrCOM_AutoReconnect"))
                {
                    if (key != null) return true;
                }
            }
            catch (System.Security.SecurityException)
            {
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
            catch { }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = "/Query /TN \"\\GUET_DrCOM_AutoReconnect\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    if (p != null)
                    {
                        var errTask = Task.Run(() => p.StandardError.ReadToEnd());
                        var outTask = Task.Run(() => p.StandardOutput.ReadToEnd());
                        if (p.WaitForExit(4000))
                        {
                            string stderr = errTask.Wait(1000) ? errTask.Result : "";
                            outTask.Wait(1000);
                            if (p.ExitCode == 0 ||
                                (!string.IsNullOrEmpty(stderr) && (stderr.Contains("拒绝访问") || stderr.IndexOf("Access is denied", StringComparison.OrdinalIgnoreCase) >= 0)))
                            {
                                return true;
                            }
                        }
                    }
                }
            }
            catch { }

            return false;
        }

        public static string BuildRegisterScript(string exePath, string workDir, string configPath, string logPath)
        {
            Func<string, string> psEsc = s => (s ?? "").Replace("'", "''");
            return string.Format(@"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$ErrorActionPreference = 'Stop'
$taskName = 'GUET_DrCOM_AutoReconnect'
$logonTaskName = 'GUET_DrCOM_AutoReconnect_Logon'
$exePath = '{0}'
$workDir = '{1}'
$cfgPath = '{2}'
$logPath = '{3}'

if (-not (Test-Path -LiteralPath $logPath)) {{
    New-Item -ItemType File -Path $logPath -Force | Out-Null
}}

$baseArgs = '--check --config ""' + $cfgPath + '"" --log ""' + $logPath + '""'
$action = New-ScheduledTaskAction -Execute $exePath -Argument ($baseArgs + ' --event ""$(GuetTriggerEventId)""') -WorkingDirectory $workDir
$logonAction = New-ScheduledTaskAction -Execute $exePath -Argument ($baseArgs + ' --logon') -WorkingDirectory $workDir

$windowsUser = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
$networkReadyDelay = 'PT10S'
$logonTrigger = New-ScheduledTaskTrigger -AtLogOn -User $windowsUser
$logonTrigger.Delay = $networkReadyDelay

$timerTrigger = New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Minutes 1) -RepetitionDuration (New-TimeSpan -Days 3650)

$wakeSubscription = @'
<QueryList>
  <Query Id=""0"" Path=""System"">
    <Select Path=""System"">*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1]]</Select>
    <Select Path=""System"">*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=507]]</Select>
  </Query>
</QueryList>
'@
$networkSubscription = @'
<QueryList>
  <Query Id=""0"" Path=""Microsoft-Windows-NetworkProfile/Operational"">
    <Select Path=""Microsoft-Windows-NetworkProfile/Operational"">*[System[Provider[@Name='Microsoft-Windows-NetworkProfile'] and EventID=10000]]</Select>
  </Query>
</QueryList>
'@

$taskNamespace = 'Root/Microsoft/Windows/TaskScheduler'
$eventValueClass = Get-CimClass -Namespace $taskNamespace -ClassName 'MSFT_TaskNamedValue'
$eventIdQuery = New-CimInstance -CimClass $eventValueClass -ClientOnly -Property @{{ Name = 'GuetTriggerEventId'; Value = 'Event/System/EventID' }}
$eventTriggerClass = Get-CimClass -Namespace $taskNamespace -ClassName 'MSFT_TaskEventTrigger'

$triggers = @($timerTrigger)
foreach ($sub in $wakeSubscription, $networkSubscription) {{
    $triggers += New-CimInstance -CimClass $eventTriggerClass -ClientOnly -Property @{{
        Enabled = $true
        Subscription = $sub
        Delay = $networkReadyDelay
        ValueQueries = [Microsoft.Management.Infrastructure.CimInstance[]]@($eventIdQuery)
    }}
}}

$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -MultipleInstances Queue -WakeToRun:$false
$principal = New-ScheduledTaskPrincipal -UserId $windowsUser -LogonType Interactive -RunLevel Limited

Register-ScheduledTask -TaskName $logonTaskName -TaskPath '\' -Action $logonAction -Trigger $logonTrigger -Settings $settings -Principal $principal -Force | Out-Null
Register-ScheduledTask -TaskName $taskName -TaskPath '\' -Action $action -Trigger $triggers -Settings $settings -Principal $principal -Force | Out-Null
Write-Output '计划任务注册成功（开机登录、唤醒、联网及每分钟保活）'
", psEsc(exePath), psEsc(workDir), psEsc(configPath), psEsc(logPath));
        }

        public static string BuildUnregisterScript()
        {
            return @"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$ErrorActionPreference = 'Stop'
$tasks = @(Get-ScheduledTask -TaskName 'GUET_DrCOM_AutoReconnect', 'GUET_DrCOM_AutoReconnect_Logon' -TaskPath '\' -ErrorAction SilentlyContinue)
foreach ($t in $tasks) {
    Unregister-ScheduledTask -InputObject $t -Confirm:$false
}
Write-Output '已移除自动重连计划任务'
";
        }

        public static Tuple<int, string> RunEncodedPowerShell(string scriptText, string workDir, bool elevated)
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(scriptText));
            string args = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded;
            if (elevated)
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = args,
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = workDir
                };
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit();
                    return Tuple.Create(p.ExitCode, "");
                }
            }
            else
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    WorkingDirectory = workDir
                };
                using (var p = Process.Start(psi))
                {
                    var outTask = Task.Run(() => p.StandardOutput.ReadToEnd());
                    var errTask = Task.Run(() => p.StandardError.ReadToEnd());
                    p.WaitForExit();
                    string stdout = outTask.Result;
                    string stderr = errTask.Result;
                    return Tuple.Create(p.ExitCode, (stdout + "\n" + stderr).Trim());
                }
            }
        }
    }

    internal static class HeadlessChecker
    {
        private const long MaxLogBytes = 524288; // 512 KB

        public static int Run(string[] args)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string envCfg = Environment.GetEnvironmentVariable("GUET_DRCOM_ENV");
            string configPath = string.IsNullOrWhiteSpace(envCfg)
                ? Path.Combine(baseDir, "guet_drcom.config.json")
                : envCfg;
            string envLog = Environment.GetEnvironmentVariable("AUTO_LOG");
            string logPath = string.IsNullOrWhiteSpace(envLog)
                ? Path.Combine(baseDir, "guet_drcom.log")
                : envLog;

            bool isLogon = false;
            int eventId = 0;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--logon") isLogon = true;
                else if (a == "--event" && i + 1 < args.Length) int.TryParse(args[++i], out eventId);
                else if (a == "--config" && i + 1 < args.Length) configPath = args[++i];
                else if (a == "--log" && i + 1 < args.Length) logPath = args[++i];
            }

            string triggerReason = null;
            string triggerDetail = null;
            if (isLogon)
            {
                triggerReason = "开机自启动";
                triggerDetail = "Windows 登录";
            }
            else if (eventId == 1 || eventId == 507)
            {
                triggerReason = "睡眠唤醒";
                triggerDetail = "Windows 事件 " + eventId;
            }
            else if (eventId == 10000)
            {
                triggerReason = "网络恢复";
                triggerDetail = "Windows 事件 " + eventId;
            }

            string mutexName = BuildMutexName(baseDir);
            using (var mutex = new Mutex(false, mutexName))
            {
                bool acquired = false;
                TimeSpan wait = string.IsNullOrEmpty(triggerReason) ? TimeSpan.Zero : TimeSpan.FromMinutes(1);
                try
                {
                    try { acquired = mutex.WaitOne(wait); }
                    catch (AbandonedMutexException) { acquired = true; }

                    if (!acquired)
                    {
                        if (!string.IsNullOrEmpty(triggerReason))
                            WriteLog(logPath, "[" + triggerReason + "] 上一次 check 仍在运行，跳过本次。");
                        return 0;
                    }

                    RotateLogIfNeeded(logPath);
                    return ExecuteCheck(configPath, logPath, triggerReason, triggerDetail);
                }
                finally
                {
                    if (acquired)
                    {
                        try { mutex.ReleaseMutex(); } catch { }
                    }
                }
            }
        }

        private static int ExecuteCheck(string configPath, string logPath, string triggerReason, string triggerDetail)
        {
            if (!string.IsNullOrEmpty(triggerReason))
                WriteLog(logPath, string.Format("[{0}] 开始检查校园网（{1}）。", triggerReason, triggerDetail));

            using (var client = new DrcomClient())
            {
                bool online = false;
                try { online = client.CheckOnlineAsync(CancellationToken.None).GetAwaiter().GetResult(); }
                catch { online = false; }

                if (online)
                {
                    if (!string.IsNullOrEmpty(triggerReason))
                        WriteLog(logPath, string.Format("[{0}] 校园网会话在线。", triggerReason));
                    return 0;
                }

                WriteLog(logPath, "未检测到“注销页”，开始重新登录。");
                string plainPwd, err;
                var cfg = ConfigStore.Load(configPath, out plainPwd, out err);
                if (cfg == null || !string.IsNullOrEmpty(err))
                {
                    WriteLog(logPath, "✗ 无法读取配置：" + (err ?? "找不到配置文件"));
                    return 1;
                }

                var net = client.DetectNetwork();
                if (string.IsNullOrWhiteSpace(net.ClientIp) || string.IsNullOrWhiteSpace(net.ClientMac))
                {
                    WriteLog(logPath, "✗ 无法探测有效 IPv4/MAC，跳过本次重连。");
                    return 1;
                }

                bool logoutOk = false;
                try
                {
                    var lo = client.LogoutAsync(net, CancellationToken.None).GetAwaiter().GetResult();
                    logoutOk = lo.Item1;
                }
                catch { }

                if (client.LogoutDelay > 0 && (logoutOk || client.ForceLogoutDelay))
                {
                    Thread.Sleep(client.LogoutDelay * 1000);
                }

                try
                {
                    Tuple<bool, string, string> li = null;
                    Exception loginEx = null;
                    try
                    {
                        li = client.LoginAsync(cfg.Account, plainPwd, net, CancellationToken.None).GetAwaiter().GetResult();
                    }
                    catch (Exception ex)
                    {
                        loginEx = ex;
                    }

                    bool alreadyOnline = li != null &&
                        !string.IsNullOrWhiteSpace(li.Item2) &&
                        li.Item2.IndexOf("clientip online", StringComparison.OrdinalIgnoreCase) >= 0;

                    if (loginEx != null || (li != null && li.Item1) || alreadyOnline)
                    {
                        Thread.Sleep(1200);
                        bool verified = false;
                        try { verified = client.CheckOnlineAsync(CancellationToken.None).GetAwaiter().GetResult(); } catch { }
                        if (verified)
                        {
                            WriteLog(logPath, "✓ 自动重连成功（" + cfg.Account + "）。");
                            return 0;
                        }
                        if (loginEx != null)
                        {
                            WriteLog(logPath, "✗ 自动重连超时且未在线：" + loginEx.Message);
                            return 1;
                        }
                        WriteLog(logPath, "! 自动重连接口返回成功但门户未放行：" + (li.Item2 ?? ""));
                        return 1;
                    }

                    WriteLog(logPath, "✗ 自动重连失败：" + (li == null ? "空响应" : (string.IsNullOrWhiteSpace(li.Item3) ? li.Item2 : li.Item3)));
                    return 1;
                }
                catch (Exception ex)
                {
                    WriteLog(logPath, "✗ 自动重连异常：" + ex.Message);
                    return 1;
                }
            }
        }

        internal static string BuildMutexName(string dir)
        {
            using (var sha1 = SHA1.Create())
            {
                byte[] bytes = sha1.ComputeHash(Encoding.UTF8.GetBytes((dir ?? "").ToLowerInvariant()));
                return "Local\\GUET_DrCOM_GuiCheck_" + string.Concat(bytes.Select(b => b.ToString("x2")));
            }
        }

        public static void RotateLogIfNeeded(string logPath)
        {
            try
            {
                if (!File.Exists(logPath)) return;
                var info = new FileInfo(logPath);
                if (info.Length > MaxLogBytes)
                {
                    var lines = File.ReadAllLines(logPath, Encoding.UTF8);
                    var tail = lines.Skip(Math.Max(0, lines.Length - 1000)).ToArray();
                    File.WriteAllLines(logPath, tail, new UTF8Encoding(false));
                }
            }
            catch { }
        }

        public static void WriteLog(string logPath, string msg)
        {
            try
            {
                string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}{2}", DateTime.Now, msg, Environment.NewLine);
                File.AppendAllText(logPath, line, new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
