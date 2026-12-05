using System.Drawing;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// DPI values, and lengths designed at 96 DPI in pixels.
internal static class Dpi
{
    public const uint Standard = 96;

    // The primary monitor's DPI at sign-in, or when the process started.
    public static uint ForSystem() => GetDpiForSystem();

    // The DPI now of the monitor the taskbar is on, which its icons follow; the primary's while there is no taskbar.
    public static uint ForTaskbar()
    {
        HWND taskbar = FindWindow("Shell_TrayWnd", null);
        return ForMonitor(taskbar.IsNull ? MonitorFromPoint(Point.Empty, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY)
            : MonitorFromWindow(taskbar, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY));
    }

    // A monitor's effective DPI; 96 when it cannot be read.
    public static uint ForMonitor(HMONITOR monitor) =>
        GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded ? dpi : Standard;

    // Integer halves up: Math.Round with a MidpointRounding pulls in 65 KB of enum formatting.
    public static int Scale(int length, uint dpi) => (int)((length * dpi + Standard / 2) / Standard);

    // Back to 96 DPI rounded up, so that a measured text scaled again is not cut by a pixel.
    public static int FromPixels(int pixels, uint dpi) => (int)((pixels * Standard + dpi - 1) / dpi);

    public static int FromPoints(int points, uint dpi) => (int)((points * dpi + 36) / 72);
}
