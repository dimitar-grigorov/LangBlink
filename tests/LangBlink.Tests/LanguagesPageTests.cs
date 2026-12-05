using LangBlink.Layouts;
using LangBlink.Settings;

namespace LangBlink.Tests;

public class LanguagesPageTests
{
    static InputLayout Layout(string tag, string name, string layout, string code = "", string country = "",
        string klid = "") =>
        new(0x0409, code.Length > 0 ? code : tag[..2].ToUpperInvariant(), country.Length > 0 ? country : tag[3..], tag,
            name, layout, klid);

    static InputLayout ForTag(string tag) => Layout(tag, "", "");

    static readonly InputLayout[] Installed =
    [
        Layout("en-US", "English (United States)", "US"),
        Layout("bg-BG", "Bulgarian (Bulgaria)", "Bulgarian (Phonetic)", klid: "00020402"),
        Layout("ru-RU", "Russian (Russia)", "Russian"),
        Layout("BG-bg", "Bulgarian (Bulgaria)", "Bulgarian", klid: "00030402"),
        Layout("en-US", "English (United States)", ""),
    ];

    // One layout per language, so no layout rows.
    static readonly InputLayout[] Single = [Installed[0], Installed[1], Installed[2]];

    static LanguageEntry[] Languages(LanguageEntry[] entries) => [.. entries.Where(e => !e.IsLayout)];

    // installed, in Windows' order; stored tags; the rows' tags; which are installed; the layouts of each
    [Theory]
    [InlineData(new string[0], "en-US bg-BG ru-RU", "1 1 1")]
    [InlineData(new[] { "bg-BG", "ru-RU" }, "en-US bg-BG ru-RU", "1 1 1")]
    [InlineData(new[] { "fr-FR", "de-DE", "BG-BG" }, "en-US bg-BG ru-RU de-DE fr-FR", "1 1 1 0 0")]
    [InlineData(new[] { "zz-ZZ", "lcid-2C00" }, "en-US bg-BG ru-RU lcid-2C00 zz-ZZ", "1 1 1 0 0")]
    public void TheListIsTheInstalledLanguagesThenTheStoredOnesNotInstalled(string[] stored, string tags, string installed)
    {
        LanguageEntry[] entries = Languages(LanguagesPage.Merge(Installed, [.. stored.Select(t => new LanguageSettings(t))],
            ForTag));
        Assert.Equal(tags, string.Join(' ', entries.Select(e => e.Tag)));
        Assert.Equal(installed, string.Join(' ', entries.Select(e => e.Installed ? 1 : 0)));
    }

    [Fact]
    public void ALanguagesLayoutsAreGroupedByItsTagInWindowsOrder()
    {
        LanguageEntry[] entries = Languages(LanguagesPage.Merge(Installed, [new("de-DE")], ForTag));
        Assert.Equal(["en-US", "bg-BG", "ru-RU", "de-DE"], entries.Select(e => e.Tag));
        // the first layout stands for the language
        Assert.Same(Installed[1], entries[1].Layout);
        Assert.Equal("de-DE", entries[3].Name);
    }

    [Fact]
    public void ThreeLayoutsOfALanguageMakeOneRowWithARowForEachUnderItInWindowsOrder()
    {
        LanguageEntry[] entries = LanguagesPage.Merge(
        [
            Layout("bg-BG", "Bulgarian (Bulgaria)", "Bulgarian (Phonetic)", klid: "00020402"),
            Layout("en-US", "English (United States)", "US"),
            Layout("bg-BG", "Bulgarian (Bulgaria)", "Bulgarian", klid: "00030402"),
            Layout("bg-bg", "Bulgarian (Bulgaria)", "Bulgarian (Typewriter)", klid: "00000402"),
        ], [], ForTag);
        Assert.Equal(["bg-BG", @"bg-BG\00020402", @"bg-BG\00030402", @"bg-bg\00000402", "en-US"], entries.Select(e => e.Key));
        Assert.Equal([false, true, true, true, false], entries.Select(e => e.IsLayout));
        Assert.Equal(["Bulgarian (Bulgaria)", "Bulgarian (Phonetic)", "Bulgarian", "Bulgarian (Typewriter)", "English (United States)"],
            entries.Select(e => e.Name));
        // the layout named as the language has no short text
        Assert.Equal(["", "pho", "", "typ", ""], entries.Select(e => e.Automatic));
    }

    // the key selected before the list was made again; the row after (en-US and 2 layouts, bg-BG and 2, ru-RU)
    [Theory]
    [InlineData("bg-BG", 3)]
    [InlineData(@"bg-BG\00030402", 5)]
    [InlineData("RU-ru", 6)]
    [InlineData("de-DE", 0)]
    [InlineData(@"bg-BG\00000402", 0)]
    [InlineData(null, 0)]
    public void TheSelectionStaysOnItsLanguageOrLayoutWhileItIsThere(string? key, int row) =>
        Assert.Equal(row, LanguagesPage.Reselect(LanguagesPage.Merge(Installed, [], ForTag), key));

