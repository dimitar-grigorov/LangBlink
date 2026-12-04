namespace LangBlink.Platform;

// The colour mode chosen in Windows' settings, under Personalisation, Colours.
internal static class WindowsTheme
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    // The mode for apps, read when asked: Windows announces a change with WM_SETTINGCHANGE "ImmersiveColorSet", but
    // sends that for other reasons too, and one registry read per bubble needs no bookkeeping.
    public static bool AppsLight() => AppsLight(new Registry(Key));

    // Light when the value is missing, as on a Windows without a dark mode.
    internal static bool AppsLight(Registry key) => !key.TryRead("AppsUseLightTheme", out uint light) || light != 0;
}
