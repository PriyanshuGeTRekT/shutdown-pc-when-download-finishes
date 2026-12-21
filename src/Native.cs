using System;
using System.Runtime.InteropServices;

namespace SleepWhenDone
{
    internal static class Native
    {
        public const int WM_NCLBUTTONDOWN = 0xA1;
        public const int HTCAPTION = 2;
        public const int WM_DPICHANGED = 0x02E0;
        public const int WS_EX_TOOLWINDOW = 0x80;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_TOPMOST = 0x8;
        public const int WS_EX_TRANSPARENT = 0x20;
        public const int WS_EX_LAYERED = 0x80000;

        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern uint GetDpiForSystem();

        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("iphlpapi.dll")] private static extern int GetBestInterface(uint destAddr, out uint bestIfIndex);

        public static int DpiOf(IntPtr hwnd)
        {
            try
            {
                if (hwnd != IntPtr.Zero) { var d = (int)GetDpiForWindow(hwnd); if (d > 0) return d; }
                var s = (int)GetDpiForSystem(); if (s > 0) return s;
            }
            catch { }
            return 96;
        }

        /// <summary>Dark title bar + caption colour on Windows 10 20H1+/11 (silently ignored elsewhere).</summary>
        public static void DarkTitleBar(IntPtr hwnd, System.Drawing.Color caption)
        {
            try
            {
                int on = 1;
                DwmSetWindowAttribute(hwnd, 20, ref on, 4);           // DWMWA_USE_IMMERSIVE_DARK_MODE
                int bgr = caption.R | (caption.G << 8) | (caption.B << 16);
                DwmSetWindowAttribute(hwnd, 35, ref bgr, 4);          // DWMWA_CAPTION_COLOR (Win11)
                int corner = 2;
                DwmSetWindowAttribute(hwnd, 33, ref corner, 4);       // DWMWA_WINDOW_CORNER_PREFERENCE = round
            }
            catch { }
        }

        public static void RoundCorners(IntPtr hwnd)
        {
            try { int corner = 2; DwmSetWindowAttribute(hwnd, 33, ref corner, 4); } catch { }
        }

        /// <summary>Interface index Windows would use to reach the given IPv4 address (or -1).</summary>
        public static int BestInterfaceFor(System.Net.IPAddress ip)
        {
            try
            {
                var b = ip.GetAddressBytes();
                uint addr = BitConverter.ToUInt32(b, 0);
                return GetBestInterface(addr, out var idx) == 0 ? (int)idx : -1;
            }
            catch { return -1; }
        }
    }
}
