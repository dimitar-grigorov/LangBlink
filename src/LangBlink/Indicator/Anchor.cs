using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace LangBlink.Indicator;

// Which monitors a bubble goes to. A preview goes to the settings window's monitor whatever the choice.
internal enum BubbleMonitor
{
    ActiveWindow,
    Pointer,
    Primary,
    All,
}

// Where a bubble goes: a monitor. The caret module adds a caret rectangle (ARCHITECTURE.md, seams for later features).
internal sealed class Anchor(RECT monitor, uint dpi, HMONITOR handle = default, bool primary = false)
{
    // The whole monitor in physical pixels, the taskbar included, as GNOME places its bubble.
    public RECT Monitor => monitor;

    // The monitor's effective DPI, which the bubble is drawn at.
    public uint Dpi => dpi;

    public HMONITOR Handle => handle;

    public bool Primary => primary;
}
