using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlinkProto;

// Memory prototype: tray icon, layout polling as in LangCue, a GDI bubble on each change.
static unsafe class Program
{
    const uint WM_TRAY = WM_APP + 1;
    const nuint TimerPoll = 1, TimerHide = 2, TimerFade = 3, TimerDemo = 4;
    const uint CmdExit = 1;
    const int ErrorAlreadyExists = 183;
    const string ClassName = "LangBlinkProto";
    const uint ActivePollMs = 50, IdlePollMs = 250, IdleAfterMs = 60_000, DemoEveryMs = 1200;

    static HWND window;
    static HICON icon;
    static uint taskbarCreated, pollPeriod;
    static bool idle;
    static readonly LayoutWatcher watcher = new();
    static string code = "";
    static int demoLeft;

    static int Main(string[] args)
    {
        string? logPath = null, dumpPath = null;
        foreach (string a in args)
        {
            if (a == "--log")
                logPath = Path.Combine(AppContext.BaseDirectory, "LangBlinkProto.log");
            else if (a.StartsWith("--log="))
                logPath = a[6..];
            else if (a == "--demo")
                demoLeft = 1;
            else if (a.StartsWith("--demo="))
                demoLeft = int.Parse(a[7..]);
            else if (a.StartsWith("--dump="))
                dumpPath = a[7..];
            else if (a == "--exit")
                return PostMessage(FindWindow(ClassName, ClassName), WM_CLOSE, default, default) ? 0 : 1;
        }

        CreateMutex(null, true, "Local\\LangBlinkProto");
        if (Marshal.GetLastWin32Error() == ErrorAlreadyExists)
            return 1;
        if (logPath != null)
            Files.OpenLog(logPath);

        HINSTANCE instance = (HINSTANCE)GetModuleHandle(default(PCWSTR)).Value;
        ushort atom;
        fixed (char* name = ClassName)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = instance,
                lpszClassName = name,
            };
            atom = RegisterClassEx(in wc);
            // a hidden top-level window, not message-only: it must receive the TaskbarCreated broadcast
            window = CreateWindowEx(0, (char*)atom, name, 0, 0, 0, 0, 0, default, default, instance, null);
        }
        Bubble.Create(window, TimerHide, TimerFade, atom);
        taskbarCreated = RegisterWindowMessage("TaskbarCreated");

        // 32512 is the id the C# compiler gives the ApplicationIcon resource
        int size = GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSMICON);
        icon = (HICON)LoadImage(instance, (char*)32512, GDI_IMAGE_TYPE.IMAGE_ICON, size, size, 0).Value;
        bool ownIcon = !icon.IsNull;
        if (!ownIcon)
            icon = LoadIcon(default, IDI_APPLICATION);

        watcher.Start();
        code = LayoutWatcher.Code(watcher.Current);
        AddTray();
        Files.Log($"start layout={watcher.Current:X} code={code} icon={(ownIcon ? "embedded" : "system")}");
        Schedule();
        if (demoLeft > 0)
        {
            ShowBubble(dumpPath);
            if (--demoLeft > 0)
                SetTimer(window, TimerDemo, DemoEveryMs, null);
        }

        MSG msg;
        while (GetMessage(&msg, default, 0, 0) > 0)
        {
            TranslateMessage(&msg);
            DispatchMessage(&msg);
        }
        Files.Log("exit");
        return 0;
    }

    // As LangCue's Activity::PollPeriod: slow down after a minute without input.
    static void Schedule()
    {
        var li = new LASTINPUTINFO { cbSize = (uint)sizeof(LASTINPUTINFO) };
        if (GetLastInputInfo(ref li))
            idle = GetTickCount() - li.dwTime >= IdleAfterMs;
        uint period = idle ? IdlePollMs : ActivePollMs;
        if (period == pollPeriod)
            return;
        pollPeriod = period;
        // lets Windows batch wakeups; a few ms later is unnoticeable
        SetCoalescableTimer(window, TimerPoll, period, null, period / 4);
        Files.Log($"poll {(idle ? "idle" : "active")} every {period} ms");
    }

    static void ShowBubble(string? dumpPath = null)
    {
        Bubble.Show(code, dumpPath);
        Files.Log($"bubble {code}");
    }

    static void OnLayoutChanged()
    {
        code = LayoutWatcher.Code(watcher.Current);
        UpdateTray(NOTIFY_ICON_MESSAGE.NIM_MODIFY);
        ShowBubble();
    }

    static void AddTray()
    {
        UpdateTray(NOTIFY_ICON_MESSAGE.NIM_ADD);
        var nid = new NOTIFYICONDATAW { cbSize = (uint)sizeof(NOTIFYICONDATAW), hWnd = window, uID = 1 };
        nid.Anonymous.uVersion = NOTIFYICON_VERSION_4;
        Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, in nid);
    }

    static void UpdateTray(NOTIFY_ICON_MESSAGE action)
    {
        var nid = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = window,
            uID = 1,
            uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP
                | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP,
            uCallbackMessage = WM_TRAY,
            hIcon = icon,
            szTip = "LangBlink: " + code,
        };
        Shell_NotifyIcon(action, in nid);
    }

    static void ShowMenu(int x, int y)
    {
        HMENU menu = CreatePopupMenu();
        AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, CmdExit, "Exit");
        // without it the menu does not close when the user clicks elsewhere
        SetForegroundWindow(window);
        uint cmd = (uint)(int)TrackPopupMenu(menu, TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON,
            x, y, 0, window, null);
        DestroyMenu(menu);
        if (cmd == CmdExit)
            DestroyWindow(window);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static LRESULT WndProc(HWND hwnd, uint msg, WPARAM wp, LPARAM lp)
    {
        if (hwnd == window)
        {
            switch (msg)
            {
                case WM_TIMER:
                    if (wp.Value == TimerPoll)
                    {
                        Schedule();
                        if (!idle && watcher.Poll())
                            OnLayoutChanged();
                    }
                    else if (wp.Value == TimerDemo)
                    {
                        ShowBubble();
                        if (--demoLeft <= 0)
                            KillTimer(window, TimerDemo);
                    }
                    else
                    {
                        Bubble.OnTimer(wp.Value);
                    }
                    return default;
                case WM_TRAY:
                    // NOTIFYICON_VERSION_4: the event in the low word of lParam, the anchor point in wParam
                    uint ev = (uint)(lp.Value & 0xFFFF);
                    if (ev == WM_CONTEXTMENU || ev == NIN_SELECT)
                        ShowMenu((short)(wp.Value & 0xFFFF), (short)((wp.Value >> 16) & 0xFFFF));
                    return default;
                case WM_DESTROY:
                    var nid = new NOTIFYICONDATAW { cbSize = (uint)sizeof(NOTIFYICONDATAW), hWnd = window, uID = 1 };
                    Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, in nid);
                    PostQuitMessage(0);
                    return default;
            }
            if (msg == taskbarCreated && msg != 0)
                AddTray();
        }
        return DefWindowProc(hwnd, msg, wp, lp);
    }
}

