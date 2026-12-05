using AppUpdate;
using LangBlink.Layouts;
using LangBlink.Platform;
using LangBlink.Tray;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using static Windows.Win32.PInvoke;

namespace LangBlink.Updates;

// Checks for updates, asks and installs, on the UI thread; UpdateFlow decides. Check and Download block, so each runs
// on a worker thread of its own, which posts its result back; the exe swap and the restart happen on the UI thread,
// so an exit cannot cut them in half.
internal sealed unsafe class UpdateController
{
    // App's messages and timer ids above its own.
    public const uint WM_APP_UPDATE = WM_APP + 2, WM_APP_PROGRESS = WM_APP + 3, WM_APP_DIALOG = WM_APP + 4;
    public const nuint TimerUpdate = 3;
    public const string App = "LangBlink";
    const string GitHubOwner = "dimitar-grigorov", GitHubRepo = "LangBlink";
    // Offered when a manifest names no page.
    const string ReleasesPage = "https://github.com/dimitar-grigorov/LangBlink/releases";
    // Where Inno Setup records the installed copy (AppId LangBlink).
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\LangBlink_is1";

    readonly HWND window;
    readonly IUpdateState state;
    readonly AppVersion running;
    // Null for a build of version 0.0.0, which does not update itself.
    readonly UpdateClient? client;
    // Why there is no client: the answer to "Check now".
    readonly string? off;
    readonly bool automatic;
    readonly string restartArguments;
    readonly UpdateDialog dialog;
    readonly Func<Settings.Settings> settings;
    readonly Func<HWND> owner;
    readonly Func<bool> away, trayShown;
    readonly Action<string, string> notify;
    readonly Action<string> quit;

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

    // updateUrl: the manifest's URL from the command line, null for the release host; online: false under a profile
    // without an update URL, so that a test never reaches the release host, not even by "Check now".
    public UpdateController(HWND window, string stateKey, string version, string? updateUrl, bool online,
        string restartArguments, Func<Settings.Settings> settings, Func<HWND> owner, Func<bool> away,
        Func<bool> trayShown, Action<string, string> notify, Action<string> quit)
    {
        this.window = window;
        state = new RegistryUpdateState(stateKey);
        if (!AppVersion.TryParse(version, out running))
            running = default;
        UpdateSource source = updateUrl is null ? UpdateSource.GitHub(GitHubOwner, GitHubRepo) : UpdateSource.Url(updateUrl)!;
        off = Off(running, online);
        client = off is null ? new UpdateClient(App, running, source, ReleasesPage) : null;
        automatic = client is not null;
        this.restartArguments = restartArguments;
        this.settings = settings;
        this.owner = owner;
        this.away = away;
        this.trayShown = trayShown;
        this.notify = notify;
        this.quit = quit;
        dialog = new UpdateDialog(window, WM_APP_DIALOG, Pressed, () => Shell.OpenPage(found?.Page));
        Log.Line(client is not null ? $"updates from {source.ManifestUrl}"
            : running == default ? "updates off: a build of version 0.0.0"
            : "updates off: a profile without --update-url");
    }

    public IUpdateState State => state;

    // The first look comes 1 to 5 minutes after the start; a new install's first check waits a full interval.
    public void Start()
    {
        UpdateSchedule.StampFirstStart(state, UtcNow());
        uint first = Tuning.UpdateFirstMs + (uint)(Environment.TickCount64 % Tuning.UpdateSpreadMs);
        SetCoalescableTimer(window, TimerUpdate, first, null, Tuning.UpdateFirstMs / 4);
        tickMs = first;
    }

