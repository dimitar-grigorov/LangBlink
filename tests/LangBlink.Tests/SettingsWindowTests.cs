using System.Drawing;
using LangBlink.Settings;
using Windows.Win32.Foundation;

namespace LangBlink.Tests;

public class SettingsWindowTests
{
    [Theory]
    [InlineData(96, 440, 480)]
    [InlineData(120, 550, 600)]
    [InlineData(144, 660, 720)]
    [InlineData(192, 880, 960)]
    public void TheClientAreaScalesWithTheDpi(uint dpi, int width, int height) =>
        Assert.Equal(new Size(width, height), SettingsWindow.ClientSize(dpi));

    [Theory]
    [InlineData(96, 8)]
    [InlineData(144, 12)]
    [InlineData(192, 16)]
    public void TheTabsKeepTheSameMarginOnEverySide(uint dpi, int margin)
    {
        Size client = SettingsWindow.ClientSize(dpi);
        Rectangle tabs = SettingsWindow.TabsBounds(dpi);
        Assert.Equal(new Point(margin, margin), tabs.Location);
        Assert.Equal(client.Width - margin, tabs.Right);
        Assert.Equal(client.Height - margin, tabs.Bottom);
    }

    [Fact]
    public void TheWindowIsCentredInTheWorkArea() =>
        Assert.Equal(new Point(730, 280), SettingsWindow.Centre(Work(0, 0, 1920, 1040), new Size(460, 480)));

    [Fact]
    public void TheWindowIsCentredOnAMonitorLeftOfThePrimary() =>
        Assert.Equal(new Point(-1190, 150), SettingsWindow.Centre(Work(-1920, -100, 0, 880), new Size(460, 480)));

    [Fact]
    public void AWindowLargerThanTheWorkAreaStartsAtItsCorner() =>
        Assert.Equal(new Point(100, 50), SettingsWindow.Centre(Work(100, 50, 500, 350), new Size(460, 480)));

    static RECT Work(int left, int top, int right, int bottom) =>
        new() { left = left, top = top, right = right, bottom = bottom };
}