// Plain Win32 file writes: System.IO streams would add buffers to a measured process.
static unsafe class Files
{
    const uint FileAppendData = 0x4, GenericWrite = 0x40000000;
    static HANDLE log;

    public static void OpenLog(string path) =>
        log = CreateFile(path, FileAppendData, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE, null,
            FILE_CREATION_DISPOSITION.OPEN_ALWAYS, FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_NORMAL, default);

    public static void Log(string text)
    {
        if (log.IsNull || (nint)log.Value == -1)
            return;
        GetLocalTime(out var t);
        string line = $"{t.wYear:D4}-{t.wMonth:D2}-{t.wDay:D2} {t.wHour:D2}:{t.wMinute:D2}:{t.wSecond:D2}.{t.wMilliseconds:D3} {text}\r\n";
        Span<byte> buffer = stackalloc byte[Encoding.UTF8.GetMaxByteCount(line.Length)];
        int n = Encoding.UTF8.GetBytes(line, buffer);
        WriteFile(log, buffer[..n]);
    }

    public static void WriteBmp(string path, byte* pixels, int w, int h)
    {
        int dataSize = w * h * 4;
        Span<byte> header = stackalloc byte[54];
        header.Clear();
        header[0] = (byte)'B';
        header[1] = (byte)'M';
        BitConverter.TryWriteBytes(header[2..], 54 + dataSize);
        BitConverter.TryWriteBytes(header[10..], 54);
        BitConverter.TryWriteBytes(header[14..], 40);
        BitConverter.TryWriteBytes(header[18..], w);
        BitConverter.TryWriteBytes(header[22..], -h);
        BitConverter.TryWriteBytes(header[26..], (short)1);
        BitConverter.TryWriteBytes(header[28..], (short)32);
        HANDLE f = CreateFile(path, GenericWrite, 0, null, FILE_CREATION_DISPOSITION.CREATE_ALWAYS,
            FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_NORMAL, default);
        WriteFile(f, header);
        WriteFile(f, new ReadOnlySpan<byte>(pixels, dataSize));
        CloseHandle(f);
    }
}
