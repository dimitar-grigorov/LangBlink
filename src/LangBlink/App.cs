using System.Runtime.InteropServices;
using AppUpdate;
using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Platform;
using LangBlink.Settings;
using LangBlink.Tray;
using LangBlink.Updates;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;
using static LangBlink.Messages;
using static Windows.Win32.PInvoke;

namespace LangBlink;

// Owns the parts and wires them together on the UI thread, behind a hidden window.
internal sealed unsafe class App(string appName) : Window, IUpdateHost
{
    // NIN_SELECT | NINF_KEY in shellapi.h, which the metadata lacks
    const uint NIN_KEYSELECT = NIN_SELECT | NINF_KEY;

    readonly uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    readonly Activity activity = new();
    readonly CenterAnchor anchors = new();
    TrayIcon? tray;
    Bubble? bubble;
    ScriptedLayouts? script;
    LayoutWatcher? watcher;
    readonly SettingsStore store = SettingsStore.ForApp(appName);
    readonly SettingsWindow settingsWindow = new();
    Settings.Settings settings = new();
    // Null under a profile, and then the menu has no "Start with Windows".
    Autostart? autostart;
    // What "Show the indicator" in the menu goes back to after "Never".
    int shownIndicator = IndicatorChoice.Center;
    // The poll timer's period, 0 while it is stopped; none yet, so that the first Schedule logs even a stop.
    uint pollPeriod = uint.MaxValue;
    // What the migration steps have to tell the user.
    readonly List<string> notes = [];
    // Tries left for the tray icon and the lock messages, while one of them is missing.
    int retriesLeft;
    // The log the command line asked for, which the setting does not switch off.
    bool logAsked;
    string? logAskedPath;
    UpdateController? updates;
    // What a click on the tray's last notice opens: the update question, or the settings after the first start.
    bool updateNotice, welcomeNotice;
    // The layouts the tray look was last made with, and when the list was last read: the codes all fit one text size.
    InputLayout[] trayLayouts = [];
    ulong layoutsReadAt;

    public int Run(CommandLine cmd)
    {
        (logAsked, logAskedPath) = (cmd.Log, cmd.LogPath);
        // the one setting read ahead of the others, so that the log has the start and a migration too
        if (new Registry(store.Key).TryRead(Schema.Of(s => ref s.DiagnosticLog).Name, out uint logOn) && logOn != 0)
            SetLog(true);
        Log.Line($"start version={BuildInfo.Version} profile={cmd.Profile ?? "none"} pid={Environment.ProcessId}" +
            (cmd.Restarted ? " restarted" : ""));
        // only now that this process holds the instance: a second start must not delete the .new the first verified
        if (Environment.ProcessPath is string self && !ExeSwap.Cleanup(self))
            Log.Line($"{self}.old or .new left from an update could not be deleted");
        LoadSettings(cmd.Profile);
        Register(Instance.WindowClass);
        // a hidden top-level window, not a message-only one: only top-level windows receive TaskbarCreated
        if (!Create(Instance.WindowClass, appName, WINDOW_STYLE.WS_POPUP, WINDOW_EX_STYLE.WS_EX_TOOLWINDOW))
        {
            Log.Line($"main window not created, error {Marshal.GetLastPInvokeError()}");
            return 2;
        }
        tray = new TrayIcon(Hwnd, WM_APP_TRAY) { Hidden = settings.TrayStyle == TrayChoice.Hidden };
        bubble = new Bubble(cmd.Dump);
        if (!bubble.Create())
            Log.Line($"bubble window not created, error {Marshal.GetLastPInvokeError()}");
        if (cmd.Simulate is not null)
        {
            script = new ScriptedLayouts(cmd.Simulate, cmd.EveryMs, cmd.Count, cmd.SimulateKlids);
            Log.Line($"scripted layouts in place of the real ones: {script.Count} switches, every {script.EveryMs} ms");
        }
        StartWatching();
        updates = new UpdateController(this, store.StateKey, cmd);
        AddTray("at start");
        if (!tray.Hidden && tray.StandIn)
            Log.Line("the exe has no icon resource; the tray shows the system's application icon");
        activity.Start(Hwnd);
        if (!activity.LockMessages)
            StartRetries();
        Schedule();
        // after an update the tray says so once
        if (updates.RecordVersion(installedCopy: cmd.Profile is null) is { } from)
            tray.Notify(Strings.UpdatedTitle(BuildInfo.Version), Strings.UpdatedText(from.ToString(), notes));
        updates.Start();
        if (Welcome.Due(cmd, store.State.TryRead(Welcome.ShownName, out uint shown) && shown != 0))
            ShowWelcome();
        if (cmd.Action == CommandAction.OpenSettings)
            OpenSettings("the command line");

        MSG msg;
        while (GetMessage(&msg, default, 0, 0) > 0)
        {
            // Ctrl+Tab, then Tab, the arrows and Escape in the settings window
            if (settingsWindow.IsOpen && (settingsWindow.Shortcut(in msg) || IsDialogMessage(settingsWindow.Hwnd, &msg)))
                continue;
            TranslateMessage(&msg);
            DispatchMessage(&msg);
        }
        Log.Line("exit");
        return 0;
    }

