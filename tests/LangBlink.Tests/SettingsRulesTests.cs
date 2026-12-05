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
        Assert.Equal(shows, s.HiddenBecause((ChangeReason)reason, fullScreen, "en-US") is null);
    }

    // reason, Hide of the language that came up
    [Theory]
    [InlineData(Switched, 1, false)]
    [InlineData(WindowChanged, 1, false)]
    [InlineData(Switched, 0, true)]
    // the settings window shows the look of a hidden language too
    [InlineData(Preview, 1, true)]
    public void AHiddenLanguageShowsNoBubble(int reason, int hide, bool shows)
    {
        var s = new Settings.Settings { Languages = [new("ru-RU") { Hide = hide }] };
        Assert.Equal(shows, s.HiddenBecause((ChangeReason)reason, false, "ru-RU") is null);
        // the tag is a registry key name, so its case does not matter
        Assert.Equal(shows, s.HiddenBecause((ChangeReason)reason, false, "RU-ru") is null);
        Assert.Null(s.HiddenBecause((ChangeReason)reason, false, "bg-BG"));
    }

    [Fact]
    public void AHiddenBubbleNamesItsSetting()
    {
        var s = new Settings.Settings { ShowOnWindowChange = 0, Languages = [new("ru-RU") { Hide = 1 }] };
        Assert.Contains("ShowOnWindowChange", s.HiddenBecause(ChangeReason.WindowChanged, fullScreen: true, ""));
        Assert.Contains("HideInFullScreen", s.HiddenBecause(ChangeReason.Switched, fullScreen: true, ""));
        Assert.Contains(@"Languages\ru-RU Hide", s.HiddenBecause(ChangeReason.Switched, fullScreen: true, "ru-RU"));
        s.Indicator = IndicatorChoice.Never;
        Assert.Contains("Indicator", s.HiddenBecause(ChangeReason.Switched, fullScreen: true, ""));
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

    // Cancel puts back the copy taken at the window's opening, so it must not share the languages.
    [Fact]
    public void ACopyHasItsOwnLanguages()
    {
        var s = new Settings.Settings { Languages = [new("bg-BG") { Text = "БГ" }] };
        Settings.Settings copy = s.Copy();
        copy.Languages[0].Text = "BG";
        copy.Languages[0].Colour = 0x33AA55;
        Assert.Equal("БГ", s.Languages[0].Text);
        Assert.Equal(-1, s.Languages[0].Colour);
        Assert.NotSame(s.Languages, copy.Languages);
        Assert.Equal(@"bg-BG\Colour auto -> #33AA55, bg-BG\Text ""БГ"" -> ""BG""", Schema.Changes(s, copy));
        Assert.NotNull(SettingsWindow.Restore(s, copy));
    }

    [Fact]
    public void ChangesNameALanguageAddedOrResetAsTheDefaultsOnTheOtherSide()
    {
        var plain = new Settings.Settings();
        var hidden = new Settings.Settings { Languages = [new("ru-RU") { Hide = 1 }] };
        Assert.Equal(@"ru-RU\Hide 0 -> 1", Schema.Changes(plain, hidden));
        Assert.Equal(@"ru-RU\Hide 1 -> 0", Schema.Changes(hidden, plain));
        // a language with only defaults is no change
        Assert.Equal("", Schema.Changes(plain, new Settings.Settings { Languages = [new("ru-RU")] }));
    }

    [Fact]
    public void ResetClearsTheLanguages()
    {
        var s = new Settings.Settings { Opacity = 25, Languages = [new("ru-RU") { Hide = 1 }] };
        Settings.Settings reset = Schema.Reset(s);
        Assert.Empty(reset.Languages);
        Assert.Equal("defaults", Schema.Describe(reset));
        Assert.Single(s.Languages);
    }

    static InputLayout Layout(string tag, string code, string country) => new(0, code, country, tag, "", "");

    // Flag, FlagCountry; the country the bubble draws the flag of
    [Theory]
    [InlineData(FlagChoice.Auto, "", "BG")]
    [InlineData(FlagChoice.Auto, "EU", "BG")]
    [InlineData(FlagChoice.None, "", "")]
    [InlineData(FlagChoice.Other, "EU", "EU")]
    // another country without a country named: the language's own
    [InlineData(FlagChoice.Other, "", "BG")]
    public void ALanguageMayShowAnotherFlagOrNone(int flag, string flagCountry, string country)
    {
        var s = new Settings.Settings { Languages = [new("bg-BG") { Flag = flag, FlagCountry = flagCountry }] };
        Assert.Equal(country, s.Country(Layout("bg-BG", "BG", "BG")));
        Assert.Equal("US", s.Country(Layout("en-US", "EN", "US")));
    }

    [Fact]
    public void ALanguagesOwnTextTakesThePlaceOfTheCode()
    {
        var s = new Settings.Settings { Languages = [new("bg-BG") { Text = "БГ" }, new("ru-RU") { Hide = 1 }] };
        Assert.Equal("БГ", s.Code(Layout("bg-BG", "BG", "BG")));
        Assert.Equal("RU", s.Code(Layout("ru-RU", "RU", "RU")));
        Assert.Equal("EN", s.Code(Layout("en-US", "EN", "US")));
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
    [InlineData(ThemeChoice.Custom, true, false)]
    public void TheThemePicksTheColours(int theme, bool windowsLight, bool light)
    {
        var s = new Settings.Settings { Theme = theme };
        Assert.Equal(light, s.LightColours(windowsLight));
        BubbleStyle style = s.Style(windowsLight);
        Assert.Equal(light ? BubbleStyle.LightBackground : BubbleStyle.DarkBackground, style.Background);
        Assert.Equal(light ? BubbleStyle.LightText : BubbleStyle.DarkText, style.Text);
        Assert.Equal(style.Text, style.Border);
        Assert.Equal(BubbleStyle.GnomeBorderOpacity, style.BorderOpacity);
        Assert.Null(style.Bar);
    }

    // background, text setting; the text drawn
    [Theory]
    [InlineData(0x1E1E1E, -1, 0xFFFFFF)]
    [InlineData(0xFFEB3B, -1, 0x1E1E1E)]
    [InlineData(0x0D47A1, -1, 0xFFFFFF)]
    // a text colour the user picked, even an unreadable one
    [InlineData(0x0D47A1, 0x0D47A1, 0x0D47A1)]
    public void TheCustomThemeTakesItsColoursAndAReadableTextByDefault(int background, int text, int drawn)
    {
        BubbleStyle style = new Settings.Settings
        {
            Theme = ThemeChoice.Custom, BackgroundColour = background, TextColour = text,
        }.Style(windowsLight: true);
        Assert.Equal((uint)background, style.Background);
        Assert.Equal((uint)drawn, style.Text);
    }

    [Fact]
    public void TheLanguagesColourReachesTheStyleInTheChosenUse()
    {
        var s = new Settings.Settings
        {
            Theme = ThemeChoice.MatchWindows, LanguageColour = LanguageColourChoice.Bar,
            Languages = [new("bg-BG") { Colour = 0x33AA55 }],
        };
        Assert.Equal(0x33AA55u, s.Style(false, null, "bg-BG").Bar);
        Assert.Equal(LanguageColours.Accent("ru-RU", BubbleStyle.DarkBackground), s.Style(false, null, "ru-RU").Bar);
        Assert.Equal(LanguageColours.Accent("ru-RU", BubbleStyle.LightBackground), s.Style(true, null, "ru-RU").Bar);
        s.LanguageColour = LanguageColourChoice.Tint;
        Assert.Equal(0x33AA55u, s.Style(false, null, "bg-BG").Background);
        s.LanguageColour = LanguageColourChoice.Border;
        BubbleStyle bordered = s.Style(false, null, "bg-BG");
        Assert.Equal((0x33AA55u, 2, 100), (bordered.Border, bordered.BorderWidth, bordered.BorderOpacity));
        // none is the look without languages
        s.LanguageColour = LanguageColourChoice.None;
        BubbleStyle plain = s.Style(false, null, "bg-BG");
        Assert.Equal((BubbleStyle.DarkBackground, BubbleStyle.DarkText, (uint?)null),
            (plain.Background, plain.Border, plain.Bar));
    }

    // The swatch on the Languages tab is the colour the bubble takes, the automatic one also while the use is None.
    [Theory]
    [InlineData(LanguageColourChoice.None)]
    [InlineData(LanguageColourChoice.Bar)]
    [InlineData(LanguageColourChoice.Tint)]
    [InlineData(LanguageColourChoice.Border)]
    public void ALanguagesSwatchIsTheColourItsBubbleUses(int use)
    {
        var s = new Settings.Settings
        {
            Theme = ThemeChoice.Custom, BackgroundColour = 0xF0F0F0, LanguageColour = use,
            Languages = [new("bg-BG") { Colour = 0x33AA55 }],
        };
        Assert.Equal(0x33AA55u, s.LanguageColourOf("bg-BG", false));
        BubbleStyle style = s.Style(false, null, "ru-RU");
        uint drawn = use switch
        {
            LanguageColourChoice.Bar => style.Bar!.Value,
            LanguageColourChoice.Tint => style.Background,
            LanguageColourChoice.Border => style.Border,
            _ => LanguageColours.Accent("ru-RU", 0xF0F0F0),
        };
        Assert.Equal(drawn, s.LanguageColourOf("ru-RU", false));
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
