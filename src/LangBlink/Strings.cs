namespace LangBlink;

// Every text the user sees.
internal static class Strings
{
    // The caption of message boxes, and the tray icon's tooltip until it names the language.
    public const string Title = BuildInfo.Name;

    public const string MenuShowIndicator = LabelIndicator;
    public const string MenuSettings = "Settings...";
    public const string MenuExit = "Exit";

    // The updater's line of the tray menu, there only while a version waits.
    public static string MenuInstall(string version) => $"Install version {version}";
    // A version this copy cannot install: the line opens the question, which offers its page.
    public static string MenuGetVersion(string version) => $"Version {version} is available...";
    public static string MenuRestart(string version) => $"Restart to use version {version}";

    // The update dialog (a task dialog) and the notification that stands in for its question.
    public static string UpdateAvailable(string version) => $"{Title} {version} is available";
    public static string UpdateQuestion(string version) => $"{Title} will download version {version}, verify it and restart.";
    public static string UpdateReady(string version) =>
        $"Version {version} is downloaded and checked. {Title} restarts to use it.";
    public static string UpdateCannotInstall(string running) =>
        $"You have version {running}. This copy cannot install the new one itself: download it from its page.";
    // The task dialog's link markup; a click opens only the release's page, whatever the link names.
    public static string UpdateWhatIsNew(string version) => $"<a href=\"page\">What is new in {version}</a>";
    public const string UpdateNotifyText = "Select to see what's new and update.";
    public static string UpdateDownloadingTitle(string version) => $"Updating {Title} to {version}";
    public static string UpdateDownloading(string received, string total) => $"Downloading {received} of {total}";
    public const string UpdateFailedTitle = $"{Title} could not update";
    public const string CheckFailedTitle = $"{Title} could not check for updates";
    public const string UpdateTryLater = "Try again later, or download the new version from its page.";
    public const string UpToDateTitle = $"{Title} is up to date";
    public static string UpToDate(string running) => $"Version {running} is the latest.";
    public const string UpdatesOffTitle = "Updates are off";
    public const string UpdatesOff = "This build has no version number, so it does not update itself.";
    public const string UpdatesOffProfile = "Updates are off under a test profile without --update-url.";
    public const string RestartFailedTitle = $"{Title} could not restart";
    public const string RestartFailed = $"The update is installed. Start {Title} again to use it.";
    public const string ButtonUpdate = "&Update and restart";
    public const string ButtonNotNow = "&Not now";
    public const string ButtonTryAgain = "&Try again";
    public const string ButtonOpenPage = "&Open the release page";
    public const string ButtonCancel = "Cancel";
    public const string ButtonClose = "Close";

    // Why a check or a download failed, in words; the detail goes into the dialog's "See details".
    public static string UpdateFailure(AppUpdate.UpdateError error) => error switch
    {
        AppUpdate.UpdateError.Network => "The update server could not be reached.",
        AppUpdate.UpdateError.RateLimited => "The update server asked to wait before the next request.",
        AppUpdate.UpdateError.HttpStatus => "The update server answered with an error.",
        AppUpdate.UpdateError.TooLarge or AppUpdate.UpdateError.NotJson or AppUpdate.UpdateError.InvalidManifest
            or AppUpdate.UpdateError.WrongApp => $"The update server sent something that is not a {Title} release.",
        AppUpdate.UpdateError.NoWriteAccess => $"{Title}'s folder cannot be written here.",
        AppUpdate.UpdateError.WriteFailed => "The new version could not be saved.",
        AppUpdate.UpdateError.SizeMismatch or AppUpdate.UpdateError.HashMismatch =>
            "The downloaded file is not the one the release names, so it was deleted.",
        AppUpdate.UpdateError.Cancelled => "The download was cancelled.",
        _ => "The update failed.",
    };
    public const string SwapFailed = "The new version could not be put in place of the running one.";
    public const string ButtonCheckNow = "Check &now";

