using LangBlink.Settings;

namespace LangBlink.Tests;

public class LanguageSettingsTests
{
    static Settings.Settings Stored() => new()
    {
        Opacity = 40,
        Languages = [new("bg-BG") { Text = "БГ" }, new("ru-RU") { Hide = 1 }],
    };

    static string Tags(Settings.Settings settings) => string.Join(' ', settings.Languages.Select(l => l.Tag));

    // the tag edited; what the edit sets; the tags after, in order; the log's line for it
    [Theory]
    [InlineData("de-DE", "text DE", "bg-BG de-DE ru-RU", "de-DE\\Text \"\" -> \"DE\"")]
    [InlineData("aa-AA", "hide", "aa-AA bg-BG ru-RU", "aa-AA\\Hide 0 -> 1")]
    [InlineData("zz-ZZ", "colour", "bg-BG ru-RU zz-ZZ", "zz-ZZ\\Colour auto -> #123456")]
    [InlineData("BG-BG", "text  БГР ", "bg-BG ru-RU", "bg-BG\\Text \"БГ\" -> \"БГР\"")]
    [InlineData("ru-RU", "show", "bg-BG", "ru-RU\\Hide 1 -> 0")]
    [InlineData("bg-BG", "text ", "ru-RU", "bg-BG\\Text \"БГ\" -> \"\"")]
    [InlineData("bg-BG", "text ABCDEFGH", "bg-BG ru-RU", "bg-BG\\Text \"БГ\" -> \"ABCDEF\"")]
    public void AnEditGivesACopyWithTheLanguageChangedClampedAndInPlace(string tag, string edit, string tags, string change)
    {
        Settings.Settings current = Stored();
        Settings.Settings next = LanguageSettings.With(current, tag, language =>
        {
            if (edit.StartsWith("text ", StringComparison.Ordinal))
                language.Text = edit[5..];
            else if (edit == "hide")
                language.Hide = 1;
            else if (edit == "show")
                language.Hide = 0;
            else
                language.Colour = 0x123456;
        });
        Assert.Equal(tags, Tags(next));
        Assert.Equal(change, Schema.Changes(current, next));
        // the settings in force stay as they are until the change is applied
        Assert.Equal("bg-BG ru-RU", Tags(current));
        Assert.Equal("БГ", current.Language("bg-BG")!.Text);
        Assert.Equal(40, next.Opacity);
    }

    [Fact]
    public void ResettingALanguageDropsItAndLeavesTheOthers()
    {
        Settings.Settings current = Stored();
        Settings.Settings next = LanguageSettings.Without(current, "RU-ru");
        Assert.Equal("bg-BG", Tags(next));
        Assert.Equal("ru-RU\\Hide 1 -> 0", Schema.Changes(current, next));
        Assert.Equal("bg-BG ru-RU", Tags(current));
        // a language without settings of its own changes nothing
        Assert.Equal("", Schema.Changes(current, LanguageSettings.Without(current, "de-DE")));
    }

    [Fact]
    public void ALanguageIsDefaultOnlyWithEveryRowAtItsDefault()
    {
        Assert.True(new LanguageSettings("bg-BG").IsDefault());
        Assert.False(new LanguageSettings("bg-BG") { Colour = 0 }.IsDefault());
        Assert.False(new LanguageSettings("bg-BG") { FlagCountry = "DE" }.IsDefault());
    }

    // Hide is shown as "Show the bubble for this language", checked while the bubble shows.
    [Fact]
    public void TheHideRowIsACheckBoxThatShowsTheBubble()
    {
        LanguageRow hide = Schema.LanguageRows.Single(r => r.Name == "Hide");
        Assert.Equal(Strings.LabelShowBubble, hide.Label);
        Assert.True(hide.Checked(new LanguageSettings("bg-BG")));
        Assert.False(hide.Checked(new LanguageSettings("bg-BG") { Hide = 1 }));
        Assert.Equal(0, hide.FromCheck(true));
        Assert.Equal(1, hide.FromCheck(false));
    }
}
