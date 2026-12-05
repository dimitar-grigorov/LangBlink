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

    // the tag edited; what the edit sets; the tags after, in order; the log's line for it
    [Theory]
    [InlineData("de-DE", "text DE", "bg-BG de-DE ru-RU", "de-DE\\Text \"\" -> \"DE\"")]
    [InlineData("aa-AA", "no flag", "aa-AA bg-BG ru-RU", "aa-AA\\Flag 0 -> 1")]
    [InlineData("zz-ZZ", "color", "bg-BG ru-RU zz-ZZ", "zz-ZZ\\Color auto -> #123456")]
    [InlineData("BG-BG", "text  БГР ", "bg-BG ru-RU", "bg-BG\\Text \"БГ\" -> \"БГР\"")]
    [InlineData("ru-RU", "flag", "bg-BG", "ru-RU\\Flag 1 -> 0")]
    [InlineData("bg-BG", "text ", "ru-RU", "bg-BG\\Text \"БГ\" -> \"\"")]
    [InlineData("bg-BG", "text ABCDEFGH", "bg-BG ru-RU", "bg-BG\\Text \"БГ\" -> \"ABCDEF\"")]
    public void AnEditGivesACopyWithTheLanguageChangedClampedAndInPlace(string tag, string edit, string tags, string change)
    {
        Settings.Settings current = Stored();
        Settings.Settings next = LanguageSettings.With(current, tag, language =>
        {
            if (edit.StartsWith("text ", StringComparison.Ordinal))
                language.Text = edit[5..];
            else if (edit == "no flag")
                language.Flag = FlagChoice.None;
            else if (edit == "flag")
                language.Flag = FlagChoice.Auto;
            else
                language.Color = 0x123456;
        });
        Assert.Equal(tags, Tags(next));
        Assert.Equal(change, Schema.Changes(current, next));
        // the settings in force stay as they are until the change is applied
        Assert.Equal("bg-BG ru-RU", Tags(current));
        Assert.Equal("БГ", current.Language("bg-BG")!.Text);
        Assert.Equal(40, next.Opacity);
    }

    [Fact]
    public void AnEditInAnotherCaseChangesTheStoredLanguageAndKeepsItsTag()
    {
        Settings.Settings next = LanguageSettings.With(Stored(), "RU-ru", language => language.Text = "РУ");
        Assert.Equal("bg-BG ru-RU", Tags(next));
        Assert.Equal("РУ", next.Language("ru-RU")!.Text);
        Assert.Equal(FlagChoice.None, next.Language("ru-RU")!.Flag);
    }

    [Fact]
    public void ANewLanguageLeftAtItsDefaultsIsNotAdded()
    {
        Settings.Settings current = Stored();
        Settings.Settings next = LanguageSettings.With(current, "de-DE", language => language.Text = "   ");
        Assert.Equal("bg-BG ru-RU", Tags(next));
        Assert.Equal("", Schema.Changes(current, next));
    }

    // Stored languages come in the registry's order, which need not be sorted: none is lost or doubled.
    [Fact]
    public void AnEditOfUnsortedLanguagesKeepsEachOnce()
    {
        var current = new Settings.Settings { Languages = [new("ru-RU") { Flag = FlagChoice.None }, new("bg-BG") { Text = "БГ" }] };
        Settings.Settings next = LanguageSettings.With(current, "de-DE", language => language.Flag = FlagChoice.None);
        Assert.Equal(["bg-BG", "de-DE", "ru-RU"], next.Languages.Select(l => l.Tag).Order());
        Settings.Settings edited = LanguageSettings.With(next, "bg-BG", language => language.Text = "Б");
        Assert.Equal(["bg-BG", "de-DE", "ru-RU"], edited.Languages.Select(l => l.Tag).Order());
        Assert.Equal(@"bg-BG\Text ""БГ"" -> ""Б""", Schema.Changes(next, edited));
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
        Settings.Settings next = LanguageSettings.WithLayout(current, "bg-BG", "00040402", layout => layout.Text = " фон ");
        Assert.Equal("фон", next.Language("bg-BG")!.Layout("00040402")!.Text);
        // the language's own text stays, and the KLID ignores case as its key does
        Assert.Equal("БГ", next.Language("bg-BG")!.Text);
        Assert.Same(next.Language("bg-BG")!.Layouts[0], next.Language("bg-BG")!.Layout("00040402"));
        Assert.Equal(@"bg-BG\Layouts\00040402\Text """" -> ""фон""", Schema.Changes(current, next));
        Assert.Null(current.Language("bg-BG")!.Layout("00040402"));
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

    [Fact]
    public void ACopyOfTheSettingsCopiesTheLayoutsToo()
    {
        Settings.Settings current = LanguageSettings.WithLayout(Stored(), "bg-BG", "00040402", layout => layout.Text = "ф");
        Settings.Settings copy = current.Copy();
        copy.Language("bg-BG")!.Layout("00040402")!.Text = "x";
        Assert.Equal("ф", current.Language("bg-BG")!.Layout("00040402")!.Text);
        Assert.False(current.Language("bg-BG")!.IsDefault());
        Assert.True(new LanguageSettings("bg-BG") { Layouts = [] }.IsDefault());
    }

    [Theory]
    [InlineData("00040402", true)]
    [InlineData("e0010411", true)]
    [InlineData("0004040", false)]
    [InlineData("0004040G", false)]
    [InlineData("Layouts", false)]
    public void ALayoutsKeyIsEightHexDigits(string name, bool klid) => Assert.Equal(klid, LayoutSettings.IsKlid(name));
}
