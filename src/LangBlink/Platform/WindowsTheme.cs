using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// The window and text colours of a contrast theme, 0xRRGGBB.
internal readonly struct ContrastColours(uint window, uint text)
{
    public uint Window => window;
    public uint Text => text;
}

// The colour mode chosen in Windows' settings, under Personalisation, Colours.
internal static unsafe class WindowsTheme
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    // The mode for apps, read when asked: Windows announces a change with WM_SETTINGCHANGE "ImmersiveColorSet", but
    // sends that for other reasons too, and one registry read per bubble needs no bookkeeping.
    public static bool AppsLight() => AppsLight(new Registry(Key));

    // Light when the value is missing, as on a Windows without a dark mode.
    internal static bool AppsLight(Registry key) => !key.TryRead("AppsUseLightTheme", out uint light) || light != 0;

    // The system's colours while a contrast theme is on, else null; read when asked, as AppsLight.
    public static ContrastColours? Contrast()
    {
        var info = new HIGHCONTRASTW { cbSize = (uint)sizeof(HIGHCONTRASTW) };
        if (!SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETHIGHCONTRAST, info.cbSize, &info, 0)
            || (info.dwFlags & HIGHCONTRASTW_FLAGS.HCF_HIGHCONTRASTON) == 0)
            return null;
        return new(Rgb(GetSysColor(SYS_COLOR_INDEX.COLOR_WINDOW)), Rgb(GetSysColor(SYS_COLOR_INDEX.COLOR_WINDOWTEXT)));
    }

    // A COLORREF has red in the low byte.
    internal static uint Rgb(uint colorref) => (colorref & 0xFF) << 16 | colorref & 0xFF00 | colorref >> 16 & 0xFF;
}
