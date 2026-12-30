using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaFontFamily = System.Windows.Media.FontFamily;
using DrawingColor = System.Drawing.Color;
using DrawingIcon = System.Drawing.Icon;
using DrawingPen = System.Drawing.Pen;
using DrawingSolidBrush = System.Drawing.SolidBrush;
using WpfPath = System.Windows.Shapes.Path;

namespace GuetDrcomGui
{
    internal sealed class ThemePalette
    {
        public string WindowBg;
        public string OuterBorder;
        public string BarBg;
        public string BarBorder;
        public string CardBg;
        public string CardBorder;
        public string Divider;
        public string InputBg;
        public string InputBorder;
        public string InputFocusBorder;
        public string TextPrimary;
        public string TextSecondary;
        public string TextMuted;
        public string Placeholder;
        public string SelectionBg;
        public string ChipBg;
        public string ChipBorder;
        public string SegActiveBg;
        public string SegActiveBorder;
        public string SegHoverBg;
        public string PrimaryBtnBg;
        public string PrimaryBtnHoverBg;
        public string PrimaryBtnFg;
        public string GlassBtnBg;
        public string GlassBtnHoverBg;
        public string GlassBtnBorder;
        public string GlassBtnFg;
        public string WinBtnHoverBg;
        public string CloseBtnHoverBg;
        public string CloseBtnHoverFg;
        public string GhostHoverBg;
        public string LogBg;
        public string LogBorder;
        public string LogFg;
        public string SwitchOffBg;
        public string SwitchOffBorder;
        public string SwitchOffThumb;

        public static readonly ThemePalette Dark = new ThemePalette
        {
            WindowBg = "#0B0B0C",
            OuterBorder = "#26262A",
            BarBg = "#151517",
            BarBorder = "#242428",
            CardBg = "#141416",
            CardBorder = "#232327",
            Divider = "#202024",
            InputBg = "#0E0E10",
            InputBorder = "#27272A",
            InputFocusBorder = "#52525B",
            TextPrimary = "#F4F4F5",
            TextSecondary = "#A1A1AA",
            TextMuted = "#71717A",
            Placeholder = "#52525B",
            SelectionBg = "#3F3F46",
            ChipBg = "#18181B",
            ChipBorder = "#27272A",
            SegActiveBg = "#27272A",
            SegActiveBorder = "#3F3F46",
            SegHoverBg = "#1F1F23",
            PrimaryBtnBg = "#ECECEF",
            PrimaryBtnHoverBg = "#FFFFFF",
            PrimaryBtnFg = "#111113",
            GlassBtnBg = "#1C1C20",
            GlassBtnHoverBg = "#27272B",
            GlassBtnBorder = "#2E2E33",
            GlassBtnFg = "#D4D4D8",
            WinBtnHoverBg = "#27272A",
            CloseBtnHoverBg = "#2A1618",
            CloseBtnHoverFg = "#F87171",
            GhostHoverBg = "#27272A",
            LogBg = "#09090B",
            LogBorder = "#222226",
            LogFg = "#A1A1AA",
            SwitchOffBg = "#27272A",
            SwitchOffBorder = "#3F3F46",
            SwitchOffThumb = "#A1A1AA"
        };

        public static readonly ThemePalette Light = new ThemePalette
        {
            WindowBg = "#FAFAFB",
            OuterBorder = "#D4D4D8",
            BarBg = "#F2F2F5",
            BarBorder = "#E4E4E7",
            CardBg = "#FFFFFF",
            CardBorder = "#E4E4E7",
            Divider = "#EFEFF2",
            InputBg = "#F4F4F5",
            InputBorder = "#D4D4D8",
            InputFocusBorder = "#71717A",
            TextPrimary = "#18181B",
            TextSecondary = "#52525B",
            TextMuted = "#71717A",
            Placeholder = "#A1A1AA",
            SelectionBg = "#D4D4D8",
            ChipBg = "#FFFFFF",
            ChipBorder = "#E4E4E7",
            SegActiveBg = "#FFFFFF",
            SegActiveBorder = "#D4D4D8",
            SegHoverBg = "#EAEAEF",
            PrimaryBtnBg = "#18181B",
            PrimaryBtnHoverBg = "#27272A",
            PrimaryBtnFg = "#FFFFFF",
            GlassBtnBg = "#FFFFFF",
            GlassBtnHoverBg = "#F4F4F5",
            GlassBtnBorder = "#D4D4D8",
            GlassBtnFg = "#27272A",
            WinBtnHoverBg = "#E4E4E7",
            CloseBtnHoverBg = "#FEE2E2",
            CloseBtnHoverFg = "#DC2626",
            GhostHoverBg = "#E4E4E7",
            LogBg = "#F4F4F5",
            LogBorder = "#E4E4E7",
            LogFg = "#3F3F46",
            SwitchOffBg = "#D4D4D8",
            SwitchOffBorder = "#D4D4D8",
            SwitchOffThumb = "#FFFFFF"
        };
    }

    internal sealed class MainWindow : Window
    {
        // #7 严格收敛的 3 档字号 Token
        private const double FontTitle = 13.0;
        private const double FontBody = 12.0;
        private const double FontCaption = 11.0;

        private readonly string _baseDir;
        private readonly string _configPath;
        private readonly string _logPath;
        private readonly DrcomClient _client = new DrcomClient();

        private bool _isBusy;
        private bool _isLoggingIn;
        private CancellationTokenSource _loginCts;
        private readonly Queue<string> _logLines = new Queue<string>();
        private const int MaxUiLogLines = 300;
        private bool _isAutoEnabled;
        private bool _minimizeToTray = true;
        private bool _isDarkTheme = true;
        private ThemePalette _theme = ThemePalette.Dark;
        private string _lastStatusHex = "#A1A1AA";
        private string _lastStatusLabel = "检测中";
        private string _lastStatusSub = "";
        private bool _lastStatusPulse = true;
        private bool _isLogExpanded;
        private bool _isPasswordVisible;
        private bool _allowExit;
        private int _selectedCarrierIndex;
        private NetworkSnapshot _network = new NetworkSnapshot();
        private DispatcherTimer _saveFeedbackTimer;
        private DispatcherTimer _copyFeedbackTimer;
        private DispatcherTimer _netChangeDebounceTimer;

        // UI 控件
        private Border _outerBorder;
        private Border _titleBar;
        private Border _bottomBar;
        private WpfPath _logoPath;
        private TextBlock _brandMainText;
        private Button _themeBtn;
        private WpfPath _themeIconPath;
        private Button _minBtn;
        private WpfPath _minIconPath;
        private Button _closeBtn;
        private WpfPath _closeIconPath;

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
        private WpfPath _refreshIconPath;

        private Border _secDivider1;
        private Border _secDivider2;
        private Border _segGroove;
        private WpfPath _studentIconPath;
        private WpfPath _passwordIconPath;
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

        private TextBlock _autoTitleText;
        private TextBlock _autoSubText;
        private TextBlock _trayTitleText;
        private TextBlock _traySubText;

        private Button _autoSwitchBtn;
        private Border _autoSwitchTrack;
        private Border _autoSwitchThumb;
        private TranslateTransform _autoThumbTransform;

        private Button _traySwitchBtn;
        private Border _traySwitchTrack;
        private Border _traySwitchThumb;
        private TranslateTransform _trayThumbTransform;

        private Button _logToggleBtn;
        private WpfPath _logChevronPath;
        private TextBlock _logToggleText;
        private Button _openLogBtn;
        private Button _clearLogBtn;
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
            string envLog = Environment.GetEnvironmentVariable("AUTO_LOG");
            _logPath = string.IsNullOrWhiteSpace(envLog)
                ? System.IO.Path.Combine(_baseDir, "guet_drcom.log")
                : envLog;

            Title = "GUET Dr.COM 校园网认证";
            Width = 436;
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

