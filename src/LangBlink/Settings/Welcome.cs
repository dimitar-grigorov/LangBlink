namespace LangBlink.Settings;

// Once, on the user's first start: Windows 11 hides a new tray icon and never shows it by itself.
internal static class Welcome
{
    // In the State key, 1 once the welcome was shown. Under a profile the profile's own.
    public const string ShownName = "WelcomeShown";

    // Not at sign-in, after an update's restart, nor in a scripted test run; --settings counts, as the user started it.
    public static bool Due(CommandLine cmd, bool shown) =>
        !shown && !cmd.Autostart && !cmd.Restarted && cmd.Simulate is null && cmd.Dump is null;
}
