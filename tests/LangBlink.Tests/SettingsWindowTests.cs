using LangBlink.Platform;
using System.Drawing;
using LangBlink.Settings;
using Windows.Win32.Foundation;
using static Windows.Win32.PInvoke;

namespace LangBlink.Tests;

public class SettingsWindowTests
{
    [Theory]
    [InlineData(96u)]
    [InlineData(144u)]
    [InlineData(192u)]
    public void ThePageAddsTheSamePaddingOnEverySide(uint dpi)
    {
        const int rowsHeight = 100;
        Point rows = SettingsWindow.RowsCorner(Point.Empty, dpi);
        Size page = SettingsWindow.PageSize(rowsHeight, dpi);

        Assert.True(rows.X > 0);
        Assert.Equal(rows.X, rows.Y);
        Assert.Equal(2 * rows.Y, page.Height - Dpi.Scale(rowsHeight, dpi));
        Assert.Equal(2 * rows.X, page.Width - Dpi.Scale(SettingsForm.PageWidth, dpi));
    }

    [Theory]
    [InlineData(96u, 8)]
    [InlineData(144u, 12)]
    [InlineData(192u, 16)]
    public void TheFooterButtonsFitBelowTheTabsWithTheirLabels(uint dpi, int margin)
    {
        var tabs = new Size(Dpi.Scale(436, dpi), 500);
        Rectangle[] buttons = SettingsWindow.ButtonBounds(tabs, margin, dpi, 110, 120);
        Rectangle reset = buttons[0], ok = buttons[1], cancel = buttons[2], preview = buttons[3];

        Assert.Equal(margin, reset.Left);
        Assert.Equal(margin + tabs.Width, cancel.Right);
        Assert.Equal(tabs.Height + 2 * margin, reset.Top);
        Assert.All(buttons, button => Assert.Equal(reset.Top, button.Top));
        Assert.Equal(ok.Size, cancel.Size);
        Assert.True(reset.Width >= Dpi.Scale(110, dpi));
        Assert.True(preview.Width >= Dpi.Scale(120, dpi));
        Assert.True(reset.Right < preview.Left && preview.Right < ok.Left && ok.Right < cancel.Left);
        Size client = SettingsWindow.ClientSize(tabs, margin, dpi);
        Assert.Equal(cancel.Right + margin, client.Width);
        Assert.Equal(cancel.Bottom + margin, client.Height);
    }

    [Fact]
    public void ALongPreviewLabelShrinksToLeaveRoomForOk()
    {
        Rectangle[] buttons = SettingsWindow.ButtonBounds(new Size(436, 500), 8, 96, 40, 400);
        Assert.Equal(buttons[1].Width, buttons[0].Width);
        Assert.Equal(buttons[1].Left - 8, buttons[3].Right);
    }

    // ticked; on the screen before and after (not minimized, not hidden); what the kept preview does
    [Theory]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, true, null)]
    [InlineData(true, false, false, null)]
    [InlineData(false, true, false, null)]
    [InlineData(false, false, true, null)]
    public void AMinimizedOrHiddenWindowTakesTheKeptPreviewAlong(bool ticked, bool before, bool after, bool? show)
    {
        Assert.Equal(show, SettingsWindow.KeptAfter(ticked, before, after));
        Assert.Equal(ticked && after, SettingsWindow.Kept(ticked, after));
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

    // what the window did to the languages it opened with (bg-BG with a text, ru-RU without a flag)
    [Theory]
    [InlineData("text")]
    [InlineData("layout")]
    [InlineData("add")]
    [InlineData("reset")]
    [InlineData("reset all")]
    public void CancelPutsBackEveryLanguageAsItWas(string edit)
    {
        var opened = new Settings.Settings { Languages = [new("bg-BG") { Text = "БГ" }, new("ru-RU") { Flag = FlagChoice.None }] };
        Settings.Settings current = edit switch
        {
            "text" => LanguageSettings.With(opened, "bg-BG", l => l.Text = "Б"),
            "layout" => LanguageSettings.WithLayout(opened, "bg-BG", "00040402", l => l.Text = "фон"),
            "add" => LanguageSettings.With(opened, "de-DE", l => l.Color = 0xFF0000),
            // the buttons of the Languages tab as the window applies them
            "reset" => LanguagesPage.ResetPressed(LanguagesPage.IdReset, BN_CLICKED, "ru-RU")!(opened),
            _ => LanguagesPage.ResetPressed(LanguagesPage.IdResetAll, BN_CLICKED, "ru-RU")!(opened),
        };
        if (edit == "reset all")
            Assert.Empty(current.Languages);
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

    [Theory]
    [InlineData(0, 0, 1920, 1040, 730, 280)]
    [InlineData(-1920, -100, 0, 880, -1190, 150)]
    [InlineData(100, 50, 500, 350, 100, 50)]
    public void CentersTheWindowInTheWorkAreaOrUsesItsCornerIfOversized(int left, int top, int right, int bottom, int x, int y)
    {
        var work = new RECT { left = left, top = top, right = right, bottom = bottom };
        Assert.Equal(new Point(x, y), SettingsWindow.Center(work, new Size(460, 480)));
    }

    [Theory]
    [InlineData(0, 2, false, 1)]
    [InlineData(1, 2, false, 0)]
    [InlineData(0, 3, true, 2)]
    [InlineData(2, 3, false, 0)]
    [InlineData(2, 3, true, 1)]
    public void CtrlTabCyclesInTheRequestedDirection(int tab, int count, bool back, int next) =>
        Assert.Equal(next, SettingsWindow.NextTab(tab, count, back));

    // COLORREFs: red in the low byte
    const uint Black = 0x000000, White = 0xFFFFFF, Yellow = 0x00FFFF, PageGray = 0xF9F9F9, DarkBlue = 0x800000;

    [Theory]
    // the light look of Windows 11: both text colors black on the gray page
    [InlineData(PageGray, Black, Black, Black)]
    // a dark contrast theme: white text on a black page
    [InlineData(Black, White, White, White)]
    // a contrast theme whose page has the button face: the button text is the one made to be read on it
    [InlineData(Black, Black, Yellow, Yellow)]
    [InlineData(White, DarkBlue, White, DarkBlue)]
    // When the window text has better contrast, it wins over the button text.
    [InlineData(0x808080, Black, White, Black)]
    public void TextOnAPageIsTheSystemTextColorThatStandsOutMore(uint page, uint windowText, uint buttonText, uint text) =>
        Assert.Equal(text, SettingsWindow.TextOn(page, windowText, buttonText));
}
