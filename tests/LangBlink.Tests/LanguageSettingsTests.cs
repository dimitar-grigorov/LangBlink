using LangBlink.Settings;

namespace LangBlink.Tests;

public class LanguageSettingsTests
{
    static Settings.Settings Stored() => new()
    {
        Opacity = 40,
        Languages = [new("bg-BG") { Text = "БГ" }, new("ru-RU") { Flag = FlagChoice.None }],
    };

    static string Tags(Settings.Settings settings) => string.Join(' ', settings.Languages.Select(l => l.Tag));

    [Theory]
    [InlineData("aa-AA", "aa-AA", "bg-BG", "ru-RU")]
    [InlineData("de-DE", "bg-BG", "de-DE", "ru-RU")]
    [InlineData("zz-ZZ", "bg-BG", "ru-RU", "zz-ZZ")]
    public void AddingALanguageToSortedSettingsInsertsItInOrder(string tag, params string[] expectedTags)
    {
        Settings.Settings next = LanguageSettings.With(Stored(), tag, language => language.Text = "New");

        Assert.Equal(expectedTags, next.Languages.Select(l => l.Tag));
        Assert.Equal("New", next.Language(tag)!.Text);
    }

    [Theory]
    [InlineData("RU-ru", "  ABCDEFGH ", "ABCDEF")]
    [InlineData("ru-RU", " РУ ", "РУ")]
    public void EditingATagKeepsItsSpellingAndOtherValues(string tag, string text, string expected)
    {
        Settings.Settings current = Stored();
        Settings.Settings next = LanguageSettings.With(current, tag, language => language.Text = text);

        Assert.Equal("bg-BG ru-RU", Tags(next));
        LanguageSettings edited = next.Language(tag)!;
        Assert.Equal("ru-RU", edited.Tag);
        Assert.Equal(expected, edited.Text);
        Assert.Equal(FlagChoice.None, edited.Flag);
        Assert.Equal("", current.Language("ru-RU")!.Text);
        Assert.Equal(current.Opacity, next.Opacity);
    }

    [Fact]
    public void ClearingTheLastOverrideDropsTheLanguage()
    {
        Settings.Settings next = LanguageSettings.With(Stored(), "bg-BG", language => language.Text = "");
        Assert.Equal("ru-RU", Tags(next));
    }

    [Fact]
    public void ANewLanguageLeftAtItsDefaultsIsNotAdded()
    {
        Settings.Settings current = Stored();
        Settings.Settings next = LanguageSettings.With(current, "de-DE", language => language.Text = "   ");
        Assert.Equal("bg-BG ru-RU", Tags(next));
        Assert.Equal("", Schema.Changes(current, next));
    }

    [Theory]
    [InlineData("de-DE", "bg-BG", "de-DE", "ru-RU")]
    [InlineData("BG-bg", "bg-BG", "ru-RU")]
    public void EditingUnsortedSettingsPreservesEachLanguageAndItsOverrides(string tag, params string[] expectedTags)
    {
        Settings.Settings current = Stored();
        Array.Reverse(current.Languages);
        Settings.Settings next = LanguageSettings.With(current, tag, language => language.Color = 0x123456);

        Assert.Equal(expectedTags, next.Languages.Select(l => l.Tag).Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal("БГ", next.Language("bg-BG")!.Text);
        Assert.Equal(FlagChoice.None, next.Language("ru-RU")!.Flag);
        Assert.Equal(0x123456, next.Language(tag)!.Color);
        Assert.Equal("ru-RU bg-BG", Tags(current));
        Assert.Equal(-1, current.Language("bg-BG")!.Color);
    }

    [Fact]
    public void ResettingALanguageDropsItAndLeavesTheOthers()
    {
        Settings.Settings current = Stored();
        Settings.Settings next = LanguageSettings.Without(current, "RU-ru");
        Assert.Equal("bg-BG", Tags(next));
        Assert.Equal("ru-RU\\Flag 1 -> 0", Schema.Changes(current, next));
        Assert.Equal("bg-BG ru-RU", Tags(current));
        // a language without settings of its own changes nothing
        Assert.Equal("", Schema.Changes(current, LanguageSettings.Without(current, "de-DE")));
    }

    [Fact]
    public void ResettingAllLanguagesDropsThemAndKeepsTheOtherSettings()
    {
        Settings.Settings current = Stored();
        Settings.Settings next = LanguageSettings.WithoutAny(current);
        Assert.Empty(next.Languages);
        Assert.Equal(40, next.Opacity);
        Assert.Equal(@"bg-BG\Text ""БГ"" -> """", ru-RU\Flag 1 -> 0", Schema.Changes(current, next));
        Assert.Equal("bg-BG ru-RU", Tags(current));
    }

    [Fact]
    public void ALanguageIsDefaultOnlyWithEveryRowAtItsDefault()
    {
        Assert.True(new LanguageSettings("bg-BG").IsDefault());
        Assert.False(new LanguageSettings("bg-BG") { Color = 0 }.IsDefault());
        Assert.False(new LanguageSettings("bg-BG") { FlagCountry = "DE" }.IsDefault());
    }

    [Fact]
    public void ALayoutsTextIsKeptUnderItsLanguageByItsKlid()
    {
        Settings.Settings current = Stored();
        Settings.Settings next = LanguageSettings.WithLayout(current, "bg-BG", "E0010402", layout => layout.Text = " фон ");
        LanguageSettings language = next.Language("bg-BG")!;
        Assert.Equal("фон", language.Layout("e0010402")!.Text);
        Assert.Equal("БГ", language.Text);
        Assert.Null(current.Language("bg-BG")!.Layout("E0010402"));
    }

    [Fact]
    public void ALanguageWithOnlyALayoutsTextIsAddedAndGoesWithIt()
    {
        Settings.Settings current = Stored();
        Settings.Settings added = LanguageSettings.WithLayout(current, "de-DE", "00000407", layout => layout.Text = "abcdefgh");
        Assert.Equal("bg-BG de-DE ru-RU", Tags(added));
        // cut to the row's six characters
        Assert.Equal("abcdef", added.Language("de-DE")!.Layout("00000407")!.Text);
        Settings.Settings cleared = LanguageSettings.WithLayout(added, "de-DE", "00000407", layout => layout.Text = "");
        Assert.Equal("bg-BG ru-RU", Tags(cleared));
        Assert.Equal(@"de-DE\Layouts\00000407\Text ""abcdef"" -> """"", Schema.Changes(added, cleared));
    }

    [Theory]
    [InlineData("00040402", true)]
    [InlineData("e0010411", true)]
    [InlineData("0004040", false)]
    [InlineData("0004040G", false)]
    [InlineData("Layouts", false)]
    public void ALayoutsKeyIsEightHexDigits(string name, bool klid) => Assert.Equal(klid, LayoutSettings.IsKlid(name));
}
