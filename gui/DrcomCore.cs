using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace GuetDrcomGui
{
    internal sealed class DrcomConfig
    {
        public string StudentId { get; set; }
        public int CarrierId { get; set; }
        public string CarrierName { get; set; }
        public string Account { get; set; }
        public string PasswordEncrypted { get; set; }
        public bool? MinimizeToTray { get; set; }
        public string Theme { get; set; }
        public double? WindowLeft { get; set; }
        public double? WindowTop { get; set; }
    }

    internal sealed class NetworkSnapshot
    {
        public string InterfaceName { get; set; }
        public string ClientIp { get; set; }
        public string ClientIpv6 { get; set; }
        public string ClientMac { get; set; }
    }

    internal sealed class DrcomClient : IDisposable
    {
        public string ServerIp { get; private set; }
        public string StatusUrl { get; private set; }
        public string LogoutUrl { get; private set; }
        public string LoginUrl { get; private set; }
        public int LogoutDelay { get; private set; }
        public bool ForceLogoutDelay { get; private set; }

        private readonly HttpClientHandler _handler;
        private readonly HttpClient _http;

        public DrcomClient()
        {
            ServerIp = EnvOr("SERVER_IP", "10.0.1.5");
            StatusUrl = EnvOr("STATUS_URL", "http://" + ServerIp + "/");
            LogoutUrl = EnvOr("LOGOUT_URL", "http://" + ServerIp + ":801/eportal/portal/logout");
            LoginUrl = EnvOr("LOGIN_URL", "http://" + ServerIp + "/drcom/login");
            int delay;
            LogoutDelay = int.TryParse(Environment.GetEnvironmentVariable("LOGOUT_DELAY"), out delay) ? delay : 16;
            ForceLogoutDelay = Environment.GetEnvironmentVariable("FORCE_LOGOUT_DELAY") == "1";

            _handler = new HttpClientHandler { UseProxy = false };
            _http = new HttpClient(_handler) { Timeout = Timeout.InfiniteTimeSpan };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
            try
            {
                _http.DefaultRequestHeaders.Referrer = new Uri("http://" + ServerIp + "/");
            }
            catch { }
        }

        private static string EnvOr(string name, string fallback)
        {
            var val = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrWhiteSpace(val) ? fallback : val.Trim();
        }

        private static bool IsVirtualAdapter(NetworkInterface nic)
        {
            string combined = ((nic.Name ?? "") + " " + (nic.Description ?? "")).ToLowerInvariant();
            string[] keywords = { "vgate", "wintun", "tailscale", "wireguard", "zerotier", "hyper-v", "vethernet", "wsl", "vmware", "virtualbox", "vpn", "tap-windows", "tun" };
            foreach (var kw in keywords)
            {
                if (combined.Contains(kw)) return true;
            }
            return false;
        }

        public NetworkSnapshot DetectNetwork()
        {
            string envIf = Environment.GetEnvironmentVariable("INTERFACE");
            string envIp = Environment.GetEnvironmentVariable("CLIENT_IP");
            string envIpv6 = Environment.GetEnvironmentVariable("CLIENT_IPV6");
            string envMac = Environment.GetEnvironmentVariable("CLIENT_MAC");

            string ifaceName = envIf;
            string ipv4 = envIp;
            string ipv6 = envIpv6;
            string mac = envMac;

            if (string.IsNullOrWhiteSpace(ipv4))
            {
                try
                {
                    using (var udp = new UdpClient(AddressFamily.InterNetwork))
                    {
                        udp.Connect(ServerIp, 80);
                        var ep = udp.Client.LocalEndPoint as IPEndPoint;
                        if (ep != null) ipv4 = ep.Address.ToString();
                    }
                }
                catch { }
            }

            NetworkInterface matched = null;
            var allNics = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .ToList();
            var physicalNics = allNics.Where(n => !IsVirtualAdapter(n)).ToList();
            var preferredNics = physicalNics.Count > 0 ? physicalNics : allNics;

            if (!string.IsNullOrWhiteSpace(ipv4))
            {
                foreach (var nic in preferredNics)
                {
                    var props = nic.GetIPProperties();
                    if (props.UnicastAddresses.Any(u => u.Address.AddressFamily == AddressFamily.InterNetwork &&
                                                        u.Address.ToString() == ipv4))
                    {
                        matched = nic;
                        break;
                    }
                }
                if (matched == null)
                {
                    ipv4 = envIp;
                }
            }

            if (matched == null && preferredNics.Count > 0)
            {
                matched = preferredNics.FirstOrDefault(n =>
                    n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                    ?? preferredNics[0];
            }

            if (matched != null)
            {
                if (string.IsNullOrWhiteSpace(ifaceName))
                    ifaceName = matched.Name;

                var props = matched.GetIPProperties();
                if (string.IsNullOrWhiteSpace(ipv4))
                {
                    var v4 = props.UnicastAddresses.FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork);
                    if (v4 != null) ipv4 = v4.Address.ToString();
                }

                if (string.IsNullOrWhiteSpace(mac))
                {
                    var phys = matched.GetPhysicalAddress();
                    if (phys != null)
                    {
                        var bytes = phys.GetAddressBytes();
                        if (bytes.Length == 6)
                            mac = string.Concat(bytes.Select(b => b.ToString("x2")));
                    }
                }

                if (string.IsNullOrWhiteSpace(ipv6))
                {
                    var v6 = props.UnicastAddresses.FirstOrDefault(u =>
                        u.Address.AddressFamily == AddressFamily.InterNetworkV6 &&
                        !u.Address.IsIPv6LinkLocal &&
                        !u.Address.IsIPv6SiteLocal &&
                        !IPAddress.IsLoopback(u.Address));
                    if (v6 != null)
                    {
                        ipv6 = v6.Address.ToString();
                        int pct = ipv6.IndexOf('%');
                        if (pct >= 0) ipv6 = ipv6.Substring(0, pct);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(mac))
            {
                mac = Regex.Replace(mac, "[:\\-]", "").ToLowerInvariant();
            }

            return new NetworkSnapshot
            {
                InterfaceName = string.IsNullOrWhiteSpace(ifaceName) ? "未检测到" : ifaceName,
                ClientIp = ipv4 ?? "",
                ClientIpv6 = ipv6 ?? "",
                ClientMac = mac ?? ""
            };
        }

        public async Task<bool> CheckOnlineAsync(CancellationToken ct)
        {
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(6));
                using (var resp = await _http.GetAsync(StatusUrl, cts.Token))
                {
                    var bytes = await resp.Content.ReadAsByteArrayAsync();
                    string page = DecodeGbkPreferred(bytes);
                    return page.Contains("注销页");
                }
            }
        }

        public async Task<Tuple<bool, string>> LogoutAsync(NetworkSnapshot net, CancellationToken ct)
        {
            long ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var pairs = new[]
            {
                Tuple.Create("callback", "dr1003"),
                Tuple.Create("login_method", "0"),
                Tuple.Create("user_account", "drcom"),
                Tuple.Create("user_password", "123"),
                Tuple.Create("ac_logout", "1"),
                Tuple.Create("register_mode", "1"),
                Tuple.Create("wlan_user_ip", net.ClientIp),
                Tuple.Create("wlan_user_ipv6", net.ClientIpv6),
                Tuple.Create("wlan_vlan_id", "1"),
                Tuple.Create("wlan_user_mac", net.ClientMac),
                Tuple.Create("wlan_ac_ip", ""),
                Tuple.Create("wlan_ac_name", ""),
                Tuple.Create("jsVersion", "4.2"),
                Tuple.Create("v", ts.ToString()),
                Tuple.Create("lang", "zh")
            };
            string body = await SendQueryAsync(LogoutUrl, pairs, TimeSpan.FromSeconds(8), ct);
            return Tuple.Create(IsResultSuccess(body), body);
        }

        public async Task<Tuple<bool, string, string>> LoginAsync(string account, string password, NetworkSnapshot net, CancellationToken ct)
        {
            long ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var pairs = new[]
            {
                Tuple.Create("callback", "dr1004"),
                Tuple.Create("DDDDD", account),
                Tuple.Create("upass", password),
                Tuple.Create("0MKKey", "123456"),
                Tuple.Create("R1", "0"),
                Tuple.Create("R2", ""),
                Tuple.Create("R3", "0"),
                Tuple.Create("R6", "0"),
                Tuple.Create("para", "00"),
                Tuple.Create("v4ip", net.ClientIp),
                Tuple.Create("v6ip", net.ClientIpv6),
                Tuple.Create("terminal_type", "1"),
                Tuple.Create("lang", "zh-cn"),
                Tuple.Create("jsVersion", "4.2"),
                Tuple.Create("v", ts.ToString()),
                Tuple.Create("lang", "zh")
            };
            string body = await SendQueryAsync(LoginUrl, pairs, TimeSpan.FromSeconds(18), ct);
            bool ok = IsResultSuccess(body);
            string detail = ok ? "" : ExtractErrorDetail(body);
            return Tuple.Create(ok, body, detail);
        }

        private async Task<string> SendQueryAsync(string baseUrl, IEnumerable<Tuple<string, string>> pairs, TimeSpan timeout, CancellationToken ct)
        {
            string query = string.Join("&", pairs.Select(p =>
                Uri.EscapeDataString(p.Item1 ?? "") + "=" + Uri.EscapeDataString(p.Item2 ?? "")));
            string url = baseUrl + "?" + query;
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(timeout);
                using (var resp = await _http.GetAsync(url, cts.Token))
                {
                    var bytes = await resp.Content.ReadAsByteArrayAsync();
                    return DecodeUtf8OrGbk(bytes);
                }
            }
        }

        private static bool IsResultSuccess(string body)
        {
            string compact = Regex.Replace(body ?? "", "\\s+", "");
            return Regex.IsMatch(compact, "\"result\":1([^0-9]|$)");
        }

        private static string ExtractErrorDetail(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return "";
            var parts = new List<string>();
            var mCode = Regex.Match(body, "\"ret_code\"\\s*:\\s*([^,\\}\\s]+)");
            if (mCode.Success)
                parts.Add("ret_code=" + mCode.Groups[1].Value.Trim('"'));

            var mMsg = Regex.Match(body, "\"msg\"\\s*:\\s*\"([^\"]+)\"");
            if (mMsg.Success && !string.IsNullOrWhiteSpace(mMsg.Groups[1].Value))
            {
                parts.Add(mMsg.Groups[1].Value);
            }
            else
            {
                var mMsga = Regex.Match(body, "\"msga\"\\s*:\\s*\"([^\"]+)\"");
                if (mMsga.Success && !string.IsNullOrWhiteSpace(mMsga.Groups[1].Value))
                    parts.Add(mMsga.Groups[1].Value);
            }
            return string.Join("，", parts);
        }

        private static string DecodeUtf8OrGbk(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch
            {
                return DecodeGbkPreferred(bytes);
            }
        }

        private static string DecodeGbkPreferred(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            try { return Encoding.GetEncoding(936).GetString(bytes); }
            catch { return Encoding.UTF8.GetString(bytes); }
        }

        public void Dispose()
        {
            _http.Dispose();
            _handler.Dispose();
        }
    }

    internal static class ConfigStore
    {
        public static readonly string[] CarrierNames = { "校园网", "中国移动", "中国联通", "中国电信", "中国广电" };
        public static readonly string[] CarrierShortNames = { "校园网", "移动", "联通", "电信", "广电" };
        public static readonly string[] CarrierSuffixes = { "", "@cmcc", "@unicom", "@telecom", "@glgd" };

        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        // 与 PowerShell ConvertFrom-SecureString 100% 兼容（DPAPI + UTF-16LE + 小写十六进制）
        public static string EncryptPassword(string plain)
        {
            byte[] raw = Encoding.Unicode.GetBytes(plain ?? "");
            byte[] protectedBytes = ProtectedData.Protect(raw, null, DataProtectionScope.CurrentUser);
            var sb = new StringBuilder(protectedBytes.Length * 2);
            foreach (byte b in protectedBytes)
                sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        public static string DecryptPassword(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return "";
            string clean = hex.Trim();
            if (clean.Length % 2 != 0) throw new FormatException("密文长度无效");
            byte[] protectedBytes = new byte[clean.Length / 2];
            for (int i = 0; i < protectedBytes.Length; i++)
                protectedBytes[i] = Convert.ToByte(clean.Substring(i * 2, 2), 16);
            byte[] raw = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
            return Encoding.Unicode.GetString(raw);
        }

        public static DrcomConfig Load(string path, out string plainPassword, out string error)
        {
            plainPassword = "";
            error = null;
            if (!File.Exists(path)) return null;

            try
            {
                string raw = File.ReadAllText(path, Encoding.UTF8);
                var cfg = Json.Deserialize<DrcomConfig>(raw);
                if (cfg == null)
                {
                    error = "配置文件内容为空";
                    return null;
                }
                if (!string.IsNullOrWhiteSpace(cfg.PasswordEncrypted))
                {
                    plainPassword = DecryptPassword(cfg.PasswordEncrypted);
                }
                return cfg;
            }
            catch (Exception ex)
            {
                error = "读取或解密配置失败：" + ex.Message;
                return null;
            }
        }

        public static void Save(string path, string studentId, string plainPassword, int carrierIndex, bool minimizeToTray, string theme = null, double? winLeft = null, double? winTop = null)
        {
            if (carrierIndex < 0 || carrierIndex >= CarrierNames.Length) carrierIndex = 0;
            DrcomConfig existing = null;
            if (File.Exists(path))
            {
                try { existing = Json.Deserialize<DrcomConfig>(File.ReadAllText(path, Encoding.UTF8)); } catch { }
            }

            string account = studentId + CarrierSuffixes[carrierIndex];
            var cfg = new DrcomConfig
            {
                StudentId = studentId,
                CarrierId = carrierIndex + 1,
                CarrierName = CarrierNames[carrierIndex],
                Account = account,
                PasswordEncrypted = EncryptPassword(plainPassword),
                MinimizeToTray = minimizeToTray,
                Theme = !string.IsNullOrWhiteSpace(theme) ? theme : (existing != null && !string.IsNullOrWhiteSpace(existing.Theme) ? existing.Theme : "dark"),
                WindowLeft = winLeft.HasValue ? winLeft : (existing != null ? existing.WindowLeft : null),
                WindowTop = winTop.HasValue ? winTop : (existing != null ? existing.WindowTop : null)
            };

            WriteConfigAtomic(path, cfg);
        }

        public static void TryUpdatePreferences(string path, bool? minimizeToTray, double? winLeft, double? winTop, string theme = null)
        {
            if (!File.Exists(path)) return;
            try
            {
                string raw = File.ReadAllText(path, Encoding.UTF8);
                var cfg = Json.Deserialize<DrcomConfig>(raw);
                if (cfg == null) return;
                if (minimizeToTray.HasValue) cfg.MinimizeToTray = minimizeToTray.Value;
                if (!string.IsNullOrWhiteSpace(theme)) cfg.Theme = theme;
                if (winLeft.HasValue && !double.IsNaN(winLeft.Value)) cfg.WindowLeft = Math.Round(winLeft.Value);
                if (winTop.HasValue && !double.IsNaN(winTop.Value)) cfg.WindowTop = Math.Round(winTop.Value);
                WriteConfigAtomic(path, cfg);
            }
            catch { }
        }

        private static void WriteConfigAtomic(string path, DrcomConfig cfg)
        {
            string json = FormatPrettyJson(cfg);
            string tmp = path + ".tmp." + Process.GetCurrentProcess().Id;
            try
            {
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                ProtectFileAcl(tmp);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            finally
            {
                if (File.Exists(tmp))
                {
                    try { File.Delete(tmp); } catch { }
                }
            }
        }

        private static string FormatPrettyJson(DrcomConfig cfg)
        {
            Func<string, string> esc = s => Json.Serialize(s ?? "");
            bool toTray = cfg.MinimizeToTray.HasValue ? cfg.MinimizeToTray.Value : true;
            string theme = string.IsNullOrWhiteSpace(cfg.Theme) ? "dark" : cfg.Theme;
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"StudentId\": " + esc(cfg.StudentId) + ",");
            sb.AppendLine("  \"CarrierId\": " + cfg.CarrierId + ",");
            sb.AppendLine("  \"CarrierName\": " + esc(cfg.CarrierName) + ",");
            sb.AppendLine("  \"Account\": " + esc(cfg.Account) + ",");
            sb.AppendLine("  \"PasswordEncrypted\": " + esc(cfg.PasswordEncrypted) + ",");
            sb.AppendLine("  \"MinimizeToTray\": " + (toTray ? "true" : "false") + ",");
            if (cfg.WindowLeft.HasValue && cfg.WindowTop.HasValue)
            {
                sb.AppendLine("  \"Theme\": " + esc(theme) + ",");
                sb.AppendLine("  \"WindowLeft\": " + ((int)Math.Round(cfg.WindowLeft.Value)) + ",");
                sb.AppendLine("  \"WindowTop\": " + ((int)Math.Round(cfg.WindowTop.Value)));
            }
            else
            {
                sb.AppendLine("  \"Theme\": " + esc(theme));
            }
            sb.Append("}");
            return sb.ToString();
        }

        private static void ProtectFileAcl(string path)
        {
            try
            {
                var security = File.GetAccessControl(path);
                security.SetAccessRuleProtection(true, false);
                var sid = WindowsIdentity.GetCurrent().User;
                security.SetAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, AccessControlType.Allow));
                File.SetAccessControl(path, security);
            }
            catch { }
        }
    }
}
