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
    internal sealed class MainWindow : Window
    {
        private readonly string _baseDir;
        private readonly string _configPath;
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
        private DispatcherTimer _netChangeDebounceTimer;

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

            // 使用原生 WindowChrome 标题栏：支持原生拖动、右键系统菜单、Win+↓ 最小化与 DWM 原生动画
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 36,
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
                NativeMethods.ApplyWin11DarkChrome(_hwnd);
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
                    _saveBtn.Foreground = BrushFromHex("#A1A1AA");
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
                StartStatusPulse();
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
            var outer = new Border
            {
                Background = BrushFromHex("#0B0B0C"),
                BorderBrush = BrushFromHex("#26262A"),
                BorderThickness = new Thickness(1)
            };

            var rootStack = new StackPanel();

            // 1. 原生 WindowChrome 独立顶部标题栏分区（#151517 + 1px 底部分割线）
            var titleBar = new Border
            {
                Height = 38,
                Background = BrushFromHex("#151517"),
                BorderBrush = BrushFromHex("#242428"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(14, 0, 8, 0)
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
            logoView.Child = new WpfPath
            {
                Data = Geometry.Parse("M 10,2.2 L 17.5,17.2 L 14.3,17.2 L 10,8.4 L 5.7,17.2 L 2.5,17.2 Z"),
                Fill = BrushFromHex("#F4F4F5"),
                Width = 20,
                Height = 20
            };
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
            _statusGlowDot = new Ellipse { Width = 10, Height = 10, Fill = BrushFromHex("#A1A1AA"), Opacity = 0.35 };
            _statusDot = new Ellipse { Width = 5.5, Height = 5.5, Fill = BrushFromHex("#A1A1AA"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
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

            // 窗口控制按钮（标记为 Chrome 可命中，既可点击又不影响标题栏原生拖动/右键系统菜单）
            var winBtnPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var minBtn = CreateWindowIconButton("—", "最小化 (Esc)", "#8A8A93", "#F4F4F5", "#27272A");
            WindowChrome.SetIsHitTestVisibleInChrome(minBtn, true);
            minBtn.Click += (s, e) => WindowState = WindowState.Minimized;
            var closeBtn = CreateWindowIconButton("✕", "关闭", "#8A8A93", "#F87171", "#2A1618");
            WindowChrome.SetIsHitTestVisibleInChrome(closeBtn, true);
            closeBtn.Click += (s, e) => Close();
            winBtnPanel.Children.Add(minBtn);
            winBtnPanel.Children.Add(closeBtn);
            Grid.SetColumn(winBtnPanel, 1);
            titleGrid.Children.Add(winBtnPanel);

            titleBar.Child = titleGrid;
            rootStack.Children.Add(titleBar);

            // 2. 纯黑主工作区（#0B0B0C）
            var body = new StackPanel { Margin = new Thickness(15, 13, 15, 13) };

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

            // 账号配置卡片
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
            _loginBtn.ToolTip = "注销旧会话并认证（快捷键 Enter）";
            _loginBtn.Click += async (s, e) => await RunLoginAsync();
            Grid.SetColumn(_loginBtn, 0);
            actionGrid.Children.Add(_loginBtn);

            _logoutBtn = CreateGlassButton("注销", 36);
            _logoutBtn.Click += async (s, e) => await RunLogoutAsync();
            Grid.SetColumn(_logoutBtn, 2);
            actionGrid.Children.Add(_logoutBtn);

            _checkBtn = CreateGlassButton("检测", 36);
            _checkBtn.ToolTip = "检测在线状态（快捷键 F5）";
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
                Text = "单击托盘图标切换显示，右键退出",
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

            // 3. 独立底部状态/日志栏分区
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
                if (mouseMsg == NativeMethods.WM_LBUTTONUP || mouseMsg == NativeMethods.WM_LBUTTONDBLCLK)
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
            NetworkChange.NetworkAddressChanged -= OnSystemNetworkChanged;
            if (_saveFeedbackTimer != null) _saveFeedbackTimer.Stop();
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
                ConfigStore.Save(_configPath, studentId, password, _selectedCarrierIndex, _minimizeToTray, left, top);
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
            _accountPreviewText.Text = string.IsNullOrEmpty(sid)
                ? "登录账号：未填写学号"
                : "登录账号：" + sid + ConfigStore.CarrierSuffixes[_selectedCarrierIndex];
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
                ToolTip = "刷新网络探测与在线状态 (F5)",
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
                BorderThickness = new Thickness(0),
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
                Width = 28,
                Height = 26,
                Margin = new Thickness(2, 0, 0, 0),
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
