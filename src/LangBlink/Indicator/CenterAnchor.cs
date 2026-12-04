using LangBlink.Layouts;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using static Windows.Win32.PInvoke;

namespace LangBlink.Indicator;

// Anchors the bubble to the monitor that holds the window in front, the primary one when no window is, or to the
// monitor of a window the caller names. It answers at
// once on the UI thread; the caret module's anchor will answer later, from its own thread.
internal sealed unsafe class CenterAnchor
{
    // Calls reply with the anchor, or not at all when the monitor cannot be read.
    public void Request(LayoutChange change, Action<Anchor> reply, HWND window = default)
    {
        HMONITOR monitor = MonitorFromWindow(window.IsNull ? GetForegroundWindow() : window,
            MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!GetMonitorInfo(monitor, ref info))
        {
            Log.Line($"no bubble for {change.Current.Code}: the monitor could not be read");
            return;
        }
        reply(new Anchor(info.rcMonitor, Dpi.ForMonitor(monitor)));
    }
}
