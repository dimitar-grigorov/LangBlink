using System.Drawing;
using LangBlink.Settings;
using Windows.Win32.Foundation;

namespace LangBlink.Tests;

public class SettingsWindowTests
{
    [Theory]
    [InlineData(96, 396, 124, 12)]
    [InlineData(120, 495, 155, 15)]
    [InlineData(144, 594, 186, 18)]
    [InlineData(192, 792, 248, 24)]
    public void APageIsItsRowsWithTheSamePaddingOnEverySide(uint dpi, int width, int height, int padding)
    {
        Assert.Equal(new Size(width, height), SettingsWindow.PageSize(100, dpi));
        Assert.Equal(new Point(10 + padding, 30 + padding), SettingsWindow.RowsCorner(new Point(10, 30), dpi));
    }

    [Theory]
    [InlineData(96, 8, 160, 23)]
    [InlineData(144, 12, 240, 35)]
    [InlineData(192, 16, 320, 46)]
    public void TheButtonSitsBelowTheTabsWithTheSameMarginAround(uint dpi, int margin, int width, int height)
    {
        var tabs = new Size(400, 500);
        Rectangle button = SettingsWindow.ResetBounds(tabs, dpi);
        Assert.Equal(new Rectangle(margin, margin + 500 + margin, width, height), button);
        Assert.Equal(new Size(400 + 2 * margin, button.Bottom + margin), SettingsWindow.ClientSize(tabs, dpi));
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

    [Theory]
    [InlineData(0, false, 1)]
    [InlineData(1, false, 0)]
    [InlineData(0, true, 1)]
    [InlineData(1, true, 0)]
    public void CtrlTabGoesRoundTheTwoTabs(int tab, bool back, int next) =>
        Assert.Equal(next, SettingsWindow.NextTab(tab, 2, back));

    [Fact]
    public void WithMoreTabsBackIsTheOneBefore()
    {
        Assert.Equal(2, SettingsWindow.NextTab(0, 3, back: true));
        Assert.Equal(0, SettingsWindow.NextTab(2, 3, back: false));
        Assert.Equal(1, SettingsWindow.NextTab(2, 3, back: true));
    }

    // COLORREFs: red in the low byte
    const uint Black = 0x000000, White = 0xFFFFFF, Yellow = 0x00FFFF, PageGrey = 0xF9F9F9, DarkBlue = 0x800000;

    [Theory]
    // the light look of Windows 11: both text colours black on the grey page
    [InlineData(PageGrey, Black, Black, Black)]
    // a dark contrast theme: white text on a black page
    [InlineData(Black, White, White, White)]
    // a contrast theme whose page has the button face: the button text is the one made to be read on it
    [InlineData(Black, Black, Yellow, Yellow)]
    [InlineData(White, DarkBlue, White, DarkBlue)]
    // equally far: the window text
    [InlineData(0x808080, Black, Black, Black)]
    public void TextOnAPageIsTheSystemTextColourThatStandsOutMore(uint page, uint windowText, uint buttonText, uint text) =>
        Assert.Equal(text, SettingsWindow.TextOn(page, windowText, buttonText));
}
