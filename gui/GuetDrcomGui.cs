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
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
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

namespace GuetDrcomGui
{
    internal sealed class DrcomConfig
    {
        public string StudentId { get; set; }
        public int CarrierId { get; set; }
        public string CarrierName { get; set; }
        public string Account { get; set; }
        public string PasswordEncrypted { get; set; }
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
            _http = new HttpClient(_handler) { Timeout = TimeSpan.FromSeconds(8) };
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

            if (!string.IsNullOrWhiteSpace(ipv4))
            {
                foreach (var nic in allNics)
                {
                    var props = nic.GetIPProperties();
                    if (props.UnicastAddresses.Any(u => u.Address.AddressFamily == AddressFamily.InterNetwork &&
                                                        u.Address.ToString() == ipv4))
                    {
                        matched = nic;
                        break;
                    }
                }
            }

            if (matched == null && allNics.Count > 0)
            {
                matched = allNics.FirstOrDefault(n =>
                    n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                    ?? allNics[0];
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
            var resp = await _http.GetAsync(StatusUrl, ct);
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            string page = DecodeGbkPreferred(bytes);
            return page.Contains("注销页");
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
            string body = await SendQueryAsync(LogoutUrl, pairs, ct);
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
            string body = await SendQueryAsync(LoginUrl, pairs, ct);
            bool ok = IsResultSuccess(body);
            string detail = ok ? "" : ExtractErrorDetail(body);
            return Tuple.Create(ok, body, detail);
        }

        private async Task<string> SendQueryAsync(string baseUrl, IEnumerable<Tuple<string, string>> pairs, CancellationToken ct)
        {
            string query = string.Join("&", pairs.Select(p =>
                Uri.EscapeDataString(p.Item1 ?? "") + "=" + Uri.EscapeDataString(p.Item2 ?? "")));
            string url = baseUrl + "?" + query;
            var resp = await _http.GetAsync(url, ct);
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            return DecodeUtf8OrGbk(bytes);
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

        public static void Save(string path, string studentId, string plainPassword, int carrierIndex)
        {
            if (carrierIndex < 0 || carrierIndex >= CarrierNames.Length) carrierIndex = 0;
            string account = studentId + CarrierSuffixes[carrierIndex];
            var cfg = new DrcomConfig
            {
                StudentId = studentId,
                CarrierId = carrierIndex + 1,
                CarrierName = CarrierNames[carrierIndex],
                Account = account,
                PasswordEncrypted = EncryptPassword(plainPassword)
            };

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
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"StudentId\": " + esc(cfg.StudentId) + ",");
            sb.AppendLine("  \"CarrierId\": " + cfg.CarrierId + ",");
            sb.AppendLine("  \"CarrierName\": " + esc(cfg.CarrierName) + ",");
            sb.AppendLine("  \"Account\": " + esc(cfg.Account) + ",");
            sb.AppendLine("  \"PasswordEncrypted\": " + esc(cfg.PasswordEncrypted));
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
            e.TextColor = e.Item.Selected ? DrawingColor.FromArgb(241, 245, 249) : DrawingColor.FromArgb(203, 213, 225);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.ContentRectangle.Top + e.Item.ContentRectangle.Height / 2;
            using (var pen = new DrawingPen(DrawingColor.FromArgb(38, 44, 61)))
            {
                e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
            }
        }

        private sealed class DarkColorTable : Forms.ProfessionalColorTable
        {
            public override DrawingColor ToolStripDropDownBackground { get { return DrawingColor.FromArgb(18, 21, 30); } }
            public override DrawingColor ImageMarginGradientBegin { get { return DrawingColor.FromArgb(18, 21, 30); } }
            public override DrawingColor ImageMarginGradientMiddle { get { return DrawingColor.FromArgb(18, 21, 30); } }
            public override DrawingColor ImageMarginGradientEnd { get { return DrawingColor.FromArgb(18, 21, 30); } }
            public override DrawingColor MenuBorder { get { return DrawingColor.FromArgb(38, 44, 61); } }
            public override DrawingColor MenuItemBorder { get { return DrawingColor.FromArgb(59, 68, 99); } }
            public override DrawingColor MenuItemSelected { get { return DrawingColor.FromArgb(30, 36, 54); } }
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

        private Button _logToggleBtn;
        private Border _logPanel;
        private TextBox _logBox;

        private Forms.NotifyIcon _trayIcon;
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
            Width = 446;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            FontFamily = new MediaFontFamily("Segoe UI, Microsoft YaHei UI, sans-serif");
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            Opacity = 0;

            _appDrawingIcon = CreateAppIcon();
            BuildUi();
            SetupTrayIcon();

            _saveFeedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
            _saveFeedbackTimer.Tick += (s, e) =>
            {
                _saveFeedbackTimer.Stop();
                if (_saveBtn != null)
                {
                    _saveBtn.Content = "保存配置";
                    _saveBtn.Foreground = BrushFromHex("#818CF8");
                }
            };

            Loaded += async (s, e) =>
            {
                BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                });
                StartStatusPulse();
                LoadSavedConfig();
                RefreshNetworkInfo(false);
                RefreshAutoTaskStatus();
                await RunCheckAsync(true);
            };

