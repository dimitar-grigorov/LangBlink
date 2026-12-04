using System.Runtime.InteropServices;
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

    readonly uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    TrayIcon? tray;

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
        AddTray("at start");
        if (!tray.FromExe)
            Log.Line("the exe has no icon resource; the tray shows the system's application icon");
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
            case WM_APP_TRAY:
                // NOTIFYICON_VERSION_4: the event in the low word of lParam, the anchor point in wParam
                uint ev = (uint)(lp.Value & 0xFFFF);
                if (ev == WM_CONTEXTMENU)
                    OnMenu(TrayMenu.Show(Hwnd, (short)(wp.Value & 0xFFFF), (short)((wp.Value >> 16) & 0xFFFF)));
                else if (ev is NIN_SELECT or NIN_KEYSELECT)
                    OpenSettings("the tray icon");
                return default;
            case WM_DESTROY:
                tray?.Remove();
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

    void AddTray(string when)
    {
        if (tray!.Add())
            Log.Line($"tray icon added {when}");
        else
            Log.Line($"tray icon not added {when}; it follows when the taskbar starts");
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
