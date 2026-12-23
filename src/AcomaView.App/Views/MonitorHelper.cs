using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace AcomaView.Views;

public static class MonitorHelper
{
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    public static Rect GetCurrentMonitorBoundsInDips(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var monitor = MonitorFromWindow(handle, MONITOR_DEFAULTTONEAREST);

        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            return new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);

        var dpi = VisualTreeHelper.GetDpi(window);
        var rect = info.rcMonitor;

        var left = Math.Round(rect.Left / dpi.DpiScaleX);
        var top = Math.Round(rect.Top / dpi.DpiScaleY);
        var right = Math.Round(rect.Right / dpi.DpiScaleX);
        var bottom = Math.Round(rect.Bottom / dpi.DpiScaleY);

        return new Rect(left, top, right - left, bottom - top);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }
}
