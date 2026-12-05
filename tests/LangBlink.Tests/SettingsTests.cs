using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Platform;
using LangBlink.Settings;

namespace LangBlink.Tests;

public class SettingsTests
{
    const int Switched = (int)ChangeReason.Switched, WindowChanged = (int)ChangeReason.WindowChanged,
        Preview = (int)ChangeReason.Preview;

    // indicator, reason, ShowOnWindowChange, full screen, HideInFullScreen
    [Theory]
    // the user's switch
    [InlineData(IndicatorChoice.Center, Switched, 1, false, 1, true)]
    [InlineData(IndicatorChoice.Center, Switched, 0, false, 1, true)]
    // the indicator is off
    [InlineData(IndicatorChoice.Never, Switched, 1, false, 1, false)]
    [InlineData(IndicatorChoice.Never, WindowChanged, 1, false, 1, false)]
    // another window with another layout came to the front
    [InlineData(IndicatorChoice.Center, WindowChanged, 1, false, 1, true)]
    [InlineData(IndicatorChoice.Center, WindowChanged, 0, false, 1, false)]
    // a game or a presentation
    [InlineData(IndicatorChoice.Center, Switched, 1, true, 1, false)]
    [InlineData(IndicatorChoice.Center, Switched, 1, true, 0, true)]
    [InlineData(IndicatorChoice.Center, WindowChanged, 1, true, 1, false)]
    [InlineData(IndicatorChoice.Center, WindowChanged, 1, true, 0, true)]
    [InlineData(IndicatorChoice.Center, WindowChanged, 0, true, 0, false)]
    // a preview, always
    [InlineData(IndicatorChoice.Center, Preview, 1, false, 1, true)]
    [InlineData(IndicatorChoice.Never, Preview, 1, false, 1, true)]
    [InlineData(IndicatorChoice.Center, Preview, 0, false, 1, true)]
    [InlineData(IndicatorChoice.Center, Preview, 1, true, 1, true)]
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

    // Cancel puts back the copy taken at the window's opening, so it must not share the languages.
    [Fact]
    public void ACopyHasItsOwnLanguages()
    {
        var s = new Settings.Settings { Languages = [new("bg-BG") { Text = "БГ" }] };
        Settings.Settings copy = s.Copy();
        copy.Languages[0].Text = "BG";
        copy.Languages[0].Color = 0x33AA55;
        Assert.Equal("БГ", s.Languages[0].Text);
        Assert.Equal(-1, s.Languages[0].Color);
        Assert.NotSame(s.Languages, copy.Languages);
        Assert.Equal(@"bg-BG\Color auto -> #33AA55, bg-BG\Text ""БГ"" -> ""BG""", Schema.Changes(s, copy));
        Assert.NotNull(SettingsWindow.Restore(s, copy));
    }

    // A tripwire for a new field: MemberwiseClone copies values, and the languages are the one reference Copy follows.
    [Fact]
    public void ACopySharesNothingWithTheOriginal()
    {
        const System.Reflection.BindingFlags Fields = System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        Assert.All(typeof(Settings.Settings).GetFields(Fields),
            f => Assert.True(f.FieldType.IsValueType || f.FieldType == typeof(LanguageSettings[]), f.Name));
        Assert.All(typeof(LanguageSettings).GetFields(Fields),
            f => Assert.True(f.FieldType.IsValueType || f.FieldType == typeof(string), f.Name));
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
