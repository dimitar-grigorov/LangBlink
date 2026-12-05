using LangBlink.Layouts;
using LangBlink.Settings;

namespace LangBlink.Tests;

public class LanguagesPageTests
{
    static InputLayout Layout(string tag, string name, string layout, string code = "", string country = "") =>
        new(0x0409, code.Length > 0 ? code : tag[..2].ToUpperInvariant(), country.Length > 0 ? country : tag[3..], tag,
            name, layout);

    static InputLayout ForTag(string tag) => Layout(tag, "", "");

    static readonly InputLayout[] Installed =
    [
        Layout("en-US", "English (United States)", "US"),
        Layout("bg-BG", "Bulgarian (Bulgaria)", "Bulgarian (Phonetic)"),
        Layout("ru-RU", "Russian (Russia)", "Russian"),
        Layout("BG-bg", "Bulgarian (Bulgaria)", "Bulgarian"),
        Layout("en-US", "English (United States)", ""),
    ];

    // installed, in Windows' order; stored tags; the rows' tags; which are installed; the layouts of each
    [Theory]
    [InlineData(new string[0], "en-US bg-BG ru-RU", "1 1 1")]
    [InlineData(new[] { "bg-BG", "ru-RU" }, "en-US bg-BG ru-RU", "1 1 1")]
    [InlineData(new[] { "fr-FR", "de-DE", "BG-BG" }, "en-US bg-BG ru-RU de-DE fr-FR", "1 1 1 0 0")]
    [InlineData(new[] { "zz-ZZ", "lcid-2C00" }, "en-US bg-BG ru-RU lcid-2C00 zz-ZZ", "1 1 1 0 0")]
    public void TheListIsTheInstalledLanguagesThenTheStoredOnesNotInstalled(string[] stored, string tags, string installed)
    {
        LanguageEntry[] entries = LanguagesPage.Merge(Installed, [.. stored.Select(t => new LanguageSettings(t))], ForTag);
        Assert.Equal(tags, string.Join(' ', entries.Select(e => e.Tag)));
        Assert.Equal(installed, string.Join(' ', entries.Select(e => e.Installed ? 1 : 0)));
    }

    [Fact]
    public void ALanguagesLayoutsAreGroupedByItsTagInWindowsOrder()
    {
        LanguageEntry[] entries = LanguagesPage.Merge(Installed, [new("de-DE")], ForTag);
        Assert.Equal(["US", "Bulgarian (Phonetic), Bulgarian", "Russian", ""], entries.Select(e => e.Layouts));
        // the first layout stands for the language
        Assert.Same(Installed[1], entries[1].Layout);
        Assert.Equal("de-DE", entries[3].Name);
    }

    // a language's own settings; the columns
    [Theory]
    [InlineData("", 0, "", 0, "English (United States)|EN|US|shown")]
    [InlineData("ЕН", 0, "", 0, "English (United States)|ЕН|US|shown")]
    [InlineData("", FlagChoice.None, "", 1, "English (United States)|EN|none|hidden")]
    [InlineData("", FlagChoice.Other, "GB", 0, "English (United States)|EN|GB|shown")]
    public void ARowShowsTheLanguageWhatTheBubbleShowsItsFlagAndWhetherItShows(string text, int flag, string country,
        int hide, string columns)
    {
        var entry = new LanguageEntry(Installed[0], "US", installed: true);
        var settings = new Settings.Settings
        {
            Languages = [new("en-US") { Text = text, Flag = flag, FlagCountry = country, Hide = hide }],
        };
        Assert.Equal(columns, string.Join('|', LanguagesPage.Texts(entry, settings)));
    }

    [Fact]
    public void ALanguageNotInstalledSaysSoAndARegionHasNoFlag()
    {
        var entry = new LanguageEntry(Layout("es-419", "Spanish (Latin America)", "", "ES", "419"), "", installed: false);
        Assert.Equal("Spanish (Latin America) (not installed)|ES|none|shown",
            string.Join('|', LanguagesPage.Texts(entry, new Settings.Settings())));
    }