    protected override LRESULT OnMessage(uint msg, WPARAM wp, LPARAM lp)
    {
        switch (msg)
        {
            case WM_TIMER when wp.Value == TimerPoll:
                Poll();
                return default;
            case WM_TIMER when wp.Value == TimerRetry:
                Retry();
                return default;
            case WM_TIMER when wp.Value == TimerUpdate:
                updates!.OnTimer();
                return default;
            // a second modal loop over the settings window would enable it again while the first still shows
            case WM_APP_DIALOG when settingsWindow.Modal:
                SetTimer(Hwnd, TimerDialog, Tuning.DialogWaitMs, null);
                return default;
            case WM_TIMER when wp.Value == TimerDialog:
                if (!settingsWindow.Modal)
                {
                    KillTimer(Hwnd, TimerDialog);
                    updates!.OnMessage(WM_APP_DIALOG, 0);
                }
                return default;
            case WM_APP_UPDATE or WM_APP_PROGRESS or WM_APP_DIALOG:
                updates!.OnMessage(msg, wp.Value);
                return default;
            // the Restart Manager's question: the answer stays yes, and nothing may swap or restart from here on
            case WM_QUERYENDSESSION:
                updates?.SessionEnding(true);
                return DefWindowProc(Hwnd, msg, wp, lp);
            case WM_ENDSESSION when wp.Value == 0:
                updates?.SessionEnding(false);
                return default;
            case WM_WTSSESSION_CHANGE or WM_POWERBROADCAST:
                if (activity.OnMessage(msg, wp.Value, lp.Value))
                    Schedule();
                return DefWindowProc(Hwnd, msg, wp, lp);
            case WM_DISPLAYCHANGE:
                bubble?.Release();
                if (settingsWindow.KeepPreview)
                    Preview();
                ShowTray("after the displays changed");
                return default;
            // the icon's size follows the taskbar's monitor, and a moved taskbar changes the work area
            case WM_DPICHANGED:
                ShowTray("after the scale changed");
                return default;
            case WM_SETTINGCHANGE when wp.Value == (uint)SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETWORKAREA:
                ShowTray("after the work area changed");
                return DefWindowProc(Hwnd, msg, wp, lp);
            // the taskbar's light or dark mode, which the code alone follows
            case WM_SETTINGCHANGE when lp.Value != 0
                && MemoryMarshal.CreateReadOnlySpanFromNullTerminated((char*)lp.Value).SequenceEqual("ImmersiveColorSet"):
                ShowTray("after the colors changed");
                return DefWindowProc(Hwnd, msg, wp, lp);
            case WM_APP_TRAY:
                // NOTIFYICON_VERSION_4: the event in the low word of lParam, the anchor point in wParam
                uint ev = (uint)(lp.Value & 0xFFFF);
                if (ev == WM_CONTEXTMENU)
                    OnMenu(TrayMenu.Show(Hwnd, (short)(wp.Value & 0xFFFF), (short)((wp.Value >> 16) & 0xFFFF),
                        TrayMenu.Items(settings.Indicator != IndicatorChoice.Never, updates!.Menu())));
                else if (ev is NIN_SELECT or NIN_KEYSELECT)
                    OpenSettings("the tray icon");
                else if (ev == NIN_BALLOONUSERCLICK && updateNotice)
                {
                    updateNotice = false;
                    updates!.Open();
                }
                else if (ev == NIN_BALLOONUSERCLICK && welcomeNotice)
                {
                    welcomeNotice = false;
                    OpenSettings("the first start's notification");
                }
                return default;
            case WM_DESTROY:
                KillTimer(Hwnd, TimerPoll);
                KillTimer(Hwnd, TimerRetry);
                KillTimer(Hwnd, TimerDialog);
                updates?.Stop();
                activity.Stop(Hwnd);
                settingsWindow.Close();
                tray?.Remove();
                bubble?.Close();
                PostQuitMessage(0);
                return default;
        }
        // a registration that failed gives 0, which is WM_NULL
        if (msg == Instance.Message && msg != 0)
        {
            if (wp.Value == (nuint)InstanceCommand.OpenSettings)
                OpenSettings("another start");
            else if (wp.Value == (nuint)InstanceCommand.Exit)
                Quit("another start");
            else if (wp.Value == (nuint)InstanceCommand.CheckForUpdates)
                updates!.CheckNow("a message");
            return default;
        }
        if (msg == taskbarCreated && msg != 0)
        {
            AddTray("after the taskbar restarted");
            return default;
        }
        return DefWindowProc(Hwnd, msg, wp, lp);
    }

