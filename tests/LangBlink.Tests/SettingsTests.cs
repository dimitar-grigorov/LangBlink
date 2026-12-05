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
    public void EditingACopyLeavesTheOriginalLanguageAndLayoutAlone()
    {
        var original = new Settings.Settings
        {
            Languages = [new("bg-BG") { Text = "БГ", Layouts = [new("00040402") { Text = "фон" }] }],
        };
        Settings.Settings copy = original.Copy();
        copy.Languages[0].Text = "BG";
        copy.Languages[0].Layouts[0].Text = "pho";

        Assert.Equal("БГ", original.Languages[0].Text);
        Assert.Equal("фон", original.Languages[0].Layouts[0].Text);
    }

    [Fact]
    public void ChangesNameALanguageAddedOrResetAsTheDefaultsOnTheOtherSide()
    {
        var plain = new Settings.Settings();
        var hidden = new Settings.Settings { Languages = [new("ru-RU") { Flag = FlagChoice.None }] };
        Assert.Equal(@"ru-RU\Flag 0 -> 1", Schema.Changes(plain, hidden));
        Assert.Equal(@"ru-RU\Flag 1 -> 0", Schema.Changes(hidden, plain));
        // a language with only defaults is no change
        Assert.Equal("", Schema.Changes(plain, new Settings.Settings { Languages = [new("ru-RU")] }));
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
        var s = new Settings.Settings { Languages = [new("bg-BG") { Text = "БГ" }, new("ru-RU") { Flag = FlagChoice.None }] };
        Assert.Equal("БГ", s.Code(Layout("bg-BG", "BG", "BG")));
        Assert.Equal("RU", s.Code(Layout("ru-RU", "RU", "RU")));
        Assert.Equal("EN", s.Code(Layout("en-US", "EN", "US")));
    }

    static InputLayout Bulgarian(uint hkl, string name, string klid) =>
        new((int)hkl, "BG", "BG", "bg-BG", "Bulgarian (Bulgaria)", name, klid);

    static readonly InputLayout Phonetic = Bulgarian(0xF0AF0402, "Bulgarian (Phonetic Traditional)", "00040402"),
        Typewriter = Bulgarian(0x04020402, "Bulgarian (Typewriter)", "00000402"),
        English = new(0x04090409, "EN", "US", "en-US", "English (United States)", "US", "00000409");

    [Fact]
    public void ALanguageWithTwoLayoutsShowsEachOnesShortText()
    {
        var s = new Settings.Settings();
        InputLayout[] installed = [English, Phonetic, Typewriter];
        Assert.Equal("pho", s.Variant(Phonetic, installed));
        Assert.Equal("typ", s.Variant(Typewriter, installed));
        Assert.Equal("", s.Variant(English, installed));
        // with one layout the bubble looks as before, and a layout not in the list has none
        Assert.Equal("", s.Variant(Phonetic, [English, Phonetic]));
        Assert.Equal("", s.Variant(Bulgarian(0xF0A30402, "Bulgarian (Phonetic)", "00020402"), installed));
    }

    [Fact]
    public void ALayoutsOwnTextTakesThePlaceOfTheShortOneWhileTheLanguageHasSeveral()
    {
        Settings.Settings s = LanguageSettings.WithLayout(new Settings.Settings(), "bg-BG", "00040402", l => l.Text = "фон");
        s = LanguageSettings.With(s, "bg-BG", l => l.Text = "БГ");
        Assert.Equal("фон", s.Variant(Phonetic, [Phonetic, Typewriter]));
        Assert.Equal("typ", s.Variant(Typewriter, [Phonetic, Typewriter]));
        // the language's own text stays in place of the code
        Assert.Equal("БГ", s.Code(Phonetic));
        Assert.Equal("", s.Variant(Phonetic, [Phonetic]));
    }

    [Fact]
    public void ChangesNameEachValueThatDiffers()
    {
        var s = new Settings.Settings();
        Assert.Equal("", Schema.Changes(s, s.Copy()));
        Assert.Equal($"Opacity 85 -> 25, {Strings.LabelAutostart} 0 -> 1",
            Schema.Changes(s, new Settings.Settings { Opacity = 25, Autostart = 1 }));
    }
}