    // the swatch colours of the rows (the last one not installed); the selected row; the note
    [Theory]
    [InlineData(new uint[] { 1, 2, 3, 2 }, 0, "")]
    [InlineData(new uint[] { 1, 2, 2, 2 }, 1, "Same color as Russian (Russia).")]
    [InlineData(new uint[] { 2, 2, 2, 2 }, 1, "Same color as English (United States), Russian (Russia).")]
    [InlineData(new uint[] { 1, 2, 3, 2 }, 3, "")]
    [InlineData(new uint[] { 1, 2, 3, 2 }, -1, "")]
    public void ANoteNamesTheOtherInstalledLanguagesOfTheSameColour(uint[] colours, int selected, string note)
    {
        LanguageEntry[] entries = LanguagesPage.Merge(Installed, [new("de-DE")], ForTag);
        Assert.Equal(note, LanguagesPage.SameColour(entries, colours, selected));
    }

    // flag; country; the list's entry
    [Theory]
    [InlineData(FlagChoice.Auto, "", 0)]
    [InlineData(FlagChoice.None, "", 1)]
    [InlineData(FlagChoice.Other, "BG", 2)]
    [InlineData(FlagChoice.Other, "US", 4)]
    [InlineData(FlagChoice.Other, "XX", 0)]
    public void TheFlagListIsAutomaticNoneThenTheCountries(int flag, string country, int index)
    {
        string[] countries = ["BG", "DE", "US"];
        var language = new LanguageSettings("bg-BG") { Flag = flag, FlagCountry = country };
        Assert.Equal(index, LanguagesPage.FlagIndex(language, countries));
        if (index == 0 && flag != FlagChoice.Auto)
            return;
        var picked = new LanguageSettings("bg-BG") { Flag = FlagChoice.Other, FlagCountry = "DE" };
        LanguagesPage.SetFlag(picked, index, countries);
        Assert.Equal(flag, picked.Flag);
        Assert.Equal(country, picked.FlagCountry);
    }

    [Theory]
    [InlineData(356, false, 148)]
    [InlineData(314, true, 133)]
    public void TheDetailIsMadeFromTheLanguageRowsAndTheListTakesTheRest(int pageHeight, bool compact, int listHeight)
    {
        LanguagesLayout plan = LanguagesPage.Plan(pageHeight, compact);
        Assert.Equal(listHeight, plan.ListHeight);
        // a row per language row with a label, in their order; the country goes with the flag's list
        Assert.Equal(["Color", "Text", "Flag", "Show the bubble for this language"],
            Schema.LanguageRows.Where(r => r.Label.Length > 0).Select(r => r.Label));
        Assert.Equal(-1, plan.RowY[Array.FindIndex(Schema.LanguageRows, r => r.Name == "FlagCountry")]);
        int[] tops = [plan.TitleY, .. plan.RowY.Where(y => y >= 0), plan.NoteY, plan.KeepY];
        Assert.True(plan.TitleY > plan.ListHeight);
        for (int i = 1; i < tops.Length; i++)
            Assert.True(tops[i] >= tops[i - 1] + 19, $"line {i} at {tops[i]}");
        // the page ends where the tallest other tab ends, so the window grows by nothing
        Assert.Equal(pageHeight, plan.KeepY + 23);
    }

    [Fact]
    public void TheListShowsAboutSixLanguagesAtTheWindowsHeights()
    {
        int normal = SettingsForm.PageHeight(SettingsForm.Plan(autostart: true));
        int compact = SettingsForm.PageHeight(SettingsForm.Plan(autostart: true, compact: true));
        // a header and rows of about 19 DIPs at 100 %
        Assert.InRange((LanguagesPage.Plan(normal, compact: false).ListHeight - 28) / 19, 6, 7);
        Assert.InRange((LanguagesPage.Plan(compact, compact: true).ListHeight - 28) / 19, 5, 6);
    }
}