    void SetLog(bool setting)
    {
        string? path = Log.Target(logAsked, logAskedPath, setting, () => Paths.DefaultLogFile(appName));
        if (path is null)
            Log.Line("log off");
        Log.Enable(path);
    }

    Settings.Settings IUpdateHost.Settings => settings;

    HWND IUpdateHost.DialogOwner => settingsWindow.Hwnd;

    // An update installed without asking restarts the app only then.
    bool IUpdateHost.Away => activity.Locked || activity.DisplayOff || Activity.InputIdleMs() >= Tuning.IdleAfterMs;

    bool IUpdateHost.TrayShown => tray!.Added;

    void IUpdateHost.Notify(string title, string text)
    {
        (updateNotice, welcomeNotice) = (true, false);
        tray!.Notify(title, text);
    }

    void IUpdateHost.Quit(string from) => Quit(from);

    // Recorded at once, so that a crash later does not show it again.
    void ShowWelcome()
    {
        Log.Line("first start: the bubble and the notification about the tray icon");
        InputLayout layout = LayoutNames.For(watcher!.Current);
        OnLayoutChanged(new LayoutChange(layout, layout, ChangeReason.Switched));
        (updateNotice, welcomeNotice) = (false, true);
        tray!.Notify(Strings.Title, Strings.WelcomeText);
        if (!store.State.Write(Welcome.ShownName, 1))
            Log.Line(@$"welcome not recorded in HKCU\{store.StateKey}");
    }

    void LoadSettings(string? profile)
    {
        settings = store.Load(notes);
        Log.Line($@"settings in HKCU\{store.Key}: {Schema.Describe(settings)}");
        foreach (string note in notes)
            Log.Line($"settings migrated: {note}");
        if (settings.Indicator != IndicatorChoice.Never)
            shownIndicator = settings.Indicator;
        if (Environment.ProcessPath is string exe)
            autostart = Autostart.ForApp(profile, exe);
        if (autostart is null)
            return;
        settings.Autostart = autostart.Enabled ? 1 : 0;
        Log.Line(settings.Autostart != 0 ? "autostart is on" : "autostart is off");
        // also while Task Manager has it disabled, so that turning it on there starts with --autostart
        autostart.Repair();
    }

    // Task Manager and the installer switch autostart too, so it is read again before it is shown.
    void RefreshAutostart()
    {
        if (autostart is null)
            return;
        int on = autostart.Enabled ? 1 : 0;
        if (on == settings.Autostart)
            return;
        Log.Line(on != 0 ? "autostart switched on outside LangBlink" : "autostart switched off outside LangBlink");
        // a copy: an open settings window holds the old object as what Cancel puts back
        Settings.Settings next = settings.Copy();
        next.Autostart = on;
        settings = next;
        // an open window would show the old state, and Open only brings it to the front
        settingsWindow.Show(settings);
    }

    // The bubble takes its look from the settings at each show, so it needs nothing here.
    bool ApplySettings(Settings.Settings next)
    {
        Schema.Clamp(next);
        SettingsEffects effects = SettingsEffects.Of(settings, next, autostart is not null);
        if (effects.PutBackAutostart || effects.SetAutostart && !autostart!.Set(next.Autostart != 0))
            next.Autostart = settings.Autostart;
        string changes = Schema.Changes(settings, next);
        if (changes.Length == 0)
            return false;
        Log.Line($"settings changed: {changes}");
        settings = next;
        if (effects.SwitchLog)
        {
            SetLog(settings.DiagnosticLog != 0);
            if (settings.DiagnosticLog != 0)
                Log.Line($"log on, version={BuildInfo.Version}, settings: {Schema.Describe(settings)}");
        }
        if (effects.RestyleTray)
            tray!.Hidden = settings.TrayStyle == TrayChoice.Hidden;
        // a language's color, text or flag shows in the icon too
        ShowTray("after the setting changed");
        if (settings.Indicator != IndicatorChoice.Never)
            shownIndicator = settings.Indicator;
        store.Save(settings);
        return true;
    }

