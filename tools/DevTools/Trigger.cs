// Switches the layout N times in a window of its own with ActivateKeyboardLayout, no input simulated, so LangBlink's
// real detection shows N bubbles. Only works when started by a person from a terminal (the foreground lock). Usage:
//   dotnet run --project tools/DevTools -- trigger [--count N] [--interval-ms MS] [--min-idle S] [--wait-idle-min M] [--dry-run]
using System.Runtime.InteropServices;

static class TriggerNative
{
    [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr hwnd; public uint message; public UIntPtr wParam; public IntPtr lParam; public uint time; public int x, y; }

    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO p);
    [DllImport("user32.dll")] public static extern int GetKeyboardLayoutList(int n, [Out] IntPtr[]? list);
    [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] public static extern IntPtr ActivateKeyboardLayout(IntPtr hkl, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool PeekMessageW(out MSG m, IntPtr h, uint min, uint max, uint remove);
    [DllImport("user32.dll")] public static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32.dll")] public static extern IntPtr DispatchMessageW(ref MSG m);
}

static class Trigger
{
    const uint WS_OVERLAPPEDWINDOW = 0x00CF0000, WS_VISIBLE = 0x10000000;

    static string Hex(IntPtr h) => "0x" + ((long)h & 0xFFFFFFFF).ToString("X8");

    static uint IdleMs()
    {
        var li = new TriggerNative.LASTINPUTINFO { cbSize = 8 };
        TriggerNative.GetLastInputInfo(ref li);
        return unchecked((uint)Environment.TickCount - li.dwTime);
    }

    static uint LastInputTick()
    {
        var li = new TriggerNative.LASTINPUTINFO { cbSize = 8 };
        TriggerNative.GetLastInputInfo(ref li);
        return li.dwTime;
    }

    // Sleeps while pumping messages so the window stays responsive; false if aborted.
    static bool Wait(int ms, uint baseline, ref bool aborted)
    {
        var end = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < end)
        {
            while (TriggerNative.PeekMessageW(out var m, IntPtr.Zero, 0, 0, 1)) { TriggerNative.TranslateMessage(ref m); TriggerNative.DispatchMessageW(ref m); }
            if (LastInputTick() != baseline) { Console.WriteLine("User input detected, aborting."); aborted = true; return false; }
            Thread.Sleep(20);
        }
        return true;
    }

    public static int Run(string[] args)
    {
        int count = 10, interval = 2500, minIdle = 60, waitMin = 0;
        bool dry = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--count": count = int.Parse(args[++i]); break;
                case "--interval-ms": interval = int.Parse(args[++i]); break;
                case "--min-idle": minIdle = int.Parse(args[++i]); break;
                case "--dry-run": dry = true; break;
                case "--wait-idle-min": waitMin = int.Parse(args[++i]); break;
                default: Console.Error.WriteLine("unknown arg " + args[i]); return 2;
            }
        }

        var n = TriggerNative.GetKeyboardLayoutList(0, null);
        var list = new IntPtr[n];
        TriggerNative.GetKeyboardLayoutList(n, list);
        var orig = TriggerNative.GetKeyboardLayout(0);
        Console.WriteLine($"Layouts: {string.Join(", ", list.Select(Hex))}; this thread: {Hex(orig)}");
        var waitUntil = DateTime.Now.AddMinutes(waitMin);
        while (IdleMs() / 1000.0 < minIdle && DateTime.Now < waitUntil) Thread.Sleep(1000);
        var idle = IdleMs() / 1000.0;
        Console.WriteLine($"Idle: {idle:F0} s (need {minIdle} s)");
        if (n < 2) { Console.WriteLine("Fewer than 2 layouts installed, nothing to alternate."); return 1; }
        if (idle < minIdle) { Console.WriteLine("User not idle long enough, refusing to start."); return 1; }
        if (dry) { Console.WriteLine("Dry run: nothing changed."); return 0; }

        var hwnd = TriggerNative.CreateWindowExW(0, "STATIC", "DevTools trigger (do not touch input)", WS_OVERLAPPEDWINDOW | WS_VISIBLE, 200, 200, 420, 120, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (hwnd == IntPtr.Zero) { Console.WriteLine("CreateWindow failed."); return 1; }
        bool aborted = false;
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; aborted = true; };
        try
        {
            TriggerNative.SetForegroundWindow(hwnd);
            Wait(500, LastInputTick(), ref aborted);
            if (TriggerNative.GetForegroundWindow() != hwnd) { Console.WriteLine("Could not get the foreground (foreground lock), exiting."); return 1; }

            var baseline = LastInputTick();
            if (!Wait(1000, baseline, ref aborted)) return 3;
            var cur = TriggerNative.GetKeyboardLayout(0);
            for (int i = 1; i <= count && !aborted; i++)
            {
                var target = cur == list[0] ? list[1] : list[0];
                TriggerNative.ActivateKeyboardLayout(target, 0);
                cur = TriggerNative.GetKeyboardLayout(0);
                Console.WriteLine($"{i}/{count} -> {Hex(cur)}");
                if (!Wait(interval, baseline, ref aborted)) break;
            }
            return aborted ? 3 : 0;
        }
        finally
        {
            TriggerNative.ActivateKeyboardLayout(orig, 0);
            TriggerNative.DestroyWindow(hwnd);
            Console.WriteLine($"Restored layout {Hex(TriggerNative.GetKeyboardLayout(0))}.");
        }
    }
}
