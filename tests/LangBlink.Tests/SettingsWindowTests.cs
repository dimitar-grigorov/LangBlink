using System.Drawing;
using LangBlink.Settings;
using Windows.Win32.Foundation;

namespace LangBlink.Tests;

public class SettingsWindowTests
{
    [Theory]
    [InlineData(96, 426, 124, 12)]
    [InlineData(120, 533, 155, 15)]
    [InlineData(144, 639, 186, 18)]
    [InlineData(192, 852, 248, 24)]
    public void APageIsItsRowsWithTheSamePaddingOnEverySide(uint dpi, int width, int height, int padding)
    {
        Assert.Equal(new Size(width, height), SettingsWindow.PageSize(100, dpi));
        Assert.Equal(new Point(10 + padding, 30 + padding), SettingsWindow.RowsCorner(new Point(10, 30), dpi));
    }

    [Theory]
    [InlineData(96, 8, 160, 75, 23)]
    [InlineData(144, 12, 240, 113, 35)]
    [InlineData(192, 16, 320, 150, 46)]
    public void ResetSitsLeftAndOkAndCancelRightBelowTheTabs(uint dpi, int margin, int resetWidth, int width, int height)
    {
        var tabs = new Size(400, 500);
        Assert.Equal(margin, SettingsWindow.TabsTop(0, dpi));
        Rectangle[] buttons = SettingsWindow.ButtonBounds(tabs, margin, dpi);
        int y = margin + 500 + margin;
        Assert.Equal(new Rectangle(margin, y, resetWidth, height), buttons[0]);
        Assert.Equal(new Rectangle(margin + 400 - width, y, width, height), buttons[2]);
        Assert.Equal(new Rectangle(margin + 400 - width - margin - width, y, width, height), buttons[1]);
        Assert.Equal(new Size(400 + 2 * margin, y + height + margin), SettingsWindow.ClientSize(tabs, margin, dpi));
    }

    [Theory]
    [InlineData(96, 8)]
    [InlineData(144, 12)]
    public void TheWelcomePushesTheTabsDownAndMakesTheWindowTaller(uint dpi, int margin)
    {
        var tabs = new Size(400, 500);
        int top = SettingsWindow.TabsTop(120, dpi);
        Assert.Equal(margin + 120 + margin, top);
        Assert.All(SettingsWindow.ButtonBounds(tabs, top, dpi), b => Assert.Equal(margin + 120 + margin + 500 + margin, b.Y));
        Assert.Equal(SettingsWindow.ClientSize(tabs, margin, dpi).Height + 120 + margin,
            SettingsWindow.ClientSize(tabs, top, dpi).Height);
    }

    [Theory]
    [InlineData(96, 8, 250, 75, 23)]
    [InlineData(144, 12, 375, 113, 35)]
    public void TheWelcomeIsItsTextAndTheButtonsAtTheRightUnderIt(uint dpi, int gap, int taskbarWidth, int okWidth,
        int height)
    {
        Rectangle[] boxes = WelcomeBar.Place(new Point(8, 8), 400, 60, dpi);
        Assert.Equal(new Rectangle(8, 8, 400, 60), boxes[0]);
        int y = boxes[0].Bottom + gap;
        Assert.Equal(new Rectangle(408 - okWidth, y, okWidth, height), boxes[2]);
        Assert.Equal(new Rectangle(408 - okWidth - gap - taskbarWidth, y, taskbarWidth, height), boxes[1]);
    }

    [Fact]
    public void CancelPutsBackEverySettingFromWhenTheWindowOpened()
    {
        var opened = new Settings.Settings { Opacity = 40, Autostart = 1 };
        var current = new Settings.Settings { Opacity = 70, Autostart = 0, Theme = ThemeChoice.Light, DurationMs = 2000 };
        Settings.Settings back = SettingsWindow.Restore(opened, current)!;
        Assert.NotSame(opened, back);
        Assert.Equal("", Schema.Changes(opened, back));
        // autostart too, which App then writes back to the Run value
        Assert.Equal("DurationMs 2000 -> 800, Theme 1 -> 0, Opacity 70 -> 40, Start with Windows 0 -> 1",
            Schema.Changes(current, back));
    }

    // what the window did to the languages it opened with (bg-BG with a text, ru-RU hidden)
    [Theory]
    [InlineData("text")]
    [InlineData("add")]
    [InlineData("reset")]
    [InlineData("reset all")]
    public void CancelPutsBackEveryLanguageAsItWas(string edit)
    {
        var opened = new Settings.Settings { Languages = [new("bg-BG") { Text = "БГ" }, new("ru-RU") { Hide = 1 }] };
        Settings.Settings current = edit switch
        {
            "text" => LanguageSettings.With(opened, "bg-BG", l => l.Text = "Б"),
            "add" => LanguageSettings.With(opened, "de-DE", l => l.Colour = 0xFF0000),
            "reset" => LanguageSettings.Without(opened, "ru-RU"),
            _ => Schema.Reset(opened),
        };
        Assert.NotEqual("", Schema.Changes(opened, current));
        Settings.Settings back = SettingsWindow.Restore(opened, current)!;
        Assert.Equal("", Schema.Changes(opened, back));
        Assert.Equal(["bg-BG", "ru-RU"], back.Languages.Select(l => l.Tag));
        // a copy, so a later edit cannot reach the settings the window opened with
        Assert.NotSame(opened.Languages[0], back.Languages[0]);
        Assert.Equal("БГ", opened.Languages[0].Text);
    }

    [Fact]
    public void CancelWithNothingChangedPutsNothingBack()
    {
        var opened = new Settings.Settings { Opacity = 40 };
        Assert.Null(SettingsWindow.Restore(opened, opened.Copy()));
        Assert.Null(SettingsWindow.Restore(opened, opened));
    }

    [Fact]
    public void ACopyOfTheSettingsSharesNothingWithTheOriginal()
    {
        // MemberwiseClone is a full copy of the values; the languages are the one reference, copied one by one
        Assert.All(typeof(Settings.Settings).GetFields(System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance),
            f => Assert.True(f.FieldType.IsValueType || f.FieldType == typeof(LanguageSettings[]), f.Name));
        Assert.All(typeof(LanguageSettings).GetFields(System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance),
            f => Assert.True(f.FieldType.IsValueType || f.FieldType == typeof(string), f.Name));
        var settings = new Settings.Settings { Opacity = 40, Languages = [new("bg-BG") { Hide = 1 }] };
        Settings.Settings copy = settings.Copy();
        copy.Opacity = 10;
        copy.Languages[0].Hide = 0;
        Assert.Equal(40, settings.Opacity);
        Assert.Equal(1, settings.Languages[0].Hide);
        // Cancel after a change of a language only puts the language back
        Assert.Equal(1, SettingsWindow.Restore(settings, copy)!.Languages[0].Hide);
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
    public void CtrlTabGoesRoundTwoTabs(int tab, bool back, int next) =>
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
