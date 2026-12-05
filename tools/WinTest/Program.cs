// Drives the windows of a running LangBlink by messages and saves their pictures, for tests without simulated input.
// It finds the instance by its main window, as a second start does, and touches only top-level windows of that
// process, which must be named LangBlink: a window of any other process is refused.
// Usage, from the repository root: dotnet run --project tools/WinTest -- [--profile <name>] <command>
//   wait <window class> [seconds]             until one such window is visible (10 s); prints how many there are
//   shot <window class> <file.png>            the window as it draws itself (PrintWindow), even when covered
//   click <window class> <control id>         BM_CLICK to a button
//   set <window class> <control id> <value>   an edit's text, a combo box's entry by its text, a check box's 0 or 1,
//                                             a tab control's tab by its index; the parent is told as after a click
//   close <window class> [seconds]            WM_CLOSE, then waits until the window is gone (5 s)
//   list <window class>                       the window's controls from the top of the Z order down, which is the tab
//                                             order: id, class, place in the window, "hidden" for one not shown
//   send <window class> <message> [wparam]    posts a message without a pointer, numbers decimal or 0x hex:
//                                             WM_THEMECHANGED (0x031A) or WM_SYSCOLORCHANGE (0x15) makes the window
//                                             read its colours again; Windows does not deliver a posted WM_DPICHANGED
//   command <n>                               the app's own command message to its main window, as a second start
//                                             sends it: 3 is "Check now" (InstanceCommand in the exe)
//   idle <seconds> [max wait seconds]          until there has been no user input for that long (waits up to 600 s)
//   state                                      lock=locked|unlocked sessionDisplay=0|1|2; exit 0 only when bubbles
//                                             can show: unlocked, display on
//   trayrect                                   where Explorer has the tray icon (Shell_NotifyIconGetRect): on the
//                                             taskbar, or the overflow's place while the icon is among the hidden
// Exit code 0 when done, 1 when not, 2 for a wrong command line.
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

static unsafe class Program
{
    // Instance.WindowClass in the exe; the main window's title is the app name, "LangBlink" or "LangBlink.<profile>".
    const string MainClass = "LangBlink.Main", ProcessName = "LangBlink";

