using AppUpdate;
using LangBlink.Layouts;
using LangBlink.Platform;
using LangBlink.Tray;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using static LangBlink.Messages;
using static Windows.Win32.PInvoke;

namespace LangBlink.Updates;

internal interface IUpdateHost
{
    HWND Hwnd { get; }
    Settings.Settings Settings { get; }
    // The settings window while it is open, so that the dialog sits on it.
    HWND DialogOwner { get; }
    // Idle, locked or the display off.
    bool Away { get; }
    bool TrayShown { get; }
    // A tray notification whose click opens the question.
    void Notify(string title, string text);
    void Quit(string from);
}

// Checks for updates, asks and installs; UpdateFlow decides. Check and Download block, so each runs on a worker thread
// that posts its result back; the swap and the restart happen on the UI thread, so an exit cannot cut them in half.
internal sealed unsafe class UpdateController
{
    const string App = "LangBlink";
    const string GitHubOwner = "dimitar-grigorov", GitHubRepo = "LangBlink";
    // Offered when a manifest names no page.
    const string ReleasesPage = "https://github.com/dimitar-grigorov/LangBlink/releases";

    readonly IUpdateHost host;
    readonly HWND window;
    readonly IUpdateState state;
    readonly AppVersion running;
    readonly UpdateClient? client;
    // Why there is no client: the answer to "Check now".
    readonly string? off;
    readonly string restartArguments;
    readonly UpdateDialog dialog;

    UpdatePhase phase;
    // The check that runs was asked for; the download that runs installs without asking.
    bool manual, silent;
    // WM_QUERYENDSESSION came and no WM_ENDSESSION took it back.
    bool ending;
    // An announcement that could not be shown: no dialog possible and no tray icon.
    bool askWaiting;
    // The newer version last found, which the menu keeps offering.
    CheckResult? found;
    // Kept for this run: tried once without asking, then announced (UPDATE-PROTOCOL.md, "Asking").
    AppVersion? failedVersion;
    // Automatic checks that failed in a row in this run, for UpdateSchedule.
    int failures;
    DateTimeOffset? lastAttempt, retryAt;
    uint tickMs;
    // The worker's answer, read on the UI thread when its message comes.
    volatile CheckResult? checkResult;
    volatile TransferResult? downloadResult;
    CancelFlag? cancel;

    public UpdateController(IUpdateHost host, string stateKey, CommandLine cmd)
    {
        this.host = host;
        window = host.Hwnd;
        state = new RegistryUpdateState(stateKey);
        if (!AppVersion.TryParse(BuildInfo.Version, out running))
            running = default;
        UpdateSource source = cmd.UpdateUrl is null ? UpdateSource.GitHub(GitHubOwner, GitHubRepo)
            : UpdateSource.Url(cmd.UpdateUrl)!;
        // a test profile never reaches the release host, not even by "Check now"
        off = Off(running, online: cmd.Profile is null || cmd.UpdateUrl is not null);
        client = off is null ? new UpdateClient(App, running, source, ReleasesPage) : null;
        restartArguments = cmd.RestartArguments();
        dialog = new UpdateDialog(window, WM_APP_DIALOG, Pressed, () => Shell.OpenPage(found?.Page));
        Log.Line(client is not null ? $"updates from {source.ManifestUrl}"
            : running == default ? "updates off: a build of version 0.0.0"
            : "updates off: a profile without --update-url");
    }

    // The version an update replaced, once, at the first start after it; else null. installedCopy: no profile, so the
    // uninstall entry may be this copy's.
    public AppVersion? RecordVersion(bool installedCopy)
    {
        AppVersion? last = state.LastVersion;
        if (last == running)
            return null;
        state.LastVersion = running;
        if (installedCopy && Environment.ProcessPath is string exe)
            InstalledCopy.Record(running, exe);
        return last;
    }

