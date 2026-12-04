using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Settings;

namespace LangBlink.Tests;

public class SettingsRulesTests
{
    const int Switched = (int)ChangeReason.Switched, WindowChanged = (int)ChangeReason.WindowChanged,
        Preview = (int)ChangeReason.Preview;

    // indicator, reason, ShowOnWindowChange, full screen, HideInFullScreen
    [Theory]
    // the user's switch
    [InlineData(IndicatorChoice.Centre, Switched, 1, false, 1, true)]
    [InlineData(IndicatorChoice.Centre, Switched, 0, false, 1, true)]
    // the indicator is off
    [InlineData(IndicatorChoice.Never, Switched, 1, false, 1, false)]
    [InlineData(IndicatorChoice.Never, WindowChanged, 1, false, 1, false)]
    // another window with another layout came to the front
    [InlineData(IndicatorChoice.Centre, WindowChanged, 1, false, 1, true)]
    [InlineData(IndicatorChoice.Centre, WindowChanged, 0, false, 1, false)]
    // a game or a presentation
    [InlineData(IndicatorChoice.Centre, Switched, 1, true, 1, false)]
    [InlineData(IndicatorChoice.Centre, Switched, 1, true, 0, true)]
    [InlineData(IndicatorChoice.Centre, WindowChanged, 1, true, 1, false)]
    [InlineData(IndicatorChoice.Centre, WindowChanged, 1, true, 0, true)]
    [InlineData(IndicatorChoice.Centre, WindowChanged, 0, true, 0, false)]
    // a preview, always
    [InlineData(IndicatorChoice.Centre, Preview, 1, false, 1, true)]
    [InlineData(IndicatorChoice.Never, Preview, 1, false, 1, true)]
    [InlineData(IndicatorChoice.Centre, Preview, 0, false, 1, true)]
    [InlineData(IndicatorChoice.Centre, Preview, 1, true, 1, true)]
    [InlineData(IndicatorChoice.Never, Preview, 0, true, 1, true)]
    public void AChangeShowsTheBubble(int indicator, int reason, int showOnWindowChange, bool fullScreen,
        int hideInFullScreen, bool shows)
    {
        var s = new Settings.Settings
        {
            Indicator = indicator, ShowOnWindowChange = showOnWindowChange, HideInFullScreen = hideInFullScreen,
        };
        Assert.Equal(shows, s.ShowsBubble((ChangeReason)reason, fullScreen));
        Assert.Equal(shows, s.HiddenBecause((ChangeReason)reason, fullScreen) is null);
    }

    [Fact]
    public void AHiddenBubbleNamesItsSetting()
    {
        var s = new Settings.Settings { ShowOnWindowChange = 0 };
        Assert.Contains("ShowOnWindowChange", s.HiddenBecause(ChangeReason.WindowChanged, fullScreen: true));
        Assert.Contains("HideInFullScreen", s.HiddenBecause(ChangeReason.Switched, fullScreen: true));
        s.Indicator = IndicatorChoice.Never;
        Assert.Contains("Indicator", s.HiddenBecause(ChangeReason.Switched, fullScreen: true));
    }

    [Fact]
    public void ACopyChangesAlone()
    {
        var s = new Settings.Settings { Opacity = 25 };
        Settings.Settings copy = s.Copy();
        copy.Indicator = IndicatorChoice.Never;
        Assert.Equal(25, copy.Opacity);
        Assert.Equal(IndicatorChoice.Centre, s.Indicator);
        Assert.Equal("Indicator 0 -> 3", Schema.Changes(s, copy));
    }

    [Fact]
    public void ChangesNameEachValueThatDiffers()
    {
        var s = new Settings.Settings();
        Assert.Equal("", Schema.Changes(s, s.Copy()));
        Assert.Equal($"Opacity 85 -> 25, {Strings.LabelAutostart} 0 -> 1",
            Schema.Changes(s, new Settings.Settings { Opacity = 25, Autostart = 1 }));
    }

    // theme, the Windows app mode is light
    [Theory]
    [InlineData(ThemeChoice.Dark, false, false)]
    [InlineData(ThemeChoice.Dark, true, false)]
    [InlineData(ThemeChoice.Light, false, true)]
    [InlineData(ThemeChoice.Light, true, true)]
    [InlineData(ThemeChoice.MatchWindows, false, false)]
    [InlineData(ThemeChoice.MatchWindows, true, true)]
    public void TheThemePicksTheColours(int theme, bool windowsLight, bool light)
    {
        var s = new Settings.Settings { Theme = theme };
        Assert.Equal(light, s.LightColours(windowsLight));
        BubbleStyle style = s.Style(windowsLight), expected = light ? BubbleStyle.Light : BubbleStyle.Dark;
        Assert.Equal(expected.Background, style.Background);
        Assert.Equal(expected.Text, style.Text);
    }

    [Fact]
    public void TheStyleCarriesTheSettings()
    {
        BubbleStyle style = new Settings.Settings
        {
            Opacity = 25, TextSize = 30, BorderWidth = 2, PositionX = 10, PositionY = 90, DurationMs = 1500,
            FadeOutMs = 0, FlagSize = 24,
        }.Style(windowsLight: false);
        Assert.Equal(25, style.Opacity);
        Assert.Equal(30, style.TextSize);
        Assert.Equal(2, style.BorderWidth);
        Assert.Equal(10, style.PositionX);
        Assert.Equal(90, style.PositionY);
        Assert.Equal(1500u, style.DurationMs);
        Assert.Equal(0u, style.FadeOutMs);
        Assert.Equal(24, style.FlagSize);
    }

    [Fact]
    public void TheStyleShowsWhatTheContentSettingPicks()
    {
        static BubbleContent Shown(int content) => new Settings.Settings { Content = content }.Style(windowsLight: false).Content;
        Assert.Equal(BubbleContent.FlagAndCode, Shown(ContentChoice.FlagAndCode));
        Assert.Equal(BubbleContent.CodeOnly, Shown(ContentChoice.CodeOnly));
        Assert.Equal(BubbleContent.FlagOnly, Shown(ContentChoice.FlagOnly));
    }
}
