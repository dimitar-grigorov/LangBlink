using System.Drawing;
using LangBlink.Indicator;
using LangBlink.Settings;
using Windows.Win32.Foundation;

namespace LangBlink.Tests;

// A 100x40 bubble on a 1920x1080 monitor unless a test says otherwise.
public class PlacementTests
{
    static Anchor Monitor(int left, int top, int width = 1920, int height = 1080) =>
        new(new RECT { left = left, top = top, right = left + width, bottom = top + height }, 96);

    [Fact]
    public void PutsTheCentreAtThePosition() =>
        Assert.Equal(new Point(910, 520), Placement.Place(Monitor(0, 0), 100, 40, 50, 50));

    [Fact]
    public void TheDefaultIsCentredAt70PercentOfTheHeight() =>
        Assert.Equal(new Point(910, 736),
            Placement.Place(Monitor(0, 0), 100, 40, new Settings.Settings().PositionX, new Settings.Settings().PositionY));

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(100, 100, 1820, 1040)]
    [InlineData(1, 99, 0, 1040)]
    public void KeepsTheBubbleOnTheMonitor(int positionX, int positionY, int x, int y) =>
        Assert.Equal(new Point(x, y), Placement.Place(Monitor(0, 0), 100, 40, positionX, positionY));

    [Fact]
    public void WorksOnAMonitorWithNegativeCoordinates()
    {
        // left of the primary monitor and higher up
        Anchor monitor = Monitor(-1920, -300);
        Assert.Equal(new Point(-1010, 436), Placement.Place(monitor, 100, 40, 50, 70));
        Assert.Equal(new Point(-1920, -300), Placement.Place(monitor, 100, 40, 0, 0));
        Assert.Equal(new Point(-100, 740), Placement.Place(monitor, 100, 40, 100, 100));
    }

    [Fact]
    public void RoundsAHalfPixelTheSameOnEveryMonitor()
    {
        // 960 - 50.5 = 909.5
        Assert.Equal(910, Placement.Place(Monitor(0, 0), 101, 40, 50, 50).X);
        Assert.Equal(-1920 + 910, Placement.Place(Monitor(-1920, 0), 101, 40, 50, 50).X);
    }

    [Fact]
    public void ABubbleOnASecondMonitorIsDrawnAtItsDpiAndPlacedOnIt()
    {
        // a 150% monitor right of the 100% primary, and the same bubble on the primary
        var second = new Anchor(new RECT { left = 1920, top = -200, right = 1920 + 2560, bottom = -200 + 1440 }, 144);
        BubbleStyle style = new Settings.Settings().Style(windowsLight: false);
        using BubbleImage there = BubbleRenderer.Render("BG", "BG", style, second.Dpi)!,
            here = BubbleRenderer.Render("BG", "BG", style, 96)!;
        Assert.InRange(there.Width, here.Width * 3 / 2 - 3, here.Width * 3 / 2 + 3);
        Point at = Placement.Place(second, there.Width, there.Height, style.PositionX, style.PositionY);
        // the same place in percent of that monitor
        Assert.Equal(1920 + 1280 - there.Width / 2, at.X, tolerance: 1);
        Assert.Equal(-200 + 1008 - there.Height / 2, at.Y, tolerance: 1);
    }

    [Fact]
    public void ABubbleLargerThanTheMonitorKeepsItsTopLeftCornerOnIt() =>
        Assert.Equal(new Point(0, 0), Placement.Place(Monitor(0, 0, 80, 30), 100, 40, 50, 50));

    static RECT Box(int left, int top, int right, int bottom) => new() { left = left, top = top, right = right, bottom = bottom };

    // The kept preview: the settings window's rectangle; where the 100x40 bubble goes with a gap of 12.
    [Theory]
    // centred window: right of it, centred on its height
    [InlineData(700, 300, 1200, 800, 1212, 530)]
    // no room on the right: left of it
    [InlineData(1400, 300, 1900, 800, 1288, 530)]
    // as wide as the monitor but for 100: below it, centred on its width
    [InlineData(50, 100, 1870, 800, 910, 812)]
    // no room below either: above it
    [InlineData(50, 100, 1870, 1070, 910, 48)]
    // a window over all of the monitor: the right edge, centred on the window
    [InlineData(0, 0, 1920, 1080, 1820, 520)]
    // a window running off the top: kept on the monitor
    [InlineData(700, -500, 1200, 10, 1212, 0)]
    public void AKeptPreviewSitsBesideTheSettingsWindow(int left, int top, int right, int bottom, int x, int y) =>
        Assert.Equal(new Point(x, y), Placement.Beside(Box(left, top, right, bottom), Box(0, 0, 1920, 1080), 100, 40, 12));

    [Fact]
    public void AKeptPreviewNeverCoversTheWindowWhileThereIsRoom()
    {
        RECT monitor = Box(-1920, 0, 0, 1080), window = Box(-1500, 200, -1000, 900);
        Point at = Placement.Beside(window, monitor, 100, 40, 12);
        Assert.True(at.X >= window.right || at.X + 100 <= window.left || at.Y >= window.bottom || at.Y + 40 <= window.top);
        Assert.InRange(at.X, monitor.left, monitor.right - 100);
    }
}