    // The first look comes 1 to 5 minutes after the start; a new install's first check waits a full interval.
    public void Start()
    {
        UpdateSchedule.StampFirstStart(state, UtcTime.Now);
        uint first = Tuning.UpdateFirstMs + (uint)(Environment.TickCount64 % Tuning.UpdateSpreadMs);
        SetCoalescableTimer(window, TimerUpdate, first, null, Tuning.UpdateFirstMs / 4);
        tickMs = first;
    }

    public void Stop()
    {
        KillTimer(window, TimerUpdate);
        cancel?.Set();
        dialog.Close();
    }

    // WM_QUERYENDSESSION, and WM_ENDSESSION with false when the end was called off.
    public void SessionEnding(bool value)
    {
        if (ending == value)
            return;
        ending = value;
        Log.Line(value ? "update: the session ends, no swap and no restart" : "update: the session goes on");
    }

    public MenuItem? Menu() =>
        UpdateFlow.Menu(phase, found?.Status == CheckStatus.Available ? found.Manifest!.Version.ToString() : null,
            found?.Asset is not null);

    public void OnTimer()
    {
        Do(UpdateEvent.Tick);
        Rearm();
    }

    public void CheckNow(string from)
    {
        Log.Line($"update check requested by {from}");
        if (off is not null)
        {
            dialog.Show(UpdatePages.Answer(Strings.UpdatesOffTitle, off));
            return;
        }
        Do(UpdateEvent.CheckNow);
    }

    public void Install(string from)
    {
        Log.Line($"update install requested by {from}");
        Do(UpdateEvent.Install);
    }

    // A click on the notification about a version.
    public void Open() => Do(UpdateEvent.Open);

    // Also while its message is on the way: the settings window then waits, one modal window at a time.
    public bool DialogOpen => dialog.IsOpen;

    public void FrontDialog() => dialog.Front();

    public void OnMessage(uint msg, nuint wp)
    {
        if (msg == WM_APP_DIALOG)
            dialog.Run(host.DialogOwner);
        else if (msg == WM_APP_PROGRESS && found?.Asset is { } asset)
            dialog.Progress(UpdatePages.Position((long)wp, asset.Size),
                Strings.UpdateDownloading(UpdatePages.Size((long)wp), UpdatePages.Size(asset.Size)));
        else if (msg == WM_APP_UPDATE && phase == UpdatePhase.Checking && checkResult is not null)
            Checked();
        else if (msg == WM_APP_UPDATE && phase == UpdatePhase.Downloading && downloadResult is not null)
            Downloaded();
    }

    // Why this process never checks, or null; online is false under a profile without an update URL.
    internal static string? Off(AppVersion running, bool online) =>
        running == default ? Strings.UpdatesOff : online ? null : Strings.UpdatesOffProfile;

