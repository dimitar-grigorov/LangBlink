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

    [Fact]
    public void ThreeLayoutsOfALanguageMakeOneRowInWindowsOrder()
    {
        LanguageEntry[] entries = LanguagesPage.Merge(
        [
            Layout("bg-BG", "Bulgarian (Bulgaria)", "Bulgarian (Phonetic)"),
            Layout("en-US", "English (United States)", "US"),
            Layout("bg-BG", "Bulgarian (Bulgaria)", "Bulgarian"),
            Layout("bg-bg", "Bulgarian (Bulgaria)", "Bulgarian (Typewriter)"),
        ], [], ForTag);
        Assert.Equal(["bg-BG", "en-US"], entries.Select(e => e.Tag));
        Assert.Equal("Bulgarian (Phonetic), Bulgarian, Bulgarian (Typewriter)", entries[0].Layouts);
    }

    // the tag selected before the list was made again; the row selected after
    [Theory]
    [InlineData("bg-BG", 1)]
    [InlineData("RU-ru", 2)]
    [InlineData("de-DE", 0)]
    [InlineData(null, 0)]
    public void TheSelectionStaysOnItsLanguageWhileItIsThere(string? tag, int row) =>
        Assert.Equal(row, LanguagesPage.Reselect(LanguagesPage.Merge(Installed, [], ForTag), tag));

    [Fact]
    public void ALayoutAddedRemovedOrMovedInWindowsChangesTheList()
    {
        InputLayout english = new(0x04090409, "EN", "US", "en-US", "", ""), bulgarian = new(0x04020402, "BG", "BG", "bg-BG", "", "");
        InputLayout[] before = [english, bulgarian];
        Assert.True(LanguagesPage.SameLayouts(before, [new(0x04090409, "EN", "US", "en-US", "", ""), bulgarian]));
        Assert.False(LanguagesPage.SameLayouts(before, [english, bulgarian, new(0x04190419, "RU", "RU", "ru-RU", "", "")]));
        Assert.False(LanguagesPage.SameLayouts(before, [english]));
        Assert.False(LanguagesPage.SameLayouts(before, [bulgarian, english]));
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

    // the swatch colors of the rows (the last one not installed); the selected row; the note
    [Theory]
    [InlineData(new uint[] { 1, 2, 3, 2 }, 0, "")]
    [InlineData(new uint[] { 1, 2, 2, 2 }, 1, "Same color as Russian (Russia).")]
    [InlineData(new uint[] { 2, 2, 2, 2 }, 1, "Same color as English (United States), Russian (Russia).")]
    [InlineData(new uint[] { 1, 2, 3, 2 }, 3, "")]
    [InlineData(new uint[] { 1, 2, 3, 2 }, -1, "")]
    public void ANoteNamesTheOtherInstalledLanguagesOfTheSameColor(uint[] colors, int selected, string note)
    {
        LanguageEntry[] entries = LanguagesPage.Merge(Installed, [new("de-DE")], ForTag);
        Assert.Equal(note, LanguagesPage.SameColor(entries, colors, selected));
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

    // countries sort as the language sorts, not by their code points
    [Theory]
    [InlineData("Éire", "Zambia", "en-US", -1)]
    [InlineData("albania", "Algeria", "en-US", -1)]
    [InlineData("Åland", "Zambia", "en-US", -1)]
    [InlineData("Åland", "Zambia", "sv-SE", 1)]
    [InlineData("Malta", "MALTA", "en-US", 0)]
    public void CountryNamesSortInTheLanguage(string a, string b, string locale, int order)
    {
        Assert.Equal(order, Math.Sign(LanguagesPage.CompareNames(a, b, locale)));
    }

    [Theory]
    [InlineData(356, false)]
    [InlineData(314, true)]
    public void TheDetailIsMadeFromTheLanguageRowsAndTheListTakesTheRest(int pageHeight, bool compact)
    {
        LanguagesLayout plan = LanguagesPage.Plan(pageHeight, compact);
        // a row per language row with a label, in their order; the country goes with the flag's list
        Assert.Equal(["Color", "Text", "Flag", "Show the bubble for this language"],
            Schema.LanguageRows.Where(r => r.Label.Length > 0).Select(r => r.Label));
        Assert.Equal(-1, plan.RowY[Array.FindIndex(Schema.LanguageRows, r => r.Name == "FlagCountry")]);
        // no title: the first row a group's gap under the list, the note's line, then the buttons
        int[] tops = [.. plan.RowY.Where(y => y >= 0), plan.NoteY, plan.ButtonsY];
        Assert.Equal(plan.ListHeight + (compact ? 6 : 12), tops[0]);
        for (int i = 1; i < tops.Length; i++)
            Assert.True(tops[i] >= tops[i - 1] + 17, $"line {i} at {tops[i]}");
        Assert.True(plan.ButtonsY >= plan.NoteY + 17);
        // the page ends where the tallest other tab ends, so the window grows by nothing
        Assert.Equal(pageHeight, plan.ButtonsY + 23);
    }
}
