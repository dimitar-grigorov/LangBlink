using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// DPI values, and lengths designed at 96 DPI in pixels.
internal static class Dpi
{
    public const uint Standard = 96;

    // The primary monitor's DPI at sign-in, which the taskbar's icons follow.
    public static uint ForSystem() => GetDpiForSystem();

    // A monitor's effective DPI; 96 when it cannot be read.
    public static uint ForMonitor(HMONITOR monitor) =>
        GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Succeeded ? dpi : Standard;

    // Halves rounded up in integer arithmetic: Math.Round with a MidpointRounding brings in enum formatting for its
    // exception, 65 KB of exe.
    public static int Scale(int length, uint dpi) => (int)((length * dpi + Standard / 2) / Standard);

    public static int FromPoints(int points, uint dpi) => (int)((points * dpi + 36) / 72);
}
