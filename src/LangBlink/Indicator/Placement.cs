using System.Drawing;

namespace LangBlink.Indicator;

internal static class Placement
{
    // The bubble's top-left corner: its centre at positionX % of the monitor's width and positionY % of its height,
    // then moved as little as needed to keep all of it on the monitor.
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

    // Halves up, without Math.Round's MidpointRounding (Dpi.Scale says why).
    static int Round(double value) => (int)Math.Floor(value + 0.5);
}
