using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace DeskLoaf
{
    public static class WindowTracker
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

        public static Rect? GetActiveWindowSurface(Rect workArea, double dpiScale)
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd))
                {
                    return null;
                }

                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == (uint)Process.GetCurrentProcess().Id)
                {
                    return null;
                }

                int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0)
                {
                    return null;
                }

                RECT raw;
                int hr = DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out raw, Marshal.SizeOf(typeof(RECT)));
                if (hr != 0)
                {
                    if (!GetWindowRect(hwnd, out raw)) return null;
                }

                double scale = dpiScale > 0 ? dpiScale : 1.0;
                double left = raw.Left / scale;
                double top = raw.Top / scale;
                double right = raw.Right / scale;
                double bottom = raw.Bottom / scale;
                double width = right - left;
                double height = bottom - top;

                if (width < 220 || height < 120) return null;
                // Ensure the top edge of the window has room above it within the work area.
                if (top < workArea.Top + 48 || top > workArea.Bottom - 40) return null;

                double clampedLeft = Math.Max(left, workArea.Left);
                double clampedRight = Math.Min(right, workArea.Right);
                if (clampedRight - clampedLeft < 180) return null;

                return new Rect(clampedLeft, top, clampedRight - clampedLeft, bottom - top);
            }
            catch
            {
                return null;
            }
        }
    }
}
