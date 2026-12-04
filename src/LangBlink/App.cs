using System.Runtime.InteropServices;
using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Platform;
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

    readonly uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    readonly Activity activity = new();
    readonly CenterAnchor anchors = new();
    TrayIcon? tray;
    Bubble? bubble;
    ScriptedLayouts? script;
    LayoutWatcher? watcher;
    // The poll timer's period, 0 while it is stopped; none yet, so that the first Schedule logs even a stop.
    uint pollPeriod = uint.MaxValue;
    // Tries left for the tray icon and the lock messages, while one of them is missing.
    int retriesLeft;

    public int Run(CommandLine cmd)
    {
        Log.Line($"start version={BuildInfo.Version} profile={cmd.Profile ?? "none"}");
        Register(Instance.WindowClass);
        // a hidden top-level window, not a message-only one: only top-level windows receive TaskbarCreated
        if (!Create(Instance.WindowClass, appName, WINDOW_STYLE.WS_POPUP, WINDOW_EX_STYLE.WS_EX_TOOLWINDOW))
        {
            Log.Line($"main window not created, error {Marshal.GetLastPInvokeError()}");
            return 2;
        }
        tray = new TrayIcon(Hwnd, WM_APP_TRAY);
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
        if (!tray.FromExe)
            Log.Line("the exe has no icon resource; the tray shows the system's application icon");
        activity.Start(Hwnd);
        if (!activity.LockMessages)
            StartRetries();
        Schedule();
        if (cmd.Action == CommandAction.OpenSettings)
            OpenSettings("the command line");

        MSG msg;
        while (GetMessage(&msg, default, 0, 0) > 0)
        {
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
                    OnMenu(TrayMenu.Show(Hwnd, (short)(wp.Value & 0xFFFF), (short)((wp.Value >> 16) & 0xFFFF)));
                else if (ev is NIN_SELECT or NIN_KEYSELECT)
                    OpenSettings("the tray icon");
                return default;
            case WM_DESTROY:
                KillTimer(Hwnd, TimerPoll);
                KillTimer(Hwnd, TimerRetry);
                activity.Stop(Hwnd);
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
        // step 5 brings the settings: the style, the full-screen rule and the window-change rule
        anchors.Request(change, anchor => bubble!.Show(change.Current.Code, BubbleStyle.Dark, anchor));
    }

    // EN US 04090409; the handle's low 32 bits, since Windows sign-extends a variant layout's on x64.
    static string Describe(InputLayout layout) => $"{layout.Code} {layout.Country} {(uint)layout.Hkl:X8}";

    void AddTray(string when)
    {
        if (tray!.Add())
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
        if (!tray!.Added && tray.Add())
            Log.Line($"tray icon added on retry {retry}");
        if (!activity.LockMessages && activity.ListenForLock(Hwnd))
        {
            Log.Line($"session lock messages on retry {retry}");
            // the lock state was read again
            Schedule();
        }
        if ((tray.Added && activity.LockMessages) || retriesLeft == 0)
        {
            KillTimer(Hwnd, TimerRetry);
            if (!tray.Added)
                Log.Line($"tray icon not added after {retry} retries; it follows when the taskbar starts");
            if (!activity.LockMessages)
                Log.Line($"no session lock messages after {retry} retries");
        }
    }

    // The settings window comes with roadmap step 7; until then the request is logged.
    void OpenSettings(string from) => Log.Line($"settings requested by {from}");

    void OnMenu(MenuCommand command)
    {
        if (command == MenuCommand.Exit)
            Quit("the tray menu");
    }

    // Destroying the window removes the tray icon and ends the message loop.
    void Quit(string from)
    {
        Log.Line($"exit requested by {from}");
        DestroyWindow(Hwnd);
    }
}