    // A change in the settings window shows at once as a preview bubble; Cancel's put back comes after it closed.
    Settings.Settings EditSettings(Settings.Settings next)
    {
        if (ApplySettings(next) && settingsWindow.IsOpen)
            Preview();
        return settings;
    }

    // "Keep preview shown": on shows the bubble beside the window to stay, off hides it, as when the window is minimized.
    void KeepPreview(bool on)
    {
        if (on)
            Preview();
        else
            bubble!.Hide();
    }

    void Preview()
    {
        InputLayout layout = settingsWindow.Previewed ?? LayoutNames.For(watcher!.Current);
        OnLayoutChanged(new LayoutChange(layout, layout, ChangeReason.Preview));
    }

    nint Read(ulong now, out nint foreground) =>
        script is null ? LayoutReader.ReadFocused(out foreground) : script.Read(now, out foreground);

    void StartWatching()
    {
        ulong now = GetTickCount64();
        nint hkl = Read(now, out nint foreground);
        // no window in front, as while the session is locked: a layout of 0 would make any first reading a change
        if (hkl == 0)
            hkl = LayoutReader.OwnThread();
        watcher = new LayoutWatcher(foreground, hkl, now);
        InputLayout layout = LayoutNames.For(hkl);
        Log.Line($"layout at start {Describe(layout)}, {layout.LanguageName}, {layout.LayoutName}");
        // the first Add shows it
        tray!.Update(layout, LookOf(layout));
    }

    // On each tick, and when the lock or the display state changes.
    void Schedule()
    {
        uint period = activity.Period(script?.IdleMs(GetTickCount64()) ?? Activity.InputIdleMs());
        if (period == pollPeriod)
            return;
        pollPeriod = period;
        if (period == 0)
        {
            KillTimer(Hwnd, TimerPoll);
            Log.Line($"poll {activity.Describe()}");
            return;
        }
        // lets Windows batch wakeups; a few ms later is unnoticeable
        SetCoalescableTimer(Hwnd, TimerPoll, period, null, period / 4);
        Log.Line($"poll {activity.Describe()}, every {period} ms");
    }

    void Poll()
    {
        Schedule();
        if (pollPeriod == 0 || activity.Idle)
            return;
        ulong now = GetTickCount64();
        nint hkl = Read(now, out nint foreground);
        if (watcher!.Observe(foreground, hkl, now))
            OnLayoutChanged(new LayoutChange(LayoutNames.For(watcher.Previous), LayoutNames.For(watcher.Current),
                watcher.Reason));
        // no message tells of a layout added or removed in Windows
        else if (now - layoutsReadAt >= Tuning.LayoutListCheckMs)
        {
            layoutsReadAt = now;
            if (!LanguagesPage.SameLayouts(Installed(), trayLayouts))
                ShowTray("after Windows' layouts changed");
        }
    }

    void OnLayoutChanged(LayoutChange change)
    {
        Log.Line($"change {Describe(change.Previous)} -> {Describe(change.Current)}, {change.ReasonText}");
        if (settings.HiddenBecause(change.Reason, fullScreen: false) is string why)
            Log.Line($"no bubble for {change.Current.Code}: {why}");
        else
            // a preview goes beside the settings window, where the user looks, and so does any bubble while one is kept
            anchors.Request(change, settings.Monitor, targets => ShowBubble(change, targets),
                change.Reason == ChangeReason.Preview || settingsWindow.KeepPreview ? settingsWindow.Hwnd : default);
        // after the bubble, since Shell_NotifyIcon waits for a hung Explorer; a preview leaves the tray alone
        if (change.Reason != ChangeReason.Preview)
            ShowTray("again: it was missing when the language changed", change.Current);
    }

    // The tray icon and its tooltip for the layout in force; an icon Explorer lost is added again.
    void ShowTray(string when, InputLayout? layout = null)
    {
        if (tray is null || watcher is null)
            return;
        layout ??= LayoutNames.For(watcher.Current);
        if (!tray.Update(layout, LookOf(layout)))
            AddTray(when);
    }

    TrayLook LookOf(InputLayout layout)
    {
        trayLayouts = Installed();
        return settings.Tray(layout, trayLayouts, WindowsTheme.TaskbarLight(),
            settings.Theme == ThemeChoice.MatchWindows && WindowsTheme.AppsLight());
    }

    // Windows' layouts, or under --simulate the script's, which stand in for them.
    InputLayout[] Installed() => script?.Installed() ?? LayoutNames.Installed();

