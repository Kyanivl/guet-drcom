using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;
using DrawingColor = System.Drawing.Color;
using DrawingPen = System.Drawing.Pen;

[assembly: AssemblyTitle("GUET Dr.COM 校园网认证")]
[assembly: AssemblyDescription("桂林电子科技大学（GUET）校园网轻量原生 Windows 11 客户端")]
[assembly: AssemblyProduct("GUET Dr.COM")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace GuetDrcomGui
{
    internal static class NativeMethods
    {
        public static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);
        public static readonly int WM_SHOWME = RegisterWindowMessage("GUET_DRCOM_GUI_SHOW_WINDOW");
        public static readonly int WM_TASKBARCREATED = RegisterWindowMessage("TaskbarCreated");

        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWCP_ROUND = 2;
        public const int DWMWA_BORDER_COLOR = 34;

        public const uint NIM_ADD = 0x00000000;
        public const uint NIM_DELETE = 0x00000002;
        public const uint NIF_MESSAGE = 0x00000001;
        public const uint NIF_ICON = 0x00000002;
        public const uint NIF_TIP = 0x00000004;

        public const int WM_TRAYICON = 0x8000 + 1;
        public const int WM_LBUTTONUP = 0x0202;
        public const int WM_LBUTTONDBLCLK = 0x0203;
        public const int WM_RBUTTONUP = 0x0205;

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern int RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool Shell_NotifyIcon(uint dwMessage, ref NOTIFYICONDATA lpData);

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

        public static void ApplyWin11Chrome(IntPtr hwnd, bool isDark)
        {
            if (hwnd == IntPtr.Zero) return;
            int dark = isDark ? 1 : 0;
            try { DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)); } catch { }
            int round = DWMWCP_ROUND;
            try { DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int)); } catch { }
            int borderColor = isDark ? 0x002A2626 : 0x00D8D4D4; // BGR for #26262A / #D4D4D8
            try { DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int)); } catch { }
        }

        public static bool IsWindowRectVisible(double left, double top, double width, double height)
        {
            if (double.IsNaN(left) || double.IsNaN(top) || double.IsInfinity(left) || double.IsInfinity(top))
                return false;
            double vLeft = System.Windows.SystemParameters.VirtualScreenLeft;
            double vTop = System.Windows.SystemParameters.VirtualScreenTop;
            double vWidth = System.Windows.SystemParameters.VirtualScreenWidth;
            double vHeight = System.Windows.SystemParameters.VirtualScreenHeight;
            double cx = left + Math.Max(width, 200) / 2.0;
            double cy = top + Math.Max(height, 100) / 2.0;
            return cx >= vLeft && cx <= vLeft + vWidth && cy >= vTop && cy <= vTop + vHeight;
        }
    }

    internal sealed class ThemedMenuRenderer : Forms.ToolStripProfessionalRenderer
    {
        private readonly bool _isDark;

        public ThemedMenuRenderer(bool isDark) : base(new ThemedColorTable(isDark))
        {
            _isDark = isDark;
        }

        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            if (_isDark)
            {
                e.TextColor = e.Item.Selected ? DrawingColor.FromArgb(244, 244, 245) : DrawingColor.FromArgb(161, 161, 170);
            }
            else
            {
                e.TextColor = e.Item.Selected ? DrawingColor.FromArgb(24, 24, 27) : DrawingColor.FromArgb(82, 82, 91);
            }
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.ContentRectangle.Top + e.Item.ContentRectangle.Height / 2;
            var sepColor = _isDark ? DrawingColor.FromArgb(39, 39, 42) : DrawingColor.FromArgb(228, 228, 231);
            using (var pen = new DrawingPen(sepColor))
            {
                e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
            }
        }

        private sealed class ThemedColorTable : Forms.ProfessionalColorTable
        {
            private readonly bool _isDark;
            public ThemedColorTable(bool isDark) { _isDark = isDark; }

            public override DrawingColor ToolStripDropDownBackground { get { return _isDark ? DrawingColor.FromArgb(20, 20, 22) : DrawingColor.FromArgb(255, 255, 255); } }
            public override DrawingColor ImageMarginGradientBegin { get { return ToolStripDropDownBackground; } }
            public override DrawingColor ImageMarginGradientMiddle { get { return ToolStripDropDownBackground; } }
            public override DrawingColor ImageMarginGradientEnd { get { return ToolStripDropDownBackground; } }
            public override DrawingColor MenuBorder { get { return _isDark ? DrawingColor.FromArgb(46, 46, 51) : DrawingColor.FromArgb(212, 212, 216); } }
            public override DrawingColor MenuItemBorder { get { return _isDark ? DrawingColor.FromArgb(63, 63, 70) : DrawingColor.FromArgb(212, 212, 216); } }
            public override DrawingColor MenuItemSelected { get { return _isDark ? DrawingColor.FromArgb(39, 39, 42) : DrawingColor.FromArgb(244, 244, 245); } }
        }
    }
}
