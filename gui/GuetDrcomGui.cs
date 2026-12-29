using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaPoint = System.Windows.Point;
using MediaFontFamily = System.Windows.Media.FontFamily;
using MediaLinearGradientBrush = System.Windows.Media.LinearGradientBrush;
using MediaRadialGradientBrush = System.Windows.Media.RadialGradientBrush;
using MediaGradientStop = System.Windows.Media.GradientStop;
using MediaGradientStopCollection = System.Windows.Media.GradientStopCollection;
using DrawingColor = System.Drawing.Color;
using DrawingIcon = System.Drawing.Icon;
using DrawingPen = System.Drawing.Pen;
using DrawingRect = System.Drawing.Rectangle;
using DrawingLinearGradientBrush = System.Drawing.Drawing2D.LinearGradientBrush;
using DrawingSolidBrush = System.Drawing.SolidBrush;
using WpfPath = System.Windows.Shapes.Path;

[assembly: AssemblyTitle("GUET Dr.COM 校园网认证")]
[assembly: AssemblyDescription("桂林电子科技大学（GUET）校园网轻量原生客户端")]
[assembly: AssemblyProduct("GUET Dr.COM")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace GuetDrcomGui
{
    internal static class NativeMethods
    {
        public const int GWL_STYLE = -16;
        public const int WS_MINIMIZEBOX = 0x00020000;
        public const int WS_SYSMENU = 0x00080000;
        public static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);
        public static readonly int WM_SHOWME = RegisterWindowMessage("GUET_DRCOM_GUI_SHOW_WINDOW");

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern int RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool Shell_NotifyIcon(uint dwMessage, ref NOTIFYICONDATA lpData);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWCP_ROUND = 2;
        public const int DWMWA_BORDER_COLOR = 34;

        public const uint NIM_ADD = 0x00000000;
        public const uint NIM_MODIFY = 0x00000001;
        public const uint NIM_DELETE = 0x00000002;
        public const uint NIF_MESSAGE = 0x00000001;
        public const uint NIF_ICON = 0x00000002;
        public const uint NIF_TIP = 0x00000004;
        public const int WM_TRAYICON = 0x8000 + 1;
        public const int WM_LBUTTONDBLCLK = 0x0203;
        public const int WM_RBUTTONUP = 0x0205;
        public static readonly int WM_TASKBARCREATED = RegisterWindowMessage("TaskbarCreated");

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct NOTIFYICONDATA
        {
            public uint cbSize;
            public IntPtr hWnd;
            public uint uID;
            public uint uFlags;
            public uint uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szTip;
            public uint dwState;
            public uint dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string szInfo;
            public uint uTimeoutOrVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string szInfoTitle;
            public uint dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }
    }

    internal sealed class DrcomConfig
    {
        public string StudentId { get; set; }
        public int CarrierId { get; set; }
        public string CarrierName { get; set; }
        public string Account { get; set; }
        public string PasswordEncrypted { get; set; }
        public bool? MinimizeToTray { get; set; }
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
                        if (ep != null)
                        {
                            ipv4 = ep.Address.ToString();
                        }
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
                    // 如果路由 IP 落在了虚拟网卡上，放弃该虚拟 IP，回退到物理网卡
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
                var resp = await _http.GetAsync(StatusUrl, cts.Token);
                var bytes = await resp.Content.ReadAsByteArrayAsync();
                string page = DecodeGbkPreferred(bytes);
                return page.Contains("注销页");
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
            bool ok = IsResultSuccess(body);
            return Tuple.Create(ok, body);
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
                var resp = await _http.GetAsync(url, cts.Token);
                var bytes = await resp.Content.ReadAsByteArrayAsync();
                return DecodeUtf8OrGbk(bytes);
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
                var strictUtf8 = new UTF8Encoding(false, true);
                return strictUtf8.GetString(bytes);
            }
            catch
            {
                return DecodeGbkPreferred(bytes);
            }
        }

        private static string DecodeGbkPreferred(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            try
            {
                return Encoding.GetEncoding(936).GetString(bytes);
            }
            catch
            {
                return Encoding.UTF8.GetString(bytes);
            }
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

        public static void Save(string path, string studentId, string plainPassword, int carrierIndex, bool minimizeToTray)
        {
            if (carrierIndex < 0 || carrierIndex >= CarrierNames.Length) carrierIndex = 0;
            string account = studentId + CarrierSuffixes[carrierIndex];
            var cfg = new DrcomConfig
            {
                StudentId = studentId,
                CarrierId = carrierIndex + 1,
                CarrierName = CarrierNames[carrierIndex],
                Account = account,
                PasswordEncrypted = EncryptPassword(plainPassword),
                MinimizeToTray = minimizeToTray
            };

            WriteConfigAtomic(path, cfg);
        }

        public static void TryUpdateMinimizeToTray(string path, bool minimizeToTray)
        {
            if (!File.Exists(path)) return;
            try
            {
                string raw = File.ReadAllText(path, Encoding.UTF8);
                var cfg = Json.Deserialize<DrcomConfig>(raw);
                if (cfg == null) return;
                cfg.MinimizeToTray = minimizeToTray;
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
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"StudentId\": " + esc(cfg.StudentId) + ",");
            sb.AppendLine("  \"CarrierId\": " + cfg.CarrierId + ",");
            sb.AppendLine("  \"CarrierName\": " + esc(cfg.CarrierName) + ",");
            sb.AppendLine("  \"Account\": " + esc(cfg.Account) + ",");
            sb.AppendLine("  \"PasswordEncrypted\": " + esc(cfg.PasswordEncrypted) + ",");
            sb.AppendLine("  \"MinimizeToTray\": " + (toTray ? "true" : "false"));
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

    internal sealed class DarkMenuRenderer : Forms.ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected ? DrawingColor.FromArgb(244, 244, 245) : DrawingColor.FromArgb(161, 161, 170);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.ContentRectangle.Top + e.Item.ContentRectangle.Height / 2;
            using (var pen = new DrawingPen(DrawingColor.FromArgb(39, 39, 42)))
            {
                e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
            }
        }

        private sealed class DarkColorTable : Forms.ProfessionalColorTable
        {
            public override DrawingColor ToolStripDropDownBackground { get { return DrawingColor.FromArgb(20, 20, 22); } }
            public override DrawingColor ImageMarginGradientBegin { get { return DrawingColor.FromArgb(20, 20, 22); } }
            public override DrawingColor ImageMarginGradientMiddle { get { return DrawingColor.FromArgb(20, 20, 22); } }
            public override DrawingColor ImageMarginGradientEnd { get { return DrawingColor.FromArgb(20, 20, 22); } }
            public override DrawingColor MenuBorder { get { return DrawingColor.FromArgb(46, 46, 51); } }
            public override DrawingColor MenuItemBorder { get { return DrawingColor.FromArgb(63, 63, 70); } }
            public override DrawingColor MenuItemSelected { get { return DrawingColor.FromArgb(39, 39, 42); } }
        }
    }

    internal sealed class MainWindow : Window
    {
        private readonly string _baseDir;
        private readonly string _configPath;
        private readonly string _psScriptPath;
        private readonly string _logPath;
        private readonly DrcomClient _client = new DrcomClient();

        private bool _isBusy;
        private bool _isAutoEnabled;
        private bool _minimizeToTray = true;
        private bool _isLogExpanded;
        private bool _isPasswordVisible;
        private bool _allowExit;
        private int _selectedCarrierIndex;
        private NetworkSnapshot _network = new NetworkSnapshot();
        private DispatcherTimer _saveFeedbackTimer;

        // UI 控件
        private Border _statusPill;
        private Ellipse _statusDot;
        private Ellipse _statusGlowDot;
        private TextBlock _statusPillText;
        private TextBlock _statusSubText;

        private Border _chipIface;
        private TextBlock _chipIfaceText;
        private Border _chipIp;
        private TextBlock _chipIpText;
        private Border _chipMac;
        private TextBlock _chipMacText;
        private Button _refreshNetBtn;

        private TextBox _studentIdBox;
        private TextBlock _studentPlaceholder;
        private PasswordBox _passwordBox;
        private TextBox _passwordPlainBox;
        private TextBlock _passwordPlaceholder;
        private Button _togglePwdBtn;
        private WpfPath _eyeIconPath;
        private Border _studentFrame;
        private Border _passwordFrame;

        private readonly List<ToggleButton> _carrierButtons = new List<ToggleButton>();
        private TextBlock _accountPreviewText;
        private Button _saveBtn;

        private Button _loginBtn;
        private Button _logoutBtn;
        private Button _checkBtn;

        private Button _autoSwitchBtn;
        private Border _autoSwitchTrack;
        private Border _autoSwitchThumb;
        private TranslateTransform _autoThumbTransform;

        private Button _traySwitchBtn;
        private Border _traySwitchTrack;
        private Border _traySwitchThumb;
        private TranslateTransform _trayThumbTransform;

        private Button _logToggleBtn;
        private Border _logPanel;
        private TextBox _logBox;

        private bool _wndProcHooked;
        private IntPtr _hwnd;
        private bool _trayRegistered;
        private Forms.ContextMenuStrip _trayMenu;
        private DrawingIcon _appDrawingIcon;

        public MainWindow()
        {
            _baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string envCfg = Environment.GetEnvironmentVariable("GUET_DRCOM_ENV");
            _configPath = string.IsNullOrWhiteSpace(envCfg)
                ? System.IO.Path.Combine(_baseDir, "guet_drcom.config.json")
                : envCfg;
            _psScriptPath = System.IO.Path.Combine(_baseDir, "guet_drcom.ps1");
            string envLog = Environment.GetEnvironmentVariable("AUTO_LOG");
            _logPath = string.IsNullOrWhiteSpace(envLog)
                ? System.IO.Path.Combine(_baseDir, "guet_drcom.log")
                : envLog;

            Title = "GUET Dr.COM 校园网认证";
            Width = 420;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.CanMinimize;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ShowInTaskbar = true;
            AllowsTransparency = false;
            Background = BrushFromHex("#0B0B0C");
            FontFamily = new MediaFontFamily("Segoe UI, Microsoft YaHei UI, sans-serif");
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(8),
                UseAeroCaptionButtons = false
            });

            _appDrawingIcon = CreateAppIcon();
            try
            {
                Icon = Imaging.CreateBitmapSourceFromHIcon(
                    _appDrawingIcon.Handle,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
            }
            catch { }

            SourceInitialized += (s, e) =>
            {
                EnsureWindowHandleAndHook();
                int dark = 1;
                try { NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)); } catch { }
                int round = NativeMethods.DWMWCP_ROUND;
                try { NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int)); } catch { }
                int borderColor = 0x002A2626; // BGR for #26262A
                try { NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref borderColor, sizeof(int)); } catch { }
                RegisterTrayIcon();
            };

            BuildUi();

            _saveFeedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
            _saveFeedbackTimer.Tick += (s, e) =>
            {
                _saveFeedbackTimer.Stop();
                if (_saveBtn != null)
                {
                    _saveBtn.Content = "保存配置";
                    _saveBtn.Foreground = BrushFromHex("#A1A1AA");
                }
            };

            Loaded += async (s, e) =>
            {
                if (!_trayRegistered) RegisterTrayIcon();
                StartStatusPulse();
                LoadSavedConfig();
                RefreshNetworkInfo(false);
                RefreshAutoTaskStatus(false);
                await RunCheckAsync(true);
            };

            Closing += (s, e) =>
            {
                if (!_allowExit && _minimizeToTray)
                {
                    e.Cancel = true;
                    if (!_trayRegistered) RegisterTrayIcon();
                    Hide();
                }
                else
                {
                    CleanupResources();
                    Application.Current.Shutdown();
                }
            };
        }

        private void BuildUi()
        {
            var outer = new Border
            {
                Background = BrushFromHex("#0B0B0C"),
                BorderBrush = BrushFromHex("#26262A"),
                BorderThickness = new Thickness(1)
            };

            var rootStack = new StackPanel();

            // 1. 独立顶部标题栏分区（#151517 + 1px 底部分割线）
            var titleBar = new Border
            {
                Background = BrushFromHex("#151517"),
                BorderBrush = BrushFromHex("#242428"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(14, 9, 10, 9)
            };
            titleBar.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Left)
                {
                    try { DragMove(); } catch { }
                }
            };

            var titleGrid = new Grid();
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var brandPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            // 极简纯白几何飞翼 Λ 图标（仿 Antigravity 左上角标志）
            var logoView = new Viewbox
            {
                Width = 15,
                Height = 15,
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var logoPath = new WpfPath
            {
                Data = Geometry.Parse("M 10,2.2 L 17.5,17.2 L 14.3,17.2 L 10,8.4 L 5.7,17.2 L 2.5,17.2 Z"),
                Fill = BrushFromHex("#F4F4F5"),
                Width = 20,
                Height = 20
            };
            logoView.Child = logoPath;
            brandPanel.Children.Add(logoView);

            brandPanel.Children.Add(new TextBlock
            {
                Text = "GUET Dr.COM",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#E4E4E7"),
                VerticalAlignment = VerticalAlignment.Center
            });
            brandPanel.Children.Add(new TextBlock
            {
                Text = " / ",
                FontSize = 12,
                Foreground = BrushFromHex("#52525B"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 2, 0)
            });
            brandPanel.Children.Add(new TextBlock
            {
                Text = "校园网认证",
                FontSize = 12,
                Foreground = BrushFromHex("#8A8A93"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });

            // Live 状态胶囊
            _statusPill = new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 2, 7, 2),
                Background = BrushFromHex("#1D1D20"),
                BorderBrush = BrushFromHex("#2A2A2E"),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center
            };
            var pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var dotHost = new Grid { Width = 10, Height = 10, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            _statusGlowDot = new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = BrushFromHex("#A1A1AA"),
                Opacity = 0.35
            };
            _statusDot = new Ellipse
            {
                Width = 5.5,
                Height = 5.5,
                Fill = BrushFromHex("#A1A1AA"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            dotHost.Children.Add(_statusGlowDot);
            dotHost.Children.Add(_statusDot);
            _statusPillText = new TextBlock
            {
                Text = "检测中",
                FontSize = 10.5,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex("#D4D4D8"),
                VerticalAlignment = VerticalAlignment.Center
            };
            pillRow.Children.Add(dotHost);
            pillRow.Children.Add(_statusPillText);
            _statusPill.Child = pillRow;
            brandPanel.Children.Add(_statusPill);
            titleGrid.Children.Add(brandPanel);

            // 窗口控制按钮
            var winBtnPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var minBtn = CreateWindowIconButton("—", "最小化", "#8A8A93", "#F4F4F5", "#27272A");
            minBtn.Click += (s, e) => WindowState = WindowState.Minimized;
            var closeBtn = CreateWindowIconButton("✕", "关闭", "#8A8A93", "#F87171", "#2A1618");
            closeBtn.Click += (s, e) => Close();
            winBtnPanel.Children.Add(minBtn);
            winBtnPanel.Children.Add(closeBtn);
            Grid.SetColumn(winBtnPanel, 1);
            titleGrid.Children.Add(winBtnPanel);

            titleBar.Child = titleGrid;
            rootStack.Children.Add(titleBar);

            // 2. 纯黑主工作区（#0B0B0C）
            var body = new StackPanel { Margin = new Thickness(15, 13, 15, 13) };

            // 状态副标题 & 网络信息芯片条
            _statusSubText = new TextBlock
            {
                Text = "直连门户 " + _client.ServerIp + "（已绕过系统代理）",
                FontSize = 12,
                Foreground = BrushFromHex("#A1A1AA"),
                Margin = new Thickness(1, 0, 0, 9),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            body.Children.Add(_statusSubText);

            var chipsGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            chipsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            chipsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var chipsRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _chipIface = CreateNetChip("网卡", out _chipIfaceText);
            _chipIp = CreateNetChip("IPv4", out _chipIpText);
            _chipMac = CreateNetChip("MAC", out _chipMacText);
            _chipIface.MaxWidth = 122;
            chipsRow.Children.Add(_chipIface);
            chipsRow.Children.Add(_chipIp);
            chipsRow.Children.Add(_chipMac);
            chipsGrid.Children.Add(chipsRow);

            _refreshNetBtn = CreateRefreshIconButton();
            _refreshNetBtn.Click += async (s, e) =>
            {
                RefreshNetworkInfo(true);
                await RunCheckAsync(false);
            };
            Grid.SetColumn(_refreshNetBtn, 1);
            chipsGrid.Children.Add(_refreshNetBtn);
            body.Children.Add(chipsGrid);

            // 紧凑中性黑账号卡片
            var accountCard = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 12, 12, 10),
                Margin = new Thickness(0, 0, 0, 11),
                Background = BrushFromHex("#141416"),
                BorderBrush = BrushFromHex("#232327"),
                BorderThickness = new Thickness(1)
            };
            var accountStack = new StackPanel();

            // 学号输入框（带占位符）
            _studentFrame = CreateInputFrame(new Thickness(0, 0, 0, 8));
            var studentHost = new Grid();
            _studentPlaceholder = new TextBlock
            {
                Text = "输入学号",
                FontSize = 13,
                Foreground = BrushFromHex("#52525B"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(11, 0, 11, 0),
                IsHitTestVisible = false
            };
            _studentIdBox = new TextBox
            {
                Height = 34,
                Padding = new Thickness(11, 0, 11, 0),
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex("#F4F4F5"),
                CaretBrush = BrushFromHex("#F4F4F5"),
                BorderThickness = new Thickness(0),
                SelectionBrush = BrushFromHex("#3F3F46")
            };
            _studentIdBox.TextChanged += (s, e) =>
            {
                _studentPlaceholder.Visibility = string.IsNullOrEmpty(_studentIdBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                UpdateAccountPreview();
            };
            _studentIdBox.GotKeyboardFocus += (s, e) => SetInputFocused(_studentFrame, true);
            _studentIdBox.LostKeyboardFocus += (s, e) => SetInputFocused(_studentFrame, false);
            studentHost.Children.Add(_studentPlaceholder);
            studentHost.Children.Add(_studentIdBox);
            _studentFrame.Child = studentHost;
            accountStack.Children.Add(_studentFrame);

            // 密码输入框（内嵌显隐按钮）
            _passwordFrame = CreateInputFrame(new Thickness(0, 0, 0, 9));
            var pwdGrid = new Grid();
            pwdGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pwdGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var pwdTextHost = new Grid();
            _passwordPlaceholder = new TextBlock
            {
                Text = "输入校园网密码",
                FontSize = 13,
                Foreground = BrushFromHex("#52525B"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(11, 0, 4, 0),
                IsHitTestVisible = false
            };
            _passwordBox = new PasswordBox
            {
                Height = 34,
                Padding = new Thickness(11, 0, 4, 0),
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex("#F4F4F5"),
                CaretBrush = BrushFromHex("#F4F4F5"),
                BorderThickness = new Thickness(0),
                SelectionBrush = BrushFromHex("#3F3F46")
            };
            _passwordPlainBox = new TextBox
            {
                Height = 34,
                Padding = new Thickness(11, 0, 4, 0),
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex("#F4F4F5"),
                CaretBrush = BrushFromHex("#F4F4F5"),
                BorderThickness = new Thickness(0),
                SelectionBrush = BrushFromHex("#3F3F46"),
                Visibility = Visibility.Collapsed
            };
            _passwordBox.PasswordChanged += (s, e) =>
            {
                if (!_isPasswordVisible) _passwordPlainBox.Text = _passwordBox.Password;
                UpdatePasswordPlaceholder();
            };
            _passwordPlainBox.TextChanged += (s, e) =>
            {
                if (_isPasswordVisible) _passwordBox.Password = _passwordPlainBox.Text;
                UpdatePasswordPlaceholder();
            };
            _passwordBox.GotKeyboardFocus += (s, e) => SetInputFocused(_passwordFrame, true);
            _passwordBox.LostKeyboardFocus += (s, e) => SetInputFocused(_passwordFrame, false);
            _passwordPlainBox.GotKeyboardFocus += (s, e) => SetInputFocused(_passwordFrame, true);
            _passwordPlainBox.LostKeyboardFocus += (s, e) => SetInputFocused(_passwordFrame, false);

            pwdTextHost.Children.Add(_passwordPlaceholder);
            pwdTextHost.Children.Add(_passwordBox);
            pwdTextHost.Children.Add(_passwordPlainBox);
            pwdGrid.Children.Add(pwdTextHost);

            _togglePwdBtn = CreateEmbeddedEyeButton();
            _togglePwdBtn.Click += (s, e) => TogglePasswordVisibility();
            Grid.SetColumn(_togglePwdBtn, 1);
            pwdGrid.Children.Add(_togglePwdBtn);
            _passwordFrame.Child = pwdGrid;
            accountStack.Children.Add(_passwordFrame);

            // 一体式分段运营商选择器
            var segGroove = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = BrushFromHex("#0B0B0D"),
                BorderBrush = BrushFromHex("#232327"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2.5)
            };
            var segGrid = new UniformGrid { Columns = 5, Rows = 1 };
            for (int i = 0; i < ConfigStore.CarrierShortNames.Length; i++)
            {
                int idx = i;
                var tb = CreateSegmentButton(ConfigStore.CarrierShortNames[i]);
                tb.Click += (s, e) => SelectCarrier(idx);
                _carrierButtons.Add(tb);
                segGrid.Children.Add(tb);
            }
            segGroove.Child = segGrid;
            accountStack.Children.Add(segGroove);
            SelectCarrier(0);

            // 预览行 + 保存配置
            var previewGrid = new Grid { Margin = new Thickness(2, 8, 1, 0) };
            previewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            previewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _accountPreviewText = new TextBlock
            {
                Text = "登录账号：未填写学号",
                FontSize = 11.5,
                Foreground = BrushFromHex("#71717A"),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            previewGrid.Children.Add(_accountPreviewText);

            _saveBtn = CreateGhostLinkButton("保存配置", "#A1A1AA", "#27272A");
            _saveBtn.Click += (s, e) => SaveConfigFromUi(true);
            Grid.SetColumn(_saveBtn, 1);
            previewGrid.Children.Add(_saveBtn);
            accountStack.Children.Add(previewGrid);

            accountCard.Child = accountStack;
            body.Children.Add(accountCard);

            // 主操作栏
            var actionGrid = new Grid { Margin = new Thickness(0, 0, 0, 11) };
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.15, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _loginBtn = CreatePrimaryButton("连接校园网", 36);
            _loginBtn.Click += async (s, e) => await RunLoginAsync();
            Grid.SetColumn(_loginBtn, 0);
            actionGrid.Children.Add(_loginBtn);

            _logoutBtn = CreateGlassButton("注销", 36);
            _logoutBtn.Click += async (s, e) => await RunLogoutAsync();
            Grid.SetColumn(_logoutBtn, 2);
            actionGrid.Children.Add(_logoutBtn);

            _checkBtn = CreateGlassButton("检测", 36);
            _checkBtn.Click += async (s, e) => await RunCheckAsync(false);
            Grid.SetColumn(_checkBtn, 4);
            actionGrid.Children.Add(_checkBtn);
            body.Children.Add(actionGrid);

            // 保活与托盘设置卡片
            var autoCard = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 9, 12, 9),
                Background = BrushFromHex("#141416"),
                BorderBrush = BrushFromHex("#232327"),
                BorderThickness = new Thickness(1)
            };
            var settingsStack = new StackPanel();

            var autoGrid = new Grid();
            autoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            autoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var autoLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            autoLeft.Children.Add(new TextBlock
            {
                Text = "开机自启 & 掉线重连",
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex("#E4E4E7")
            });
            autoLeft.Children.Add(new TextBlock
            {
                Text = "计划任务后台无窗保活",
                FontSize = 10.5,
                Foreground = BrushFromHex("#71717A"),
                Margin = new Thickness(0, 2, 0, 0)
            });
            autoGrid.Children.Add(autoLeft);

            _autoSwitchBtn = CreateToggleSwitch(out _autoSwitchTrack, out _autoSwitchThumb, out _autoThumbTransform);
            _autoSwitchBtn.Click += async (s, e) => await ToggleAutoTaskAsync();
            Grid.SetColumn(_autoSwitchBtn, 1);
            autoGrid.Children.Add(_autoSwitchBtn);
            settingsStack.Children.Add(autoGrid);

            settingsStack.Children.Add(new Border
            {
                Height = 1,
                Background = BrushFromHex("#202024"),
                Margin = new Thickness(0, 8, 0, 8)
            });

            var trayGrid = new Grid();
            trayGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            trayGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var trayLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            trayLeft.Children.Add(new TextBlock
            {
                Text = "关闭时隐藏到托盘",
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex("#E4E4E7")
            });
            trayLeft.Children.Add(new TextBlock
            {
                Text = "开启后点关闭按钮不退出程序，常驻右下角托盘",
                FontSize = 10.5,
                Foreground = BrushFromHex("#71717A"),
                Margin = new Thickness(0, 2, 0, 0)
            });
            trayGrid.Children.Add(trayLeft);

            _traySwitchBtn = CreateToggleSwitch(out _traySwitchTrack, out _traySwitchThumb, out _trayThumbTransform);
            _traySwitchBtn.Click += (s, e) => ToggleMinimizeToTray();
            Grid.SetColumn(_traySwitchBtn, 1);
            trayGrid.Children.Add(_traySwitchBtn);
            settingsStack.Children.Add(trayGrid);
            UpdateSwitchVisual(_traySwitchTrack, _traySwitchThumb, _trayThumbTransform, _traySwitchBtn, _minimizeToTray, false,
                "开启：点击关闭按钮隐藏到托盘", "关闭：点击关闭按钮直接退出");

            autoCard.Child = settingsStack;
            body.Children.Add(autoCard);

            rootStack.Children.Add(body);

            // 3. 独立底部状态/日志栏分区（#151517 + 1px 顶部分割线）
            var bottomBar = new Border
            {
                Background = BrushFromHex("#151517"),
                BorderBrush = BrushFromHex("#242428"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(14, 7, 14, 8)
            };
            var bottomStack = new StackPanel();

            var logBar = new Grid();
            logBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            logBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _logToggleBtn = CreateGhostLinkButton("▸ 实时日志", "#A1A1AA", "#27272A");
            _logToggleBtn.HorizontalAlignment = HorizontalAlignment.Left;
            _logToggleBtn.Click += (s, e) => ToggleLogPanel();
            logBar.Children.Add(_logToggleBtn);

            var logActions = new StackPanel { Orientation = Orientation.Horizontal };
            var openLogBtn = CreateGhostLinkButton("打开文件", "#71717A", "#27272A");
            openLogBtn.Margin = new Thickness(0, 0, 6, 0);
            openLogBtn.Click += (s, e) => OpenLogFile();
            var clearLogBtn = CreateGhostLinkButton("清空", "#71717A", "#27272A");
            clearLogBtn.Click += (s, e) => _logBox.Clear();
            logActions.Children.Add(openLogBtn);
            logActions.Children.Add(clearLogBtn);
            Grid.SetColumn(logActions, 1);
            logBar.Children.Add(logActions);
            bottomStack.Children.Add(logBar);

            _logPanel = new Border
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 7, 0, 2),
                CornerRadius = new CornerRadius(6),
                Background = BrushFromHex("#09090B"),
                BorderBrush = BrushFromHex("#222226"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 7, 9, 7)
            };
            _logBox = new TextBox
            {
                Height = 120,
                IsReadOnly = true,
                BorderThickness = new Thickness(0),
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex("#A1A1AA"),
                FontFamily = new MediaFontFamily("Consolas, Cascadia Mono, monospace"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            _logPanel.Child = _logBox;
            bottomStack.Children.Add(_logPanel);

            bottomBar.Child = bottomStack;
            rootStack.Children.Add(bottomBar);

            outer.Child = rootStack;
            Content = outer;
        }

        private void StartStatusPulse()
        {
            var pulseAnim = new DoubleAnimation(0.55, 0.12, TimeSpan.FromMilliseconds(1100))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            _statusGlowDot.BeginAnimation(UIElement.OpacityProperty, pulseAnim);
        }

        private void EnsureWindowHandleAndHook()
        {
            if (_hwnd == IntPtr.Zero)
            {
                _hwnd = new WindowInteropHelper(this).EnsureHandle();
            }
            if (!_wndProcHooked && _hwnd != IntPtr.Zero)
            {
                var src = HwndSource.FromHwnd(_hwnd);
                if (src != null)
                {
                    src.AddHook(WndProc);
                    _wndProcHooked = true;
                }
            }
        }

        private void RegisterTrayIcon()
        {
            EnsureWindowHandleAndHook();
            if (_hwnd == IntPtr.Zero || _appDrawingIcon == null || _trayRegistered) return;
            if (_trayMenu == null)
            {
                _trayMenu = new Forms.ContextMenuStrip
                {
                    Renderer = new DarkMenuRenderer(),
                    ShowImageMargin = false
                };
                _trayMenu.Items.Add("显示主窗口", null, (s, e) => Dispatcher.Invoke(ShowMainWindow));
                _trayMenu.Items.Add(new Forms.ToolStripSeparator());
                _trayMenu.Items.Add("连接校园网", null, (s, e) => Dispatcher.InvokeAsync(() => RunLoginAsync()));
                _trayMenu.Items.Add("注销会话", null, (s, e) => Dispatcher.InvokeAsync(() => RunLogoutAsync()));
                _trayMenu.Items.Add("检测状态", null, (s, e) => Dispatcher.InvokeAsync(() => RunCheckAsync(false)));
                _trayMenu.Items.Add(new Forms.ToolStripSeparator());
                _trayMenu.Items.Add("退出", null, (s, e) => Dispatcher.Invoke(ExitApplication));
            }

            var nid = new NativeMethods.NOTIFYICONDATA
            {
                cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.NOTIFYICONDATA)),
                hWnd = _hwnd,
                uID = 1,
                uFlags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP,
                uCallbackMessage = NativeMethods.WM_TRAYICON,
                hIcon = _appDrawingIcon.Handle,
                szTip = "GUET Dr.COM 校园网认证"
            };
            _trayRegistered = NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_ADD, ref nid);
            int trayErr = _trayRegistered ? 0 : Marshal.GetLastWin32Error();
            if (!_trayRegistered && _logBox != null)
            {
                AppendLog(string.Format("[警告] 托盘图标注册失败（Win32 错误码：{0}）", trayErr));
            }
        }

        private void UnregisterTrayIcon()
        {
            if (_hwnd == IntPtr.Zero || !_trayRegistered) return;
            var nid = new NativeMethods.NOTIFYICONDATA
            {
                cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.NOTIFYICONDATA)),
                hWnd = _hwnd,
                uID = 1
            };
            NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_DELETE, ref nid);
            _trayRegistered = false;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_SHOWME)
            {
                ShowMainWindow();
                handled = true;
            }
            else if (msg == NativeMethods.WM_TASKBARCREATED)
            {
                _trayRegistered = false;
                RegisterTrayIcon();
                handled = true;
            }
            else if (msg == NativeMethods.WM_TRAYICON)
            {
                int mouseMsg = lParam.ToInt32() & 0xFFFF;
                if (mouseMsg == NativeMethods.WM_LBUTTONDBLCLK)
                {
                    ShowMainWindow();
                    handled = true;
                }
                else if (mouseMsg == NativeMethods.WM_RBUTTONUP)
                {
                    if (_trayMenu != null)
                    {
                        NativeMethods.SetForegroundWindow(_hwnd);
                        _trayMenu.Show(Forms.Control.MousePosition);
                    }
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private void ShowMainWindow()
        {
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        private void CleanupResources()
        {
            if (_saveFeedbackTimer != null) _saveFeedbackTimer.Stop();
            UnregisterTrayIcon();
            if (_trayMenu != null)
            {
                _trayMenu.Dispose();
                _trayMenu = null;
            }
            if (_appDrawingIcon != null)
            {
                _appDrawingIcon.Dispose();
                _appDrawingIcon = null;
            }
            _client.Dispose();
        }

        private void ExitApplication()
        {
            _allowExit = true;
            Close();
        }

        private void LoadSavedConfig()
        {
            string pwd, err;
            var cfg = ConfigStore.Load(_configPath, out pwd, out err);
            if (!string.IsNullOrEmpty(err))
            {
                AppendLog("[警告] " + err);
                return;
            }
            if (cfg == null)
            {
                AppendLog("未找到配置文件，请填写学号、密码并选择运营商。");
                return;
            }

            _studentIdBox.Text = cfg.StudentId ?? "";
            _passwordBox.Password = pwd ?? "";
            _passwordPlainBox.Text = pwd ?? "";
            UpdatePasswordPlaceholder();
            int idx = cfg.CarrierId - 1;
            if (idx < 0 || idx >= ConfigStore.CarrierNames.Length) idx = 0;
            SelectCarrier(idx);
            _minimizeToTray = cfg.MinimizeToTray.HasValue ? cfg.MinimizeToTray.Value : true;
            UpdateSwitchVisual(_traySwitchTrack, _traySwitchThumb, _trayThumbTransform, _traySwitchBtn, _minimizeToTray, false,
                "开启：点击关闭按钮隐藏到托盘", "关闭：点击关闭按钮直接退出");
            UpdateAccountPreview();
            AppendLog("已加载本地配置：" + cfg.Account + "（" + cfg.CarrierName + "）");
        }

        private bool SaveConfigFromUi(bool showToast)
        {
            string studentId = (_studentIdBox.Text ?? "").Trim();
            string password = _isPasswordVisible ? (_passwordPlainBox.Text ?? "") : (_passwordBox.Password ?? "");

            if (!Regex.IsMatch(studentId, "^[0-9]+$"))
            {
                AppendLog("[错误] 学号只能包含数字。");
                if (showToast) MessageBox.Show("学号只能包含数字，请检查输入。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            if (string.IsNullOrEmpty(password))
            {
                AppendLog("[错误] 密码不能为空。");
                if (showToast) MessageBox.Show("请输入校园网密码。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            try
            {
                ConfigStore.Save(_configPath, studentId, password, _selectedCarrierIndex, _minimizeToTray);
                string account = studentId + ConfigStore.CarrierSuffixes[_selectedCarrierIndex];
                AppendLog("配置已保存（DPAPI 加密）：" + account);
                if (showToast)
                {
                    _saveBtn.Content = "已保存 ✓";
                    _saveBtn.Foreground = BrushFromHex("#10B981");
                    _saveFeedbackTimer.Stop();
                    _saveFeedbackTimer.Start();
                }
                return true;
            }
            catch (Exception ex)
            {
                AppendLog("[错误] 保存配置失败：" + ex.Message);
                if (showToast) MessageBox.Show("保存配置失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        private void RefreshNetworkInfo(bool logIt)
        {
            _network = _client.DetectNetwork();
            string iface = string.IsNullOrWhiteSpace(_network.InterfaceName) ? "未检测" : _network.InterfaceName;
            string ipPart = string.IsNullOrWhiteSpace(_network.ClientIp) ? "无 IPv4" : _network.ClientIp;
            string macPart = string.IsNullOrWhiteSpace(_network.ClientMac) ? "无 MAC" : _network.ClientMac;
            string ipv6Tip = string.IsNullOrWhiteSpace(_network.ClientIpv6) ? "IPv6：未获取" : ("IPv6：" + _network.ClientIpv6);

            _chipIfaceText.Text = iface;
            _chipIpText.Text = ipPart;
            _chipMacText.Text = macPart;

            _chipIface.ToolTip = "网卡：" + iface + "\n" + ipv6Tip;
            _chipIp.ToolTip = "IPv4：" + ipPart + "\n" + ipv6Tip;
            _chipMac.ToolTip = "MAC：" + macPart + "\n" + ipv6Tip;

            if (logIt)
            {
                AppendLog(string.Format("网络探测：{0} | IPv4={1} | IPv6={2} | MAC={3}",
                    iface,
                    ipPart,
                    string.IsNullOrWhiteSpace(_network.ClientIpv6) ? "未获取" : _network.ClientIpv6,
                    macPart));
            }
        }

        private async Task RunCheckAsync(bool silentOnFail)
        {
            if (_isBusy) return;
            SetBusy(true);
            SetStatus("#A1A1AA", "检测中", "直连门户 " + _client.ServerIp + "（已绕过系统代理）");

            try
            {
                bool online = await _client.CheckOnlineAsync(CancellationToken.None);
                if (online)
                {
                    SetStatus("#10B981", "在线", "校园网已连接，门户返回注销页");
                    AppendLog("状态检测：校园网在线 ✓");
                }
                else
                {
                    SetStatus("#F59E0B", "未登录", "未检测到在线会话，可点击「连接校园网」");
                    if (!silentOnFail) AppendLog("状态检测：当前未登录校园网。");
                }
            }
            catch (Exception ex)
            {
                SetStatus("#F43F5E", "不可达", "无法连接门户 " + _client.ServerIp + "（请确认已接入校园网）");
                AppendLog("状态检测失败：" + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task RunLoginAsync()
        {
            if (_isBusy) return;
            if (!SaveConfigFromUi(false))
            {
                SaveConfigFromUi(true);
                return;
            }

            RefreshNetworkInfo(true);
            if (string.IsNullOrWhiteSpace(_network.ClientIp) || string.IsNullOrWhiteSpace(_network.ClientMac))
            {
                SetStatus("#F43F5E", "异常", "无法获取本机 IPv4 或 MAC 地址");
                AppendLog("[错误] 无法获取有效的 IPv4 或 MAC 地址。");
                return;
            }

            string studentId = (_studentIdBox.Text ?? "").Trim();
            string password = _isPasswordVisible ? (_passwordPlainBox.Text ?? "") : (_passwordBox.Password ?? "");
            string account = studentId + ConfigStore.CarrierSuffixes[_selectedCarrierIndex];

            SetBusy(true);
            Mutex opMutex = null;
            bool opLockAcquired = false;
            try
            {
                try
                {
                    opMutex = new Mutex(false, HeadlessChecker.BuildMutexName(_baseDir));
                    try { opLockAcquired = opMutex.WaitOne(TimeSpan.FromSeconds(2)); }
                    catch (AbandonedMutexException) { opLockAcquired = true; }
                }
                catch { }

                SetStatus("#A1A1AA", "认证中", "步骤 1/2：正在清理旧会话…");
                _loginBtn.Content = "清理旧会话…";
                AppendLog("[1/2] 正在注销旧会话…");

                bool logoutOk = false;
                try
                {
                    var logoutRes = await _client.LogoutAsync(_network, CancellationToken.None);
                    logoutOk = logoutRes.Item1;
                    AppendLog("  注销响应：" + TrimLog(logoutRes.Item2));
                }
                catch (Exception ex)
                {
                    AppendLog("  注销请求异常（继续尝试登录）：" + ex.Message);
                }

                if (_client.LogoutDelay > 0 && (logoutOk || _client.ForceLogoutDelay))
                {
                    AppendLog("  旧会话已注销，等待 " + _client.LogoutDelay + " 秒让门户释放会话…");
                    for (int sec = _client.LogoutDelay; sec > 0; sec--)
                    {
                        SetStatus("#A1A1AA", "等待释放", "等待门户释放旧会话（" + sec + "s），避免风控拦截");
                        _loginBtn.Content = "等待释放 " + sec + "s…";
                        await Task.Delay(1000);
                    }
                }
                else if (!logoutOk)
                {
                    AppendLog("  当前无活跃旧会话，跳过等待直接登录。");
                }

                SetStatus("#A1A1AA", "认证中", "步骤 2/2：正在认证账号 " + account);
                _loginBtn.Content = "正在认证…";
                AppendLog("[2/2] 正在提交登录认证（" + account + "）…");

                Tuple<bool, string, string> loginRes = null;
                Exception loginEx = null;
                try
                {
                    loginRes = await _client.LoginAsync(account, password, _network, CancellationToken.None);
                    AppendLog("  登录响应：" + TrimLog(loginRes.Item2));
                }
                catch (Exception ex)
                {
                    loginEx = ex;
                    AppendLog("  登录请求超时或中断（" + ex.Message + "），正在核验是否已实际放行…");
                }

                bool alreadyOnlineResp = loginRes != null &&
                    !string.IsNullOrWhiteSpace(loginRes.Item2) &&
                    loginRes.Item2.IndexOf("clientip online", StringComparison.OrdinalIgnoreCase) >= 0;

                if (loginEx != null || (loginRes != null && loginRes.Item1) || alreadyOnlineResp)
                {
                    SetStatus("#A1A1AA", "核验中", "正在向门户确认会话状态…");
                    _loginBtn.Content = "核验状态…";
                    await Task.Delay(1200);

                    bool verified = false;
                    try
                    {
                        verified = await _client.CheckOnlineAsync(CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        AppendLog("  在线核验异常：" + ex.Message);
                    }

                    if (verified)
                    {
                        SetStatus("#10B981", "在线", "账号 " + account + " 已接入校园网");
                        if (alreadyOnlineResp)
                            AppendLog("✓ 当前设备已在线（门户返回 clientip online，核验确认在线）。");
                        else if (loginEx != null)
                            AppendLog("✓ 登录已生效（门户响应较慢，核验确认在线）！");
                        else
                            AppendLog("✓ 登录成功，门户已确认在线！");
                    }
                    else if (loginEx != null)
                    {
                        SetStatus("#F43F5E", "异常", "登录请求超时且门户未在线");
                        AppendLog("✗ 请求超时且核验未在线：" + loginEx.Message);
                    }
                    else
                    {
                        SetStatus("#F59E0B", "未生效", "接口返回成功但门户未放行，请查看下方日志或检查运营商/代理");
                        AppendLog("! 警告：门户未检测到“注销页”（可能运营商账号后缀/欠费/多端超限/TUN 代理干扰）。");
                    }
                }
                else
                {
                    string reason = (loginRes == null || string.IsNullOrWhiteSpace(loginRes.Item3))
                        ? "服务器未返回 result=1"
                        : loginRes.Item3;
                    SetStatus("#F43F5E", "失败", reason);
                    AppendLog("✗ 登录失败：" + reason);
                }
            }
            catch (Exception ex)
            {
                SetStatus("#F43F5E", "异常", ex.Message);
                AppendLog("✗ 请求异常：" + ex.Message);
            }
            finally
            {
                if (opMutex != null)
                {
                    if (opLockAcquired) { try { opMutex.ReleaseMutex(); } catch { } }
                    opMutex.Dispose();
                }
                _loginBtn.Content = "连接校园网";
                SetBusy(false);
            }
        }

        private async Task RunLogoutAsync()
        {
            if (_isBusy) return;
            RefreshNetworkInfo(true);
            if (string.IsNullOrWhiteSpace(_network.ClientIp) || string.IsNullOrWhiteSpace(_network.ClientMac))
            {
                SetStatus("#F43F5E", "异常", "无法获取本机 IPv4 或 MAC 地址");
                return;
            }

            SetBusy(true);
            SetStatus("#A1A1AA", "注销中", "正在向门户发送下线请求…");
            try
            {
                var res = await _client.LogoutAsync(_network, CancellationToken.None);
                AppendLog("注销响应：" + TrimLog(res.Item2));
                if (res.Item1)
                {
                    SetStatus("#F59E0B", "未登录", "当前会话已安全注销");
                    AppendLog("✓ 注销成功。");
                }
                else
                {
                    SetStatus("#F59E0B", "未登录", "未返回注销成功，可能已处于离线状态");
                    AppendLog("! 注销未返回 result=1。");
                }
            }
            catch (Exception ex)
            {
                SetStatus("#F43F5E", "异常", ex.Message);
                AppendLog("✗ 注销异常：" + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void RefreshAutoTaskStatus(bool animate = true)
        {
            bool enabled = false;
            try
            {
                using (var hklm64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var key = hklm64.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Schedule\TaskCache\Tree\GUET_DrCOM_AutoReconnect"))
                {
                    if (key != null) enabled = true;
                }
            }
            catch (System.Security.SecurityException)
            {
                // 子键存在但普通用户无权打开 -> 说明计划任务确实存在
                enabled = true;
            }
            catch (UnauthorizedAccessException)
            {
                enabled = true;
            }
            catch { }

            if (!enabled)
            {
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
                            string stderr = p.StandardError.ReadToEnd();
                            p.StandardOutput.ReadToEnd();
                            if (p.WaitForExit(4000))
                            {
                                if (p.ExitCode == 0 ||
                                    (!string.IsNullOrEmpty(stderr) && (stderr.Contains("拒绝访问") || stderr.IndexOf("Access is denied", StringComparison.OrdinalIgnoreCase) >= 0)))
                                {
                                    enabled = true;
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            _isAutoEnabled = enabled;
            UpdateToggleSwitchVisual(enabled, animate);
        }

        private void ToggleMinimizeToTray()
        {
            _minimizeToTray = !_minimizeToTray;
            UpdateSwitchVisual(_traySwitchTrack, _traySwitchThumb, _trayThumbTransform, _traySwitchBtn, _minimizeToTray, true,
                "开启：点击关闭按钮隐藏到托盘", "关闭：点击关闭按钮直接退出");
            ConfigStore.TryUpdateMinimizeToTray(_configPath, _minimizeToTray);
            AppendLog(_minimizeToTray ? "已开启：关闭窗口时隐藏到系统托盘。" : "已关闭：关闭窗口时直接退出程序。");
        }

        private void UpdateToggleSwitchVisual(bool on, bool animate)
        {
            UpdateSwitchVisual(_autoSwitchTrack, _autoSwitchThumb, _autoThumbTransform, _autoSwitchBtn, on, animate,
                "已启用后台保活，点击关闭", "未启用后台保活，点击开启");
        }

        private static void UpdateSwitchVisual(Border track, Border thumb, TranslateTransform thumbTransform, Button btn, bool on, bool animate, string onTip, string offTip)
        {
            if (track == null || thumb == null || thumbTransform == null) return;
            if (on)
            {
                track.Background = BrushFromHex("#10B981");
                track.BorderBrush = BrushFromHex("#10B981");
                thumb.Background = BrushFromHex("#FFFFFF");
            }
            else
            {
                track.Background = BrushFromHex("#27272A");
                track.BorderBrush = BrushFromHex("#3F3F46");
                thumb.Background = BrushFromHex("#A1A1AA");
            }

            double targetX = on ? 17.0 : 0.0;
            if (animate)
            {
                var slide = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(160))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                thumbTransform.BeginAnimation(TranslateTransform.XProperty, slide);
            }
            else
            {
                thumbTransform.X = targetX;
            }
            if (btn != null) btn.ToolTip = on ? onTip : offTip;
        }

        private async Task ToggleAutoTaskAsync()
        {
            if (_isBusy) return;
            if (!_isAutoEnabled && !SaveConfigFromUi(true)) return;

            bool enable = !_isAutoEnabled;
            SetBusy(true);
            AppendLog(enable ? "正在注册开机自启与掉线重连计划任务…" : "正在移除自动重连计划任务…");

            try
            {
                string psScript = enable ? BuildRegisterTaskScript() : BuildUnregisterTaskScript();
                var result = await Task.Run(() => RunEncodedPowerShell(psScript, false));
                if (result.Item1 != 0 && (result.Item2.Contains("拒绝访问") || result.Item2.Contains("Access") || result.Item2.Contains("denied") || result.Item2.Contains("权限")))
                {
                    AppendLog("普通权限操作计划任务受限，正在请求管理员权限（UAC）…");
                    result = await Task.Run(() => RunEncodedPowerShell(psScript, true));
                }

                if (!string.IsNullOrWhiteSpace(result.Item2))
                {
                    foreach (var line in result.Item2.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        AppendLog("  " + line.Trim());
                }

                await Task.Delay(250);
                RefreshAutoTaskStatus(true);
                if (result.Item1 == 0 && _isAutoEnabled == enable)
                {
                    AppendLog(enable ? "✓ 开机自启与掉线重连已启用（直接由 GUI 静默后台执行）。" : "✓ 自动重连计划任务已关闭。");
                }
                else
                {
                    AppendLog("✗ 计划任务操作未生效（退出码 " + result.Item1 + "）。");
                }
            }
            catch (System.ComponentModel.Win32Exception wex)
            {
                if (wex.NativeErrorCode == 1223)
                    AppendLog("! 已取消管理员权限（UAC）授权。");
                else
                    AppendLog("✗ 计划任务操作异常：" + wex.Message);
            }
            catch (Exception ex)
            {
                AppendLog("✗ 计划任务操作异常：" + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private string BuildRegisterTaskScript()
        {
            string exePath = Process.GetCurrentProcess().MainModule.FileName;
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
", psEsc(exePath), psEsc(_baseDir), psEsc(_configPath), psEsc(_logPath));
        }

        private static string BuildUnregisterTaskScript()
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

        private Tuple<int, string> RunEncodedPowerShell(string scriptText, bool elevated)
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
                    WorkingDirectory = _baseDir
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
                    WorkingDirectory = _baseDir
                };
                using (var p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    return Tuple.Create(p.ExitCode, (stdout + "\n" + stderr).Trim());
                }
            }
        }

        private void TogglePasswordVisibility()
        {
            _isPasswordVisible = !_isPasswordVisible;
            if (_isPasswordVisible)
            {
                _passwordPlainBox.Text = _passwordBox.Password;
                _passwordBox.Visibility = Visibility.Collapsed;
                _passwordPlainBox.Visibility = Visibility.Visible;
                _eyeIconPath.Data = Geometry.Parse("M 2,8 C 3.8,4.6 6.2,3 9,3 C 11.8,3 14.2,4.6 16,8 C 14.2,11.4 11.8,13 9,13 C 6.2,13 3.8,11.4 2,8 Z M 6.8,8 A 2.2,2.2 0 1 0 11.2,8 A 2.2,2.2 0 1 0 6.8,8 Z M 3,13 L 15,3");
                _eyeIconPath.Stroke = BrushFromHex("#F4F4F5");
                _togglePwdBtn.ToolTip = "隐藏密码";
            }
            else
            {
                _passwordBox.Password = _passwordPlainBox.Text;
                _passwordPlainBox.Visibility = Visibility.Collapsed;
                _passwordBox.Visibility = Visibility.Visible;
                _eyeIconPath.Data = Geometry.Parse("M 2,8 C 3.8,4.6 6.2,3 9,3 C 11.8,3 14.2,4.6 16,8 C 14.2,11.4 11.8,13 9,13 C 6.2,13 3.8,11.4 2,8 Z M 6.8,8 A 2.2,2.2 0 1 0 11.2,8 A 2.2,2.2 0 1 0 6.8,8 Z");
                _eyeIconPath.Stroke = BrushFromHex("#71717A");
                _togglePwdBtn.ToolTip = "显示密码";
            }
            UpdatePasswordPlaceholder();
        }

        private void UpdatePasswordPlaceholder()
        {
            if (_passwordPlaceholder == null) return;
            string val = _isPasswordVisible ? _passwordPlainBox.Text : _passwordBox.Password;
            _passwordPlaceholder.Visibility = string.IsNullOrEmpty(val) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ToggleLogPanel()
        {
            _isLogExpanded = !_isLogExpanded;
            _logPanel.Visibility = _isLogExpanded ? Visibility.Visible : Visibility.Collapsed;
            _logToggleBtn.Content = _isLogExpanded ? "▾ 实时日志" : "▸ 实时日志";
        }

        private void OpenLogFile()
        {
            try
            {
                if (!File.Exists(_logPath))
                {
                    MessageBox.Show("尚未生成后台日志文件：\n" + _logPath, "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                Process.Start(new ProcessStartInfo(_logPath) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                AppendLog("[错误] 无法打开日志文件：" + ex.Message);
            }
        }

        private void SelectCarrier(int index)
        {
            _selectedCarrierIndex = index;
            for (int i = 0; i < _carrierButtons.Count; i++)
            {
                bool active = (i == index);
                var btn = _carrierButtons[i];
                btn.IsChecked = active;
                btn.Background = active ? BrushFromHex("#27272A") : MediaBrushes.Transparent;
                btn.Foreground = active ? BrushFromHex("#F4F4F5") : BrushFromHex("#71717A");
                btn.BorderBrush = active ? BrushFromHex("#3F3F46") : MediaBrushes.Transparent;
                btn.FontWeight = active ? FontWeights.Medium : FontWeights.Normal;
            }
            UpdateAccountPreview();
        }

        private void UpdateAccountPreview()
        {
            if (_accountPreviewText == null) return;
            string sid = (_studentIdBox.Text ?? "").Trim();
            if (string.IsNullOrEmpty(sid))
            {
                _accountPreviewText.Text = "登录账号：未填写学号";
            }
            else
            {
                string suffix = ConfigStore.CarrierSuffixes[_selectedCarrierIndex];
                _accountPreviewText.Text = "登录账号：" + sid + suffix;
            }
        }

        private void SetStatus(string hexDot, string shortLabel, string subText)
        {
            var c = ColorFromHex(hexDot);
            var solid = BrushFromHex(hexDot);
            _statusDot.Fill = solid;
            _statusGlowDot.Fill = solid;
            _statusPillText.Text = shortLabel;
            _statusPillText.Foreground = BrushFromHex("#E4E4E7");
            _statusPill.Background = new SolidColorBrush(MediaColor.FromArgb(20, c.R, c.G, c.B));
            _statusPill.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(56, c.R, c.G, c.B));
            _statusSubText.Text = subText;
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            _loginBtn.IsEnabled = !busy;
            _logoutBtn.IsEnabled = !busy;
            _checkBtn.IsEnabled = !busy;
            _refreshNetBtn.IsEnabled = !busy;
            _autoSwitchBtn.IsEnabled = !busy;
            _saveBtn.IsEnabled = !busy;
        }

        private void AppendLog(string message)
        {
            string line = string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, message);
            _logBox.AppendText(line + Environment.NewLine);
            _logBox.ScrollToEnd();
        }

        private static string TrimLog(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "(空响应)";
            string clean = Regex.Replace(text, "\\s+", " ").Trim();
            return clean.Length > 420 ? clean.Substring(0, 420) + "…" : clean;
        }

        // ---------------- UI 控件工厂 ----------------

        private static Border CreateNetChip(string defaultText, out TextBlock label)
        {
            label = new TextBlock
            {
                Text = defaultText,
                FontSize = 11,
                Foreground = BrushFromHex("#A1A1AA"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            return new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = BrushFromHex("#18181B"),
                BorderBrush = BrushFromHex("#27272A"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 2.5, 7, 2.5),
                Margin = new Thickness(0, 0, 6, 0),
                Child = label
            };
        }

        private static Border CreateInputFrame(Thickness margin)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = BrushFromHex("#0E0E10"),
                BorderBrush = BrushFromHex("#27272A"),
                BorderThickness = new Thickness(1),
                Margin = margin
            };
        }

        private static void SetInputFocused(Border frame, bool focused)
        {
            frame.BorderBrush = focused ? BrushFromHex("#52525B") : BrushFromHex("#27272A");
        }

        private Button CreateEmbeddedEyeButton()
        {
            _eyeIconPath = new WpfPath
            {
                Data = Geometry.Parse("M 2,8 C 3.8,4.6 6.2,3 9,3 C 11.8,3 14.2,4.6 16,8 C 14.2,11.4 11.8,13 9,13 C 6.2,13 3.8,11.4 2,8 Z M 6.8,8 A 2.2,2.2 0 1 0 11.2,8 A 2.2,2.2 0 1 0 6.8,8 Z"),
                Stroke = BrushFromHex("#71717A"),
                StrokeThickness = 1.35,
                Stretch = Stretch.None,
                Width = 18,
                Height = 16,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var btn = new Button
            {
                Content = _eyeIconPath,
                Width = 32,
                Height = 31,
                Margin = new Thickness(0, 0, 2, 0),
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "显示密码"
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 5, BrushFromHex("#1F1F23"), null);
            return btn;
        }

        private static Button CreateRefreshIconButton()
        {
            var btn = new Button
            {
                Content = "↻",
                Width = 24,
                Height = 22,
                FontSize = 13,
                Foreground = BrushFromHex("#A1A1AA"),
                Background = BrushFromHex("#18181B"),
                BorderBrush = BrushFromHex("#27272A"),
                BorderThickness = new Thickness(1),
                ToolTip = "刷新网络探测与在线状态",
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 5, BrushFromHex("#27272A"), BrushFromHex("#F4F4F5"));
            return btn;
        }

        private static ToggleButton CreateSegmentButton(string text)
        {
            var btn = new ToggleButton
            {
                Content = text,
                Height = 26,
                FontSize = 12,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
                Background = MediaBrushes.Transparent,
                BorderBrush = MediaBrushes.Transparent
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(ToggleButton), 4, BrushFromHex("#1F1F23"), null);
            return btn;
        }

        private static Button CreatePrimaryButton(string text, double height)
        {
            var btn = new Button
            {
                Content = text,
                Height = height,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#111113"),
                Background = BrushFromHex("#ECECEF"),
                BorderBrush = BrushFromHex("#FFFFFF"),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(
                typeof(Button),
                6,
                BrushFromHex("#FFFFFF"),
                null);
            return btn;
        }

        private static Button CreateGlassButton(string text, double height)
        {
            var btn = new Button
            {
                Content = text,
                Height = height,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex("#D4D4D8"),
                Background = BrushFromHex("#1C1C20"),
                BorderBrush = BrushFromHex("#2E2E33"),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 6, BrushFromHex("#27272B"), BrushFromHex("#F4F4F5"));
            return btn;
        }

        private static Button CreateWindowIconButton(string symbol, string tooltip, string fgHex, string hoverFgHex, string hoverBgHex)
        {
            var btn = new Button
            {
                Content = symbol,
                Width = 26,
                Height = 24,
                Margin = new Thickness(4, 0, 0, 0),
                FontSize = 11,
                Foreground = BrushFromHex(fgHex),
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                ToolTip = tooltip,
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 5, BrushFromHex(hoverBgHex), BrushFromHex(hoverFgHex));
            return btn;
        }

        private static Button CreateGhostLinkButton(string text, string fgHex, string hoverBgHex)
        {
            var btn = new Button
            {
                Content = text,
                FontSize = 11.5,
                Foreground = BrushFromHex(fgHex),
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(5, 2, 5, 2),
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 4, BrushFromHex(hoverBgHex), null);
            return btn;
        }

        private static Button CreateToggleSwitch(out Border track, out Border thumb, out TranslateTransform thumbTransform)
        {
            thumbTransform = new TranslateTransform(0, 0);
            thumb = new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(7),
                Background = BrushFromHex("#A1A1AA"),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2.5, 0, 0, 0),
                RenderTransform = thumbTransform
            };
            track = new Border
            {
                Width = 38,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = BrushFromHex("#27272A"),
                BorderBrush = BrushFromHex("#3F3F46"),
                BorderThickness = new Thickness(1),
                Child = thumb
            };
            var btn = new Button
            {
                Content = track,
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 10, null, null);
            return btn;
        }

        private static ControlTemplate CreateRoundedButtonTemplate(Type targetType, double radius, MediaBrush hoverBrush, MediaBrush hoverFgBrush)
        {
            var tpl = new ControlTemplate(targetType);
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));

            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.Name = "cp";
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            tpl.VisualTree = bd;

            if (hoverBrush != null || hoverFgBrush != null)
            {
                var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                if (hoverBrush != null) hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBrush, "bd"));
                if (hoverFgBrush != null) hover.Setters.Add(new Setter(Control.ForegroundProperty, hoverFgBrush));
                tpl.Triggers.Add(hover);
            }

            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5, "bd"));
            tpl.Triggers.Add(disabled);

            return tpl;
        }

        private static MediaColor ColorFromHex(string hex)
        {
            return (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        }

        private static SolidColorBrush BrushFromHex(string hex)
        {
            var b = new SolidColorBrush(ColorFromHex(hex));
            b.Freeze();
            return b;
        }

        private static DrawingIcon CreateAppIcon()
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                var associated = DrawingIcon.ExtractAssociatedIcon(exePath);
                if (associated != null) return associated;
            }
            catch { }

            using (var bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var bg = new DrawingSolidBrush(DrawingColor.FromArgb(20, 20, 22)))
                    g.FillEllipse(bg, 1, 1, 30, 30);
                using (var borderPen = new DrawingPen(DrawingColor.FromArgb(72, 72, 80), 1.4f))
                    g.DrawEllipse(borderPen, 1.5f, 1.5f, 29, 29);
                using (var whiteBrush = new DrawingSolidBrush(DrawingColor.FromArgb(244, 244, 245)))
                {
                    var pts = new[]
                    {
                        new System.Drawing.PointF(16f, 6.5f),
                        new System.Drawing.PointF(24.5f, 23.5f),
                        new System.Drawing.PointF(20.8f, 23.5f),
                        new System.Drawing.PointF(16f, 13.8f),
                        new System.Drawing.PointF(11.2f, 23.5f),
                        new System.Drawing.PointF(7.5f, 23.5f)
                    };
                    g.FillPolygon(whiteBrush, pts);
                }

                using (var pngStream = new MemoryStream())
                using (var icoStream = new MemoryStream())
                using (var bw = new BinaryWriter(icoStream))
                {
                    bmp.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
                    byte[] pngBytes = pngStream.ToArray();
                    bw.Write((ushort)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)1);
                    bw.Write((byte)32);
                    bw.Write((byte)32);
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)32);
                    bw.Write((uint)pngBytes.Length);
                    bw.Write((uint)22);
                    bw.Write(pngBytes);
                    bw.Flush();
                    icoStream.Position = 0;
                    return new DrawingIcon(icoStream);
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
                ? System.IO.Path.Combine(baseDir, "guet_drcom.config.json")
                : envCfg;
            string envLog = Environment.GetEnvironmentVariable("AUTO_LOG");
            string logPath = string.IsNullOrWhiteSpace(envLog)
                ? System.IO.Path.Combine(baseDir, "guet_drcom.log")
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
                    try
                    {
                        acquired = mutex.WaitOne(wait);
                    }
                    catch (AbandonedMutexException)
                    {
                        acquired = true;
                    }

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
                try
                {
                    online = client.CheckOnlineAsync(CancellationToken.None).GetAwaiter().GetResult();
                }
                catch
                {
                    online = false;
                }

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

                    if (loginEx != null || (li != null && li.Item1))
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
                    else
                    {
                        WriteLog(logPath, "✗ 自动重连失败：" + (li == null ? "空响应" : (string.IsNullOrWhiteSpace(li.Item3) ? li.Item2 : li.Item3)));
                        return 1;
                    }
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

        private static void RotateLogIfNeeded(string logPath)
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

        private static void WriteLog(string logPath, string msg)
        {
            try
            {
                string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}{2}", DateTime.Now, msg, Environment.NewLine);
                File.AppendAllText(logPath, line, new UTF8Encoding(false));
            }
            catch { }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Any(a => string.Equals(a, "--check", StringComparison.OrdinalIgnoreCase)))
            {
                return HeadlessChecker.Run(args);
            }

            bool createdNew;
            using (var mutex = new Mutex(true, "Local\\GUET_DrCOM_GUI_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, NativeMethods.WM_SHOWME, IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }

                var app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.Run(new MainWindow());
                return 0;
            }
        }
    }
}