            Closing += (s, e) =>
            {
                if (!_allowExit)
                {
                    e.Cancel = true;
                    Hide();
                    if (_trayIcon != null)
                    {
                        _trayIcon.ShowBalloonTip(1800, "GUET Dr.COM", "已最小化到系统托盘，双击图标可恢复界面。", Forms.ToolTipIcon.None);
                    }
                }
            };
        }

        private void BuildUi()
        {
            var outer = new Border
            {
                Margin = new Thickness(16),
                CornerRadius = new CornerRadius(18),
                Background = BrushFromHex("#0B0D12"),
                BorderBrush = BrushFromHex("#232838"),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 28,
                    ShadowDepth = 8,
                    Direction = 270,
                    Opacity = 0.62,
                    Color = MediaColor.FromRgb(0, 0, 0)
                }
            };

            // 使用 Grid 叠放顶部氛围极光层和内容层
            var layerHost = new Grid { ClipToBounds = true };

            // 顶部极光微光（克制、深邃、反重力空间感）
            var auroraLayer = new Grid { IsHitTestVisible = false };
            var indigoAurora = new Border
            {
                CornerRadius = new CornerRadius(17, 17, 0, 0),
                Height = 200,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new MediaRadialGradientBrush(
                    new MediaGradientStopCollection
                    {
                        new MediaGradientStop(MediaColor.FromArgb(36, 99, 102, 241), 0.0),
                        new MediaGradientStop(MediaColor.FromArgb(14, 99, 102, 241), 0.45),
                        new MediaGradientStop(MediaColor.FromArgb(0, 11, 13, 18), 1.0)
                    })
                {
                    Center = new MediaPoint(0.28, 0.0),
                    GradientOrigin = new MediaPoint(0.28, 0.0),
                    RadiusX = 0.72,
                    RadiusY = 0.95
                }
            };
            var cyanAurora = new Border
            {
                CornerRadius = new CornerRadius(17, 17, 0, 0),
                Height = 180,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new MediaRadialGradientBrush(
                    new MediaGradientStopCollection
                    {
                        new MediaGradientStop(MediaColor.FromArgb(20, 34, 211, 238), 0.0),
                        new MediaGradientStop(MediaColor.FromArgb(0, 11, 13, 18), 1.0)
                    })
                {
                    Center = new MediaPoint(0.76, 0.0),
                    GradientOrigin = new MediaPoint(0.76, 0.0),
                    RadiusX = 0.56,
                    RadiusY = 0.85
                }
            };
            // 顶部 1px 极细高光折射条
            var topHighlight = new Border
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(28, 0, 28, 0),
                Background = new MediaLinearGradientBrush(
                    new MediaGradientStopCollection
                    {
                        new MediaGradientStop(MediaColor.FromArgb(0, 129, 140, 248), 0.0),
                        new MediaGradientStop(MediaColor.FromArgb(100, 129, 140, 248), 0.38),
                        new MediaGradientStop(MediaColor.FromArgb(85, 34, 211, 238), 0.65),
                        new MediaGradientStop(MediaColor.FromArgb(0, 34, 211, 238), 1.0)
                    },
                    new MediaPoint(0, 0),
                    new MediaPoint(1, 0))
            };
            auroraLayer.Children.Add(indigoAurora);
            auroraLayer.Children.Add(cyanAurora);
            auroraLayer.Children.Add(topHighlight);
            layerHost.Children.Add(auroraLayer);

            var rootStack = new StackPanel();

            // 1. 极简顶部栏（可拖动）
            var titleBar = new Border
            {
                Background = MediaBrushes.Transparent,
                Padding = new Thickness(18, 15, 13, 8),
                CornerRadius = new CornerRadius(18, 18, 0, 0)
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

            // Antigravity 星轨/双弧矢量几何 Logo
            var logoCanvas = new Canvas { Width = 24, Height = 24, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
            var logoGradient = new MediaLinearGradientBrush(
                ColorFromHex("#818CF8"),
                ColorFromHex("#22D3EE"),
                new MediaPoint(0, 0),
                new MediaPoint(1, 1));
            var orbitArc1 = new WpfPath
            {
                Data = Geometry.Parse("M 4,14 C 5.5,6.5 14,3.5 20,7.5"),
                Stroke = logoGradient,
                StrokeThickness = 2.0,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            var orbitArc2 = new WpfPath
            {
                Data = Geometry.Parse("M 20,10 C 18.5,17.5 10,20.5 4,16.5"),
                Stroke = logoGradient,
                StrokeThickness = 2.0,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Opacity = 0.78
            };
            var coreStar = new Ellipse
            {
                Width = 4.5,
                Height = 4.5,
                Fill = logoGradient
            };
            Canvas.SetLeft(coreStar, 9.75);
            Canvas.SetTop(coreStar, 9.75);
            logoCanvas.Children.Add(orbitArc1);
            logoCanvas.Children.Add(orbitArc2);
            logoCanvas.Children.Add(coreStar);
            brandPanel.Children.Add(logoCanvas);

            brandPanel.Children.Add(new TextBlock
            {
                Text = "GUET Dr.COM",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#F1F5F9"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });

            // Live 状态胶囊（含脉冲呼吸光点）
            _statusPill = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 3, 9, 3),
                Background = BrushFromHex("#181C28"),
                BorderBrush = BrushFromHex("#282F42"),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center
            };
            var pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var dotHost = new Grid { Width = 10, Height = 10, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            _statusGlowDot = new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = BrushFromHex("#6366F1"),
                Opacity = 0.35
            };
            _statusDot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = BrushFromHex("#6366F1"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            dotHost.Children.Add(_statusGlowDot);
            dotHost.Children.Add(_statusDot);
            _statusPillText = new TextBlock
            {
                Text = "检测中",
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex("#CBD5E1"),
                VerticalAlignment = VerticalAlignment.Center
            };
            pillRow.Children.Add(dotHost);
            pillRow.Children.Add(_statusPillText);
            _statusPill.Child = pillRow;
            brandPanel.Children.Add(_statusPill);
            titleGrid.Children.Add(brandPanel);

            // 窗口控制按钮
            var winBtnPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var minBtn = CreateWindowIconButton("—", "最小化到托盘", "#64748B", "#F1F5F9", "#1E2436");
            minBtn.Click += (s, e) => Hide();
            var closeBtn = CreateWindowIconButton("✕", "退出程序", "#64748B", "#F43F5E", "#2D161E");
            closeBtn.Click += (s, e) => ExitApplication();
            winBtnPanel.Children.Add(minBtn);
            winBtnPanel.Children.Add(closeBtn);
            Grid.SetColumn(winBtnPanel, 1);
            titleGrid.Children.Add(winBtnPanel);

            titleBar.Child = titleGrid;
            rootStack.Children.Add(titleBar);

            // 主体内容
            var body = new StackPanel { Margin = new Thickness(18, 2, 18, 16) };

            // 2. 状态副标题 & 网络信息芯片条
            _statusSubText = new TextBlock
            {
                Text = "直连门户 " + _client.ServerIp + "（已绕过系统代理）",
                FontSize = 12,
                Foreground = BrushFromHex("#94A3B8"),
                Margin = new Thickness(2, 0, 0, 10),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            body.Children.Add(_statusSubText);

            var chipsGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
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

            // 3. 紧凑现代账号卡片
            var accountCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 14, 14, 12),
                Margin = new Thickness(0, 0, 0, 12),
                Background = BrushFromHex("#12151E"),
                BorderBrush = BrushFromHex("#1F2433"),
                BorderThickness = new Thickness(1)
            };
            var accountStack = new StackPanel();

            // 学号输入框（带占位符）
            _studentFrame = CreateInputFrame(new Thickness(0, 0, 0, 10));
            var studentHost = new Grid();
            _studentPlaceholder = new TextBlock
            {
                Text = "输入学号",
                FontSize = 13,
                Foreground = BrushFromHex("#475569"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 12, 0),
                IsHitTestVisible = false
            };
            _studentIdBox = new TextBox
            {
                Height = 36,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex("#F1F5F9"),
                CaretBrush = BrushFromHex("#818CF8"),
                BorderThickness = new Thickness(0),
                SelectionBrush = BrushFromHex("#4F46E5")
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

            // 密码输入框（内嵌显隐按钮，无边框割裂）
            _passwordFrame = CreateInputFrame(new Thickness(0, 0, 0, 11));
            var pwdGrid = new Grid();
            pwdGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pwdGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var pwdTextHost = new Grid();
            _passwordPlaceholder = new TextBlock
            {
                Text = "输入校园网密码",
                FontSize = 13,
                Foreground = BrushFromHex("#475569"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 4, 0),
                IsHitTestVisible = false
            };
            _passwordBox = new PasswordBox
            {
                Height = 36,
                Padding = new Thickness(12, 0, 4, 0),
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex("#F1F5F9"),
                CaretBrush = BrushFromHex("#818CF8"),
                BorderThickness = new Thickness(0),
                SelectionBrush = BrushFromHex("#4F46E5")
            };
            _passwordPlainBox = new TextBox
            {
                Height = 36,
                Padding = new Thickness(12, 0, 4, 0),
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex("#F1F5F9"),
                CaretBrush = BrushFromHex("#818CF8"),
                BorderThickness = new Thickness(0),
                SelectionBrush = BrushFromHex("#4F46E5"),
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

            // 一体式分段运营商选择器（Segmented Control）
            var segGroove = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = BrushFromHex("#090B10"),
                BorderBrush = BrushFromHex("#1E2330"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(3)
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
            var previewGrid = new Grid { Margin = new Thickness(2, 10, 2, 0) };
            previewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            previewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _accountPreviewText = new TextBlock
            {
                Text = "登录账号：未填写学号",
                FontSize = 11.5,
                Foreground = BrushFromHex("#64748B"),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            previewGrid.Children.Add(_accountPreviewText);

            _saveBtn = CreateGhostLinkButton("保存配置", "#818CF8", "#1E2235");
            _saveBtn.Click += (s, e) => SaveConfigFromUi(true);
            Grid.SetColumn(_saveBtn, 1);
            previewGrid.Children.Add(_saveBtn);
            accountStack.Children.Add(previewGrid);

            accountCard.Child = accountStack;
            body.Children.Add(accountCard);

            // 4. 主操作栏
            var actionGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.15, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _loginBtn = CreatePrimaryButton("连接校园网", 40);
            _loginBtn.Click += async (s, e) => await RunLoginAsync();
            Grid.SetColumn(_loginBtn, 0);
            actionGrid.Children.Add(_loginBtn);

            _logoutBtn = CreateGlassButton("注销", 40);
            _logoutBtn.Click += async (s, e) => await RunLogoutAsync();
            Grid.SetColumn(_logoutBtn, 2);
            actionGrid.Children.Add(_logoutBtn);

            _checkBtn = CreateGlassButton("检测", 40);
            _checkBtn.Click += async (s, e) => await RunCheckAsync(false);
            Grid.SetColumn(_checkBtn, 4);
            actionGrid.Children.Add(_checkBtn);
            body.Children.Add(actionGrid);

            // 5. 保活滑动开关 & 暗夜终端日志面板
            var footerCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 11, 14, 10),
                Background = BrushFromHex("#12151E"),
                BorderBrush = BrushFromHex("#1F2433"),
                BorderThickness = new Thickness(1)
            };
            var footerStack = new StackPanel();

            var autoGrid = new Grid();
            autoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            autoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var autoLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            autoLeft.Children.Add(new TextBlock
            {
                Text = "开机自启 & 掉线重连",
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex("#E2E8F0")
            });
            autoLeft.Children.Add(new TextBlock
            {
                Text = "计划任务后台无窗保活",
                FontSize = 10.5,
                Foreground = BrushFromHex("#64748B"),
                Margin = new Thickness(0, 2, 0, 0)
            });
            autoGrid.Children.Add(autoLeft);

            _autoSwitchBtn = CreateToggleSwitch(out _autoSwitchTrack, out _autoSwitchThumb, out _autoThumbTransform);
            _autoSwitchBtn.Click += async (s, e) => await ToggleAutoTaskAsync();
            Grid.SetColumn(_autoSwitchBtn, 1);
            autoGrid.Children.Add(_autoSwitchBtn);
            footerStack.Children.Add(autoGrid);

            footerStack.Children.Add(new Border
            {
                Height = 1,
                Background = BrushFromHex("#1B202E"),
                Margin = new Thickness(0, 10, 0, 8)
            });

            var logBar = new Grid();
            logBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            logBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _logToggleBtn = CreateGhostLinkButton("▸ 实时日志", "#94A3B8", "#1B202E");
            _logToggleBtn.HorizontalAlignment = HorizontalAlignment.Left;
            _logToggleBtn.Click += (s, e) => ToggleLogPanel();
            logBar.Children.Add(_logToggleBtn);

            var logActions = new StackPanel { Orientation = Orientation.Horizontal };
            var openLogBtn = CreateGhostLinkButton("打开文件", "#64748B", "#1B202E");
            openLogBtn.Margin = new Thickness(0, 0, 8, 0);
            openLogBtn.Click += (s, e) => OpenLogFile();
            var clearLogBtn = CreateGhostLinkButton("清空", "#64748B", "#1B202E");
            clearLogBtn.Click += (s, e) => _logBox.Clear();
            logActions.Children.Add(openLogBtn);
            logActions.Children.Add(clearLogBtn);
            Grid.SetColumn(logActions, 1);
            logBar.Children.Add(logActions);
            footerStack.Children.Add(logBar);

            _logPanel = new Border
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 8, 0, 2),
                CornerRadius = new CornerRadius(9),
                Background = BrushFromHex("#07090D"),
                BorderBrush = BrushFromHex("#1A1F2C"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 7, 9, 7)
            };
            _logBox = new TextBox
            {
                Height = 124,
                IsReadOnly = true,
                BorderThickness = new Thickness(0),
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex("#94A3B8"),
                FontFamily = new MediaFontFamily("Consolas, Cascadia Mono, monospace"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            _logPanel.Child = _logBox;
            footerStack.Children.Add(_logPanel);

            footerCard.Child = footerStack;
            body.Children.Add(footerCard);

            rootStack.Children.Add(body);
            layerHost.Children.Add(rootStack);
            outer.Child = layerHost;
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

        private void SetupTrayIcon()
        {
            var menu = new Forms.ContextMenuStrip
            {
                Renderer = new DarkMenuRenderer(),
                ShowImageMargin = false
            };
            menu.Items.Add("显示主窗口", null, (s, e) => ShowMainWindow());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("连接校园网", null, (s, e) => Dispatcher.InvokeAsync(() => RunLoginAsync()));
            menu.Items.Add("注销会话", null, (s, e) => Dispatcher.InvokeAsync(() => RunLogoutAsync()));
            menu.Items.Add("检测状态", null, (s, e) => Dispatcher.InvokeAsync(() => RunCheckAsync(false)));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => Dispatcher.Invoke(ExitApplication));

            _trayIcon = new Forms.NotifyIcon
            {
                Icon = _appDrawingIcon,
                Text = "GUET Dr.COM 校园网认证",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (s, e) => Dispatcher.Invoke(ShowMainWindow);
        }

        private void ShowMainWindow()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private void ExitApplication()
        {
            _allowExit = true;
            if (_saveFeedbackTimer != null) _saveFeedbackTimer.Stop();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            if (_appDrawingIcon != null)
            {
                _appDrawingIcon.Dispose();
                _appDrawingIcon = null;
            }
            _client.Dispose();
            Close();
            Application.Current.Shutdown();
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
                ConfigStore.Save(_configPath, studentId, password, _selectedCarrierIndex);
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
            SetStatus("#6366F1", "检测中", "直连门户 " + _client.ServerIp + "（已绕过系统代理）");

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
            try
            {
                SetStatus("#6366F1", "认证中", "步骤 1/2：正在清理旧会话…");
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
                        SetStatus("#6366F1", "等待释放", "等待门户释放旧会话（" + sec + "s），避免风控拦截");
                        _loginBtn.Content = "等待释放 " + sec + "s…";
                        await Task.Delay(1000);
                    }
                }
                else if (!logoutOk)
                {
                    AppendLog("  当前无活跃旧会话，跳过等待直接登录。");
                }

                SetStatus("#6366F1", "认证中", "步骤 2/2：正在认证账号 " + account);
                _loginBtn.Content = "正在认证…";
                AppendLog("[2/2] 正在提交登录认证（" + account + "）…");

                var loginRes = await _client.LoginAsync(account, password, _network, CancellationToken.None);
                AppendLog("  登录响应：" + TrimLog(loginRes.Item2));

                if (loginRes.Item1)
                {
                    SetStatus("#10B981", "在线", "账号 " + account + " 已接入校园网");
                    AppendLog("✓ 登录成功！");
                }
                else
                {
                    string reason = string.IsNullOrWhiteSpace(loginRes.Item3)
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
            SetStatus("#6366F1", "注销中", "正在向门户发送下线请求…");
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

        private void RefreshAutoTaskStatus()
        {
            bool enabled = false;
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
                    p.WaitForExit(3000);
                    enabled = (p.ExitCode == 0);
                }
            }
            catch { }

            _isAutoEnabled = enabled;
            UpdateToggleSwitchVisual(enabled, true);
        }

        private void UpdateToggleSwitchVisual(bool on, bool animate)
        {
            if (_autoSwitchTrack == null || _autoSwitchThumb == null || _autoThumbTransform == null) return;
            if (on)
            {
                _autoSwitchTrack.Background = new MediaLinearGradientBrush(
                    ColorFromHex("#6366F1"),
                    ColorFromHex("#3B82F6"),
                    new MediaPoint(0, 0),
                    new MediaPoint(1, 0));
                _autoSwitchTrack.BorderBrush = BrushFromHex("#818CF8");
                _autoSwitchThumb.Background = BrushFromHex("#FFFFFF");
            }
            else
            {
                _autoSwitchTrack.Background = BrushFromHex("#262B3A");
                _autoSwitchTrack.BorderBrush = BrushFromHex("#32394D");
                _autoSwitchThumb.Background = BrushFromHex("#CBD5E1");
            }

            double targetX = on ? 18.0 : 0.0;
            if (animate)
            {
                var slide = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(160))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                _autoThumbTransform.BeginAnimation(TranslateTransform.XProperty, slide);
            }
            else
            {
                _autoThumbTransform.X = targetX;
            }
            _autoSwitchBtn.ToolTip = on ? "已启用后台保活，点击关闭" : "未启用后台保活，点击开启";
        }

        private async Task ToggleAutoTaskAsync()
        {
            if (_isBusy) return;
            if (!File.Exists(_psScriptPath))
            {
                MessageBox.Show("未在程序同目录找到 guet_drcom.ps1，无法管理计划任务。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!_isAutoEnabled && !SaveConfigFromUi(true)) return;

            string subCmd = _isAutoEnabled ? "disable" : "auto";
            SetBusy(true);
            AppendLog("正在执行计划任务操作：" + subCmd + " …");

            try
            {
                var result = await Task.Run(() => RunPowerShellSubcommand(subCmd, false));
                if (result.Item1 != 0 && (result.Item2.Contains("拒绝访问") || result.Item2.Contains("Access") || result.Item2.Contains("管理员")))
                {
                    AppendLog("普通权限注册计划任务受限，正在请求管理员权限（UAC）…");
                    result = await Task.Run(() => RunPowerShellSubcommand(subCmd, true));
                }

                if (!string.IsNullOrWhiteSpace(result.Item2))
                {
                    foreach (var line in result.Item2.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        AppendLog("  " + line.Trim());
                }

                RefreshAutoTaskStatus();
                if (result.Item1 == 0)
                {
                    AppendLog(_isAutoEnabled ? "✓ 自动重连计划任务已启用。" : "✓ 自动重连计划任务已关闭。");
                }
                else
                {
                    AppendLog("✗ 计划任务操作失败（退出码 " + result.Item1 + "）。");
                }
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

        private Tuple<int, string> RunPowerShellSubcommand(string subCmd, bool elevated)
        {
            string args = string.Format("-NoProfile -ExecutionPolicy Bypass -File \"{0}\" {1}", _psScriptPath, subCmd);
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
                _eyeIconPath.Stroke = BrushFromHex("#818CF8");
                _togglePwdBtn.ToolTip = "隐藏密码";
            }
            else
            {
                _passwordBox.Password = _passwordPlainBox.Text;
                _passwordPlainBox.Visibility = Visibility.Collapsed;
                _passwordBox.Visibility = Visibility.Visible;
                _eyeIconPath.Data = Geometry.Parse("M 2,8 C 3.8,4.6 6.2,3 9,3 C 11.8,3 14.2,4.6 16,8 C 14.2,11.4 11.8,13 9,13 C 6.2,13 3.8,11.4 2,8 Z M 6.8,8 A 2.2,2.2 0 1 0 11.2,8 A 2.2,2.2 0 1 0 6.8,8 Z");
                _eyeIconPath.Stroke = BrushFromHex("#64748B");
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
                btn.Background = active ? BrushFromHex("#1E2436") : MediaBrushes.Transparent;
                btn.Foreground = active ? BrushFromHex("#F1F5F9") : BrushFromHex("#64748B");
                btn.BorderBrush = active ? BrushFromHex("#3B4463") : MediaBrushes.Transparent;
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
            _statusPillText.Foreground = BrushFromHex("#E2E8F0");
            _statusPill.Background = new SolidColorBrush(MediaColor.FromArgb(24, c.R, c.G, c.B));
            _statusPill.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(72, c.R, c.G, c.B));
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
            return clean.Length > 180 ? clean.Substring(0, 180) + "…" : clean;
        }

        // ---------------- UI 控件工厂 ----------------

        private static Border CreateNetChip(string defaultText, out TextBlock label)
        {
            label = new TextBlock
            {
                Text = defaultText,
                FontSize = 11,
                Foreground = BrushFromHex("#94A3B8"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            return new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = BrushFromHex("#121621"),
                BorderBrush = BrushFromHex("#202636"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 6, 0),
                Child = label
            };
        }

        private static Border CreateInputFrame(Thickness margin)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = BrushFromHex("#090B10"),
                BorderBrush = BrushFromHex("#1E2330"),
                BorderThickness = new Thickness(1),
                Margin = margin
            };
        }

        private static void SetInputFocused(Border frame, bool focused)
        {
            frame.BorderBrush = focused ? BrushFromHex("#6366F1") : BrushFromHex("#1E2330");
            frame.Effect = focused
                ? new DropShadowEffect
                {
                    BlurRadius = 10,
                    ShadowDepth = 0,
                    Opacity = 0.28,
                    Color = ColorFromHex("#6366F1")
                }
                : null;
        }

        private Button CreateEmbeddedEyeButton()
        {
            _eyeIconPath = new WpfPath
            {
                Data = Geometry.Parse("M 2,8 C 3.8,4.6 6.2,3 9,3 C 11.8,3 14.2,4.6 16,8 C 14.2,11.4 11.8,13 9,13 C 6.2,13 3.8,11.4 2,8 Z M 6.8,8 A 2.2,2.2 0 1 0 11.2,8 A 2.2,2.2 0 1 0 6.8,8 Z"),
                Stroke = BrushFromHex("#64748B"),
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
                Width = 34,
                Height = 32,
                Margin = new Thickness(0, 0, 2, 0),
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "显示密码"
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 8, BrushFromHex("#151924"), null);
            return btn;
        }

        private static Button CreateRefreshIconButton()
        {
            var btn = new Button
            {
                Content = "↻",
                Width = 26,
                Height = 24,
                FontSize = 13.5,
                Foreground = BrushFromHex("#94A3B8"),
                Background = BrushFromHex("#121621"),
                BorderBrush = BrushFromHex("#202636"),
                BorderThickness = new Thickness(1),
                ToolTip = "刷新网络探测与在线状态",
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 8, BrushFromHex("#1E2436"), BrushFromHex("#F1F5F9"));
            return btn;
        }

        private static ToggleButton CreateSegmentButton(string text)
        {
            var btn = new ToggleButton
            {
                Content = text,
                Height = 28,
                FontSize = 12,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
                Background = MediaBrushes.Transparent,
                BorderBrush = MediaBrushes.Transparent
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(ToggleButton), 7, BrushFromHex("#171C2B"), null);
            return btn;
        }

        private static Button CreatePrimaryButton(string text, double height)
        {
            var stops = new MediaGradientStopCollection
            {
                new MediaGradientStop(ColorFromHex("#4F46E5"), 0.0),
                new MediaGradientStop(ColorFromHex("#2563EB"), 0.55),
                new MediaGradientStop(ColorFromHex("#0EA5E9"), 1.0)
            };
            var hoverStops = new MediaGradientStopCollection
            {
                new MediaGradientStop(ColorFromHex("#6366F1"), 0.0),
                new MediaGradientStop(ColorFromHex("#3B82F6"), 0.55),
                new MediaGradientStop(ColorFromHex("#22D3EE"), 1.0)
            };

            var btn = new Button
            {
                Content = text,
                Height = height,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = MediaBrushes.White,
                Background = new MediaLinearGradientBrush(stops, new MediaPoint(0, 0), new MediaPoint(1, 0)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(65, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Effect = new DropShadowEffect
                {
                    BlurRadius = 16,
                    ShadowDepth = 2,
                    Direction = 270,
                    Opacity = 0.34,
                    Color = ColorFromHex("#4F46E5")
                }
            };
            btn.Template = CreateRoundedButtonTemplate(
                typeof(Button),
                11,
                new MediaLinearGradientBrush(hoverStops, new MediaPoint(0, 0), new MediaPoint(1, 0)),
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
                Foreground = BrushFromHex("#CBD5E1"),
                Background = BrushFromHex("#161A26"),
                BorderBrush = BrushFromHex("#262C3D"),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 11, BrushFromHex("#1E2436"), BrushFromHex("#F1F5F9"));
            return btn;
        }

        private static Button CreateWindowIconButton(string symbol, string tooltip, string fgHex, string hoverFgHex, string hoverBgHex)
        {
            var btn = new Button
            {
                Content = symbol,
                Width = 28,
                Height = 26,
                Margin = new Thickness(4, 0, 0, 0),
                FontSize = 11.5,
                Foreground = BrushFromHex(fgHex),
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                ToolTip = tooltip,
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 7, BrushFromHex(hoverBgHex), BrushFromHex(hoverFgHex));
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
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 6, BrushFromHex(hoverBgHex), null);
            return btn;
        }

        private static Button CreateToggleSwitch(out Border track, out Border thumb, out TranslateTransform thumbTransform)
        {
            thumbTransform = new TranslateTransform(0, 0);
            thumb = new Border
            {
                Width = 16,
                Height = 16,
                CornerRadius = new CornerRadius(8),
                Background = BrushFromHex("#CBD5E1"),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0),
                RenderTransform = thumbTransform
            };
            track = new Border
            {
                Width = 40,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = BrushFromHex("#262B3A"),
                BorderBrush = BrushFromHex("#32394D"),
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
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 12, null, null);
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
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var bg = new DrawingSolidBrush(DrawingColor.FromArgb(11, 13, 18)))
                {
                    g.FillEllipse(bg, 1, 1, 30, 30);
                }
                using (var borderPen = new DrawingPen(DrawingColor.FromArgb(46, 54, 78), 1.5f))
                {
                    g.DrawEllipse(borderPen, 1.5f, 1.5f, 29, 29);
                }
                using (var grad = new DrawingLinearGradientBrush(
                    new DrawingRect(4, 4, 24, 24),
                    DrawingColor.FromArgb(129, 140, 248),
                    DrawingColor.FromArgb(34, 211, 238),
                    45f))
                using (var arcPen = new DrawingPen(grad, 2.8f))
                {
                    arcPen.StartCap = LineCap.Round;
                    arcPen.EndCap = LineCap.Round;
                    g.DrawArc(arcPen, 6, 7, 20, 18, 195, 145);
                    g.DrawArc(arcPen, 6, 7, 20, 18, 15, 145);
                    g.FillEllipse(grad, 13.5f, 13.5f, 5, 5);
                }
                IntPtr hIcon = bmp.GetHicon();
                return DrawingIcon.FromHandle(hIcon);
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (var mutex = new Mutex(true, "Local\\GUET_DrCOM_GUI_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("GUET Dr.COM 图形界面已在运行（请检查右下角系统托盘图标）。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.Run(new MainWindow());
            }
        }
    }
}
