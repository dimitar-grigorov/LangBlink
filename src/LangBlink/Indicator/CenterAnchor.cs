using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using LangBlink.Layouts;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using static Windows.Win32.PInvoke;

namespace LangBlink.Indicator;

// Answers at once on the UI thread; the caret module's anchor will answer later, from its own thread.
internal sealed unsafe class CenterAnchor
{
    // reply is not called at all when no monitor can be read. window: the settings window, whose monitor a preview
    // goes to whatever the choice.
    public void Request(LayoutChange change, BubbleMonitor choice, Action<Anchor[]> reply, HWND window = default)
    {
        if (!window.IsNull)
            choice = BubbleMonitor.ActiveWindow;
        HMONITOR active = choice == BubbleMonitor.ActiveWindow
            ? MonitorFromWindow(window.IsNull ? GetForegroundWindow() : window, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONULL)
            : default;
        // fails on another desktop, such as the lock screen
        HMONITOR pointer = choice == BubbleMonitor.Pointer && GetCursorPos(out Point at)
            ? MonitorFromPoint(at, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONULL)
            : default;
        Anchor[] targets = Placement.Targets(Monitors(), choice, active, pointer);
        if (targets.Length == 0)
        {
            Log.Line($"no bubble for {change.Current.Code}: no monitor could be read");
            return;
        }
        reply(targets);
    }

    static Anchor[] Monitors()
    {
        var monitors = new List<Anchor>();
        GCHandle list = GCHandle.Alloc(monitors);
        EnumDisplayMonitors(default, null, &Add, (LPARAM)GCHandle.ToIntPtr(list));
        list.Free();
        return monitors.ToArray();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static BOOL Add(HMONITOR monitor, HDC dc, RECT* bounds, LPARAM list)
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (GetMonitorInfo(monitor, ref info))
            ((List<Anchor>)GCHandle.FromIntPtr(list.Value).Target!).Add(new Anchor(info.rcMonitor, Dpi.ForMonitor(monitor),
                monitor, (info.dwFlags & MONITORINFOF_PRIMARY) != 0));
        return true;
    }
}