            // 使用原生 WindowChrome 标题栏：支持原生拖动、右键系统菜单、Win+↓ 最小化与 DWM 原生动画
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 38,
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
                NativeMethods.ApplyWin11Chrome(_hwnd, _isDarkTheme);
                RegisterTrayIcon();
            };

            BuildUi();
            SetupTimersAndEvents();
        }

        private void SetupTimersAndEvents()
        {
            _saveFeedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
            _saveFeedbackTimer.Tick += (s, e) =>
            {
                _saveFeedbackTimer.Stop();
                if (_saveBtn != null)
                {
                    _saveBtn.Content = "保存配置";
                    _saveBtn.Foreground = BrushFromHex(_theme.TextSecondary);
                }
            };

            _copyFeedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
            _copyFeedbackTimer.Tick += (s, e) =>
            {
                _copyFeedbackTimer.Stop();
                if (_statusSubText != null && !string.IsNullOrEmpty(_lastStatusSub))
                {
                    _statusSubText.Text = _lastStatusSub;
                }
            };

            _netChangeDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            _netChangeDebounceTimer.Tick += async (s, e) =>
            {
                _netChangeDebounceTimer.Stop();
                RefreshNetworkInfo(true);
                await RunCheckAsync(true);
            };

            NetworkChange.NetworkAddressChanged += OnSystemNetworkChanged;
            PreviewKeyDown += OnWindowPreviewKeyDown;

            Loaded += async (s, e) =>
            {
                if (!_trayRegistered) RegisterTrayIcon();
                LoadSavedConfig();
                RefreshNetworkInfo(false);
                RefreshAutoTaskStatus(false);
                await RunCheckAsync(true);
            };

            Closing += (s, e) =>
            {
                SaveWindowPosition();
                if (!_allowExit && _minimizeToTray)
                {
                    if (!_trayRegistered) RegisterTrayIcon();
                    if (_trayRegistered)
                    {
                        e.Cancel = true;
                        Hide();
                        return;
                    }
                    // 防“幽灵进程”保护：托盘注册被安全软件拦截时，绝不隐藏成无法唤出的后台进程
                    AppendLog("! 托盘图标不可用，为避免窗口无法恢复，本次直接退出程序。");
                }
                CleanupResources();
                Application.Current.Shutdown();
            };
        }

        private void OnSystemNetworkChanged(object sender, EventArgs e)
        {
            try
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_netChangeDebounceTimer == null) return;
                    _netChangeDebounceTimer.Stop();
                    _netChangeDebounceTimer.Start();
                }));
            }
            catch { }
        }

        private async void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F5)
            {
                e.Handled = true;
                RefreshNetworkInfo(true);
                await RunCheckAsync(false);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                WindowState = WindowState.Minimized;
            }
            else if (e.Key == Key.Enter && (Keyboard.FocusedElement == _studentIdBox || Keyboard.FocusedElement == _passwordBox || Keyboard.FocusedElement == _passwordPlainBox))
            {
                e.Handled = true;
                await RunLoginAsync();
            }
        }

        private void BuildUi()
        {
            _outerBorder = new Border
            {
                Background = BrushFromHex(_theme.WindowBg),
                BorderBrush = BrushFromHex(_theme.OuterBorder),
                BorderThickness = new Thickness(1)
            };

            var rootStack = new StackPanel();

            // 1. 原生 WindowChrome 独立顶部标题栏分区（40px 标准高度 + 16px 统一边距）
            _titleBar = new Border
            {
                Height = 40,
                Background = BrushFromHex(_theme.BarBg),
                BorderBrush = BrushFromHex(_theme.BarBorder),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 0, 10, 0)
            };

            var titleGrid = new Grid();
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var brandPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var logoView = new Viewbox
            {
                Width = 15,
                Height = 15,
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _logoPath = new WpfPath
            {
                Data = Geometry.Parse("M 10,2.2 L 17.5,17.2 L 14.3,17.2 L 10,8.4 L 5.7,17.2 L 2.5,17.2 Z"),
                Fill = BrushFromHex(_theme.TextPrimary),
                Width = 20,
                Height = 20
            };
            logoView.Child = _logoPath;
            brandPanel.Children.Add(logoView);

            _brandMainText = new TextBlock
            {
                Text = "GUET Dr.COM",
                FontSize = FontTitle,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex(_theme.TextPrimary),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            brandPanel.Children.Add(_brandMainText);

            _statusPill = new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 2.5, 8, 2.5),
                Background = BrushFromHex("#1D1D20"),
                BorderBrush = BrushFromHex("#2A2A2E"),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center
            };
            var pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var dotHost = new Grid { Width = 10, Height = 10, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            _statusGlowDot = new Ellipse { Width = 10, Height = 10, Fill = BrushFromHex("#A1A1AA"), Opacity = 0 };
            _statusDot = new Ellipse { Width = 5.5, Height = 5.5, Fill = BrushFromHex("#A1A1AA"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            dotHost.Children.Add(_statusGlowDot);
            dotHost.Children.Add(_statusDot);
            _statusPillText = new TextBlock
            {
                Text = "检测中",
                FontSize = FontCaption,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex(_theme.TextPrimary),
                VerticalAlignment = VerticalAlignment.Center
            };
            pillRow.Children.Add(dotHost);
            pillRow.Children.Add(_statusPillText);
            _statusPill.Child = pillRow;
            brandPanel.Children.Add(_statusPill);
            titleGrid.Children.Add(brandPanel);

            // 窗口控制按钮（#2 全套统一 1.35px 线性矢量图标）
            var winBtnPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _themeIconPath = CreateVectorIcon("", 16, _theme.TextSecondary);
            _themeBtn = CreateChromeIconButton(_themeIconPath, "切换到浅色模式", _theme.WinBtnHoverBg);
            _themeBtn.Click += (s, e) => ToggleTheme();

            _minIconPath = CreateVectorIcon("M 3.5,8 L 12.5,8", 16, _theme.TextSecondary);
            _minBtn = CreateChromeIconButton(_minIconPath, "最小化 (Esc)", _theme.WinBtnHoverBg);
            _minBtn.Click += (s, e) => WindowState = WindowState.Minimized;

            _closeIconPath = CreateVectorIcon("M 4.2,4.2 L 11.8,11.8 M 11.8,4.2 L 4.2,11.8", 16, _theme.TextSecondary);
            _closeBtn = CreateChromeIconButton(_closeIconPath, "关闭", _theme.CloseBtnHoverBg);
            _closeBtn.MouseEnter += (s, e) => _closeIconPath.Stroke = BrushFromHex(_theme.CloseBtnHoverFg);
            _closeBtn.MouseLeave += (s, e) => _closeIconPath.Stroke = BrushFromHex(_theme.TextSecondary);
            _closeBtn.Click += (s, e) => Close();

            winBtnPanel.Children.Add(_themeBtn);
            winBtnPanel.Children.Add(_minBtn);
            winBtnPanel.Children.Add(_closeBtn);
            Grid.SetColumn(winBtnPanel, 1);
            titleGrid.Children.Add(winBtnPanel);

            _titleBar.Child = titleGrid;
            rootStack.Children.Add(_titleBar);

            // 2. 主工作区（#4 去掉盒中盒嵌套边框，采用留白与细分割线自然分区）
            var body = new StackPanel { Margin = new Thickness(16, 14, 16, 14) };

            _lastStatusSub = "直连门户 " + _client.ServerIp + "（已绕过系统代理）";
            _statusSubText = new TextBlock
            {
                Text = _lastStatusSub,
                FontSize = FontBody,
                Foreground = BrushFromHex(_theme.TextSecondary),
                Margin = new Thickness(0, 0, 0, 10),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            body.Children.Add(_statusSubText);

            var chipsGrid = new Grid();
            chipsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            chipsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var chipsRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _chipIface = CreateNetChip("网卡", out _chipIfaceText, false, false);
            _chipIp = CreateNetChip("IPv4", out _chipIpText, true, true);
            _chipMac = CreateNetChip("MAC", out _chipMacText, true, true);
            _chipIface.MaxWidth = 104;
            _chipIp.MouseLeftButtonUp += (s, e) => CopyChipValue("IPv4", _network.ClientIp);
            _chipMac.MouseLeftButtonUp += (s, e) => CopyChipValue("MAC", FormatMacDisplay(_network.ClientMac));
            AttachChipHover(_chipIp);
            AttachChipHover(_chipMac);
            chipsRow.Children.Add(_chipIface);
            chipsRow.Children.Add(_chipIp);
            chipsRow.Children.Add(_chipMac);
            chipsGrid.Children.Add(chipsRow);

            _refreshIconPath = CreateVectorIcon("M 11.8,5.6 A 4.4,4.4 0 1 0 12.1,9.5 M 12.2,2.8 L 12.2,5.8 L 9.2,5.8", 14, _theme.TextSecondary);
            _refreshNetBtn = new Button
            {
                Content = _refreshIconPath,
                Width = 24,
                Height = 24,
                Background = BrushFromHex(_theme.ChipBg),
                BorderBrush = BrushFromHex(_theme.ChipBorder),
                BorderThickness = new Thickness(1),
                FocusVisualStyle = null,
                ToolTip = "刷新网络探测与在线状态 (F5)",
                Cursor = Cursors.Hand
            };
            _refreshNetBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 5, BrushFromHex(_theme.WinBtnHoverBg), null);
            _refreshNetBtn.Click += async (s, e) =>
            {
                RefreshNetworkInfo(true);
                await RunCheckAsync(false);
            };
            Grid.SetColumn(_refreshNetBtn, 1);
            chipsGrid.Children.Add(_refreshNetBtn);
            body.Children.Add(chipsGrid);

            _secDivider1 = CreateSectionDivider(14);
            body.Children.Add(_secDivider1);

            // 账号与运营商区域（无外框，直接平铺）
            _studentFrame = CreateInputFrame(new Thickness(0, 0, 0, 8));
            var studentGrid = new Grid();
            studentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            studentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _studentIconPath = CreateVectorIcon("M 7,6.2 A 2.6,2.6 0 1 0 7,1 A 2.6,2.6 0 1 0 7,6.2 Z M 2.2,12.5 C 2.4,9.8 4.4,8.6 7,8.6 C 9.6,8.6 11.6,9.8 11.8,12.5", 14, _theme.TextMuted);
            _studentIconPath.Margin = new Thickness(4, 0, 0, 0);
            _studentIconPath.IsHitTestVisible = false;
            studentGrid.Children.Add(_studentIconPath);

            var studentHost = new Grid();
            _studentPlaceholder = new TextBlock
            {
                Text = "输入学号",
                FontSize = FontTitle,
                Foreground = BrushFromHex(_theme.Placeholder),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 10, 0),
                IsHitTestVisible = false
            };
            _studentIdBox = new TextBox
            {
                Height = 36,
                Padding = new Thickness(2, 0, 10, 0),
                FontSize = FontTitle,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex(_theme.TextPrimary),
                CaretBrush = BrushFromHex(_theme.TextPrimary),
                BorderThickness = new Thickness(0),
                SelectionBrush = BrushFromHex(_theme.SelectionBg)
            };
            _studentIdBox.TextChanged += (s, e) =>
            {
                _studentPlaceholder.Visibility = string.IsNullOrEmpty(_studentIdBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                UpdateAccountPreview();
            };
            _studentIdBox.GotKeyboardFocus += (s, e) => SetInputFocused(_studentFrame, _studentIconPath, true);
            _studentIdBox.LostKeyboardFocus += (s, e) => SetInputFocused(_studentFrame, _studentIconPath, false);
            studentHost.Children.Add(_studentPlaceholder);
            studentHost.Children.Add(_studentIdBox);
            Grid.SetColumn(studentHost, 1);
            studentGrid.Children.Add(studentHost);
            _studentFrame.Child = studentGrid;
            body.Children.Add(_studentFrame);

            _passwordFrame = CreateInputFrame(new Thickness(0, 0, 0, 10));
            var pwdGrid = new Grid();
            pwdGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            pwdGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pwdGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _passwordIconPath = CreateVectorIcon("M 4.2,6.2 L 4.2,4.4 A 2.8,2.8 0 0 1 9.8,4.4 L 9.8,6.2 M 3.2,6.2 L 10.8,6.2 A 1,1 0 0 1 11.8,7.2 L 11.8,11.6 A 1,1 0 0 1 10.8,12.6 L 3.2,12.6 A 1,1 0 0 1 2.2,11.6 L 2.2,7.2 A 1,1 0 0 1 3.2,6.2 Z", 14, _theme.TextMuted);
            _passwordIconPath.Margin = new Thickness(4, 0, 0, 0);
            _passwordIconPath.IsHitTestVisible = false;
            pwdGrid.Children.Add(_passwordIconPath);

            var pwdTextHost = new Grid();
            _passwordPlaceholder = new TextBlock
            {
                Text = "输入校园网密码",
                FontSize = FontTitle,
                Foreground = BrushFromHex(_theme.Placeholder),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 4, 0),
                IsHitTestVisible = false
            };
            _passwordBox = new PasswordBox
            {
                Height = 36,
                Padding = new Thickness(2, 0, 4, 0),
                FontSize = FontTitle,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex(_theme.TextPrimary),
                CaretBrush = BrushFromHex(_theme.TextPrimary),
                BorderThickness = new Thickness(0),
                SelectionBrush = BrushFromHex(_theme.SelectionBg)
            };
            _passwordPlainBox = new TextBox
            {
                Height = 36,
                Padding = new Thickness(2, 0, 4, 0),
                FontSize = FontTitle,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex(_theme.TextPrimary),
                CaretBrush = BrushFromHex(_theme.TextPrimary),
                BorderThickness = new Thickness(0),
                SelectionBrush = BrushFromHex(_theme.SelectionBg),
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
            _passwordBox.GotKeyboardFocus += (s, e) => SetInputFocused(_passwordFrame, _passwordIconPath, true);
            _passwordBox.LostKeyboardFocus += (s, e) => SetInputFocused(_passwordFrame, _passwordIconPath, false);
            _passwordPlainBox.GotKeyboardFocus += (s, e) => SetInputFocused(_passwordFrame, _passwordIconPath, true);
            _passwordPlainBox.LostKeyboardFocus += (s, e) => SetInputFocused(_passwordFrame, _passwordIconPath, false);

            pwdTextHost.Children.Add(_passwordPlaceholder);
            pwdTextHost.Children.Add(_passwordBox);
            pwdTextHost.Children.Add(_passwordPlainBox);
            Grid.SetColumn(pwdTextHost, 1);
            pwdGrid.Children.Add(pwdTextHost);

            _togglePwdBtn = CreateEmbeddedEyeButton();
            _togglePwdBtn.Click += (s, e) => TogglePasswordVisibility();
            Grid.SetColumn(_togglePwdBtn, 2);
            pwdGrid.Children.Add(_togglePwdBtn);
            _passwordFrame.Child = pwdGrid;
            body.Children.Add(_passwordFrame);

            _segGroove = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = BrushFromHex(_theme.InputBg),
                BorderBrush = BrushFromHex(_theme.InputBorder),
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
            _segGroove.Child = segGrid;
            body.Children.Add(_segGroove);
            SelectCarrier(0);

            var previewGrid = new Grid { Margin = new Thickness(1, 8, 0, 12) };
            previewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            previewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _accountPreviewText = new TextBlock
            {
                Text = "登录账号：未填写学号",
                FontSize = FontCaption,
                Foreground = BrushFromHex(_theme.TextMuted),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            previewGrid.Children.Add(_accountPreviewText);

            _saveBtn = CreateGhostLinkButton("保存配置", _theme.TextSecondary, _theme.GhostHoverBg);
            _saveBtn.Click += (s, e) => SaveConfigFromUi(true);
            Grid.SetColumn(_saveBtn, 1);
            previewGrid.Children.Add(_saveBtn);
            body.Children.Add(previewGrid);

            // 主操作栏（#6 唯一高对比主按钮）
            var actionGrid = new Grid();
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.15, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _loginBtn = CreatePrimaryButton("连接校园网", 38);
            _loginBtn.ToolTip = "注销旧会话并认证（快捷键 Enter）";
            _loginBtn.Click += async (s, e) =>
            {
                if (_isLoggingIn)
                {
                    CancelActiveLogin();
                    return;
                }
                await RunLoginAsync();
            };
            Grid.SetColumn(_loginBtn, 0);
            actionGrid.Children.Add(_loginBtn);

            _logoutBtn = CreateGlassButton("注销", 38);
            _logoutBtn.Click += async (s, e) => await RunLogoutAsync();
            Grid.SetColumn(_logoutBtn, 2);
            actionGrid.Children.Add(_logoutBtn);

            _checkBtn = CreateGlassButton("检测", 38);
            _checkBtn.ToolTip = "检测在线状态（快捷键 F5）";
            _checkBtn.Click += async (s, e) => await RunCheckAsync(false);
            Grid.SetColumn(_checkBtn, 4);
            actionGrid.Children.Add(_checkBtn);
            body.Children.Add(actionGrid);

            _secDivider2 = CreateSectionDivider(14);
            body.Children.Add(_secDivider2);

            // #10 相同布尔设置严格复用同一组件与行布局（无多余外框）
            body.Children.Add(CreateSettingRow(
                "开机自启 & 掉线重连",
                "计划任务后台无窗保活",
                new Thickness(0, 0, 0, 11),
                out _autoTitleText,
                out _autoSubText,
                out _autoSwitchBtn,
                out _autoSwitchTrack,
                out _autoSwitchThumb,
                out _autoThumbTransform));
            _autoSwitchBtn.Click += async (s, e) => await ToggleAutoTaskAsync();

            body.Children.Add(CreateSettingRow(
                "关闭时隐藏到托盘",
                "单击托盘图标切换显示，右键退出",
                new Thickness(0),
                out _trayTitleText,
                out _traySubText,
                out _traySwitchBtn,
                out _traySwitchTrack,
                out _traySwitchThumb,
                out _trayThumbTransform));
            _traySwitchBtn.Click += (s, e) => ToggleMinimizeToTray();

            rootStack.Children.Add(body);

            // 3. 独立底部状态/日志栏分区
            _bottomBar = new Border
            {
                Background = BrushFromHex(_theme.BarBg),
                BorderBrush = BrushFromHex(_theme.BarBorder),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 8, 16, 9)
            };
            var bottomStack = new StackPanel();

            var logBar = new Grid();
            logBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            logBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _logChevronPath = CreateVectorIcon("M 5,3.5 L 9.5,8 L 5,12.5", 14, _theme.TextSecondary);
            _logChevronPath.Margin = new Thickness(0, 0, 4, 0);
            _logToggleText = new TextBlock
            {
                Text = "实时日志",
                FontSize = FontCaption,
                Foreground = BrushFromHex(_theme.TextSecondary),
                VerticalAlignment = VerticalAlignment.Center
            };
            var logToggleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            logToggleRow.Children.Add(_logChevronPath);
            logToggleRow.Children.Add(_logToggleText);

            _logToggleBtn = new Button
            {
                Content = logToggleRow,
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(2, 2, 6, 2),
                FocusVisualStyle = null,
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            _logToggleBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 4, BrushFromHex(_theme.GhostHoverBg), null);
            _logToggleBtn.Click += (s, e) => ToggleLogPanel();
            logBar.Children.Add(_logToggleBtn);

            var logActions = new StackPanel { Orientation = Orientation.Horizontal };
            _openLogBtn = CreateGhostLinkButton("打开文件", _theme.TextMuted, _theme.GhostHoverBg);
            _openLogBtn.Margin = new Thickness(0, 0, 6, 0);
            _openLogBtn.Click += (s, e) => OpenLogFile();
            _clearLogBtn = CreateGhostLinkButton("清空", _theme.TextMuted, _theme.GhostHoverBg);
            _clearLogBtn.Click += (s, e) => { _logLines.Clear(); _logBox.Clear(); };
            logActions.Children.Add(_openLogBtn);
            logActions.Children.Add(_clearLogBtn);
            Grid.SetColumn(logActions, 1);
            logBar.Children.Add(logActions);
            bottomStack.Children.Add(logBar);

            _logPanel = new Border
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 8, 0, 2),
                CornerRadius = new CornerRadius(6),
                Background = BrushFromHex(_theme.LogBg),
                BorderBrush = BrushFromHex(_theme.LogBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 7, 4, 7)
            };
            // #3 固定预留 6px 滚动槽位，避免日志增删时文本横向重排抖动
            _logBox = new TextBox
            {
                Height = 120,
                IsReadOnly = true,
                BorderThickness = new Thickness(0),
                Background = MediaBrushes.Transparent,
                Foreground = BrushFromHex(_theme.LogFg),
                FontFamily = new MediaFontFamily("Consolas, Cascadia Mono, monospace"),
                FontSize = FontCaption,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Visible
            };
            _logPanel.Child = _logBox;
            bottomStack.Children.Add(_logPanel);

            _bottomBar.Child = bottomStack;
            rootStack.Children.Add(_bottomBar);

            _outerBorder.Child = rootStack;
            Content = _outerBorder;
            ApplyTheme(true, false);
        }

        private void ToggleTheme()
        {
            ApplyTheme(!_isDarkTheme, true);
        }

        private void ApplyTheme(bool isDark, bool persist)
        {
            _isDarkTheme = isDark;
            _theme = isDark ? ThemePalette.Dark : ThemePalette.Light;

            Background = BrushFromHex(_theme.WindowBg);
            if (_hwnd != IntPtr.Zero) NativeMethods.ApplyWin11Chrome(_hwnd, isDark);

            _outerBorder.Background = BrushFromHex(_theme.WindowBg);
            _outerBorder.BorderBrush = BrushFromHex(_theme.OuterBorder);

            _titleBar.Background = BrushFromHex(_theme.BarBg);
            _titleBar.BorderBrush = BrushFromHex(_theme.BarBorder);
            _bottomBar.Background = BrushFromHex(_theme.BarBg);
            _bottomBar.BorderBrush = BrushFromHex(_theme.BarBorder);

            _logoPath.Fill = BrushFromHex(_theme.TextPrimary);
            _brandMainText.Foreground = BrushFromHex(_theme.TextPrimary);

            // 深色时显示太阳图标（点击切浅色），浅色时显示月亮图标（点击切深色）
            _themeIconPath.Data = isDark
                ? Geometry.Parse("M 8,5 A 3,3 0 1 0 8,11 A 3,3 0 1 0 8,5 Z M 8,1.5 L 8,3 M 8,13 L 8,14.5 M 1.5,8 L 3,8 M 13,8 L 14.5,8 M 3.4,3.4 L 4.5,4.5 M 11.5,11.5 L 12.6,12.6 M 12.6,3.4 L 11.5,4.5 M 4.5,11.5 L 3.4,12.6")
                : Geometry.Parse("M 11.8,9.8 A 4.8,4.8 0 1 1 6.2,4.2 A 3.7,3.7 0 0 0 11.8,9.8 Z");
            _themeIconPath.Stroke = BrushFromHex(_theme.TextSecondary);
            _themeBtn.ToolTip = isDark ? "切换到浅色模式" : "切换到深色模式";
            _themeBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 5, BrushFromHex(_theme.WinBtnHoverBg), null);

            _minIconPath.Stroke = BrushFromHex(_theme.TextSecondary);
            _minBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 5, BrushFromHex(_theme.WinBtnHoverBg), null);
            _closeIconPath.Stroke = BrushFromHex(_theme.TextSecondary);
            _closeBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 5, BrushFromHex(_theme.CloseBtnHoverBg), null);

            _statusSubText.Foreground = BrushFromHex(_theme.TextSecondary);
            SetStatus(_lastStatusHex, _lastStatusLabel, _lastStatusSub, _lastStatusPulse);

            foreach (var chip in new[] { _chipIface, _chipIp, _chipMac })
            {
                chip.Background = BrushFromHex(_theme.ChipBg);
                chip.BorderBrush = BrushFromHex(_theme.ChipBorder);
            }
            _chipIfaceText.Foreground = BrushFromHex(_theme.TextSecondary);
            _chipIpText.Foreground = BrushFromHex(_theme.TextSecondary);
            _chipMacText.Foreground = BrushFromHex(_theme.TextSecondary);

            _refreshIconPath.Stroke = BrushFromHex(_theme.TextSecondary);
            _refreshNetBtn.Background = BrushFromHex(_theme.ChipBg);
            _refreshNetBtn.BorderBrush = BrushFromHex(_theme.ChipBorder);
            _refreshNetBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 5, BrushFromHex(_theme.WinBtnHoverBg), null);

            _secDivider1.Background = BrushFromHex(_theme.Divider);
            _secDivider2.Background = BrushFromHex(_theme.Divider);

            _studentFrame.Background = BrushFromHex(_theme.InputBg);
            _studentFrame.BorderBrush = BrushFromHex(_studentIdBox.IsKeyboardFocused ? _theme.InputFocusBorder : _theme.InputBorder);
            _studentIconPath.Stroke = BrushFromHex(_studentIdBox.IsKeyboardFocused ? _theme.TextPrimary : _theme.TextMuted);
            _passwordFrame.Background = BrushFromHex(_theme.InputBg);
            bool pwdFocused = _passwordBox.IsKeyboardFocused || _passwordPlainBox.IsKeyboardFocused;
            _passwordFrame.BorderBrush = BrushFromHex(pwdFocused ? _theme.InputFocusBorder : _theme.InputBorder);
            _passwordIconPath.Stroke = BrushFromHex(pwdFocused ? _theme.TextPrimary : _theme.TextMuted);

            _studentPlaceholder.Foreground = BrushFromHex(_theme.Placeholder);
            _passwordPlaceholder.Foreground = BrushFromHex(_theme.Placeholder);
            _studentIdBox.Foreground = BrushFromHex(_theme.TextPrimary);
            _studentIdBox.CaretBrush = BrushFromHex(_theme.TextPrimary);
            _studentIdBox.SelectionBrush = BrushFromHex(_theme.SelectionBg);
            _passwordBox.Foreground = BrushFromHex(_theme.TextPrimary);
            _passwordBox.CaretBrush = BrushFromHex(_theme.TextPrimary);
            _passwordBox.SelectionBrush = BrushFromHex(_theme.SelectionBg);
            _passwordPlainBox.Foreground = BrushFromHex(_theme.TextPrimary);
            _passwordPlainBox.CaretBrush = BrushFromHex(_theme.TextPrimary);
            _passwordPlainBox.SelectionBrush = BrushFromHex(_theme.SelectionBg);

            _eyeIconPath.Stroke = BrushFromHex(_isPasswordVisible ? _theme.TextPrimary : _theme.TextMuted);
            _togglePwdBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 5, BrushFromHex(_theme.SegHoverBg), null);

            _segGroove.Background = BrushFromHex(_theme.InputBg);
            _segGroove.BorderBrush = BrushFromHex(_theme.InputBorder);
            foreach (var btn in _carrierButtons)
            {
                btn.Template = CreateRoundedButtonTemplate(typeof(ToggleButton), 4, BrushFromHex(_theme.SegHoverBg), null);
            }
            SelectCarrier(_selectedCarrierIndex);

            _accountPreviewText.Foreground = BrushFromHex(_theme.TextMuted);
            _saveBtn.Foreground = BrushFromHex(_theme.TextSecondary);
            _saveBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 4, BrushFromHex(_theme.GhostHoverBg), null);

            SetLoginButtonVisual(_isLoggingIn);

            foreach (var btn in new[] { _logoutBtn, _checkBtn })
            {
                btn.Background = BrushFromHex(_theme.GlassBtnBg);
                btn.BorderBrush = BrushFromHex(_theme.GlassBtnBorder);
                btn.Foreground = BrushFromHex(_theme.GlassBtnFg);
                btn.Template = CreateRoundedButtonTemplate(typeof(Button), 6, BrushFromHex(_theme.GlassBtnHoverBg), BrushFromHex(_theme.TextPrimary));
            }

            _autoTitleText.Foreground = BrushFromHex(_theme.TextPrimary);
            _autoSubText.Foreground = BrushFromHex(_theme.TextMuted);
            _trayTitleText.Foreground = BrushFromHex(_theme.TextPrimary);
            _traySubText.Foreground = BrushFromHex(_theme.TextMuted);

            UpdateToggleSwitchVisual(_isAutoEnabled, false);
            UpdateSwitchVisual(_traySwitchTrack, _traySwitchThumb, _trayThumbTransform, _traySwitchBtn, _minimizeToTray, false,
                "开启：点击关闭按钮隐藏到托盘", "关闭：点击关闭按钮直接退出");

            _logChevronPath.Stroke = BrushFromHex(_theme.TextSecondary);
            _logToggleText.Foreground = BrushFromHex(_theme.TextSecondary);
            _logToggleBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 4, BrushFromHex(_theme.GhostHoverBg), null);
            _openLogBtn.Foreground = BrushFromHex(_theme.TextMuted);
            _openLogBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 4, BrushFromHex(_theme.GhostHoverBg), null);
            _clearLogBtn.Foreground = BrushFromHex(_theme.TextMuted);
            _clearLogBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 4, BrushFromHex(_theme.GhostHoverBg), null);

            _logPanel.Background = BrushFromHex(_theme.LogBg);
            _logPanel.BorderBrush = BrushFromHex(_theme.LogBorder);
            _logBox.Foreground = BrushFromHex(_theme.LogFg);
            _logBox.Resources[typeof(ScrollBar)] = CreateThinScrollBarStyle(isDark);

            if (_trayMenu != null)
            {
                _trayMenu.Renderer = new ThemedMenuRenderer(isDark);
            }

            if (persist)
            {
                ConfigStore.TryUpdatePreferences(_configPath, null, null, null, isDark ? "dark" : "light");
            }
        }

        private void UpdateStatusPulse(bool active)
        {
            if (_statusGlowDot == null) return;
            if (active)
            {
                var pulseAnim = new DoubleAnimation(0.55, 0.12, TimeSpan.FromMilliseconds(1000))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                _statusGlowDot.BeginAnimation(UIElement.OpacityProperty, pulseAnim);
            }
            else
            {
                _statusGlowDot.BeginAnimation(UIElement.OpacityProperty, null);
                _statusGlowDot.Opacity = 0;
            }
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
                    Renderer = new ThemedMenuRenderer(_isDarkTheme),
                    ShowImageMargin = false
                };
                _trayMenu.Items.Add("显示 / 隐藏窗口", null, (s, e) => Dispatcher.Invoke(ToggleWindowVisibility));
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
            if (!_trayRegistered && _logBox != null)
            {
                AppendLog(string.Format("[警告] 托盘图标注册失败（Win32 错误码：{0}，请检查安全软件权限组）", Marshal.GetLastWin32Error()));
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
                if (mouseMsg == NativeMethods.WM_LBUTTONUP)
                {
                    ToggleWindowVisibility();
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

        private void ToggleWindowVisibility()
        {
            if (IsVisible && WindowState != WindowState.Minimized)
            {
                Hide();
            }
            else
            {
                ShowMainWindow();
            }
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

        private void SaveWindowPosition()
        {
            if (WindowState == WindowState.Normal && !double.IsNaN(Left) && !double.IsNaN(Top))
            {
                ConfigStore.TryUpdatePreferences(_configPath, null, Left, Top);
            }
        }

        private void CleanupResources()
        {
            CancelActiveLogin();
            NetworkChange.NetworkAddressChanged -= OnSystemNetworkChanged;
            if (_saveFeedbackTimer != null) _saveFeedbackTimer.Stop();
            if (_copyFeedbackTimer != null) _copyFeedbackTimer.Stop();
            if (_netChangeDebounceTimer != null) _netChangeDebounceTimer.Stop();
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

            bool savedDark = !string.Equals(cfg.Theme, "light", StringComparison.OrdinalIgnoreCase);
            if (savedDark != _isDarkTheme) ApplyTheme(savedDark, false);

            if (cfg.WindowLeft.HasValue && cfg.WindowTop.HasValue &&
                NativeMethods.IsWindowRectVisible(cfg.WindowLeft.Value, cfg.WindowTop.Value, ActualWidth, ActualHeight))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = cfg.WindowLeft.Value;
                Top = cfg.WindowTop.Value;
            }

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
                double? left = WindowState == WindowState.Normal ? (double?)Left : null;
                double? top = WindowState == WindowState.Normal ? (double?)Top : null;
                ConfigStore.Save(_configPath, studentId, password, _selectedCarrierIndex, _minimizeToTray, _isDarkTheme ? "dark" : "light", left, top);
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
            string macDisplay = FormatMacDisplay(_network.ClientMac);
            string ipv6Tip = string.IsNullOrWhiteSpace(_network.ClientIpv6) ? "IPv6：未获取" : ("IPv6：" + _network.ClientIpv6);

            _chipIfaceText.Text = iface;
            _chipIpText.Text = ipPart;
            _chipMacText.Text = string.IsNullOrWhiteSpace(macDisplay) ? "无 MAC" : macDisplay;

            _chipIface.ToolTip = "网卡：" + iface + "\n" + ipv6Tip;
            _chipIp.ToolTip = "IPv4：" + ipPart + "（点击复制）\n" + ipv6Tip;
            _chipMac.ToolTip = "MAC：" + (string.IsNullOrWhiteSpace(macDisplay) ? "无 MAC" : macDisplay) + "（点击复制）\n" + ipv6Tip;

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
            SetStatus("#A1A1AA", "检测中", "直连门户 " + _client.ServerIp + "（已绕过系统代理）", true);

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

        private void CopyChipValue(string label, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            try
            {
                Clipboard.SetText(value);
                AppendLog("已复制 " + label + "：" + value);
                _statusSubText.Text = "已复制 " + label + "：" + value;
                _copyFeedbackTimer.Stop();
                _copyFeedbackTimer.Start();
            }
            catch { }
        }

        private void CancelActiveLogin()
        {
            if (_loginCts != null)
            {
                try { _loginCts.Cancel(); } catch { }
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

            Mutex opMutex = null;
            bool opLockAcquired = false;
            try
            {
                opMutex = new Mutex(false, HeadlessChecker.BuildMutexName(_baseDir));
                try { opLockAcquired = opMutex.WaitOne(TimeSpan.Zero); }
                catch (AbandonedMutexException) { opLockAcquired = true; }
            }
            catch { }

            if (opMutex != null && !opLockAcquired)
            {
                opMutex.Dispose();
                SetStatus("#F59E0B", "请稍候", "后台自动保活正在执行重连，请几秒后重试");
                AppendLog("! 后台保活任务正在运行，本次手动连接已跳过。");
                return;
            }

            _isLoggingIn = true;
            _loginCts = new CancellationTokenSource();
            var ct = _loginCts.Token;

            SetLoginButtonVisual(true);
            SetBusy(true, true);
            try
            {
                SetStatus("#A1A1AA", "认证中", "步骤 1/2：正在清理旧会话…", true);
                _loginBtn.Content = "取消（清理旧会话…）";
                AppendLog("[1/2] 正在注销旧会话…");

                bool logoutOk = false;
                try
                {
                    var logoutRes = await _client.LogoutAsync(_network, ct);
                    logoutOk = logoutRes.Item1;
                    AppendLog("  注销响应：" + TrimLog(logoutRes.Item2));
                }
                catch (OperationCanceledException)
                {
                    throw;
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
                        ct.ThrowIfCancellationRequested();
                        SetStatus("#A1A1AA", "等待释放", "等待门户释放旧会话（" + sec + "s），点击按钮可取消", true);
                        _loginBtn.Content = "取消 (" + sec + "s)";
                        await Task.Delay(1000, ct);
                    }
                }
                else if (!logoutOk)
                {
                    AppendLog("  当前无活跃旧会话，跳过等待直接登录。");
                }

                ct.ThrowIfCancellationRequested();
                SetStatus("#A1A1AA", "认证中", "步骤 2/2：正在认证账号 " + account, true);
                _loginBtn.Content = "取消（认证中…）";
                AppendLog("[2/2] 正在提交登录认证（" + account + "）…");

                Tuple<bool, string, string> loginRes = null;
                Exception loginEx = null;
                try
                {
                    loginRes = await _client.LoginAsync(account, password, _network, ct);
                    AppendLog("  登录响应：" + TrimLog(loginRes.Item2));
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested) throw;
                    loginEx = new TimeoutException("登录请求超时");
                    AppendLog("  登录请求超时，正在核验是否已实际放行…");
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
                    SetStatus("#A1A1AA", "核验中", "正在向门户确认会话状态…", true);
                    _loginBtn.Content = "核验状态…";
                    await Task.Delay(1200, ct);

                    bool verified = false;
                    try
                    {
                        verified = await _client.CheckOnlineAsync(ct);
                    }
                    catch (OperationCanceledException)
                    {
                        if (ct.IsCancellationRequested) throw;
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
            catch (OperationCanceledException)
            {
                SetStatus("#F59E0B", "已取消", "已手动取消本次连接操作");
                AppendLog("! 已取消本次连接操作。");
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
                if (_loginCts != null)
                {
                    _loginCts.Dispose();
                    _loginCts = null;
                }
                _isLoggingIn = false;
                _loginBtn.Content = "连接校园网";
                SetLoginButtonVisual(false);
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

            Mutex opMutex = null;
            bool opLockAcquired = false;
            try
            {
                opMutex = new Mutex(false, HeadlessChecker.BuildMutexName(_baseDir));
                try { opLockAcquired = opMutex.WaitOne(TimeSpan.Zero); }
                catch (AbandonedMutexException) { opLockAcquired = true; }
            }
            catch { }

            if (opMutex != null && !opLockAcquired)
            {
                opMutex.Dispose();
                SetStatus("#F59E0B", "请稍候", "后台自动保活正在运行，请几秒后重试注销");
                AppendLog("! 后台保活任务正在运行，本次注销已跳过。");
                return;
            }

            SetBusy(true);
            SetStatus("#A1A1AA", "注销中", "正在向门户发送下线请求…", true);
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
                if (opMutex != null)
                {
                    if (opLockAcquired) { try { opMutex.ReleaseMutex(); } catch { } }
                    opMutex.Dispose();
                }
                SetBusy(false);
            }
        }

        private void RefreshAutoTaskStatus(bool animate = true)
        {
            _isAutoEnabled = ScheduledTaskManager.IsAutoTaskEnabled();
            UpdateToggleSwitchVisual(_isAutoEnabled, animate);
        }

        private void ToggleMinimizeToTray()
        {
            _minimizeToTray = !_minimizeToTray;
            UpdateSwitchVisual(_traySwitchTrack, _traySwitchThumb, _trayThumbTransform, _traySwitchBtn, _minimizeToTray, true,
                "开启：点击关闭按钮隐藏到托盘", "关闭：点击关闭按钮直接退出");
            ConfigStore.TryUpdatePreferences(_configPath, _minimizeToTray, null, null);
            AppendLog(_minimizeToTray ? "已开启：关闭窗口时隐藏到系统托盘。" : "已关闭：关闭窗口时直接退出程序。");
        }

        private void UpdateToggleSwitchVisual(bool on, bool animate)
        {
            UpdateSwitchVisual(_autoSwitchTrack, _autoSwitchThumb, _autoThumbTransform, _autoSwitchBtn, on, animate,
                "已启用后台保活，点击关闭", "未启用后台保活，点击开启");
        }

        private void UpdateSwitchVisual(Border track, Border thumb, TranslateTransform thumbTransform, Button btn, bool on, bool animate, string onTip, string offTip)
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
                track.Background = BrushFromHex(_theme.SwitchOffBg);
                track.BorderBrush = BrushFromHex(_theme.SwitchOffBorder);
                thumb.Background = BrushFromHex(_theme.SwitchOffThumb);
            }

            double targetX = on ? 16.0 : 0.0;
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
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string psScript = enable
                    ? ScheduledTaskManager.BuildRegisterScript(exePath, _baseDir, _configPath, _logPath)
                    : ScheduledTaskManager.BuildUnregisterScript();

                var result = await Task.Run(() => ScheduledTaskManager.RunEncodedPowerShell(psScript, _baseDir, false));
                if (result.Item1 != 0 && (result.Item2.Contains("拒绝访问") || result.Item2.Contains("Access") || result.Item2.Contains("denied") || result.Item2.Contains("权限")))
                {
                    AppendLog("普通权限操作计划任务受限，正在请求管理员权限（UAC）…");
                    result = await Task.Run(() => ScheduledTaskManager.RunEncodedPowerShell(psScript, _baseDir, true));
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
                    AppendLog(enable ? "✓ 开机自启与掉线重连已启用（静默后台保活）。" : "✓ 自动重连计划任务已关闭。");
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

        private void TogglePasswordVisibility()
        {
            _isPasswordVisible = !_isPasswordVisible;
            if (_isPasswordVisible)
            {
                _passwordPlainBox.Text = _passwordBox.Password;
                _passwordBox.Visibility = Visibility.Collapsed;
                _passwordPlainBox.Visibility = Visibility.Visible;
                _eyeIconPath.Data = Geometry.Parse("M 2,8 C 3.8,4.6 6.2,3 9,3 C 11.8,3 14.2,4.6 16,8 C 14.2,11.4 11.8,13 9,13 C 6.2,13 3.8,11.4 2,8 Z M 6.8,8 A 2.2,2.2 0 1 0 11.2,8 A 2.2,2.2 0 1 0 6.8,8 Z M 3,13 L 15,3");
                _eyeIconPath.Stroke = BrushFromHex(_theme.TextPrimary);
                _togglePwdBtn.ToolTip = "隐藏密码";
            }
            else
            {
                _passwordBox.Password = _passwordPlainBox.Text;
                _passwordPlainBox.Visibility = Visibility.Collapsed;
                _passwordBox.Visibility = Visibility.Visible;
                _eyeIconPath.Data = Geometry.Parse("M 2,8 C 3.8,4.6 6.2,3 9,3 C 11.8,3 14.2,4.6 16,8 C 14.2,11.4 11.8,13 9,13 C 6.2,13 3.8,11.4 2,8 Z M 6.8,8 A 2.2,2.2 0 1 0 11.2,8 A 2.2,2.2 0 1 0 6.8,8 Z");
                _eyeIconPath.Stroke = BrushFromHex(_theme.TextMuted);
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
            _logChevronPath.Data = _isLogExpanded
                ? Geometry.Parse("M 3.5,5 L 8,9.5 L 12.5,5")
                : Geometry.Parse("M 5,3.5 L 9.5,8 L 5,12.5");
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
                btn.Background = active ? BrushFromHex(_theme.SegActiveBg) : MediaBrushes.Transparent;
                btn.Foreground = active ? BrushFromHex(_theme.TextPrimary) : BrushFromHex(_theme.TextMuted);
                btn.BorderBrush = active ? BrushFromHex(_theme.SegActiveBorder) : MediaBrushes.Transparent;
                btn.FontWeight = active ? FontWeights.Medium : FontWeights.Normal;
            }
            UpdateAccountPreview();
        }

        private void UpdateAccountPreview()
        {
            if (_accountPreviewText == null) return;
            string sid = (_studentIdBox.Text ?? "").Trim();
            _accountPreviewText.Text = string.IsNullOrEmpty(sid)
                ? "登录账号：未填写学号"
                : "登录账号：" + sid + ConfigStore.CarrierSuffixes[_selectedCarrierIndex];
        }

        private void SetStatus(string hexDot, string shortLabel, string subText, bool isActiveProgress = false)
        {
            _lastStatusHex = hexDot;
            _lastStatusLabel = shortLabel;
            _lastStatusSub = subText;
            _lastStatusPulse = isActiveProgress;
            var c = ColorFromHex(hexDot);
            var solid = BrushFromHex(hexDot);
            _statusDot.Fill = solid;
            _statusGlowDot.Fill = solid;
            UpdateStatusPulse(isActiveProgress);
            _statusPillText.Text = shortLabel;
            _statusPillText.Foreground = BrushFromHex(_theme.TextPrimary);
            _statusPill.Background = new SolidColorBrush(MediaColor.FromArgb(_isDarkTheme ? (byte)20 : (byte)28, c.R, c.G, c.B));
            _statusPill.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(_isDarkTheme ? (byte)56 : (byte)76, c.R, c.G, c.B));
            _statusSubText.Text = subText;
        }

        private static string FormatMacDisplay(string mac)
        {
            if (string.IsNullOrWhiteSpace(mac)) return "";
            string clean = Regex.Replace(mac, "[:\\-]", "").ToLowerInvariant();
            if (clean.Length != 12) return clean;
            return string.Join(":", Enumerable.Range(0, 6).Select(i => clean.Substring(i * 2, 2)));
        }

        private void SetBusy(bool busy, bool keepLoginBtnEnabled = false)
        {
            _isBusy = busy;
            _loginBtn.IsEnabled = !busy || keepLoginBtnEnabled;
            _logoutBtn.IsEnabled = !busy;
            _checkBtn.IsEnabled = !busy;
            _refreshNetBtn.IsEnabled = !busy;
            _autoSwitchBtn.IsEnabled = !busy;
            _saveBtn.IsEnabled = !busy;
        }

        private void AppendLog(string message)
        {
            string line = string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, message);
            _logLines.Enqueue(line);
            while (_logLines.Count > MaxUiLogLines)
            {
                _logLines.Dequeue();
            }
            _logBox.Text = string.Join(Environment.NewLine, _logLines);
            _logBox.ScrollToEnd();
        }

        private static string TrimLog(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "(空响应)";
            string clean = Regex.Replace(text, "\\s+", " ").Trim();
            return clean.Length > 420 ? clean.Substring(0, 420) + "…" : clean;
        }

        private void SetLoginButtonVisual(bool cancelMode)
        {
            if (_loginBtn == null) return;
            if (cancelMode)
            {
                if (_isDarkTheme)
                {
                    _loginBtn.Background = BrushFromHex("#2A1518");
                    _loginBtn.BorderBrush = BrushFromHex("#5C232B");
                    _loginBtn.BorderThickness = new Thickness(1);
                    _loginBtn.Foreground = BrushFromHex("#F87171");
                    _loginBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 6, BrushFromHex("#381B20"), null);
                }
                else
                {
                    _loginBtn.Background = BrushFromHex("#FEF2F2");
                    _loginBtn.BorderBrush = BrushFromHex("#FECACA");
                    _loginBtn.BorderThickness = new Thickness(1);
                    _loginBtn.Foreground = BrushFromHex("#DC2626");
                    _loginBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 6, BrushFromHex("#FEE2E2"), null);
                }
            }
            else
            {
                _loginBtn.Background = BrushFromHex(_theme.PrimaryBtnBg);
                _loginBtn.BorderThickness = new Thickness(0);
                _loginBtn.Foreground = BrushFromHex(_theme.PrimaryBtnFg);
                _loginBtn.Template = CreateRoundedButtonTemplate(typeof(Button), 6, BrushFromHex(_theme.PrimaryBtnHoverBg), null);
            }
        }

        private void AttachChipHover(Border chip)
        {
            chip.MouseEnter += (s, e) => chip.BorderBrush = BrushFromHex(_theme.InputFocusBorder);
            chip.MouseLeave += (s, e) => chip.BorderBrush = BrushFromHex(_theme.ChipBorder);
        }

        // ---------------- UI 控件工厂 ----------------

        private static WpfPath CreateVectorIcon(string pathData, double size, string strokeHex)
        {
            return new WpfPath
            {
                Data = string.IsNullOrEmpty(pathData) ? null : Geometry.Parse(pathData),
                Stroke = BrushFromHex(strokeHex),
                StrokeThickness = 1.35,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Stretch = Stretch.None,
                Width = size,
                Height = size,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static Button CreateChromeIconButton(WpfPath icon, string tooltip, string hoverBgHex)
        {
            var btn = new Button
            {
                Content = icon,
                Width = 30,
                Height = 28,
                Margin = new Thickness(2, 0, 0, 0),
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                ToolTip = tooltip,
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 5, BrushFromHex(hoverBgHex), null);
            WindowChrome.SetIsHitTestVisibleInChrome(btn, true);
            return btn;
        }

        private Border CreateSectionDivider(double verticalMargin)
        {
            return new Border
            {
                Height = 1,
                Background = BrushFromHex(_theme.Divider),
                Margin = new Thickness(0, verticalMargin, 0, verticalMargin)
            };
        }

        private Grid CreateSettingRow(
            string title,
            string subtitle,
            Thickness margin,
            out TextBlock titleBlock,
            out TextBlock subBlock,
            out Button switchBtn,
            out Border track,
            out Border thumb,
            out TranslateTransform thumbTransform)
        {
            var row = new Grid { Margin = margin };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleBlock = new TextBlock
            {
                Text = title,
                FontSize = FontBody,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex(_theme.TextPrimary)
            };
            subBlock = new TextBlock
            {
                Text = subtitle,
                FontSize = FontCaption,
                Foreground = BrushFromHex(_theme.TextMuted),
                Margin = new Thickness(0, 2, 0, 0)
            };
            left.Children.Add(titleBlock);
            left.Children.Add(subBlock);
            row.Children.Add(left);

            switchBtn = CreateToggleSwitch(out track, out thumb, out thumbTransform);
            Grid.SetColumn(switchBtn, 1);
            row.Children.Add(switchBtn);
            return row;
        }

        private static Border CreateNetChip(string defaultText, out TextBlock label, bool clickable, bool monospace)
        {
            label = new TextBlock
            {
                Text = defaultText,
                FontSize = FontCaption,
                FontFamily = monospace
                    ? new MediaFontFamily("Consolas, Cascadia Mono, monospace")
                    : new MediaFontFamily("Segoe UI, Microsoft YaHei UI, sans-serif"),
                Foreground = BrushFromHex("#A1A1AA"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            return new Border
            {
                Height = 24,
                CornerRadius = new CornerRadius(5),
                Background = BrushFromHex("#18181B"),
                BorderBrush = BrushFromHex("#27272A"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = clickable ? Cursors.Hand : Cursors.Arrow,
                Child = label
            };
        }

        private static Style CreateThinScrollBarStyle(bool isDark)
        {
            string thumbColor = isDark ? "#323238" : "#C4C4CC";
            string hoverColor = isDark ? "#4A4A52" : "#9F9FA8";
            string xaml = string.Format(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='ScrollBar'>
  <Setter Property='Width' Value='6'/>
  <Setter Property='MinWidth' Value='6'/>
  <Setter Property='Background' Value='Transparent'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ScrollBar'>
        <Grid Background='Transparent'>
          <Track x:Name='PART_Track' IsDirectionReversed='True'>
            <Track.Thumb>
              <Thumb>
                <Thumb.Template>
                  <ControlTemplate TargetType='Thumb'>
                    <Border x:Name='tb' CornerRadius='3' Margin='1,2,1,2' Background='{0}'/>
                    <ControlTemplate.Triggers>
                      <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='tb' Property='Background' Value='{1}'/>
                      </Trigger>
                    </ControlTemplate.Triggers>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
          </Track>
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>", thumbColor, hoverColor);
            return (Style)System.Windows.Markup.XamlReader.Parse(xaml);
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

        private void SetInputFocused(Border frame, WpfPath iconPath, bool focused)
        {
            frame.BorderBrush = BrushFromHex(focused ? _theme.InputFocusBorder : _theme.InputBorder);
            if (iconPath != null) iconPath.Stroke = BrushFromHex(focused ? _theme.TextPrimary : _theme.TextMuted);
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
                Height = 32,
                Margin = new Thickness(0, 0, 2, 0),
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = Cursors.Hand,
                ToolTip = "显示密码"
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 5, BrushFromHex("#1F1F23"), null);
            return btn;
        }

        private static ToggleButton CreateSegmentButton(string text)
        {
            var btn = new ToggleButton
            {
                Content = text,
                Height = 26,
                FontSize = FontBody,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
                Background = MediaBrushes.Transparent,
                BorderBrush = MediaBrushes.Transparent,
                FocusVisualStyle = null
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
                FontSize = FontTitle,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#111113"),
                Background = BrushFromHex("#ECECEF"),
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 6, BrushFromHex("#FFFFFF"), null);
            return btn;
        }

        private static Button CreateGlassButton(string text, double height)
        {
            var btn = new Button
            {
                Content = text,
                Height = height,
                FontSize = FontBody,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex("#D4D4D8"),
                Background = BrushFromHex("#1C1C20"),
                BorderBrush = BrushFromHex("#2E2E33"),
                BorderThickness = new Thickness(1),
                FocusVisualStyle = null,
                Cursor = Cursors.Hand
            };
            btn.Template = CreateRoundedButtonTemplate(typeof(Button), 6, BrushFromHex("#27272B"), BrushFromHex("#F4F4F5"));
            return btn;
        }

        private static Button CreateGhostLinkButton(string text, string fgHex, string hoverBgHex)
        {
            var btn = new Button
            {
                Content = text,
                FontSize = FontCaption,
                Foreground = BrushFromHex(fgHex),
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(5, 2, 5, 2),
                FocusVisualStyle = null,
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
                Margin = new Thickness(2, 0, 0, 0),
                RenderTransform = thumbTransform
            };
            track = new Border
            {
                Width = 36,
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
                FocusVisualStyle = null,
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

            var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.84, "bd"));
            tpl.Triggers.Add(pressed);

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

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string crashLog = System.IO.Path.Combine(baseDir, "guet_drcom.log");

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                var ex = e.ExceptionObject as Exception;
                HeadlessChecker.WriteLog(crashLog, "[崩溃] 未处理异常：" + (ex != null ? ex.ToString() : Convert.ToString(e.ExceptionObject)));
            };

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
                app.DispatcherUnhandledException += (s, e) =>
                {
                    HeadlessChecker.WriteLog(crashLog, "[异常] UI 线程异常：" + e.Exception);
                    MessageBox.Show("程序发生未预期异常（已记录至 guet_drcom.log）：\n" + e.Exception.Message,
                        "GUET Dr.COM", MessageBoxButton.OK, MessageBoxImage.Error);
                    e.Handled = true;
                };
                app.Run(new MainWindow());
                return 0;
            }
        }
    }
}