    // --profile, --simulate, --every, --count and --dump are left out on purpose: they are for tests; --autostart is
    // for the Run value.
    public const string Usage =
        $"{Title} shows the keyboard language for a moment when it changes.\n\n" +
        $"{Title}.exe [--settings | --exit] [--log [file]]\n\n" +
        $"--settings\tOpen the settings, starting {Title} if needed\n" +
        $"--exit\t\tClose the running {Title}\n" +
        "--log [file]\tWrite a diagnostic log, by default to\n" +
        $"\t\t%LOCALAPPDATA%\\{Title}\\{Title}.log";

    public static string UnknownArgument(string argument) => $"Unknown argument: {argument}\n\n{Usage}";

    // The tray icon's tooltip: the language, then the layout when its name says more, as the Windows indicator does.
    public static string Tooltip(string code, string language, string layout)
    {
        string text = $"{Title}: {(language.Length > 0 ? language : code)}";
        return layout.Length > 0 && layout != language ? $"{text}\n{layout}" : text;
    }

    // The notification after a start with another version than the last one; notes are the migration steps' lines.
    public static string UpdatedTitle(string version) => $"{Title} {version}";
    public static string UpdatedText(string from, IReadOnlyList<string> notes)
    {
        string text = $"Updated from version {from}.";
        foreach (string note in notes)
            text += " " + note;
        return text;
    }

    public const string SettingsTitle = $"{Title} settings";
    // At the bottom of every tab; "&" marks a mnemonic, which the labels' automatic ones leave alone.
    public const string ButtonReset = "&Reset all to defaults";
    public const string ButtonOk = "OK";
    public const string ResetQuestion =
        "Reset all settings to their defaults, each language's color, text and flag included?\n\n" +
        "Start with Windows stays as it is.";

    // The bar on top of the settings window at the first start the user makes.
    public const string WelcomeText =
        $"{Title} shows your keyboard language when you switch. Its icon sits by the clock; if it is hidden under ^, " +
        "drag it onto the taskbar.";
    // Where it leads: Windows has no link to the section itself, only to the taskbar page.
    public const string ButtonTaskbarSettings = "&Taskbar settings › Other system tray icons";
    public const string ButtonGotIt = "&Got it";

    // The settings: tabs, groups, then each setting with its choices. Schema.cs puts them in order.
    public const string TabIndicator = "Indicator";
    public const string TabAppearance = "Appearance";
    public const string TabLanguages = "Languages";
    public const string TabApp = "App";

    public const string GroupShow = "Show";
    public const string GroupPosition = "Position";
    public const string GroupTiming = "Timing";
    public const string GroupBehavior = "Behavior";
    public const string GroupStyle = "Style";
    public const string GroupSize = "Size";
    public const string GroupStartup = "Startup";
    public const string GroupTaskbar = "Taskbar";
    public const string GroupUpdates = "Updates";
    public const string GroupTroubleshooting = "Troubleshooting";

    // Lines of the window that are not settings. <a> marks a link.
    public const string KeepPreview = "Keep the preview shown";
    public const string ProblemLinks = "<a>Report a problem</a>  ·  <a>Copy diagnostic info</a>";
    public static string About(string version) => $"{Title} {version}  ·  GPL-3.0 license  ·  <a>GitHub</a>";

    // The diagnostic info for a problem report, which the user sees in the issue form's fields or pastes themselves.
    public static string ReportVersion(string version) => $"{Title} {version}";
    public static string ReportWindows(string version) => $"Windows {version}";
    public static string ReportScale(uint dpi) => $"{(dpi * 100 + 48) / 96} % ({dpi} dpi)";
    public static string ReportScaleLine(string scale) => $"Display scale {scale}";
    public static string ReportLayouts(string layouts) => $"Keyboard layouts: {layouts}";

    public const string UnitPercentOfWidth = "% of width";
    public const string UnitPercentOfHeight = "% of height";
    public const string UnitPercent = "%";
    public const string UnitPoints = "pt";
    public const string UnitPixels = "px";
    public const string UnitMilliseconds = "ms";

    public const string LabelIndicator = "Show the indicator";
    public const string IndicatorCenter = "In the center of the screen";
    public const string IndicatorCaretOrCenter = "At the text caret, in the center when no caret is found";
    public const string IndicatorCaretOnly = "At the text caret only";
    public const string IndicatorNever = "Never";