    const uint WM_SETTEXT = 0x000C, WM_CLOSE = 0x0010, WM_COMMAND = 0x0111;
    const uint BM_GETCHECK = 0x00F0, BM_SETCHECK = 0x00F1, BM_CLICK = 0x00F5;
    const uint CB_SETCURSEL = 0x014E, CB_FINDSTRINGEXACT = 0x0158, TCM_SETCURFOCUS = 0x1330;
    const uint BN_CLICKED = 0, CBN_SELCHANGE = 1;
    const uint SMTO_ABORTIFHUNG = 2, PW_RENDERFULLCONTENT = 2, DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    const uint WM_POWERBROADCAST = 0x0218, PBT_POWERSETTINGCHANGE = 0x8013, WS_POPUP = 0x80000000;
    const uint TimeoutMs = 5000;

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint Size, Time; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public nint Hwnd; public uint Message; public nuint WParam; public nint LParam; public uint Time; public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct WNDCLASSEXW
    {
        public uint Size, Style; public delegate* unmanaged<nint, uint, nuint, nint, nint> WndProc; public int ClsExtra, WndExtra;
        public nint Instance, Icon, Cursor, Background; public char* MenuName, ClassName; public nint IconSmall;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public uint Size; public int Width, Height; public ushort Planes, BitCount; public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter; public uint ClrUsed, ClrImportant;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string? cls, string? title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] static extern bool EnumWindows(delegate* unmanaged<nint, nint, int> each, nint param);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(nint parent, delegate* unmanaged<nint, nint, int> each, nint param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint hwnd, char* text, int max);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] static extern int GetDlgCtrlID(nint hwnd);
    [DllImport("user32.dll")] static extern nint GetParent(nint hwnd);
    // GW_CHILD 5, GW_HWNDNEXT 2
    [DllImport("user32.dll")] static extern nint GetWindow(nint hwnd, uint which);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport("user32.dll")] static extern bool PostMessageW(nint hwnd, uint msg, nuint wp, nint lp);
    [DllImport("user32.dll")] static extern nint SendMessageTimeoutW(nint hwnd, uint msg, nuint wp, nint lp, uint flags, uint ms, out nint result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
    static extern nint SendTextTimeoutW(nint hwnd, uint msg, nuint wp, string lp, uint flags, uint ms, out nint result);
    [DllImport("user32.dll")] static extern bool PrintWindow(nint hwnd, nint dc, uint flags);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(nint context);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint hwnd, uint attribute, out RECT value, int size);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateDIBSection(nint dc, in BITMAPINFOHEADER info, uint usage, out byte* bits, nint section, uint offset);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("wtsapi32.dll")] static extern bool WTSQuerySessionInformationW(nint server, int session, int infoClass, out nint buffer, out int bytes);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(nint memory);
    [DllImport("user32.dll")] static extern ushort RegisterClassExW(in WNDCLASSEXW wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint CreateWindowExW(uint exStyle, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] static extern nint DefWindowProcW(nint hwnd, uint msg, nuint wp, nint lp);
    [DllImport("user32.dll")] static extern bool PeekMessageW(out MSG msg, nint hwnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] static extern nint DispatchMessageW(in MSG msg);
    [DllImport("user32.dll")] static extern nint RegisterPowerSettingNotification(nint recipient, in Guid setting, uint flags);
    [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(nint handle);
    [DllImport("kernel32.dll")] static extern nint GetModuleHandleW(char* name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string name);
    [StructLayout(LayoutKind.Sequential)] struct NOTIFYICONIDENTIFIER { public uint Size; public nint Hwnd; public uint Id; public Guid Item; }
    [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(in NOTIFYICONIDENTIFIER id, out RECT rect);

    static int Main(string[] args)
    {
        // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2: window rectangles in real pixels
        SetProcessDpiAwarenessContext(-4);
        var rest = new List<string>(args);
        string app = ProcessName;
        if (rest.Count >= 2 && rest[0] == "--profile")
        {
            app = $"{ProcessName}.{rest[1]}";
            rest.RemoveRange(0, 2);
        }
        try
        {
            switch (rest.Count > 0 ? rest[0] : "")
            {
                case "wait" when rest.Count is 2 or 3:
                    return Wait(app, rest[1], rest.Count == 3 ? Seconds(rest[2]) : 10);
                case "shot" when rest.Count == 3:
                    return Shot(Window(app, rest[1]), rest[2]);
                case "click" when rest.Count == 3:
                    return Click(Control(Window(app, rest[1]), int.Parse(rest[2])));
                case "set" when rest.Count == 4:
                    return Set(Control(Window(app, rest[1]), int.Parse(rest[2])), rest[3]);
                case "list" when rest.Count == 2:
                    return List(Window(app, rest[1]));
                case "send" when rest.Count is 3 or 4:
                    PostMessageW(Window(app, rest[1]), Number(rest[2]), rest.Count == 4 ? Number(rest[3]) : 0, 0);
                    Console.WriteLine($"{rest[1]} sent 0x{Number(rest[2]):X4}");
                    return 0;
                case "command" when rest.Count == 2:
                    // the main window is hidden; Instance checks that it is LangBlink's. "LangBlink.Command" is
                    // Instance.Message in the exe.
                    if (Instance(app) == 0)
                        throw new InvalidOperationException($"{app} is not running");
                    PostMessageW(FindWindowW(MainClass, app), RegisterWindowMessageW("LangBlink.Command"), Number(rest[1]), 0);
                    Console.WriteLine($"command {rest[1]} sent");
                    return 0;
                case "close" when rest.Count is 2 or 3:
                    return Close(app, rest[1], rest.Count == 3 ? Seconds(rest[2]) : 5);
                case "idle" when rest.Count is 2 or 3:
                    return Idle(Seconds(rest[1]), rest.Count == 3 ? Seconds(rest[2]) : 600);
                case "state" when rest.Count == 1:
                    return State();
                case "trayrect" when rest.Count == 1:
                    return TrayRect(app);
            }
        }
        catch (FormatException)
        {
        }
        catch (InvalidOperationException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
        Console.Error.WriteLine("WinTest [--profile <name>] wait <class> [seconds] | shot <class> <file.png> | "
            + "click <class> <id> | set <class> <id> <value> | close <class> [seconds] | send <class> <message> [wparam] | list <class> | command <n> | "
            + "idle <seconds> [max wait seconds] | state | trayrect");
        return 2;
    }

    static int List(nint window)
    {
        GetWindowRect(window, out RECT outer);
        for (nint child = GetWindow(window, 5); child != 0; child = GetWindow(child, 2))
        {
            GetWindowRect(child, out RECT r);
            Console.WriteLine($"{GetDlgCtrlID(child),4} {ClassOf(child),-18} {r.Left - outer.Left},{r.Top - outer.Top} "
                + $"{r.Right - r.Left}x{r.Bottom - r.Top}{(IsWindowVisible(child) ? "" : " hidden")}");
        }
        return 0;
    }

    static uint Number(string text) => text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
        ? Convert.ToUInt32(text[2..], 16) : uint.Parse(text);

    static double Seconds(string text) => double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    static string ClassOf(nint hwnd)
    {
        char* name = stackalloc char[256];
        return new string(name, 0, GetClassNameW(hwnd, name, 256));
    }

    // 0 when none runs; a main window whose process is not named LangBlink is someone else's and is refused.
    static uint Instance(string app)
    {
        nint main = FindWindowW(MainClass, app);
        if (main == 0 || GetWindowThreadProcessId(main, out uint pid) == 0)
            return 0;
        string name;
        try
        {
            using Process process = Process.GetProcessById((int)pid);
            name = process.ProcessName;
        }
        catch (ArgumentException)
        {
            return 0;
        }
        if (!name.Equals(ProcessName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"refused: the window {MainClass} \"{app}\" belongs to {name}, not {ProcessName}");
        return pid;
    }

    [ThreadStatic] static List<nint>? found;
    [ThreadStatic] static uint wantedPid;
    [ThreadStatic] static string? wantedClass;
    [ThreadStatic] static int wantedId;

    [UnmanagedCallersOnly]
    static int EachWindow(nint hwnd, nint param)
    {
        if (IsWindowVisible(hwnd) && GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == wantedPid
            && ClassOf(hwnd) == wantedClass)
            found!.Add(hwnd);
        return 1;
    }

    [UnmanagedCallersOnly]
    static int EachChild(nint hwnd, nint param)
    {
        if (GetDlgCtrlID(hwnd) == wantedId)
            found!.Add(hwnd);
        return 1;
    }

    // The instance's visible top-level windows of a class, topmost first.
    static List<nint> Windows(uint pid, string cls)
    {
        found = [];
        wantedPid = pid;
        wantedClass = cls;
        if (pid != 0)
            EnumWindows(&EachWindow, 0);
        return found;
    }

    static nint Window(string app, string cls)
    {
        uint pid = Instance(app);
        if (pid == 0)
            throw new InvalidOperationException($"{app} is not running");
        List<nint> windows = Windows(pid, cls);
        if (windows.Count == 0)
            throw new InvalidOperationException($"{app} (process {pid}) has no visible window of class {cls}");
        return windows[0];
    }

    static nint Control(nint window, int id)
    {
        found = [];
        wantedId = id;
        EnumChildWindows(window, &EachChild, 0);
        if (found.Count == 0)
            throw new InvalidOperationException($"no control with id {id}");
        return found[0];
    }

    static int Wait(string app, string cls, double seconds)
    {
        long end = Environment.TickCount64 + (long)(seconds * 1000);
        while (true)
        {
            uint pid = Instance(app);
            List<nint> windows = Windows(pid, cls);
            if (windows.Count > 0)
            {
                GetWindowRect(windows[0], out RECT r);
                Console.WriteLine($"{cls}: {windows.Count} window(s) of process {pid}, the first 0x{windows[0]:X} "
                    + $"at {r.Left},{r.Top}, {r.Right - r.Left}x{r.Bottom - r.Top}");
                return 0;
            }
            if (Environment.TickCount64 >= end)
            {
                Console.Error.WriteLine(pid == 0 ? $"{app} is not running" : $"no visible window of class {cls} after {seconds} s");
                return 1;
            }
            Thread.Sleep(100);
        }
    }

    static int Close(string app, string cls, double seconds)
    {
        nint window = Window(app, cls);
        PostMessageW(window, WM_CLOSE, 0, 0);
        long end = Environment.TickCount64 + (long)(seconds * 1000);
        while (IsWindow(window))
        {
            if (Environment.TickCount64 >= end)
            {
                Console.Error.WriteLine($"{cls} is still there after {seconds} s");
                return 1;
            }
            Thread.Sleep(50);
        }
        Console.WriteLine($"{cls} closed");
        return 0;
    }

    // Only the time of the last input, as layout-trigger --dry-run reads it; never what the input was.
    static double IdleSeconds()
    {
        var info = new LASTINPUTINFO { Size = (uint)sizeof(LASTINPUTINFO) };
        GetLastInputInfo(ref info);
        return unchecked((uint)Environment.TickCount - info.Time) / 1000.0;
    }

    static int Idle(double seconds, double maxWait)
    {
        long end = Environment.TickCount64 + (long)(maxWait * 1000);
        double idle;
        while ((idle = IdleSeconds()) < seconds)
        {
            long left = end - Environment.TickCount64;
            if (left <= 0)
            {
                Console.Error.WriteLine($"idle only {idle:F0} s after waiting {maxWait} s");
                return 1;
            }
            Thread.Sleep((int)Math.Clamp((seconds - idle) * 1000, 50, left));
        }
        Console.WriteLine($"idle {idle:F0} s");
        return 0;
    }

    // GUID_SESSION_DISPLAY_STATUS: Windows sends its value as soon as a window registers for it.
    static readonly Guid SessionDisplay = new("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5");
    [ThreadStatic] static int displayState;

    [UnmanagedCallersOnly]
    static nint StateProc(nint hwnd, uint msg, nuint wp, nint lp)
    {
        // POWERBROADCAST_SETTING: the setting's GUID, the data's length, then the data
        if (msg == WM_POWERBROADCAST && wp == PBT_POWERSETTINGCHANGE && *(Guid*)lp == SessionDisplay && *(uint*)(lp + 16) >= 4)
        {
            displayState = *(int*)(lp + 20);
            return 1;
        }
        return DefWindowProcW(hwnd, msg, wp, lp);
    }

    // TrayIcon's uID in the exe is 1.
    static int TrayRect(string app)
    {
        if (Instance(app) == 0)
            throw new InvalidOperationException($"{app} is not running");
        var id = new NOTIFYICONIDENTIFIER { Size = (uint)sizeof(NOTIFYICONIDENTIFIER), Hwnd = FindWindowW(MainClass, app), Id = 1 };
        int hr = Shell_NotifyIconGetRect(in id, out RECT r);
        if (hr != 0)
        {
            Console.Error.WriteLine($"Shell_NotifyIconGetRect 0x{hr:X8}");
            return 1;
        }
        Console.WriteLine($"tray icon at {r.Left},{r.Top}, {r.Right - r.Left}x{r.Bottom - r.Top}");
        return 0;
    }

    static int State()
    {
        string locked = "unknown";
        // WTSSessionInfoEx (25) of this session: Level at 0, then WTSINFOEX_LEVEL1_W at 8 with SessionFlags at 16
        if (WTSQuerySessionInformationW(0, -1, 25, out nint info, out int bytes))
        {
            if (bytes >= 20 && *(int*)info == 1)
                locked = *(int*)(info + 16) switch { 0 => "locked", 1 => "unlocked", _ => "unknown" };
            WTSFreeMemory(info);
        }

        displayState = -1;
        nint module = GetModuleHandleW(null);
        fixed (char* name = "WinTest.State")
            RegisterClassExW(new WNDCLASSEXW { Size = (uint)sizeof(WNDCLASSEXW), WndProc = &StateProc, Instance = module, ClassName = name });
        // a hidden window of its own, the only kind that can receive the power setting
        nint window = CreateWindowExW(0, "WinTest.State", "", WS_POPUP, 0, 0, 0, 0, 0, 0, module, 0);
        nint registration = RegisterPowerSettingNotification(window, SessionDisplay, 0);
        for (long end = Environment.TickCount64 + 1500; displayState < 0 && Environment.TickCount64 < end; Thread.Sleep(20))
            while (PeekMessageW(out MSG msg, 0, 0, 0, 1))
                DispatchMessageW(msg);
        UnregisterPowerSettingNotification(registration);
        DestroyWindow(window);

        Console.WriteLine($"lock={locked} sessionDisplay={(displayState < 0 ? "none" : displayState.ToString())}");
        return locked == "unlocked" && displayState == 1 ? 0 : 1;
    }

    static nint Send(nint hwnd, uint msg, nuint wp, nint lp)
    {
        if (SendMessageTimeoutW(hwnd, msg, wp, lp, SMTO_ABORTIFHUNG, TimeoutMs, out nint result) == 0)
            throw new InvalidOperationException($"message 0x{msg:X4} was not answered");
        return result;
    }

    static nint SendText(nint hwnd, uint msg, nuint wp, string text)
    {
        if (SendTextTimeoutW(hwnd, msg, wp, text, SMTO_ABORTIFHUNG, TimeoutMs, out nint result) == 0)
            throw new InvalidOperationException($"message 0x{msg:X4} was not answered");
        return result;
    }

    // What a control sends its parent when the user changes it; a message that sets a value does not send it.
    static void Notify(nint control, uint code) =>
        Send(GetParent(control), WM_COMMAND, (nuint)((code << 16) | (uint)(GetDlgCtrlID(control) & 0xFFFF)), control);

    static int Click(nint control)
    {
        if (!ClassOf(control).Equals("Button", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"control is a {ClassOf(control)}, not a button");
        Send(control, BM_CLICK, 0, 0);
        Console.WriteLine("clicked");
        return 0;
    }

    static int Set(nint control, string value)
    {
        string cls = ClassOf(control);
        switch (cls.ToLowerInvariant())
        {
            case "edit":
                // the edit tells its parent itself (EN_CHANGE)
                SendText(control, WM_SETTEXT, 0, value);
                break;
            case "combobox":
                nint index = SendText(control, CB_FINDSTRINGEXACT, unchecked((nuint)(-1)), value);
                if (index < 0)
                    throw new InvalidOperationException($"the list has no entry \"{value}\"");
                Send(control, CB_SETCURSEL, (nuint)index, 0);
                Notify(control, CBN_SELCHANGE);
                break;
            case "button":
                if (value is not ("0" or "1"))
                    throw new InvalidOperationException("a check box takes 0 or 1");
                if (Send(control, BM_GETCHECK, 0, 0) == (value == "1" ? 1 : 0))
                    break;
                // not BM_CLICK: it can fail while the window is not the active one
                Send(control, BM_SETCHECK, value == "1" ? 1u : 0u, 0);
                Notify(control, BN_CLICKED);
                break;
            case "systabcontrol32":
                // sends the parent TCN_SELCHANGING and TCN_SELCHANGE, as a click on the tab does
                Send(control, TCM_SETCURFOCUS, (nuint)int.Parse(value), 0);
                break;
            default:
                throw new InvalidOperationException($"cannot set a {cls}");
        }
        Console.WriteLine($"{cls} set to {value}");
        return 0;
    }

    static int Shot(nint window, string file)
    {
        GetWindowRect(window, out RECT full);
        // the window rectangle includes the invisible resize border of Windows 10 and 11; the frame bounds do not
        if (DwmGetWindowAttribute(window, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT frame, sizeof(RECT)) != 0)
            frame = full;
        int fullWidth = full.Right - full.Left, fullHeight = full.Bottom - full.Top;
        int left = frame.Left - full.Left, top = frame.Top - full.Top;
        int width = frame.Right - frame.Left, height = frame.Bottom - frame.Top;
        if (fullWidth <= 0 || fullHeight <= 0 || width <= 0 || height <= 0)
            throw new InvalidOperationException("the window has no size");

        var info = new BITMAPINFOHEADER
        {
            Size = (uint)sizeof(BITMAPINFOHEADER), Width = fullWidth, Height = -fullHeight, Planes = 1, BitCount = 32,
        };
        nint dc = CreateCompatibleDC(0);
        nint bitmap = CreateDIBSection(dc, in info, 0, out byte* bits, 0, 0);
        if (bitmap == 0)
            throw new InvalidOperationException("no bitmap for the picture");
        nint old = SelectObject(dc, bitmap);
        bool printed = PrintWindow(window, dc, PW_RENDERFULLCONTENT);
        GdiFlush();
        // PNG rows: a filter byte of 0, then red, green, blue
        byte[] rows = new byte[height * (1 + width * 3)];
        for (int y = 0, at = 0; y < height; y++)
        {
            byte* row = bits + ((long)(y + top) * fullWidth + left) * 4;
            rows[at++] = 0;
            for (int x = 0; x < width; x++, row += 4)
            {
                rows[at++] = row[2];
                rows[at++] = row[1];
                rows[at++] = row[0];
            }
        }
        SelectObject(dc, old);
        DeleteObject(bitmap);
        DeleteDC(dc);
        if (!printed)
            throw new InvalidOperationException("PrintWindow failed");

        File.WriteAllBytes(file, Png(rows, width, height));
        Console.WriteLine($"{file} {width}x{height}");
        return 0;
    }

    static byte[] Png(byte[] rows, int width, int height)
    {
        using var data = new MemoryStream();
        using (var zlib = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(rows);
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        // 8 bits a channel, colour type 2 (RGB)
        Chunk(png, "IHDR", [.. BigEndian(width), .. BigEndian(height), 8, 2, 0, 0, 0]);
        Chunk(png, "IDAT", data.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    static void Chunk(Stream png, string type, byte[] data)
    {
        byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
        png.Write(BigEndian(data.Length));
        png.Write(body);
        png.Write(BigEndian((int)Crc(body)));
    }

    static uint Crc(byte[] bytes)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }
}
