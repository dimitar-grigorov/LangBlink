using AppUpdate;
using LangBlink.Tray;
using LangBlink.Updates;
using static LangBlink.Updates.UpdateEvent;
using static LangBlink.Updates.UpdatePhase;
using static LangBlink.Updates.UpdateStep;

namespace LangBlink.Tests;

public class UpdateFlowTests
{
    // An idle controller, the user typing at the screen with a tray icon and no dialog, nothing waiting; each row
    // changes what it is about.
    static UpdateView V(UpdatePhase phase = Idle, bool manual = false, bool silent = false, bool dialog = false,
        bool ending = false, bool due = false, bool away = false, bool canTakeDialog = true, bool paused = false,
        bool tray = true, bool askWaiting = false, CheckStatus status = CheckStatus.UpToDate, bool asset = true,
        UpdateAction policy = UpdateAction.Nothing, UpdateError error = UpdateError.None) => new()
    {
        Phase = phase, Manual = manual, Silent = silent, DialogOpen = dialog, Ending = ending, Due = due, Away = away,
        CanTakeDialog = canTakeDialog, Paused = paused, TrayShown = tray, AskWaiting = askWaiting, Status = status,
        HasAsset = asset, Policy = policy, Error = error,
    };

    // why, the event, the state, the step
    static readonly (string Why, UpdateEvent Event, UpdateView View, UpdateStep Step)[] Table =
    [
        // the timer
        ("nothing due", Tick, V(), None),
        ("a check is due", Tick, V(due: true), StartCheck),
        ("due while one runs", Tick, V(Checking, due: true), None),
        ("due while a download runs", Tick, V(Downloading, due: true), None),
        ("due while the session ends", Tick, V(due: true, ending: true), None),
        ("a silent install waits for the user to leave", Tick, V(Ready, silent: true), None),
        ("the user is away: swap and restart", Tick, V(Ready, silent: true, away: true), Swap),
        ("away, but the session ends", Tick, V(Ready, silent: true, away: true, ending: true), None),
        ("a version the user turned down waits for the menu", Tick, V(Ready, away: true), None),
        ("a waiting question, the tray icon is back: a notification", Tick, V(askWaiting: true, due: true), Notify),
        ("a waiting question, no tray icon, the user types", Tick, V(askWaiting: true, tray: false), None),
        ("a waiting question, the user types, a check is due", Tick, V(askWaiting: true, tray: false, due: true),
            StartCheck),
        ("a waiting question, a pause in the input: unprompted", Tick, V(askWaiting: true, tray: false, paused: true),
            AskUnprompted),
        ("a waiting question, a pause, but in full screen", Tick,
            V(askWaiting: true, tray: false, paused: true, canTakeDialog: false), None),
        ("the dialog shows", Tick, V(askWaiting: true, dialog: true, due: true), StartCheck),
        ("the dialog shows, a pause in the input", Tick, V(askWaiting: true, tray: false, paused: true, dialog: true),
            None),

        // "Check now"
        ("check now", CheckNow, V(), StartCheck),
        ("a second check now while the dialog shows", CheckNow, V(dialog: true), FrontDialog),
        ("check now during an automatic check", CheckNow, V(Checking), AnswerWhenBack),
        ("check now while a silent download runs", CheckNow, V(Downloading, silent: true), None),
        ("check now with a version ready", CheckNow, V(Ready, silent: true), Ask),
        ("check now after the restart failed", CheckNow, V(Installed), Ask),
        ("check now while the session ends", CheckNow, V(ending: true), None),

        // a manual check always answers
        ("manual: available", Checked, V(manual: true, status: CheckStatus.Available), Ask),
        ("manual: only the page", Checked, V(manual: true, status: CheckStatus.Available, asset: false), Ask),
        ("manual: up to date", Checked, V(manual: true), UpToDate),
        ("manual: failed", Checked, V(manual: true, status: CheckStatus.Failed), CheckFailed),
        ("manual, but the session ends", Checked, V(manual: true, ending: true), None),

        // an automatic one follows UpdatePolicy
        ("automatic: up to date", Checked, V(), None),
        ("automatic: failed", Checked, V(status: CheckStatus.Failed), None),
        ("automatic: announced before", Checked, V(status: CheckStatus.Available), None),
        ("automatic: a notification, never a dialog of its own", Checked,
            V(status: CheckStatus.Available, policy: UpdateAction.Announce), Notify),
        ("automatic: a notification also after a pause in the input", Checked,
            V(status: CheckStatus.Available, policy: UpdateAction.Announce, paused: true), Notify),
        ("automatic: in full screen a notification", Checked,
            V(status: CheckStatus.Available, policy: UpdateAction.Announce, canTakeDialog: false), Notify),
        ("automatic: no tray icon, the user types", Checked,
            V(status: CheckStatus.Available, policy: UpdateAction.Announce, tray: false), AskLater),
        ("automatic: no tray icon, a pause in the input", Checked,
            V(status: CheckStatus.Available, policy: UpdateAction.Announce, tray: false, paused: true), AskUnprompted),
        ("automatic: in full screen without a tray icon", Checked,
            V(status: CheckStatus.Available, policy: UpdateAction.Announce, canTakeDialog: false, tray: false,
                paused: true), AskLater),
        ("automatic: a dialog shows already", Checked,
            V(status: CheckStatus.Available, policy: UpdateAction.Announce, dialog: true), None),
        ("automatic: install without asking", Checked,
            V(status: CheckStatus.Available, policy: UpdateAction.Install), StartSilentDownload),
        ("automatic, the session ends", Checked,
            V(status: CheckStatus.Available, policy: UpdateAction.Install, ending: true), None),

        // a click on the notification
        ("the notification", Open, V(), Ask),
        ("the notification while the dialog shows", Open, V(dialog: true), FrontDialog),
        ("the notification during a check", Open, V(Checking), None),

        // "Update and restart", "Install version X", "Restart to use version X"
        ("install", Install, V(), StartDownload),
        ("install a version without a file", Install, V(asset: false), Ask),
        ("install a downloaded version", Install, V(Ready), Swap),
        ("restart after a failed restart", Install, V(Installed), Swap),
        ("install during a check", Install, V(Checking), None),
        ("install during a download", Install, V(Downloading), None),
        ("install while the session ends", Install, V(Ready, ending: true), None),

        // the download
        ("verified: swap", Downloaded, V(), Swap),
        ("verified, the session ends", Downloaded, V(ending: true), None),
        ("verified without asking, the user at the screen", Downloaded, V(silent: true), WaitForAway),
        ("verified without asking, the user away", Downloaded, V(silent: true, away: true), Swap),
        ("cancelled", Downloaded, V(error: UpdateError.Cancelled), CloseDialog),
        ("wrong hash", Downloaded, V(error: UpdateError.HashMismatch), InstallFailed),
        ("no write access", Downloaded, V(error: UpdateError.NoWriteAccess), InstallFailed),
        ("failed without asking: announced", Downloaded,
            V(silent: true, error: UpdateError.HashMismatch, policy: UpdateAction.Announce), Notify),
        ("failed without asking, no tray icon", Downloaded,
            V(silent: true, error: UpdateError.HashMismatch, policy: UpdateAction.Announce, tray: false), AskLater),
        ("failed without asking, in full screen", Downloaded,
            V(silent: true, error: UpdateError.Network, policy: UpdateAction.Announce, canTakeDialog: false), Notify),
        ("failed without asking, announced before", Downloaded, V(silent: true, error: UpdateError.Network), None),
    ];

