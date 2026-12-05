using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Platform;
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
        BubbleStyle style = s.Style(windowsLight);
        Assert.Equal(light ? BubbleStyle.LightBackground : BubbleStyle.DarkBackground, style.Background);
        Assert.Equal(light ? BubbleStyle.LightText : BubbleStyle.DarkText, style.Text);
        Assert.Equal(BubbleStyle.GnomeBorderOpacity, style.BorderOpacity);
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

    // theme, opacity, border width: a contrast theme overrides all three
    [Theory]
    [InlineData(ThemeChoice.Dark, 85, 0)]
    [InlineData(ThemeChoice.Light, 25, 4)]
    [InlineData(ThemeChoice.MatchWindows, 0, 2)]
    public void AContrastThemeGivesTheSystemColoursOpaqueWithABorder(int theme, int opacity, int borderWidth)
    {
        var s = new Settings.Settings { Theme = theme, Opacity = opacity, BorderWidth = borderWidth, TextSize = 30 };
        BubbleStyle style = s.Style(windowsLight: true, new ContrastColours(0x000000, 0xFFFF00));
        Assert.Equal(0x000000u, style.Background);
        Assert.Equal(0xFFFF00u, style.Text);
        Assert.Equal(100, style.Opacity);
        Assert.Equal(1, style.BorderWidth);
        Assert.Equal(100, style.BorderOpacity);
        // the rest still follows the settings
        Assert.Equal(30, style.TextSize);
    }

    // what changed: Autostart, DiagnosticLog, TrayStyle, Opacity; whether this run has autostart; then what to do
    [Theory]
    [InlineData(0, 0, 0, 0, true, false, false, false, false)]
    [InlineData(0, 0, 0, 1, true, false, false, false, false)]
    [InlineData(1, 0, 0, 0, true, true, false, false, false)]
    [InlineData(1, 0, 0, 0, false, false, true, false, false)]
    [InlineData(0, 1, 0, 0, true, false, false, true, false)]
    [InlineData(0, 0, 1, 0, false, false, false, false, true)]
    [InlineData(1, 1, 1, 1, true, true, false, true, true)]
    [InlineData(1, 1, 1, 1, false, false, true, true, true)]
    public void ASettingsChangeSaysWhatToDo(int autostartChanged, int logChanged, int trayChanged, int opacityChanged,
        bool autostart, bool setAutostart, bool putBackAutostart, bool switchLog, bool restyleTray)
    {
        var before = new Settings.Settings();
        Settings.Settings next = before.Copy();
        next.Autostart ^= autostartChanged;
        next.DiagnosticLog ^= logChanged;
        next.TrayStyle = trayChanged != 0 ? TrayChoice.Hidden : before.TrayStyle;
        next.Opacity -= 5 * opacityChanged;
        SettingsEffects effects = SettingsEffects.Of(before, next, autostart);
        Assert.Equal(setAutostart, effects.SetAutostart);
        Assert.Equal(putBackAutostart, effects.PutBackAutostart);
        Assert.Equal(switchLog, effects.SwitchLog);
        Assert.Equal(restyleTray, effects.RestyleTray);
    }
}
