using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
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
using DrawingIcon = System.Drawing.Icon;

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

        // UI 控件
        private Ellipse _statusDot;
        private TextBlock _statusTitleText;
        private TextBlock _statusSubText;
        private TextBlock _netInfoText;
        private TextBox _studentIdBox;
        private PasswordBox _passwordBox;
        private TextBox _passwordPlainBox;
        private Button _togglePwdBtn;
        private TextBlock _accountPreviewText;
        private readonly List<ToggleButton> _carrierButtons = new List<ToggleButton>();
        private Button _loginBtn;
        private Button _logoutBtn;
        private Button _checkBtn;
        private Button _saveBtn;
        private Button _refreshNetBtn;
        private Button _autoToggleBtn;
        private TextBlock _autoStatusBadge;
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
            Width = 468;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            FontFamily = new MediaFontFamily("Microsoft YaHei UI, Segoe UI, sans-serif");
            SnapsToDevicePixels = true;

            _appDrawingIcon = CreateAppIcon();
            BuildUi();
            SetupTrayIcon();

            Loaded += async (s, e) =>
            {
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
                Margin = new Thickness(14),
                CornerRadius = new CornerRadius(16),
                Background = BrushFromHex("#F6F8FC"),
                BorderBrush = BrushFromHex("#E2E8F0"),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 24,
                    ShadowDepth = 6,
                    Direction = 270,
                    Opacity = 0.16,
                    Color = MediaColor.FromRgb(15, 23, 42)
                }
            };

            var rootStack = new StackPanel();

            // 1. 顶部自定义标题栏
            var titleBar = new Border
            {
                Background = MediaBrushes.Transparent,
                Padding = new Thickness(18, 14, 14, 8),
                CornerRadius = new CornerRadius(16, 16, 0, 0)
            };
            titleBar.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Left) DragMove();
            };

            var titleGrid = new Grid();
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var brandPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var logoBadge = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 10, 0),
                Background = new MediaLinearGradientBrush(
                    ColorFromHex("#2563EB"),
                    ColorFromHex("#06B6D4"),
                    new MediaPoint(0, 0),
                    new MediaPoint(1, 1)),
                Child = new TextBlock
                {
                    Text = "G",
                    Foreground = MediaBrushes.White,
                    FontWeight = FontWeights.Bold,
                    FontSize = 14,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            brandPanel.Children.Add(logoBadge);

            var titleTextStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleTextStack.Children.Add(new TextBlock
            {
                Text = "GUET Dr.COM",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#0F172A")
            });
            titleTextStack.Children.Add(new TextBlock
            {
                Text = "桂电校园网轻量认证助手",
                FontSize = 11,
                Foreground = BrushFromHex("#64748B")
            });
            brandPanel.Children.Add(titleTextStack);
            titleGrid.Children.Add(brandPanel);

            var winBtnPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            var minBtn = CreateIconButton("—", "最小化到托盘", "#64748B", "#E2E8F0");
            minBtn.Click += (s, e) => Hide();
            var closeBtn = CreateIconButton("✕", "退出程序", "#64748B", "#FEE2E2");
            closeBtn.Click += (s, e) => ExitApplication();
            winBtnPanel.Children.Add(minBtn);
            winBtnPanel.Children.Add(closeBtn);
            Grid.SetColumn(winBtnPanel, 1);
            titleGrid.Children.Add(winBtnPanel);

            titleBar.Child = titleGrid;
            rootStack.Children.Add(titleBar);

            // 主体内容区
            var body = new StackPanel { Margin = new Thickness(18, 4, 18, 18) };

            // 2. 状态卡片（Hero Card）
            var statusCard = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 12),
                Background = new MediaLinearGradientBrush(
                    ColorFromHex("#FFFFFF"),
                    ColorFromHex("#EFF6FF"),
                    new MediaPoint(0, 0),
                    new MediaPoint(1, 1)),
                BorderBrush = BrushFromHex("#DBEAFE"),
                BorderThickness = new Thickness(1)
            };

            var statusGrid = new Grid();
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var statusLeft = new StackPanel();
            var statusRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusDot = new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = BrushFromHex("#94A3B8"),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _statusTitleText = new TextBlock
            {
                Text = "正在检测网络状态…",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#0F172A")
            };
            statusRow.Children.Add(_statusDot);
            statusRow.Children.Add(_statusTitleText);
            statusLeft.Children.Add(statusRow);

            _statusSubText = new TextBlock
            {
                Text = "直连门户 " + _client.ServerIp + "（已绕过系统代理）",
                FontSize = 11.5,
                Foreground = BrushFromHex("#475569"),
                Margin = new Thickness(18, 3, 0, 0)
            };
            statusLeft.Children.Add(_statusSubText);

            _netInfoText = new TextBlock
            {
                Text = "网卡：探测中…",
                FontSize = 11,
                Foreground = BrushFromHex("#64748B"),
                Margin = new Thickness(18, 4, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            statusLeft.Children.Add(_netInfoText);
            statusGrid.Children.Add(statusLeft);

            _refreshNetBtn = CreateSecondaryButton("刷新", 54, 28);
            _refreshNetBtn.VerticalAlignment = VerticalAlignment.Top;
            _refreshNetBtn.Click += async (s, e) =>
            {
                RefreshNetworkInfo(true);
                await RunCheckAsync(false);
            };
            Grid.SetColumn(_refreshNetBtn, 1);
            statusGrid.Children.Add(_refreshNetBtn);

            statusCard.Child = statusGrid;
            body.Children.Add(statusCard);

            // 3. 账号配置卡片
            var formCard = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(15, 13, 15, 14),
                Margin = new Thickness(0, 0, 0, 12),
                Background = MediaBrushes.White,
                BorderBrush = BrushFromHex("#E2E8F0"),
                BorderThickness = new Thickness(1)
            };

            var formStack = new StackPanel();

            var formHeader = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            formHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            formHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            formHeader.Children.Add(new TextBlock
            {
                Text = "账号配置",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#1E293B"),
                VerticalAlignment = VerticalAlignment.Center
            });
            _saveBtn = CreateGhostLinkButton("保存配置");
            _saveBtn.Click += (s, e) => SaveConfigFromUi(true);
            Grid.SetColumn(_saveBtn, 1);
            formHeader.Children.Add(_saveBtn);
            formStack.Children.Add(formHeader);

            // 学号
            formStack.Children.Add(CreateFieldLabel("学号"));
            _studentIdBox = CreateRoundedTextBox("请输入校园网学号");
            _studentIdBox.TextChanged += (s, e) => UpdateAccountPreview();
            formStack.Children.Add(_studentIdBox);

            // 密码
            formStack.Children.Add(CreateFieldLabel("密码", 10));
            var pwdGrid = new Grid();
            pwdGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pwdGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _passwordBox = CreateRoundedPasswordBox();
            _passwordPlainBox = CreateRoundedTextBox("请输入校园网密码");
            _passwordPlainBox.Visibility = Visibility.Collapsed;
            _passwordBox.PasswordChanged += (s, e) =>
            {
                if (!_isPasswordVisible) _passwordPlainBox.Text = _passwordBox.Password;
            };
            _passwordPlainBox.TextChanged += (s, e) =>
            {
                if (_isPasswordVisible) _passwordBox.Password = _passwordPlainBox.Text;
            };

            pwdGrid.Children.Add(_passwordBox);
            pwdGrid.Children.Add(_passwordPlainBox);

            _togglePwdBtn = CreateSecondaryButton("显示", 52, 34);
            _togglePwdBtn.Margin = new Thickness(8, 0, 0, 0);
            _togglePwdBtn.Click += (s, e) => TogglePasswordVisibility();
            Grid.SetColumn(_togglePwdBtn, 1);
            pwdGrid.Children.Add(_togglePwdBtn);
            formStack.Children.Add(pwdGrid);

            // 运营商胶囊选择
            formStack.Children.Add(CreateFieldLabel("运营商", 10));
            var carrierWrap = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            for (int i = 0; i < ConfigStore.CarrierNames.Length; i++)
            {
                int idx = i;
                var tb = CreateCarrierPill(ConfigStore.CarrierNames[i]);
                tb.Click += (s, e) => SelectCarrier(idx);
                _carrierButtons.Add(tb);
                carrierWrap.Children.Add(tb);
            }
            formStack.Children.Add(carrierWrap);
            SelectCarrier(0);

            _accountPreviewText = new TextBlock
            {
                Text = "登录账号：未填写学号",
                FontSize = 11.5,
                Foreground = BrushFromHex("#64748B"),
                Margin = new Thickness(2, 8, 0, 0)
            };
            formStack.Children.Add(_accountPreviewText);

            formCard.Child = formStack;
            body.Children.Add(formCard);

            // 4. 操作按钮栏
            var actionGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _loginBtn = CreatePrimaryButton("一键登录", 38);
            _loginBtn.Click += async (s, e) => await RunLoginAsync();
            Grid.SetColumn(_loginBtn, 0);
            actionGrid.Children.Add(_loginBtn);

            _logoutBtn = CreateSecondaryButton("注销", double.NaN, 38);
            _logoutBtn.Click += async (s, e) => await RunLogoutAsync();
            Grid.SetColumn(_logoutBtn, 2);
            actionGrid.Children.Add(_logoutBtn);

            _checkBtn = CreateSecondaryButton("检测", double.NaN, 38);
            _checkBtn.Click += async (s, e) => await RunCheckAsync(false);
            Grid.SetColumn(_checkBtn, 4);
            actionGrid.Children.Add(_checkBtn);

            body.Children.Add(actionGrid);

            // 5. 自动重连与日志控制栏
            var footerCard = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 10, 14, 10),
                Background = MediaBrushes.White,
                BorderBrush = BrushFromHex("#E2E8F0"),
                BorderThickness = new Thickness(1)
            };

            var footerStack = new StackPanel();

            var autoGrid = new Grid();
            autoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            autoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var autoLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var autoTitleRow = new StackPanel { Orientation = Orientation.Horizontal };
            autoTitleRow.Children.Add(new TextBlock
            {
                Text = "开机自启 & 掉线自动重连",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#1E293B")
            });
            _autoStatusBadge = new TextBlock
            {
                Text = "未启用",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#64748B"),
                Margin = new Thickness(8, 1, 0, 0)
            };
            autoTitleRow.Children.Add(_autoStatusBadge);
            autoLeft.Children.Add(autoTitleRow);
            autoLeft.Children.Add(new TextBlock
            {
                Text = "Windows 计划任务后台无窗保活（登录/唤醒/联网/每分钟）",
                FontSize = 10.5,
                Foreground = BrushFromHex("#64748B"),
                Margin = new Thickness(0, 2, 0, 0)
            });
            autoGrid.Children.Add(autoLeft);

            _autoToggleBtn = CreateSecondaryButton("开启", 64, 30);
            _autoToggleBtn.Click += async (s, e) => await ToggleAutoTaskAsync();
            Grid.SetColumn(_autoToggleBtn, 1);
            autoGrid.Children.Add(_autoToggleBtn);
            footerStack.Children.Add(autoGrid);

            // 分隔线 + 日志工具条
            footerStack.Children.Add(new Border
            {
                Height = 1,
                Background = BrushFromHex("#F1F5F9"),
                Margin = new Thickness(0, 9, 0, 7)
            });

            var logBar = new Grid();
            logBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            logBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _logToggleBtn = CreateGhostLinkButton("▸ 展开运行日志");
            _logToggleBtn.HorizontalAlignment = HorizontalAlignment.Left;
            _logToggleBtn.Click += (s, e) => ToggleLogPanel();
            logBar.Children.Add(_logToggleBtn);

            var logActions = new StackPanel { Orientation = Orientation.Horizontal };
            var openLogBtn = CreateGhostLinkButton("打开日志文件");
            openLogBtn.Margin = new Thickness(0, 0, 10, 0);
            openLogBtn.Click += (s, e) => OpenLogFile();
            var clearLogBtn = CreateGhostLinkButton("清空");
            clearLogBtn.Click += (s, e) => _logBox.Clear();
            logActions.Children.Add(openLogBtn);
            logActions.Children.Add(clearLogBtn);
            Grid.SetColumn(logActions, 1);
            logBar.Children.Add(logActions);
            footerStack.Children.Add(logBar);

            // 折叠日志区
            _logPanel = new Border
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 8, 0, 0),
                CornerRadius = new CornerRadius(8),
                Background = BrushFromHex("#0F172A"),
                Padding = new Thickness(8)
            };
            _logBox = new TextBox
            {
                Height = 128,
                IsReadOnly = true,
                BorderThickness = new Thickness(0),
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex("#E2E8F0"),
                FontFamily = new MediaFontFamily("Consolas, Cascadia Mono, monospace"),
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            _logPanel.Child = _logBox;
            footerStack.Children.Add(_logPanel);

            footerCard.Child = footerStack;
            body.Children.Add(footerCard);

            rootStack.Children.Add(body);
            outer.Child = rootStack;
            Content = outer;
        }

        private void SetupTrayIcon()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("显示主窗口", null, (s, e) => ShowMainWindow());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("一键登录", null, (s, e) => Dispatcher.InvokeAsync(() => RunLoginAsync()));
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
                    SetStatus("#2563EB", "配置已保存", "登录账号：" + account);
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
            string ipPart = string.IsNullOrWhiteSpace(_network.ClientIp) ? "无 IPv4" : _network.ClientIp;
            string macPart = string.IsNullOrWhiteSpace(_network.ClientMac) ? "无 MAC" : _network.ClientMac;
            _netInfoText.Text = string.Format("网卡：{0}  ·  {1}  ·  {2}", _network.InterfaceName, ipPart, macPart);
            if (!string.IsNullOrWhiteSpace(_network.ClientIpv6))
            {
                _netInfoText.ToolTip = "IPv6: " + _network.ClientIpv6;
            }
            if (logIt)
            {
                AppendLog(string.Format("网络探测：{0} | IPv4={1} | IPv6={2} | MAC={3}",
                    _network.InterfaceName,
                    ipPart,
                    string.IsNullOrWhiteSpace(_network.ClientIpv6) ? "未获取" : _network.ClientIpv6,
                    macPart));
            }
        }

        private async Task RunCheckAsync(bool silentOnFail)
        {
            if (_isBusy) return;
            SetBusy(true);
            SetStatus("#2563EB", "正在检测状态…", "直连门户 " + _client.ServerIp);

            try
            {
                bool online = await _client.CheckOnlineAsync(CancellationToken.None);
                if (online)
                {
                    SetStatus("#10B981", "校园网已连接", "门户返回注销页，当前会话在线");
                    AppendLog("状态检测：校园网在线 ✓");
                }
                else
                {
                    SetStatus("#F59E0B", "未登录校园网", "未检测到在线会话，可点击「一键登录」");
                    if (!silentOnFail) AppendLog("状态检测：当前未登录校园网。");
                }
            }
            catch (Exception ex)
            {
                SetStatus("#EF4444", "门户不可达", "无法连接 " + _client.ServerIp + "（请确认已接入校园网）");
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
            if (!SaveConfigFromUi(true)) return;

            RefreshNetworkInfo(true);
            if (string.IsNullOrWhiteSpace(_network.ClientIp) || string.IsNullOrWhiteSpace(_network.ClientMac))
            {
                SetStatus("#EF4444", "网络信息不完整", "无法获取本机 IPv4 或 MAC 地址");
                AppendLog("[错误] 无法获取有效的 IPv4 或 MAC 地址。");
                return;
            }

            string studentId = (_studentIdBox.Text ?? "").Trim();
            string password = _isPasswordVisible ? (_passwordPlainBox.Text ?? "") : (_passwordBox.Password ?? "");
            string account = studentId + ConfigStore.CarrierSuffixes[_selectedCarrierIndex];

            SetBusy(true);
            try
            {
                SetStatus("#2563EB", "步骤 1/2：清理旧会话…", "正在向门户发送注销请求");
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
                        SetStatus("#2563EB", "等待会话释放 (" + sec + "s)…", "避免门户风控拦截，请稍候");
                        await Task.Delay(1000);
                    }
                }
                else if (!logoutOk)
                {
                    AppendLog("  当前无活跃旧会话，跳过等待直接登录。");
                }

                SetStatus("#2563EB", "步骤 2/2：正在认证…", "登录账号：" + account);
                AppendLog("[2/2] 正在提交登录认证（" + account + "）…");

                var loginRes = await _client.LoginAsync(account, password, _network, CancellationToken.None);
                AppendLog("  登录响应：" + TrimLog(loginRes.Item2));

                if (loginRes.Item1)
                {
                    SetStatus("#10B981", "登录成功", "账号 " + account + " 已接入校园网");
                    AppendLog("✓ 登录成功！");
                }
                else
                {
                    string reason = string.IsNullOrWhiteSpace(loginRes.Item3)
                        ? "服务器未返回 result=1"
                        : loginRes.Item3;
                    SetStatus("#EF4444", "登录失败", reason);
                    AppendLog("✗ 登录失败：" + reason);
                }
            }
            catch (Exception ex)
            {
                SetStatus("#EF4444", "登录请求异常", ex.Message);
                AppendLog("✗ 请求异常：" + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task RunLogoutAsync()
        {
            if (_isBusy) return;
            RefreshNetworkInfo(true);
            if (string.IsNullOrWhiteSpace(_network.ClientIp) || string.IsNullOrWhiteSpace(_network.ClientMac))
            {
                SetStatus("#EF4444", "网络信息不完整", "无法获取本机 IPv4 或 MAC 地址");
                return;
            }

            SetBusy(true);
            SetStatus("#2563EB", "正在注销会话…", "向门户发送下线请求");
            try
            {
                var res = await _client.LogoutAsync(_network, CancellationToken.None);
                AppendLog("注销响应：" + TrimLog(res.Item2));
                if (res.Item1)
                {
                    SetStatus("#F59E0B", "已注销校园网", "当前会话已安全下线");
                    AppendLog("✓ 注销成功。");
                }
                else
                {
                    SetStatus("#F59E0B", "未返回注销成功", "当前可能已处于离线状态");
                    AppendLog("! 注销未返回 result=1。");
                }
            }
            catch (Exception ex)
            {
                SetStatus("#EF4444", "注销失败", ex.Message);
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
            if (enabled)
            {
                _autoStatusBadge.Text = "● 已启用";
                _autoStatusBadge.Foreground = BrushFromHex("#059669");
                _autoToggleBtn.Content = "关闭";
            }
            else
            {
                _autoStatusBadge.Text = "○ 未启用";
                _autoStatusBadge.Foreground = BrushFromHex("#64748B");
                _autoToggleBtn.Content = "开启";
            }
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
                _togglePwdBtn.Content = "隐藏";
            }
            else
            {
                _passwordBox.Password = _passwordPlainBox.Text;
                _passwordPlainBox.Visibility = Visibility.Collapsed;
                _passwordBox.Visibility = Visibility.Visible;
                _togglePwdBtn.Content = "显示";
            }
        }

        private void ToggleLogPanel()
        {
            _isLogExpanded = !_isLogExpanded;
            _logPanel.Visibility = _isLogExpanded ? Visibility.Visible : Visibility.Collapsed;
            _logToggleBtn.Content = _isLogExpanded ? "▾ 收起运行日志" : "▸ 展开运行日志";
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
                btn.Background = active ? BrushFromHex("#2563EB") : BrushFromHex("#F1F5F9");
                btn.Foreground = active ? MediaBrushes.White : BrushFromHex("#334155");
                btn.BorderBrush = active ? BrushFromHex("#2563EB") : BrushFromHex("#E2E8F0");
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
                _accountPreviewText.Text = "登录账号：" + sid + suffix + "（" + ConfigStore.CarrierNames[_selectedCarrierIndex] + "）";
            }
        }

        private void SetStatus(string hexDot, string title, string sub)
        {
            _statusDot.Fill = BrushFromHex(hexDot);
            _statusTitleText.Text = title;
            _statusSubText.Text = sub;
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            _loginBtn.IsEnabled = !busy;
            _logoutBtn.IsEnabled = !busy;
            _checkBtn.IsEnabled = !busy;
            _refreshNetBtn.IsEnabled = !busy;
            _autoToggleBtn.IsEnabled = !busy;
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

        private static TextBlock CreateFieldLabel(string text, double topMargin = 0)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex("#475569"),
                Margin = new Thickness(2, topMargin, 0, 4)
            };
        }

        private static TextBox CreateRoundedTextBox(string tooltip)
        {
            var tb = new TextBox
            {
                Height = 34,
                Padding = new Thickness(10, 6, 10, 6),
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = BrushFromHex("#F8FAFC"),
                Foreground = BrushFromHex("#0F172A"),
                BorderBrush = BrushFromHex("#CBD5E1"),
                BorderThickness = new Thickness(1),
                ToolTip = tooltip
            };
            tb.Template = CreateInputTemplate(false);
            return tb;
        }

        private static PasswordBox CreateRoundedPasswordBox()
        {
            var pb = new PasswordBox
            {
                Height = 34,
                Padding = new Thickness(10, 6, 10, 6),
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = BrushFromHex("#F8FAFC"),
                Foreground = BrushFromHex("#0F172A"),
                BorderBrush = BrushFromHex("#CBD5E1"),
                BorderThickness = new Thickness(1)
            };
            pb.Template = CreateInputTemplate(true);
            return pb;
        }

        private static ControlTemplate CreateInputTemplate(bool isPassword)
        {
            var tpl = new ControlTemplate(isPassword ? typeof(PasswordBox) : typeof(TextBox));
            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));

            var host = new FrameworkElementFactory(typeof(ScrollViewer));
            host.Name = "PART_ContentHost";
            host.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(host);

            tpl.VisualTree = border;

            var focusTrigger = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focusTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, BrushFromHex("#2563EB"), "bd"));
            focusTrigger.Setters.Add(new Setter(Border.BackgroundProperty, MediaBrushes.White, "bd"));
            tpl.Triggers.Add(focusTrigger);
            return tpl;
        }

        private static ToggleButton CreateCarrierPill(string text)
        {
            var btn = new ToggleButton
            {
                Content = text,
                Height = 28,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0, 0, 6, 6),
                FontSize = 12,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1)
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(ToggleButton), 14, null);
            return btn;
        }

        private static Button CreatePrimaryButton(string text, double height)
        {
            var bg = new MediaLinearGradientBrush(
                ColorFromHex("#2563EB"),
                ColorFromHex("#1D4ED8"),
                new MediaPoint(0, 0),
                new MediaPoint(1, 0));
            var hoverBg = new MediaLinearGradientBrush(
                ColorFromHex("#1D4ED8"),
                ColorFromHex("#1E40AF"),
                new MediaPoint(0, 0),
                new MediaPoint(1, 0));

            var btn = new Button
            {
                Content = text,
                Height = height,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = MediaBrushes.White,
                Background = bg,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 10, hoverBg);
            return btn;
        }

        private static Button CreateSecondaryButton(string text, double width, double height)
        {
            var btn = new Button
            {
                Content = text,
                Height = height,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex("#334155"),
                Background = BrushFromHex("#FFFFFF"),
                BorderBrush = BrushFromHex("#CBD5E1"),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            if (!double.IsNaN(width)) btn.Width = width;
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 9, BrushFromHex("#F1F5F9"));
            return btn;
        }

        private static Button CreateIconButton(string symbol, string tooltip, string fgHex, string hoverHex)
        {
            var btn = new Button
            {
                Content = symbol,
                Width = 28,
                Height = 28,
                Margin = new Thickness(4, 0, 0, 0),
                FontSize = 11.5,
                Foreground = BrushFromHex(fgHex),
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                ToolTip = tooltip,
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 7, BrushFromHex(hoverHex));
            return btn;
        }

        private static Button CreateGhostLinkButton(string text)
        {
            var btn = new Button
            {
                Content = text,
                FontSize = 11.5,
                Foreground = BrushFromHex("#2563EB"),
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(4, 2, 4, 2),
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 6, BrushFromHex("#EFF6FF"));
            return btn;
        }

        private static ControlTemplate CreateRoundedButtonTemplate(Type targetType, double radius, MediaBrush hoverBrush)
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
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            tpl.VisualTree = bd;

            if (hoverBrush != null)
            {
                var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBrush, "bd"));
                tpl.Triggers.Add(hover);
            }

            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55, "bd"));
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
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(
                    new System.Drawing.Rectangle(0, 0, 32, 32),
                    System.Drawing.Color.FromArgb(37, 99, 235),
                    System.Drawing.Color.FromArgb(6, 182, 212),
                    45f))
                {
                    g.FillEllipse(brush, 1, 1, 30, 30);
                }
                using (var font = new Font("Segoe UI", 16, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString("G", font, System.Drawing.Brushes.White, new RectangleF(0, 1, 32, 32), sf);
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