    // At exit: a running transfer stops at its next step, an open dialog closes.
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
            ShowDialog(UpdatePages.Answer(Strings.UpdatesOffTitle, off));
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
            dialog.Run(owner());
        else if (msg == WM_APP_PROGRESS && found?.Asset is { } asset)
            dialog.Progress(UpdatePages.Position((long)wp, asset.Size),
                Strings.UpdateDownloading(UpdatePages.Size((long)wp), UpdatePages.Size(asset.Size)));
        else if (msg == WM_APP_UPDATE && phase == UpdatePhase.Checking && checkResult is not null)
            Checked();
        else if (msg == WM_APP_UPDATE && phase == UpdatePhase.Downloading && downloadResult is not null)
            Downloaded();
    }

    // Inno Setup's uninstall entry names the version it installed; after a self-update this copy keeps it right.
    public void RecordVersion(string exePath)
    {
        var uninstall = new Registry(UninstallKey);
        if (!uninstall.TryReadString("InstallLocation", out string folder) || !IsInstalledCopy(folder, exePath))
            return;
        if (uninstall.TryReadString("DisplayVersion", out string shown) && shown == running.ToString())
            return;
        Log.Line(uninstall.WriteString("DisplayVersion", running.ToString())
            ? $"uninstall entry now names version {running}" : "uninstall entry not updated");
    }

    // Why this process never checks, or null; online is false under a profile without an update URL.
    internal static string? Off(AppVersion running, bool online) =>
        running == default ? Strings.UpdatesOff : online ? null : Strings.UpdatesOffProfile;

    // The installer's folder, with or without its trailing backslash, against the exe's.
    internal static bool IsInstalledCopy(string installLocation, string exePath)
    {
        string folder = installLocation.TrimEnd('\\');
        int slash = exePath.LastIndexOf('\\');
        return folder.Length > 0 && slash > 0 && exePath.AsSpan(0, slash).Equals(folder, StringComparison.OrdinalIgnoreCase);
    }

    UpdateView View(CheckStatus status = CheckStatus.Failed, UpdateAction policy = UpdateAction.Nothing,
        UpdateError error = UpdateError.None) => new()
    {
        Phase = phase,
        Manual = manual,
        Silent = silent,
        DialogOpen = dialog.IsOpen,
        Ending = ending,
        Due = Due(),
        Away = away(),
        CanTakeDialog = SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE user).Succeeded
            && user == QUERY_USER_NOTIFICATION_STATE.QUNS_ACCEPTS_NOTIFICATIONS,
        Paused = Activity.InputIdleMs() >= Tuning.UpdateAskIdleMs,
        TrayShown = trayShown(),
        AskWaiting = askWaiting,
        Status = status,
        HasAsset = found?.Asset is not null,
        Policy = policy,
        Error = error,
    };

    bool Due()
    {
        if (!automatic)
            return false;
        DateTimeOffset now = UtcNow();
        return NextCheck(now) is { } next && next <= now;
    }

    DateTimeOffset? NextCheck(DateTimeOffset now) =>
        UpdateSchedule.NextCheck(settings().UpdateCheckDays, state.LastCheck, lastAttempt, failures, retryAt, now);

    void Do(UpdateEvent e) => Carry(UpdateFlow.Next(e, View()), asked: e == UpdateEvent.CheckNow);

    void Carry(UpdateStep step, bool asked = false)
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
                ShowDialog(UpdatePages.Question(running.ToString(), Found, found!.Manifest!.Notes, found.Asset is not null,
                    phase is UpdatePhase.Ready or UpdatePhase.Installed, asked: !unprompted));
                break;
            case UpdateStep.Notify:
                Announced("by a tray notification and the tray menu's line, no dialog");
                notify(Strings.UpdateAvailable(Found), Strings.UpdateNotifyText);
                break;
            case UpdateStep.AskLater:
                askWaiting = true;
                Log.Line($"update {Found}: no tray icon; asked after {Tuning.UpdateAskIdleMs / 1000} s without input");
                Rearm();
                break;
            case UpdateStep.UpToDate:
                ShowDialog(UpdatePages.Answer(Strings.UpToDateTitle, Strings.UpToDate(running.ToString())));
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

    // Announced once per version, however many checks see it; the menu keeps the offer.
    void Announced(string how)
    {
        askWaiting = false;
        state.NotifiedVersion = found!.Manifest!.Version;
        Log.Line($"update {Found} announced {how}{(found.Asset is null ? ", its page only: " + Reason(found) : "")}");
    }

    static string Reason(CheckResult r) =>
        r.Manifest!.Protocol > 1 ? $"protocol {r.Manifest.Protocol}" : "no file for this machine";

    // asked: by the user; an automatic check counts for the schedule's back-off.
    void StartCheck(bool asked)
    {
        manual = asked;
        var flag = cancel = new CancelFlag();
        if (!asked)
            lastAttempt = UtcNow();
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
        DateTimeOffset now = UtcNow();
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
                policy = UpdatePolicy.Decide(r, state.NotifiedVersion, settings().UpdateAutomatically != 0, failedVersion);
        }
        if (automatic && NextCheck(now) is { } next)
            Log.Line($"next automatic update check at {Local(next)}");
        UpdateView view = View(r.Status, policy);
        manual = false;
        UpdateStep step = UpdateFlow.Next(UpdateEvent.Checked, view);
        if (step == UpdateStep.CheckFailed)
            ShowDialog(UpdatePages.CheckFailed(Strings.UpdateFailure(r.Error), r.Detail));
        else
            Carry(step);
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
            ShowDialog(UpdatePages.Downloading(Found, asset.Size));
    }

    void Downloaded()
    {
        TransferResult r = downloadResult!;
        downloadResult = null;
        cancel = null;
        phase = UpdatePhase.Idle;
        UpdateAction policy = UpdateAction.Nothing;
        if (r.Succeeded)
        {
            phase = UpdatePhase.Ready;
            Log.Line($"update {Found}: downloaded and verified");
        }
        else
        {
            Log.Line(r.Error == UpdateError.Cancelled
                ? $"update {Found}: download stopped"
                : $"update {Found}: download failed: {Describe(r.Error)}: {r.Detail}");
            if (silent)
                policy = FailedWithoutAsking();
        }
        UpdateStep step = UpdateFlow.Next(UpdateEvent.Downloaded, View(policy: policy, error: r.Error));
        if (step == UpdateStep.InstallFailed)
            ShowDialog(UpdatePages.InstallFailed(Strings.UpdateFailure(r.Error), r.Detail,
                r.Error != UpdateError.NoWriteAccess));
        else
            Carry(step);
        if (phase != UpdatePhase.Ready)
            silent = false;
    }

    UpdateAction FailedWithoutAsking()
    {
        failedVersion = found!.Manifest!.Version;
        silent = true;
        return UpdatePolicy.Decide(found, state.NotifiedVersion, installWithoutAsking: true, failedVersion);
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
                phase = UpdatePhase.Idle;
                if (silent)
                {
                    Carry(UpdateFlow.Next(UpdateEvent.Downloaded,
                        View(policy: FailedWithoutAsking(), error: UpdateError.WriteFailed)));
                    silent = false;
                }
                else
                    ShowDialog(UpdatePages.InstallFailed(Strings.SwapFailed, error, canRetry: true));
                return;
            }
            phase = UpdatePhase.Installed;
            silent = false;
            Log.Line($"update {Found}: in place of {exe}");
        }
        if (Shell.Run(exe, restartArguments))
        {
            quit("the update");
            return;
        }
        // the old process still runs from .old; the new exe is in place for the next start
        if (dialog.IsOpen)
            ShowDialog(UpdatePages.Answer(Strings.RestartFailedTitle, Strings.RestartFailed));
        else
            notify(Strings.RestartFailedTitle, Strings.RestartFailed);
    }

    // A button of the dialog; true keeps it open.
    bool Pressed(int id)
    {
        DialogPage? page = dialog.Page;
        switch (id)
        {
            case UpdateDialog.IdTryAgain when page?.Instruction == Strings.CheckFailedTitle:
                // after the dialog closed, so that the answer can open it again
                Instance.PostOwn(InstanceCommand.CheckForUpdates);
                return false;
            case UpdateDialog.IdUpdate or UpdateDialog.IdTryAgain:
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

    // Never blocks: the dialog opens from its own message, after the handler that got here has finished.
    void ShowDialog(DialogPage page) => dialog.Show(page);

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

    // 1601-01-01, where FILETIME counts from, in DateTime ticks.
    const long FileTimeEpoch = 504_911_232_000_000_000;

    // DateTimeOffset.UtcNow brings code of its own into the exe, as AppUpdate found.
    static DateTimeOffset UtcNow()
    {
        GetSystemTimeAsFileTime(out System.Runtime.InteropServices.ComTypes.FILETIME t);
        return new DateTimeOffset(((long)(uint)t.dwHighDateTime << 32 | (uint)t.dwLowDateTime) + FileTimeEpoch,
            TimeSpan.Zero);
    }

    // A UTC time in the log's own form, local time, without TimeZoneInfo (about 210 KB of exe).
    static string Local(DateTimeOffset utc)
    {
        long fileTime = utc.UtcTicks - FileTimeEpoch;
        var ft = new System.Runtime.InteropServices.ComTypes.FILETIME
        {
            dwLowDateTime = (int)(uint)fileTime,
            dwHighDateTime = (int)(uint)(fileTime >> 32),
        };
        if (!FileTimeToSystemTime(ft, out Windows.Win32.Foundation.SYSTEMTIME u)
            || !SystemTimeToTzSpecificLocalTime(null, u, out Windows.Win32.Foundation.SYSTEMTIME t))
            return $"{utc.Year:D4}-{utc.Month:D2}-{utc.Day:D2} {utc.Hour:D2}:{utc.Minute:D2}:{utc.Second:D2} UTC";
        return $"{t.wYear:D4}-{t.wMonth:D2}-{t.wDay:D2} {t.wHour:D2}:{t.wMinute:D2}:{t.wSecond:D2}";
    }
}