    // A layout added ahead of the one being typed for: its row now holds another layout, the text goes to the first.
    [Fact]
    public void ATextTypedBeforeTheListIsMadeAgainGoesToTheLayoutItWasTypedFor()
    {
        LanguageRow textRow = Schema.LanguageRows.Single(r => r.Name == "Text");
        LanguageEntry[] before = LanguagesPage.Merge(Installed, [], ForTag);
        int typedIn = LanguagesPage.Reselect(before, @"bg-BG\00020402");
        Func<Settings.Settings, Settings.Settings> edit = LanguagesPage.TextEdit(before[typedIn], textRow, "фон");
        LanguageEntry[] after = LanguagesPage.Merge(
            [Installed[0], Layout("bg-BG", "Bulgarian (Bulgaria)", "Bulgarian (Typewriter)", klid: "00000402"), .. Installed[1..]],
            [], ForTag);
        Assert.NotEqual(@"bg-BG\00020402", after[typedIn].Key);
        Settings.Settings next = edit(new Settings.Settings());
        Assert.Equal("фон", next.Language("bg-BG")!.Layout("00020402")!.Text);
        Assert.Null(next.Language("bg-BG")!.Layout("00000402"));
        Assert.Equal("", next.Language("bg-BG")!.Text);
        // a language's row binds its tag the same way
        LanguageEntry english = before[LanguagesPage.Reselect(before, "en-US")];
        Assert.Equal("ЕН", LanguagesPage.TextEdit(english, textRow, "ЕН")(new Settings.Settings()).Language("en-US")!.Text);
    }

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
    [InlineData("", 0, "", "English (United States)|EN|US")]
    [InlineData("ЕН", 0, "", "English (United States)|ЕН|US")]
    [InlineData("", FlagChoice.None, "", "English (United States)|EN|none")]
    [InlineData("", FlagChoice.Other, "GB", "English (United States)|EN|GB")]
    public void ARowShowsTheLanguageWhatTheBubbleShowsAndItsFlag(string text, int flag, string country, string columns)
    {
        var entry = new LanguageEntry(Installed[0], installed: true);
        var settings = new Settings.Settings
        {
            Languages = [new("en-US") { Text = text, Flag = flag, FlagCountry = country }],
        };
        Assert.Equal(columns, string.Join('|', LanguagesPage.Texts(entry, settings)));
    }

    // the language's text; the layout's; the columns of the layout's row
    [Theory]
    [InlineData("", "", "Bulgarian (Phonetic)|BG pho|")]
    [InlineData("БГ", "", "Bulgarian (Phonetic)|БГ pho|")]
    [InlineData("БГ", "фон", "Bulgarian (Phonetic)|БГ фон|")]
    public void ALayoutsRowShowsItsNameAndTheCodeWithItsShortTextAndLeavesTheFlagToItsLanguage(string text,
        string layoutText, string columns)
    {
        var entry = new LanguageEntry(Installed[1], installed: true, "pho", isLayout: true);
        var settings = new Settings.Settings
        {
            Languages = [new("bg-BG") { Text = text, Layouts = layoutText.Length > 0 ? [new("00020402") { Text = layoutText }] : [] }],
        };
        Assert.Equal(columns, string.Join('|', LanguagesPage.Texts(entry, settings)));
        var plain = new LanguageEntry(Installed[3], installed: true, "", isLayout: true);
        Assert.Equal("Bulgarian|BG|", string.Join('|', LanguagesPage.Texts(plain, new Settings.Settings())));
    }

    [Fact]
    public void ALanguageNotInstalledSaysSoAndARegionHasNoFlag()
    {
        var entry = new LanguageEntry(Layout("es-419", "Spanish (Latin America)", "", "ES", "419"), installed: false);
        Assert.Equal("Spanish (Latin America) (not installed)|ES|none",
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
        LanguageEntry[] entries = LanguagesPage.Merge(Single, [new("de-DE")], ForTag);
        Assert.Equal(note, LanguagesPage.SameColor(entries, colors, selected));
    }

    // A layout's row has its language's color and names the same languages, never its own language or layouts.
    [Fact]
    public void ALayoutsNoteIsItsLanguages()
    {
        LanguageEntry[] entries = LanguagesPage.Merge(Installed, [], ForTag);
        // en-US, its two layouts, bg-BG, its two layouts, ru-RU
        uint[] colors = [1, 1, 1, 2, 2, 2, 2];
        Assert.Equal("Same color as Russian (Russia).", LanguagesPage.SameColor(entries, colors, 4));
        Assert.Equal("Same color as Russian (Russia).", LanguagesPage.SameColor(entries, colors, 3));
        Assert.Equal("", LanguagesPage.SameColor(entries, colors, 1));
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
        Assert.Equal(["Color", "Text", "Flag"],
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