    UpdateView View(CheckStatus status = CheckStatus.Failed, UpdateAction policy = UpdateAction.Nothing,
        UpdateError error = UpdateError.None) => new()
    {
        Phase = phase,
        Manual = manual,
        Silent = silent,
        DialogOpen = dialog.IsOpen,
        Ending = ending,
        Due = Due(),
        Away = host.Away,
        CanTakeDialog = SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE user).Succeeded
            && user == QUERY_USER_NOTIFICATION_STATE.QUNS_ACCEPTS_NOTIFICATIONS,
        Paused = Activity.InputIdleMs() >= Tuning.UpdateAskIdleMs,
        TrayShown = host.TrayShown,
        AskWaiting = askWaiting,
        Status = status,
        HasAsset = found?.Asset is not null,
        Policy = policy,
        Error = error,
    };

    bool Due()
    {
        if (client is null)
            return false;
        DateTimeOffset now = UtcTime.Now;
        return NextCheck(now) is { } next && next <= now;
    }

    DateTimeOffset? NextCheck(DateTimeOffset now) =>
        UpdateSchedule.NextCheck(host.Settings.UpdateCheckDays, state.LastCheck, lastAttempt, failures, retryAt, now);

    void Do(UpdateEvent e) => Carry(UpdateFlow.Next(e, View()), asked: e == UpdateEvent.CheckNow);

    // A failed check, download or swap: the error page's text, its details and whether "Try again" can help.
    sealed class Failure(string why, string? detail, bool canRetry = true)
    {
        public string Why => why;
        public string? Detail => detail;
        public bool CanRetry => canRetry;
    }

    void Carry(UpdateStep step, bool asked = false, Failure? failure = null)
    {
        switch (step)
        {
            case UpdateStep.StartCheck:
                StartCheck(asked);
                break;
            case UpdateStep.AnswerWhenBack:
                manual = true;
                Log.Line("update check runs already: its answer will show");
                break;
            case UpdateStep.StartDownload or UpdateStep.StartSilentDownload:
                StartDownload(step == UpdateStep.StartSilentDownload);
                break;
            case UpdateStep.WaitForAway:
                phase = UpdatePhase.Ready;
                Log.Line($"update {Found} is ready: installed when the user is away (idle, locked or the display off)");
                Rearm();
                break;
            case UpdateStep.Swap:
                SwapAndRestart();
                break;
            case UpdateStep.Ask or UpdateStep.AskUnprompted:
                bool unprompted = step == UpdateStep.AskUnprompted;
                Announced(unprompted ? $"in the dialog, opened unasked after {Tuning.UpdateAskIdleMs / 1000} s without input"
                    : "in the dialog");
                dialog.Show(UpdatePages.Question(running.ToString(), Found, found!.Manifest!.Notes, found.Asset is not null,
                    phase is UpdatePhase.Ready or UpdatePhase.Installed, asked: !unprompted));
                break;
            case UpdateStep.Notify:
                Announced("by a tray notification and the tray menu's line, no dialog");
                host.Notify(Strings.UpdateAvailable(Found), Strings.UpdateNotifyText);
                break;
            case UpdateStep.AskLater:
                askWaiting = true;
                Log.Line($"update {Found}: no tray icon; asked after {Tuning.UpdateAskIdleMs / 1000} s without input");
                Rearm();
                break;
            case UpdateStep.UpToDate:
                dialog.Show(UpdatePages.Answer(Strings.UpToDateTitle, Strings.UpToDate(running.ToString())));
                break;
            case UpdateStep.CheckFailed:
                dialog.Show(UpdatePages.CheckFailed(failure!.Why, failure.Detail));
                break;
            case UpdateStep.InstallFailed:
                dialog.Show(UpdatePages.InstallFailed(failure!.Why, failure.Detail, failure.CanRetry));
                break;
            case UpdateStep.FrontDialog:
                Log.Line("update dialog shows already: it comes to the front");
                dialog.Front();
                break;
            case UpdateStep.CloseDialog:
                dialog.Close();
                break;
        }
    }

    string Found => found!.Manifest!.Version.ToString();

    // Once per version, however many checks see it; the menu keeps the offer.
    void Announced(string how)
    {
        askWaiting = false;
        state.NotifiedVersion = found!.Manifest!.Version;
        Log.Line($"update {Found} announced {how}{(found.Asset is null ? ", its page only: " + Reason(found) : "")}");
    }

    static string Reason(CheckResult r) =>
        r.Manifest!.Protocol > 1 ? $"protocol {r.Manifest.Protocol}" : "no file for this machine";

    // Only an automatic check counts for the schedule's back-off.
    void StartCheck(bool asked)
    {
        manual = asked;
        var flag = cancel = new CancelFlag();
        if (!asked)
            lastAttempt = UtcTime.Now;
        Log.Line($"update check started ({(asked ? "manual" : "automatic")})");
        phase = UpdatePhase.Checking;
        if (!Worker.Start("update check", () => checkResult = client!.Check(flag), window, WM_APP_UPDATE))
        {
            phase = UpdatePhase.Idle;
            Log.Line("update check not started: no thread");
        }
    }

    void Checked()
    {
        CheckResult r = checkResult!;
        checkResult = null;
        cancel = null;
        phase = UpdatePhase.Idle;
        DateTimeOffset now = UtcTime.Now;
        UpdateAction policy = UpdateAction.Nothing;
        if (r.Status == CheckStatus.Failed)
        {
            Log.Line($"update check failed: {Describe(r.Error)}: {r.Detail}" +
                (r.RetryAt is { } at ? $"; the server takes the next request at {Local(at)}" : ""));
            if (!manual)
            {
                failures++;
                retryAt = r.RetryAt;
            }
        }
        else
        {
            failures = 0;
            retryAt = null;
            state.LastCheck = now;
            found = r.Status == CheckStatus.Available ? r : null;
            Log.Line(found is null ? $"update check: {running} is up to date (the release is {r.Manifest!.Version})"
                : $"update check: {Found} is available{(r.Asset is null ? ", its page only: " + Reason(r) : "")}");
            if (!manual)
                policy = UpdatePolicy.Decide(r, state.NotifiedVersion, host.Settings.UpdateAutomatically != 0, failedVersion);
        }
        if (NextCheck(now) is { } next)
            Log.Line($"next automatic update check at {Local(next)}");
        UpdateView view = View(r.Status, policy);
        manual = false;
        Carry(UpdateFlow.Next(UpdateEvent.Checked, view), failure: new(Strings.UpdateFailure(r.Error), r.Detail));
    }

    void StartDownload(bool withoutAsking)
    {
        UpdateAsset asset = found!.Asset!;
        string exe = Environment.ProcessPath!;
        silent = withoutAsking;
        var flag = cancel = new CancelFlag();
        long shown = -1;
        phase = UpdatePhase.Downloading;
        Log.Line($"update {Found}: download started{(silent ? " (without asking)" : "")}, {asset.Size} bytes");
        bool started = Worker.Start("update download", () => downloadResult = client!.Download(asset, exe, flag, bytes =>
        {
            // one message per step of the bar, not per buffer
            long position = UpdatePages.Position(bytes, asset.Size);
            if (position != shown)
                PostMessage(window, WM_APP_PROGRESS, (nuint)bytes, 0);
            shown = position;
        }), window, WM_APP_UPDATE);
        if (!started)
        {
            phase = UpdatePhase.Idle;
            Log.Line("update download not started: no thread");
            return;
        }
        if (!silent)
            dialog.Show(UpdatePages.Downloading(Found, asset.Size));
    }

    void Downloaded()
    {
        TransferResult r = downloadResult!;
        downloadResult = null;
        cancel = null;
        if (!r.Succeeded)
        {
            Log.Line(r.Error == UpdateError.Cancelled
                ? $"update {Found}: download stopped"
                : $"update {Found}: download failed: {Describe(r.Error)}: {r.Detail}");
            InstallFailed(r.Error, Strings.UpdateFailure(r.Error), r.Detail);
            return;
        }
        phase = UpdatePhase.Ready;
        Log.Line($"update {Found}: downloaded and verified");
        Carry(UpdateFlow.Next(UpdateEvent.Downloaded, View()));
    }

    // A failed download or swap: the error page, or after a try without asking the version is announced instead.
    void InstallFailed(UpdateError error, string why, string? detail)
    {
        phase = UpdatePhase.Idle;
        UpdateAction policy = UpdateAction.Nothing;
        if (silent)
        {
            failedVersion = found!.Manifest!.Version;
            policy = UpdatePolicy.Decide(found, state.NotifiedVersion, installWithoutAsking: true, failedVersion);
        }
        Carry(UpdateFlow.Next(UpdateEvent.Downloaded, View(policy: policy, error: error)),
            failure: new(why, detail, error != UpdateError.NoWriteAccess));
        silent = false;
    }

    // Puts the new exe in place unless it is, then starts it with --restarted and exits; the new process waits for
    // this one.
    void SwapAndRestart()
    {
        string exe = Environment.ProcessPath!;
        if (phase != UpdatePhase.Installed)
        {
            if (!ExeSwap.Apply(exe, out string? error))
            {
                Log.Line($"update {Found}: swap failed: {error}");
                InstallFailed(UpdateError.WriteFailed, Strings.SwapFailed, error);
                return;
            }
            phase = UpdatePhase.Installed;
            silent = false;
            Log.Line($"update {Found}: in place of {exe}");
        }
        if (Shell.Run(exe, restartArguments))
        {
            host.Quit("the update");
            return;
        }
        // the old process still runs from .old; the new exe is in place for the next start
        if (dialog.IsOpen)
            dialog.Show(UpdatePages.Answer(Strings.RestartFailedTitle, Strings.RestartFailed));
        else
            host.Notify(Strings.RestartFailedTitle, Strings.RestartFailed);
    }

    // True keeps the dialog open.
    bool Pressed(int id)
    {
        switch (id)
        {
            case UpdateDialog.IdCheckAgain:
                // after the dialog closed, so that the answer can open it again
                Instance.PostOwn(InstanceCommand.CheckForUpdates);
                return false;
            case UpdateDialog.IdUpdate or UpdateDialog.IdTryAgain:
                DialogPage? page = dialog.Page;
                Install("the dialog");
                // open on the page that follows, progress or error; a restart ends it with the process
                return dialog.Page != page;
            case UpdateDialog.IdOpenPage:
                Shell.OpenPage(found?.Page);
                return false;
            default:
                // Cancel, Not now, Close, Escape
                if (phase == UpdatePhase.Downloading && !silent)
                {
                    Log.Line("update download cancelled");
                    cancel?.Set();
                }
                return false;
        }
    }

    // Hourly, but every minute while something waits for the user.
    void Rearm()
    {
        uint ms = askWaiting || phase == UpdatePhase.Ready && silent ? Tuning.UpdateAwayTickMs : Tuning.UpdateTickMs;
        if (ms == tickMs)
            return;
        tickMs = ms;
        SetCoalescableTimer(window, TimerUpdate, ms, null, ms / 4);
    }

    static string Describe(UpdateError error) => error switch
    {
        UpdateError.Network => "network",
        UpdateError.HttpStatus => "HTTP status",
        UpdateError.RateLimited => "rate limited",
        UpdateError.TooLarge => "too large",
        UpdateError.NotJson => "not JSON",
        UpdateError.InvalidManifest => "invalid manifest",
        UpdateError.WrongApp => "another app's manifest",
        UpdateError.Cancelled => "cancelled",
        UpdateError.NoWriteAccess => "no write access",
        UpdateError.WriteFailed => "write failed",
        UpdateError.SizeMismatch => "size mismatch",
        UpdateError.HashMismatch => "SHA-256 mismatch",
        _ => "none",
    };

    // In the log's own form, local time, without TimeZoneInfo (about 210 KB of exe).
    static string Local(DateTimeOffset utc)
    {
        DateTime u = utc.UtcDateTime;
        var system = new SYSTEMTIME
        {
            wYear = (ushort)u.Year,
            wMonth = (ushort)u.Month,
            wDay = (ushort)u.Day,
            wHour = (ushort)u.Hour,
            wMinute = (ushort)u.Minute,
            wSecond = (ushort)u.Second,
        };
        if (!SystemTimeToTzSpecificLocalTime(null, system, out SYSTEMTIME t))
            return $"{u.Year:D4}-{u.Month:D2}-{u.Day:D2} {u.Hour:D2}:{u.Minute:D2}:{u.Second:D2} UTC";
        return $"{t.wYear:D4}-{t.wMonth:D2}-{t.wDay:D2} {t.wHour:D2}:{t.wMinute:D2}:{t.wSecond:D2}";
    }
}
