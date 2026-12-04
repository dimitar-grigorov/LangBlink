using Windows.Win32.Foundation;

namespace LangBlink.Indicator;

// Where a bubble goes: a monitor. The caret module adds a caret rectangle (ARCHITECTURE.md, seams for later features).
internal sealed class Anchor(RECT monitor, uint dpi)
{
    // The whole monitor in physical pixels, the taskbar included, as GNOME places its bubble.
    public RECT Monitor => monitor;

    // The monitor's effective DPI, which the bubble is drawn at.
    public uint Dpi => dpi;
}
