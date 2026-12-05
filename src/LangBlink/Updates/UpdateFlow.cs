using AppUpdate;
using LangBlink.Tray;

namespace LangBlink.Updates;

internal enum UpdatePhase
{
    Idle,
    Checking,
    Downloading,
    // A verified <exe>.new waits for the swap; one installed without asking waits for the user to be away.
    Ready,
    // The new exe is in place, but it did not start; the next start or "Restart" uses it.
    Installed,
}

internal enum UpdateEvent
{
    Tick,
    CheckNow,
    Checked,
    // A click on the notification about a version.
    Open,
    // "Update and restart", "Try again", "Install version X", "Restart to use version X".
    Install,
    Downloaded,
}

internal enum UpdateStep
{
    None,
    StartCheck,
    // A manual check while an automatic one runs: that one is answered when it is back.
    AnswerWhenBack,
    StartDownload,
    StartSilentDownload,
    WaitForAway,
    // Put the new exe in place, unless it is, and restart into it.
    Swap,
    // The question, or the page when nothing can be installed; the action is the default.
    Ask,
    // The question opened unasked, after a pause in the input: "Not now" is the default.
    AskUnprompted,
    // A tray notification, which takes no focus; its click asks.
    Notify,
    // The question waits for a pause in the input: the tray icon is hidden.
    AskLater,
    UpToDate,
    CheckFailed,
    InstallFailed,
    FrontDialog,
    // A cancelled download.
    CloseDialog,
}

// What the decision reads: the controller's state, and what the event brought.
internal readonly struct UpdateView
{
    public UpdatePhase Phase { get; init; }
    public bool Manual { get; init; }
    // The download installs without asking.
    public bool Silent { get; init; }
    public bool DialogOpen { get; init; }
    // WM_QUERYENDSESSION came: Windows is ending the session or an installer closes the app.
    public bool Ending { get; init; }
    public bool Due { get; init; }
    // Idle, locked or the display off.
    public bool Away { get; init; }
    // No full screen, presentation or quiet hours (SHQueryUserNotificationState).
    public bool CanTakeDialog { get; init; }
    // No input for Tuning.UpdateAskIdleMs: the user is not typing into another window.
    public bool Paused { get; init; }
    public bool TrayShown { get; init; }
    public bool AskWaiting { get; init; }
    public CheckStatus Status { get; init; }
    // The version found has a file this copy can install.
    public bool HasAsset { get; init; }
    // UpdatePolicy.Decide's answer after an automatic check or a failed install without asking.
    public UpdateAction Policy { get; init; }
    public UpdateError Error { get; init; }
}

// The controller's decisions, pure: an event in a state gives one step, which UpdateController carries out.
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

    // A line only while a version waits for the user: a check runs from the settings window, a download in its dialog.
    public static MenuItem? Menu(UpdatePhase phase, string? found, bool hasAsset) => phase switch
    {
        UpdatePhase.Ready or UpdatePhase.Installed when found is not null =>
            new(Strings.MenuRestart(found), MenuCommand.InstallUpdate),
        UpdatePhase.Idle when found is not null =>
            new(hasAsset ? Strings.MenuInstall(found) : Strings.MenuGetVersion(found), MenuCommand.InstallUpdate),
        _ => null,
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

    // A failed swap comes here too, as a download that failed with WriteFailed.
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
