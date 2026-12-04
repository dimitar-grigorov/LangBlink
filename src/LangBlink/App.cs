using System.Runtime.InteropServices;
using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Platform;
using LangBlink.Settings;
using LangBlink.Tray;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink;

// Owns the parts and wires them together on the UI thread, behind a hidden window.
internal sealed unsafe class App(string appName) : Window
{
    const uint WM_APP_TRAY = WM_APP + 1;
    // NIN_SELECT | NINF_KEY in shellapi.h, which the metadata lacks
    const uint NIN_KEYSELECT = NIN_SELECT | NINF_KEY;
    const nuint TimerPoll = 1, TimerRetry = 2;
    // In the State key, as AppUpdate's RegistryUpdateState names it.
    const string LastVersionName = "LastVersion";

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
    int shownIndicator = IndicatorChoice.Centre;
    // The poll timer's period, 0 while it is stopped; none yet, so that the first Schedule logs even a stop.
    uint pollPeriod = uint.MaxValue;
    // What the migration steps have to tell the user.
    readonly List<string> notes = [];
    // Tries left for the tray icon and the lock messages, while one of them is missing.
    int retriesLeft;
    // The log the command line asked for, which the setting does not switch off.
    bool logAsked;
    string? logAskedPath;

    public int Run(CommandLine cmd)
    {
        (logAsked, logAskedPath) = (cmd.Log, cmd.LogPath);
        // the one setting read ahead of the others, so that the log has the start and a migration too
        if (new Registry(store.Key).TryRead(nameof(settings.DiagnosticLog), out uint logOn) && logOn != 0)
            SetLog(true);
        Log.Line($"start version={BuildInfo.Version} profile={cmd.Profile ?? "none"}");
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
            script = new ScriptedLayouts(cmd.Simulate, cmd.EveryMs, cmd.Count);
            Log.Line($"scripted layouts in place of the real ones: {script.Count} switches, every {script.EveryMs} ms");
        }
        StartWatching();
        AddTray("at start");
        if (!tray.Hidden && !tray.FromExe)
            Log.Line("the exe has no icon resource; the tray shows the system's application icon");
        activity.Start(Hwnd);
        if (!activity.LockMessages)
            StartRetries();
        Schedule();
        NoticeUpdate();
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
            case WM_WTSSESSION_CHANGE or WM_POWERBROADCAST:
                if (activity.OnMessage(msg, wp.Value, lp.Value))
                    Schedule();
                return DefWindowProc(Hwnd, msg, wp, lp);
            case WM_APP_TRAY:
                // NOTIFYICON_VERSION_4: the event in the low word of lParam, the anchor point in wParam
                uint ev = (uint)(lp.Value & 0xFFFF);
                if (ev == WM_CONTEXTMENU)
                {
                    RefreshAutostart();
                    OnMenu(TrayMenu.Show(Hwnd, (short)(wp.Value & 0xFFFF), (short)((wp.Value >> 16) & 0xFFFF),
                        TrayMenu.Items(BuildInfo.Version, settings.Indicator != IndicatorChoice.Never,
                            autostart is null ? null : settings.Autostart != 0)));
                }
                else if (ev is NIN_SELECT or NIN_KEYSELECT)
                    OpenSettings("the tray icon");
                return default;
            case WM_DESTROY:
                KillTimer(Hwnd, TimerPoll);
                KillTimer(Hwnd, TimerRetry);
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
            return default;
        }
        if (msg == taskbarCreated && msg != 0)
        {
            AddTray("after the taskbar restarted");
            return default;
        }
        return DefWindowProc(Hwnd, msg, wp, lp);
    }

    // Switches the log to where the command line and the setting send it.
    void SetLog(bool setting)
    {
        string? path = Log.Target(logAsked, logAskedPath, setting, () => Paths.DefaultLogFile(appName));
        if (path is null)
            Log.Line("log off");
        Log.Enable(path);
    }

    // After a start with another version than the last one the tray icon says so once, with the lines of the
    // migration steps; a first start only records the version.
    void NoticeUpdate()
    {
        Registry state = store.State;
        state.TryReadString(LastVersionName, out string last);
        if (last == BuildInfo.Version)
            return;
        state.WriteString(LastVersionName, BuildInfo.Version);
        if (last.Length == 0)
            return;
        tray!.Notify(Strings.UpdatedTitle(BuildInfo.Version), Strings.UpdatedText(last, notes));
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
        if (settings.Autostart != 0)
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
        settings.Autostart = on;
    }

    // Clamps and saves the new values and applies what depends on a changed one; the bubble takes its look from
    // the settings at each show.
    bool ApplySettings(Settings.Settings next)
    {
        Schema.Clamp(next);
        if (next.Autostart != settings.Autostart && autostart?.Set(next.Autostart != 0) != true)
            next.Autostart = settings.Autostart;
        string changes = Schema.Changes(settings, next);
        if (changes.Length == 0)
            return false;
        Log.Line($"settings changed: {changes}");
        Settings.Settings before = settings;
        settings = next;
        if (settings.DiagnosticLog != before.DiagnosticLog)
        {
            SetLog(settings.DiagnosticLog != 0);
            if (settings.DiagnosticLog != 0)
                Log.Line($"log on, version={BuildInfo.Version}, settings: {Schema.Describe(settings)}");
        }
        if (settings.TrayStyle != before.TrayStyle)
        {
            tray!.Hidden = settings.TrayStyle == TrayChoice.Hidden;
            AddTray("after the setting changed");
        }
        if (settings.Indicator != IndicatorChoice.Never)
            shownIndicator = settings.Indicator;
        store.Save(settings);
        return true;
    }

    // A change made in the settings window: applied, then shown as a bubble. Returns the settings now in force.
    Settings.Settings EditSettings(Settings.Settings next)
    {
        if (ApplySettings(next))
        {
            InputLayout layout = LayoutNames.For(watcher!.Current);
            OnLayoutChanged(new LayoutChange(layout, layout, ChangeReason.Preview));
        }
        return settings;
    }

    // The scripted reading under --simulate, else the focused window's layout.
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
        tray!.Update(layout);
    }

    // Sets the poll timer to what the activity asks for: on each tick, and when the lock or the display state changes.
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
    }

    void OnLayoutChanged(LayoutChange change)
    {
        Log.Line($"change {Describe(change.Previous)} -> {Describe(change.Current)}, {change.ReasonText}");
        if (!tray!.Update(change.Current) && tray.Add())
            Log.Line("tray icon added again: it was missing when the tooltip was updated");
        // Windows is asked only when its answer can hide this bubble
        bool fullScreen = settings.HideInFullScreen != 0 && change.Reason != ChangeReason.Preview
            && settings.ShowsBubble(change.Reason, fullScreen: false) && FullScreen.Now();
        if (settings.HiddenBecause(change.Reason, fullScreen) is string why)
        {
            Log.Line($"no bubble for {change.Current.Code}: {why}");
            return;
        }
        BubbleStyle style = settings.Style(settings.Theme == ThemeChoice.MatchWindows && WindowsTheme.AppsLight());
        // a preview goes to the settings window's monitor, where the user looks
        anchors.Request(change, anchor => bubble!.Show(change.Current.Code, change.Current.Country, style, anchor),
            change.Reason == ChangeReason.Preview ? settingsWindow.Hwnd : default);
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

    // A busy Explorer sends no TaskbarCreated once it can take the icon, and the lock messages fail until Remote
    // Desktop Services are up after sign-in: both are tried again on a timer.
    void StartRetries()
    {
        retriesLeft = Tuning.RetryCount;
        SetTimer(Hwnd, TimerRetry, Tuning.RetryEveryMs, null);
    }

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
        if ((!tray.Missing && activity.LockMessages) || retriesLeft == 0)
        {
            KillTimer(Hwnd, TimerRetry);
            if (tray.Missing)
                Log.Line($"tray icon not added after {retry} retries; it follows when the taskbar starts");
            if (!activity.LockMessages)
                Log.Line($"no session lock messages after {retry} retries");
        }
    }

    // Opens the settings window, or brings the open one to the front: the tray reports a key press on its icon twice.
    void OpenSettings(string from)
    {
        Log.Line(settingsWindow.IsOpen ? $"settings requested by {from}: the open window comes to the front"
            : $"settings requested by {from}");
        RefreshAutostart();
        if (!settingsWindow.Open(settings, autostart is not null, EditSettings))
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
            case MenuCommand.ToggleAutostart:
                next.Autostart = settings.Autostart == 0 ? 1 : 0;
                ApplySettings(next);
                settingsWindow.Show(settings);
                break;
            case MenuCommand.OpenSettings:
                OpenSettings("the tray menu");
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
