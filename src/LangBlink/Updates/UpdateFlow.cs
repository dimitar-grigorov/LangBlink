using AppUpdate;
using LangBlink.Tray;

namespace LangBlink.Updates;

// What the update controller is doing.
internal enum UpdatePhase
{
    Idle,
    Checking,
    Downloading,
    // A verified <exe>.new waits for the swap: an install without asking waits for the user to be away.
    Ready,
    // The new exe is in place, but it did not start; the next start or "Restart" uses it.
    Installed,
}

internal enum UpdateEvent
{
    // The update timer: a check may be due, or a question or a swap that waited may go ahead.
    Tick,
    // "Check now" from the menu, the settings window or a message.
    CheckNow,
    // The worker's check is back.
    Checked,
    // A click on the notification about a version: the question.
    Open,
    // "Update and restart", "Try again", "Install version X", "Restart to use version X".
    Install,
    // The worker's download is back.
    Downloaded,
}

internal enum UpdateStep
{
    None,
    StartCheck,
    // A manual check while an automatic one runs: that one is answered when it is back.
    AnswerWhenBack,
    // With the dialog's progress page.
    StartDownload,
    // Without asking and without a dialog.
    StartSilentDownload,
    // Keep the verified file until the user is away.
    WaitForAway,
    // Put the new exe in place (unless it is) and restart into it.
    Swap,
    // The question the user asked for, or the page to offer when nothing can be installed: "Update and restart" is the
    // default.
    Ask,
    // The question opened unasked, after a pause in the input: "Not now" is the default.
    AskUnprompted,
    // A tray notification about the version, which takes no focus; its click asks.
    Notify,
    // The question waits for a pause in the input: the tray icon is hidden.
    AskLater,
    UpToDate,
    CheckFailed,
    InstallFailed,
    // The dialog that shows comes to the front.
    FrontDialog,
    // A cancelled download: the dialog goes.
    CloseDialog,
}

// What the decision reads: the controller's state, and what the event brought.
internal readonly struct UpdateView
{
    public UpdatePhase Phase { get; init; }
    // The check that runs or came back was asked for by the user.
    public bool Manual { get; init; }
    // The download that runs or came back installs without asking.
    public bool Silent { get; init; }
    public bool DialogOpen { get; init; }
    // WM_QUERYENDSESSION came: Windows is ending the session or an installer closes the app.
    public bool Ending { get; init; }
    // Tick: the schedule says an automatic check is due.
    public bool Due { get; init; }
    // Idle, locked or the display off.
    public bool Away { get; init; }
    // No full screen, presentation or quiet hours (SHQueryUserNotificationState).
    public bool CanTakeDialog { get; init; }
    // No input for Tuning.UpdateAskIdleMs: the user is not typing into another window.
    public bool Paused { get; init; }
    public bool TrayShown { get; init; }
    // An announcement that could not be shown yet.
    public bool AskWaiting { get; init; }
    // Checked: what the check found.
    public CheckStatus Status { get; init; }
    // The version found has a file this copy can install.
    public bool HasAsset { get; init; }
    // Checked, automatic, and Downloaded after a failed silent install: UpdatePolicy.Decide's answer.
    public UpdateAction Policy { get; init; }
    // Downloaded: None when the file is verified.
    public UpdateError Error { get; init; }
}

// The update controller's decisions: an event in a state gives one step. The Win32 and WinHTTP calls stay in
// UpdateController, which carries the step out.
internal static class UpdateFlow
{
    public static UpdateStep Next(UpdateEvent e, in UpdateView v) => e switch
    {
        UpdateEvent.Tick => Tick(v),
        UpdateEvent.CheckNow => CheckNow(v),
        UpdateEvent.Checked => Checked(v),
        UpdateEvent.Open => v.DialogOpen ? UpdateStep.FrontDialog
            : v.Phase is UpdatePhase.Idle or UpdatePhase.Ready or UpdatePhase.Installed ? UpdateStep.Ask
            : UpdateStep.None,
        UpdateEvent.Install => Install(v),
        UpdateEvent.Downloaded => Downloaded(v),
        _ => UpdateStep.None,
    };