    public const string LabelContent = "Content";
    public const string ContentFlagAndCode = "Flag and code";
    public const string ContentCodeOnly = "Code only";
    public const string ContentFlagOnly = "Flag only";

    public const string LabelShowOn = "Show on";
    public const string ShowOnActiveWindow = "The monitor of the active window";
    public const string ShowOnPointer = "The monitor with the mouse pointer";
    public const string ShowOnPrimary = "The primary monitor";
    public const string ShowOnAll = "All monitors";

    public const string LabelPositionX = "Horizontal position";
    public const string LabelPositionY = "Vertical position";

    public const string LabelTheme = "Colors";
    public const string ThemeDark = "Dark";
    public const string ThemeLight = "Light";
    public const string ThemeFollowWindows = "Follow Windows";
    public const string ThemeCustom = "Custom";
    public const string LabelBackgroundColor = "Background";
    public const string LabelTextColor = "Text";
    // A color row's button, which opens Windows' color picker, and the check box that leaves the color to the app.
    public const string ButtonChangeColor = "Change...";
    public const string ColorAutomatic = "Automatic";

    public const string LabelLanguageColor = "Language color";
    public const string LanguageColorNone = "None";
    public const string LanguageColorBar = "Accent bar";
    public const string LanguageColorTint = "Tint";
    public const string LanguageColorBorder = "Border";

    public const string LabelOpacity = "Background opacity";
    public const string LabelFlagSize = "Flag size";
    public const string LabelTextSize = "Text size";
    public const string LabelBorderWidth = "Border";
    public const string LabelAutostart = "Start with Windows";

    public const string LabelUpdateCheck = "Check for updates";
    public const string UpdateNever = "Never";
    public const string UpdateDaily = "Daily";
    public const string UpdateWeekly = "Weekly";
    public const string UpdateMonthly = "Monthly";
    // For a number of days set in the registry that the list does not name.
    public static string UpdateEveryDays(int days) => $"Every {days} days";

    public const string LabelDuration = "Duration";
    public const string LabelFadeOut = "Fade-out";
    public const string LabelShowOnWindowChange = "Also show when switching to a window with another language";
    public const string LabelHideInFullScreen = "Hide in games and presentations";

    public const string LabelTrayStyle = "Tray icon";
    public const string TrayAppIcon = $"{Title} icon";
    public const string TrayFlag = "Flag";
    public const string TrayCodeOnColor = "Code on language color";
    public const string TrayCode = "Code only";
    public const string TrayHidden = "Hidden";
    // <a> marks the link, which opens the taskbar settings.
    public const string HintTrayIcon =
        "Not in view? <a>Taskbar settings › Other system tray icons</a>\n" +
        $"While it is hidden, start {Title} again from the Start menu to open the settings.";

    public const string LabelUpdateAutomatically = "Install updates without asking";
    public const string LabelDiagnosticLog = "Write a diagnostic log";
    public const string ButtonOpenLogFolder = "&Open log folder";

    // The Languages tab: the list, then the selected language's own look.
    public const string ColumnLanguage = "Language";
    public const string ColumnShows = "Shows";
    public const string ColumnFlag = "Flag";
    public const string ColumnBubble = "Bubble";
    // A language with settings of its own that is no longer installed in Windows.
    public static string NotInstalled(string language) => $"{language} (not installed)";
    public const string FlagNoneShort = "none";
    public const string BubbleShown = "shown";
    public const string BubbleHidden = "hidden";
    public static string LanguageTitle(string language, string layouts) =>
        layouts.Length > 0 ? $"{language}: {layouts}" : language;
    public const string LabelLanguageOwnColor = "Color";
    public const string LabelLanguageText = "Text";
    public static string HintLanguageText(string code) => $"Leave empty to show {code}";
    public const string LabelFlag = "Flag";
    public static string FlagAutomatic(string country) => $"Automatic ({country})";
    public const string FlagAutomaticNone = "Automatic (no flag)";
    public const string FlagNone = "None";
    public const string LabelShowBubble = "Show the bubble for this language";
    public const string ButtonResetLanguage = "Reset this &language";
    public const string ButtonResetAllLanguages = "Reset &all languages";
    public static string SameColor(string languages) => $"Same color as {languages}.";
}
