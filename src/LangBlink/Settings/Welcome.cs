using LangBlink.Platform;

namespace LangBlink.Settings;

// The first start the user makes opens the settings window with a welcome bar, once: Windows 11 puts a new tray icon
// among the hidden ones, so nothing else would show that LangBlink runs.
internal static class Welcome
{
    // In the State key, 1 once the welcome was shown. Under a profile the profile's own.
    public const string ShownName = "WelcomeShown";

    // Not at sign-in, after an update's restart, nor in a scripted test run; --settings does show it, as it opens the
    // window anyway.
    public static bool Due(CommandLine cmd, bool shown) =>
        !shown && !cmd.Autostart && !cmd.Restarted && cmd.Simulate is null && cmd.Dump is null;
}