    void ShowBubble(LayoutChange change, Anchor[] targets)
    {
        // Windows is asked only when its answer can hide this bubble
        HMONITOR game = default;
        QUERY_USER_NOTIFICATION_STATE state = settings.HideInFullScreen != 0 && change.Reason != ChangeReason.Preview
            ? FullScreen.Now(out game) : default;
        Anchor[] shown = FullScreen.Uncovered(targets, state, game);
        if (settings.HiddenBecause(change.Reason, fullScreen: shown.Length == 0) is string why)
        {
            Log.Line($"no bubble for {change.Current.Code}: {why}");
            return;
        }
        if (shown.Length < targets.Length)
            Log.Line($"no bubble for {change.Current.Code} on the monitor of a full-screen app (HideInFullScreen)");
        InputLayout layout = change.Current;
        BubbleStyle style = settings.Style(settings.Theme == ThemeChoice.MatchWindows && WindowsTheme.AppsLight(),
            WindowsTheme.Contrast(), layout.Tag);
        RECT? beside = null;
        if (settingsWindow.KeepPreview && GetWindowRect(settingsWindow.Hwnd, out RECT window))
            beside = window;
        bubble!.Show(settings.Code(layout), settings.Variant(layout, Installed()), settings.Country(layout), style, shown,
            beside);
    }

    // EN US 04090409; the handle's low 32 bits, since Windows sign-extends a variant layout's on x64.
    static string Describe(InputLayout layout) => $"{layout.Code} {layout.Country} {(uint)layout.Hkl:X8}";

    void AddTray(string when)
    {
        if (tray!.Hidden)
        {
            Log.Line($"no tray icon added {when}: the setting hides it (TrayStyle)");
            return;
        }
        if (tray.Add())
        {
            Log.Line($"tray icon added {when}");
            return;
        }
        Log.Line($"tray icon not added {when}; tried again every {Tuning.RetryEveryMs} ms");
        StartRetries();
    }

    // A busy Explorer sends no TaskbarCreated later, and the lock messages fail until Remote Desktop Services are up.
    void StartRetries()
    {
        retriesLeft = Tuning.RetryCount;
        SetTimer(Hwnd, TimerRetry, Tuning.RetryEveryMs, null);
    }

    // Done once the tray icon and the lock messages are both in place, or after the last try.
    public static bool RetriesDone(bool trayMissing, bool lockMessages, int retriesLeft) =>
        !trayMissing && lockMessages || retriesLeft == 0;

    void Retry()
    {
        int retry = Tuning.RetryCount - --retriesLeft;
        if (tray!.Missing && tray.Add())
            Log.Line($"tray icon added on retry {retry}");
        if (!activity.LockMessages && activity.ListenForLock(Hwnd))
        {
            Log.Line($"session lock messages on retry {retry}");
            // the lock state was read again
            Schedule();
        }
        if (RetriesDone(tray.Missing, activity.LockMessages, retriesLeft))
        {
            KillTimer(Hwnd, TimerRetry);
            if (tray.Missing)
                Log.Line($"tray icon not added after {retry} retries; it follows when the taskbar starts");
            if (!activity.LockMessages)
                Log.Line($"no session lock messages after {retry} retries");
        }
    }

    // The tray reports a key press on its icon twice, so a second request only brings the open window to the front.
    void OpenSettings(string from)
    {
        // one modal window at a time: under the dialog's own loop the settings window would get no Tab and no Escape
        if (updates is { DialogOpen: true })
        {
            Log.Line($"settings requested by {from}: the update dialog shows, it comes to the front");
            updates.FrontDialog();
            return;
        }
        Log.Line(settingsWindow.IsOpen ? $"settings requested by {from}: the open window comes to the front"
            : $"settings requested by {from}");
        RefreshAutostart();
        if (!settingsWindow.Open(settings, autostart is not null, EditSettings, KeepPreview, Installed))
            Log.Line($"settings window not created, error {Marshal.GetLastPInvokeError()}");
    }

    void OnMenu(MenuCommand command)
    {
        Settings.Settings next = settings.Copy();
        switch (command)
        {
            case MenuCommand.ToggleIndicator:
                next.Indicator = settings.Indicator == IndicatorChoice.Never ? shownIndicator : IndicatorChoice.Never;
                ApplySettings(next);
                settingsWindow.Show(settings);
                break;
            case MenuCommand.OpenSettings:
                OpenSettings("the tray menu");
                break;
            case MenuCommand.InstallUpdate:
                updates!.Install("the tray menu");
                break;
            case MenuCommand.Exit:
                Quit("the tray menu");
                break;
        }
    }

    // Destroying the window removes the tray icon and ends the message loop.
    void Quit(string from)
    {
        Log.Line($"exit requested by {from}");
        DestroyWindow(Hwnd);
    }
}
