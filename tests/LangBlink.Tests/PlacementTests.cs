using System.Drawing;
using LangBlink.Indicator;
using LangBlink.Platform;
using LangBlink.Settings;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace LangBlink.Tests;

// A 100x40 bubble on a 1920x1080 monitor unless a test says otherwise.
public class PlacementTests
{
    static Anchor Monitor(int left, int top, int width = 1920, int height = 1080) =>
        new(new RECT { left = left, top = top, right = left + width, bottom = top + height }, 96);

    [Fact]
    public void PutsTheCenterAtThePosition() =>
        Assert.Equal(new Point(910, 520), Placement.Place(Monitor(0, 0), 100, 40, 50, 50));

    [Fact]
    public void TheDefaultIsCenteredAt70PercentOfTheHeight() =>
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
    public void ABubbleOnASecondMonitorIsPlacedOnIt()
    {
        // a 150% monitor right of the 100% primary, with the 100x40 bubble at that DPI
        var second = new Anchor(new RECT { left = 1920, top = -200, right = 1920 + 2560, bottom = -200 + 1440 }, 144);
        Point at = Placement.Place(second, 150, 60, 50, 70);
        // the same place in percent of that monitor
        Assert.Equal(new Point(1920 + 1280 - 75, -200 + 1008 - 30), at);
    }

    [Fact]
    public void ABubbleLargerThanTheMonitorKeepsItsTopLeftCornerOnIt() =>
        Assert.Equal(new Point(0, 0), Placement.Place(Monitor(0, 0, 80, 30), 100, 40, 50, 50));

    static RECT Box(int left, int top, int right, int bottom) => new() { left = left, top = top, right = right, bottom = bottom };

    // Handle 1 the primary at 100 %, 2 a 150 % monitor right of it and higher up, 3 a 125 % one on the left.
    static readonly Anchor[] Three =
    [
        new(Box(0, 0, 1920, 1080), 96, (HMONITOR)(nint)1, primary: true),
        new(Box(1920, -200, 4480, 1240), 144, (HMONITOR)(nint)2),
        new(Box(-1280, 0, 0, 1024), 120, (HMONITOR)(nint)3),
    ];

    // choice: the setting ShowOn
    static int[] TargetHandles(Anchor[] monitors, int choice, int active, int pointer) =>
        Array.ConvertAll(Placement.Targets(monitors, new Settings.Settings { ShowOn = choice }.Monitor,
            (HMONITOR)(nint)active, (HMONITOR)(nint)pointer), m => (int)(nint)m.Handle);

    // the monitors of the window in front and of the pointer, 0 for none; 9 a monitor that is gone
    [Theory]
    [InlineData(ShowOnChoice.ActiveWindow, 2, 3, new[] { 2 })]
    // no window in front, as on the lock screen
    [InlineData(ShowOnChoice.ActiveWindow, 0, 3, new[] { 1 })]
    // the window's monitor was removed between the change and the show
    [InlineData(ShowOnChoice.ActiveWindow, 9, 3, new[] { 1 })]
    // the pointer on a secondary monitor, the window in front on the other one
    [InlineData(ShowOnChoice.Pointer, 2, 3, new[] { 3 })]
    [InlineData(ShowOnChoice.Pointer, 2, 0, new[] { 1 })]
    [InlineData(ShowOnChoice.Pointer, 2, 9, new[] { 1 })]
    [InlineData(ShowOnChoice.Primary, 2, 3, new[] { 1 })]
    [InlineData(ShowOnChoice.Primary, 0, 0, new[] { 1 })]
    [InlineData(ShowOnChoice.All, 2, 3, new[] { 1, 2, 3 })]
    [InlineData(ShowOnChoice.All, 0, 0, new[] { 1, 2, 3 })]
    public void EachChoiceNamesItsMonitors(int choice, int active, int pointer, int[] handles) =>
        Assert.Equal(handles, TargetHandles(Three, choice, active, pointer));

    [Theory]
    [InlineData(ShowOnChoice.ActiveWindow)]
    [InlineData(ShowOnChoice.Pointer)]
    [InlineData(ShowOnChoice.Primary)]
    [InlineData(ShowOnChoice.All)]
    public void ARemovedMonitorIsNeverATarget(int choice)
    {
        // monitor 2 went away after it was asked for: the list read at the show no longer has it
        Anchor[] left = [Three[0], Three[2]];
        Assert.DoesNotContain(2, TargetHandles(left, choice, 2, 2));
        Assert.Empty(TargetHandles([], choice, 2, 2));
    }

    [Fact]
    public void WithoutAPrimaryInTheListTheFirstMonitorStandsIn() =>
        Assert.Equal([3], TargetHandles([Three[2], Three[1]], ShowOnChoice.Primary, 0, 0));

    [Fact]
    public void AllMonitorsGetTheSamePlaceAtTheirOwnDpi()
    {
        foreach (Anchor monitor in Placement.Targets(Three, BubbleMonitor.All, default, default))
        {
            // the 100x40 bubble at the monitor's DPI
            int width = Dpi.Scale(100, monitor.Dpi), height = Dpi.Scale(40, monitor.Dpi);
            Point at = Placement.Place(monitor, width, height, 50, 70);
            RECT m = monitor.Monitor;
            Assert.Equal(m.left + (m.right - m.left) / 2, at.X + width / 2, tolerance: 1);
            Assert.Equal(m.top + (m.bottom - m.top) * 7 / 10, at.Y + height / 2, tolerance: 1);
        }
        Assert.Equal([96u, 144u, 120u], Array.ConvertAll(Placement.Targets(Three, BubbleMonitor.All, default, default), m => m.Dpi));
    }

    // The kept preview: the settings window's rectangle; where the 100x40 bubble goes with a gap of 12.
    [Theory]
    // centered window: right of it, centered on its height
    [InlineData(700, 300, 1200, 800, 1212, 530)]
    // no room on the right: left of it
    [InlineData(1400, 300, 1900, 800, 1288, 530)]
    // as wide as the monitor but for 100: below it, centered on its width
    [InlineData(50, 100, 1870, 800, 910, 812)]
    // no room below either: above it
    [InlineData(50, 100, 1870, 1070, 910, 48)]
    // a window over all of the monitor: the right edge, centered on the window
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
