using System.Drawing;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace LangBlink.Indicator;

internal static class Placement
{
    // From the monitors there are now: every one, or the one the choice names; the primary one when that is not in the
    // list, as with no window in front or a monitor removed since it was asked for. active and pointer are the
    // monitors of the window in front and of the pointer, default when there is none.
    public static Anchor[] Targets(Anchor[] monitors, BubbleMonitor choice, HMONITOR active, HMONITOR pointer)
    {
        if (choice == BubbleMonitor.All)
            return monitors;
        HMONITOR wanted = choice switch
        {
            BubbleMonitor.ActiveWindow => active,
            BubbleMonitor.Pointer => pointer,
            _ => default,
        };
        Anchor? primary = null;
        foreach (Anchor monitor in monitors)
        {
            if (!wanted.IsNull && monitor.Handle == wanted)
                return [monitor];
            if (monitor.Primary)
                primary ??= monitor;
        }
        return primary is not null ? [primary] : monitors.Length > 0 ? [monitors[0]] : [];
    }

    // The center at the position in percent, then moved as little as needed to keep all of it on the monitor.
    public static Point Place(Anchor anchor, int width, int height, int positionX, int positionY)
    {
        var m = anchor.Monitor;
        // rounded relative to the monitor, so that every monitor gives the same offsets
        int x = m.left + Round((m.right - m.left) * positionX / 100.0 - width / 2.0);
        int y = m.top + Round((m.bottom - m.top) * positionY / 100.0 - height / 2.0);
        // a bubble larger than the monitor keeps its top-left corner on it
        x = Math.Max(m.left, Math.Min(x, m.right - width));
        y = Math.Max(m.top, Math.Min(y, m.bottom - height));
        return new Point(x, y);
    }

    // Beside a window, never over it while there is room: right of it, else left, below, above, each centered on the
    // window and kept on the monitor; with no room anywhere, at the monitor's right edge.
    public static Point Beside(RECT window, RECT monitor, int width, int height, int gap)
    {
        int middleY = Math.Clamp((window.top + window.bottom - height) / 2, monitor.top, Math.Max(monitor.top, monitor.bottom - height));
        int middleX = Math.Clamp((window.left + window.right - width) / 2, monitor.left, Math.Max(monitor.left, monitor.right - width));
        if (window.right + gap + width <= monitor.right)
            return new Point(window.right + gap, middleY);
        if (window.left - gap - width >= monitor.left)
            return new Point(window.left - gap - width, middleY);
        if (window.bottom + gap + height <= monitor.bottom)
            return new Point(middleX, window.bottom + gap);
        if (window.top - gap - height >= monitor.top)
            return new Point(middleX, window.top - gap - height);
        return new Point(Math.Max(monitor.left, monitor.right - width), middleY);
    }

    // Halves up, without Math.Round's MidpointRounding (Dpi.Scale says why).
    static int Round(double value) => (int)Math.Floor(value + 0.5);
}
