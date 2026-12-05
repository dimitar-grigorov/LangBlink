using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// The window and text colors of a contrast theme, 0xRRGGBB.
internal readonly struct ContrastColors(uint window, uint text)
{
    public uint Window => window;
    public uint Text => text;
}

// The color mode chosen in Windows' settings, under Personalization > Colors.
internal static unsafe class WindowsTheme
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    // The mode for apps, read when asked: Windows announces a change with WM_SETTINGCHANGE "ImmersiveColorSet", but
    // sends that for other reasons too, and one registry read per bubble needs no bookkeeping.
    public static bool AppsLight() => AppsLight(new Registry(Key));

    // Light when the value is missing, as on a Windows without a dark mode.
    internal static bool AppsLight(Registry key) => !key.TryRead("AppsUseLightTheme", out uint light) || light != 0;

    // The taskbar's mode, read when asked as AppsLight; dark when the value is missing, as before Windows 10 1903.
    public static bool TaskbarLight() => TaskbarLight(new Registry(Key));

    internal static bool TaskbarLight(Registry key) => key.TryRead("SystemUsesLightTheme", out uint light) && light != 0;

    // The system's colors while a contrast theme is on, else null; read when asked, as AppsLight.
    public static ContrastColors? Contrast()
    {
        var info = new HIGHCONTRASTW { cbSize = (uint)sizeof(HIGHCONTRASTW) };
        if (!SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETHIGHCONTRAST, info.cbSize, &info, 0)
            || (info.dwFlags & HIGHCONTRASTW_FLAGS.HCF_HIGHCONTRASTON) == 0)
            return null;
        return new(SwapRedBlue(GetSysColor(SYS_COLOR_INDEX.COLOR_WINDOW)),
            SwapRedBlue(GetSysColor(SYS_COLOR_INDEX.COLOR_WINDOWTEXT)));
    }

    // 0xRRGGBB to a COLORREF, which has red in the low byte, and back; a DIB's pixel to a COLORREF too.
    public static uint SwapRedBlue(uint color) => (color & 0xFF) << 16 | color & 0xFF00 | color >> 16 & 0xFF;
}