    [Fact]
    public void EachEventInEachStateGivesOneStep() =>
        Assert.Empty(Table.Where(row => UpdateFlow.Next(row.Event, row.View) != row.Step)
            .Select(row => $"{row.Why}: {UpdateFlow.Next(row.Event, row.View)}, expected {row.Step}"));

    [Fact]
    public void TheMenuLineSaysWhatRunsOrWhatIsOffered()
    {
        Assert.Equal((Strings.MenuCheckUpdates, MenuCommand.CheckUpdates), Line(Idle, null, false));
        Assert.Equal((Strings.MenuChecking, MenuCommand.None), Line(Checking, null, false));
        Assert.Equal((Strings.MenuInstall("0.2.0"), MenuCommand.InstallUpdate), Line(Idle, "0.2.0", true));
        Assert.Equal((Strings.MenuGetVersion("0.2.0"), MenuCommand.InstallUpdate), Line(Idle, "0.2.0", false));
        Assert.Equal((Strings.MenuDownloading("0.2.0"), MenuCommand.None), Line(Downloading, "0.2.0", true));
        Assert.Equal((Strings.MenuRestart("0.2.0"), MenuCommand.InstallUpdate), Line(Ready, "0.2.0", true));
        Assert.Equal((Strings.MenuRestart("0.2.0"), MenuCommand.InstallUpdate), Line(Installed, "0.2.0", true));
    }

    static (string?, MenuCommand) Line(UpdatePhase phase, string? found, bool asset)
    {
        MenuItem item = UpdateFlow.Menu(phase, found, asset);
        return (item.Text, item.Command);
    }

    [Theory]
    [InlineData(@"C:\Users\a\AppData\Local\Programs\LangBlink\", @"C:\Users\a\AppData\Local\Programs\LangBlink\LangBlink.exe", true)]
    [InlineData(@"c:\users\a\appdata\local\programs\langblink", @"C:\Users\a\AppData\Local\Programs\LangBlink\LangBlink.exe", true)]
    [InlineData(@"C:\Users\a\AppData\Local\Programs\LangBlink\", @"C:\Temp\LangBlink\LangBlink.exe", false)]
    [InlineData(@"C:\Users\a\AppData\Local\Programs\LangBlink\", @"C:\Users\a\AppData\Local\Programs\LangBlink\sub\LangBlink.exe", false)]
    [InlineData("", @"C:\LangBlink.exe", false)]
    public void OnlyTheInstalledCopyRecordsItsVersion(string installLocation, string exe, bool installed) =>
        Assert.Equal(installed, UpdateController.IsInstalledCopy(installLocation, exe));

    // A test profile without --update-url never reaches the release host, not even by "Check now".
    [Theory]
    [InlineData("0.1.0", true, null)]
    [InlineData("0.1.0", false, Strings.UpdatesOffProfile)]
    [InlineData("0.0.0", true, Strings.UpdatesOff)]
    [InlineData("0.0.0", false, Strings.UpdatesOff)]
    public void ChecksOnlyWithAVersionAndOnline(string version, bool online, string? off)
    {
        if (!AppVersion.TryParse(version, out AppVersion running))
            running = default;
        Assert.Equal(off, UpdateController.Off(running, online));
    }
}