    // The menu's update line: what the controller does or offers; found is the newer version, null for none.
    public static MenuItem Menu(UpdatePhase phase, string? found, bool hasAsset) => phase switch
    {
        UpdatePhase.Checking => new(Strings.MenuChecking),
        UpdatePhase.Downloading when found is not null => new(Strings.MenuDownloading(found)),
        UpdatePhase.Ready or UpdatePhase.Installed when found is not null =>
            new(Strings.MenuRestart(found), MenuCommand.InstallUpdate),
        UpdatePhase.Idle when found is not null =>
            new(hasAsset ? Strings.MenuInstall(found) : Strings.MenuGetVersion(found), MenuCommand.InstallUpdate),
        _ => new(Strings.MenuCheckUpdates, MenuCommand.CheckUpdates),
    };

    static UpdateStep Tick(in UpdateView v)
    {
        // no swap and no restart once Windows ends the session: the installer's close must keep working
        if (v.Ending)
            return UpdateStep.None;
        if (v.Phase == UpdatePhase.Ready && v.Silent)
            return v.Away ? UpdateStep.Swap : UpdateStep.None;
        if (v.Phase != UpdatePhase.Idle)
            return UpdateStep.None;
        if (v.AskWaiting && !v.DialogOpen && Unasked(v) is var step && step != UpdateStep.AskLater)
            return step;
        return v.Due ? UpdateStep.StartCheck : UpdateStep.None;
    }

    // A second "Check now" while the dialog shows opens no second one.
    static UpdateStep CheckNow(in UpdateView v) =>
        v.DialogOpen ? UpdateStep.FrontDialog
        : v.Ending ? UpdateStep.None
        : v.Phase switch
        {
            UpdatePhase.Idle => UpdateStep.StartCheck,
            UpdatePhase.Checking => UpdateStep.AnswerWhenBack,
            // a version that waits for the restart is the answer
            UpdatePhase.Ready or UpdatePhase.Installed => UpdateStep.Ask,
            // only an install without asking downloads without the dialog; it answers by restarting
            _ => UpdateStep.None,
        };

    // A manual check always answers; an automatic one follows UpdatePolicy.
    static UpdateStep Checked(in UpdateView v)
    {
        if (v.Ending)
            return UpdateStep.None;
        if (v.Manual)
            return v.Status switch
            {
                CheckStatus.Available => UpdateStep.Ask,
                CheckStatus.UpToDate => UpdateStep.UpToDate,
                _ => UpdateStep.CheckFailed,
            };
        return v.Policy switch
        {
            UpdateAction.Install => UpdateStep.StartSilentDownload,
            UpdateAction.Announce => Announce(v),
            _ => UpdateStep.None,
        };
    }

    // An open dialog is not interrupted: the version is then announced by a later check.
    static UpdateStep Announce(in UpdateView v) => v.DialogOpen ? UpdateStep.None : Unasked(v);

    // Nobody asked, so no window may catch keys meant for another one: a notification, and without a tray icon the
    // question only after a pause in the input.
    static UpdateStep Unasked(in UpdateView v) =>
        v.TrayShown ? UpdateStep.Notify
        : v.CanTakeDialog && v.Paused ? UpdateStep.AskUnprompted
        : UpdateStep.AskLater;

    static UpdateStep Install(in UpdateView v) =>
        v.Ending ? UpdateStep.None
        : v.Phase switch
        {
            UpdatePhase.Ready or UpdatePhase.Installed => UpdateStep.Swap,
            UpdatePhase.Idle => v.HasAsset ? UpdateStep.StartDownload : UpdateStep.Ask,
            _ => UpdateStep.None,
        };

    static UpdateStep Downloaded(in UpdateView v)
    {
        if (v.Error == UpdateError.None)
            return v.Ending ? UpdateStep.None
                : v.Silent && !v.Away ? UpdateStep.WaitForAway
                : UpdateStep.Swap;
        if (!v.Silent)
            return v.Error == UpdateError.Cancelled ? UpdateStep.CloseDialog : UpdateStep.InstallFailed;
        // a version whose install without asking failed is announced, once, like any other
        return v.Ending || v.Policy != UpdateAction.Announce ? UpdateStep.None : Announce(v);
    }
}
