using LangBlink.Settings;
using static Windows.Win32.PInvoke;

namespace LangBlink.Tests;

public class SettingsFormTests
{
    static SettingRow Row(string name) => Schema.Rows.Single(r => r.Name == name);

    const string Others = Strings.ButtonReset + Strings.KeepPreview;

    [Fact]
    public void TheLinesAreTheSchemaRowsInOrderUnderTheirGroupTitles()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        Assert.Equal(Schema.Rows, lines.Where(l => l.Row is not null).Select(l => l.Row!));
        Assert.Equal(
        [
            Strings.GroupShow, Strings.GroupPosition, Strings.GroupTiming, Strings.GroupBehavior,
            Strings.GroupStyle, Strings.GroupSize,
            Strings.GroupStartup, Strings.GroupTaskbar, Strings.GroupUpdates, Strings.GroupTroubleshooting,
        ], lines.Where(l => l.IsTitle).Select(l => l.Text));
        Assert.All(lines.Where(l => l.Row is not null), l => Assert.Same(Schema.Rows[l.Index], l.Row));
        // a title comes right before its group's first row
        for (int i = 0; i < lines.Length; i++)
            if (lines[i].IsTitle)
                Assert.Equal(lines[i].Text, lines[i + 1].Row!.Group);
    }

    [Fact]
    public void TheTabsHoldWhatTheyAreNamedFor()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        string[] Names(int tab) => [.. lines.Where(l => l.Tab == tab && l.Row is not null).Select(l => l.Row!.Name)];
        Assert.Equal([Strings.TabIndicator, Strings.TabAppearance, Strings.TabLanguages, Strings.TabApp], Schema.Tabs);
        Assert.Equal(["Indicator", "Content", "ShowOn", "PositionX", "PositionY", "DurationMs", "FadeOutMs",
            "ShowOnWindowChange", "HideInFullScreen"], Names(0));
        Assert.Equal(["Theme", "BackgroundColor", "TextColor", "LanguageColor", "Opacity", "BorderWidth", "FlagSize",
            "TextSize", "Padding"], Names(1));
        // the Languages tab is LanguagesPage's, with no schema rows
        Assert.Equal(2, LanguagesPage.Tab);
        Assert.DoesNotContain(lines, l => l.Tab == 2);
        Assert.Equal(["", "TrayStyle", "UpdateCheckDays", "UpdateAutomatically", "DiagnosticLog"], Names(3));
    }

    [Fact]
    public void EachTabHoldsItsRowsFromTheTopDown()
    {
        foreach (bool compact in new[] { false, true })
        {
            FormLine[] lines = SettingsForm.Plan(autostart: true, compact: compact);
            Assert.All(lines.Where(l => l.Row is not null), l => Assert.Equal(Array.IndexOf(Schema.Tabs, l.Row!.Tab), l.Tab));
            foreach (int tab in new[] { 0, 1, 3 })
            {
                FormLine[] onTab = [.. lines.Where(l => l.Tab == tab)];
                Assert.Equal(0, onTab[0].Y);
                // no line starts before the one above it ends
                for (int i = 1; i < onTab.Length; i++)
                    Assert.True(onTab[i].Y >= onTab[i - 1].Y + onTab[i - 1].Height, $"tab {tab}, line {i}");
            }
        }
    }

    [Fact]
    public void TheWindowsOwnLinesSitWhereTheyBelong()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        FormLine problem = lines.Single(l => l.Extra?.Text == Strings.ProblemLinks);
        FormLine about = lines.Single(l => l.Extra is not null && l.Extra.Text.Contains("GPL-3.0"));
        // "Keep preview shown" is the window's, under the tabs: Appearance ends with its last setting
        Assert.Equal("Padding", lines.Last(l => l.Tab == 1).Row!.Name);
        Assert.Equal(2, lines.Count(l => l.Extra is not null));
        // the problem links under the log, the version line last on App
        int log = Array.FindIndex(lines, l => l.Row?.Name == "DiagnosticLog");
        Assert.Same(problem, lines[log + 1]);
        Assert.Same(about, lines[^1]);
        Assert.Equal(3, about.Tab);
        Assert.Equal(problem.Y + problem.Height + 12, about.Y);
        Assert.Equal([SettingsForm.IdProblemLinks, SettingsForm.IdAbout],
            new[] { problem, about }.Select(l => SettingsForm.IdExtraFirst + l.Index));
        Assert.Contains($"LangBlink {BuildInfo.Version}", about.Text);
        Assert.Contains("<a>GitHub</a>", about.Text);
        Assert.Equal(2, problem.Text.Split("<a>").Length - 1);
    }

    [Fact]
    public void AProfileHasNoStartWithWindowsNorItsGroup()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: false);
        Assert.DoesNotContain(lines, l => l.Row is not null && !l.Row.Stored);
        Assert.Equal(Schema.Rows.Length - 1, lines.Count(l => l.Row is not null));
        Assert.DoesNotContain(lines, l => l.IsTitle && l.Text == Strings.GroupStartup);
        Assert.Equal(Strings.GroupTaskbar, lines.First(l => l.Tab == 3).Text);
    }

    [Fact]
    public void ThePageIsAsHighAsItsTallestTab()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        Assert.Equal(lines.Max(l => l.Y + l.Height), SettingsForm.PageHeight(lines));
        Assert.Equal(0, lines.MaxBy(l => l.Y + l.Height)!.Tab);
    }

    [Fact]
    public void CompactSpacingKeepsTheLinesAndSavesHeight()
    {
        FormLine[] normal = SettingsForm.Plan(autostart: true, Others), compact = SettingsForm.Plan(autostart: true, Others, compact: true);
        Assert.Equal(normal.Select(l => (l.Tab, l.Text, l.Index)), compact.Select(l => (l.Tab, l.Text, l.Index)));
        Assert.Equal(356, SettingsForm.PageHeight(normal));
        Assert.Equal(314, SettingsForm.PageHeight(compact));
    }

    // a font of 6 DIPs a character, and a wider one
    static int Narrow(string text) => 6 * text.Length;
    static int Wide(string text) => 11 * text.Length;

    [Fact]
    public void ATabsLabelColumnIsItsLongestLabelPlusWindowsGap()
    {
        SettingsForm.Columns[] columns = SettingsForm.Measure(SettingsForm.Plan(autostart: true, Others), Narrow);
        Assert.Equal(6 * Strings.LabelPositionX.Length + 5, columns[0].Label);
        Assert.Equal(6 * Strings.LabelOpacity.Length + 5, columns[1].Label);
        Assert.Equal(6 * Strings.LabelUpdateCheck.Length + 5, columns[3].Label);
        // the check boxes span the row and take no part; the Languages tab measures its own
        Assert.Equal(new SettingsForm.Columns(0, 0), columns[2]);
        Assert.Equal(5, SettingsForm.LabelGap);
        Assert.Equal(6 * "Color".Length + 5, SettingsForm.LabelColumn(["&Color", "Text", "Flag"], Narrow));
    }

    [Fact]
    public void ATabsListsAndColorButtonsShareTheWidthOfTheWidestEntry()
    {
        foreach (Func<string, int> width in new[] { Narrow, Wide })
        {
            SettingsForm.Columns[] columns = SettingsForm.Measure(SettingsForm.Plan(autostart: true, Others), width);
            for (int tab = 0; tab < Schema.Tabs.Length; tab++)
            {
                SettingRow[] rows = [.. Schema.Rows.Where(r => r.Tab == Schema.Tabs[tab] && !r.CheckBox)];
                // each list holds its widest entry, and the color button its text beside the swatch
                foreach (SettingRow row in rows.Where(r => r.Kind == SettingKind.Choice))
                    Assert.True(SettingsForm.ListWidth(row, width) > row.Choices.Max(c => width(c.Label)));
                // the tab's fields share the width of the widest
                int widest = rows.Select(r => r.Kind == SettingKind.Choice ? SettingsForm.ListWidth(r, width)
                    : r.Kind == SettingKind.Color ? SettingsForm.ColorButtonWidth(width) : 0).DefaultIfEmpty(0).Max();
                Assert.Equal(widest, columns[tab].Field);
            }
            Assert.True(SettingsForm.ColorButtonWidth(width) > width(Strings.ButtonChangeColor));
        }
        // a number the list names only when it holds it counts too
        Assert.True(SettingsForm.ListWidth(Row("UpdateCheckDays"), Narrow) > Narrow("Every 60 days"));
    }

    [Fact]
    public void AFieldStaysOnThePageAndIsNoWiderThanItsContent()
    {
        foreach (Func<string, int> width in new[] { Narrow, Wide })
            foreach (SettingsForm.Columns column in SettingsForm.Measure(SettingsForm.Plan(autostart: true, Others), width))
            {
                int reserve = SettingsForm.ChoiceButtonWidth + SettingsForm.UnitGap;
                int field = SettingsForm.FieldWidth(column, column.Field, reserve);
                Assert.True(field <= column.Field);
                Assert.True(SettingsForm.Indent + column.Label + field + reserve <= SettingsForm.PageWidth);
            }
        // in the narrow font nothing is cut: every tab's lists keep their width beside "Check now"
        Assert.All(SettingsForm.Measure(SettingsForm.Plan(autostart: true, Others), Narrow), c => Assert.Equal(c.Field,
            SettingsForm.FieldWidth(c, c.Field, SettingsForm.ChoiceButtonWidth + SettingsForm.UnitGap)));
    }

    [Fact]
    public void AMnemonicIsAWordsFirstFreeLetterThenAnyFreeLetter() =>
        Assert.Equal(["&Content", "C&olors", "&Flag size", "Check for &updates", "Co&lors"],
            SettingsForm.Mnemonics(["Content", "Colors", "Flag size", "Check for updates", "Colors"]));

    [Fact]
    public void AMnemonicLeavesTheOthersAlone() =>
        Assert.Equal(["B&order", "&Reset"], SettingsForm.Mnemonics(["Border", "Reset"], "&Border and R&eset"));

    [Fact]
    public void ALabelWithoutAFreeLetterHasNoMnemonic() =>
        Assert.Equal(["&Ab", "A&b", "Ab", "%"], SettingsForm.Mnemonics(["Ab", "Ab", "Ab", "%"]));

    [Fact]
    public void TheMnemonicsOfATabDifferFromEachOtherAndFromTheButton()
    {
        foreach (bool autostart in new[] { true, false })
        {
            FormLine[] lines = SettingsForm.Plan(autostart, Others);
            for (int tab = 0; tab < Schema.Tabs.Length; tab++)
            {
                string[] labels = [.. lines.Where(l => l.Tab == tab && (l.Row is not null || l.IsCheckBox)).Select(l => l.Text)];
                Assert.All(labels, l => Assert.Single(l, c => c == '&'));
                string[] buttons = [.. lines.Where(l => l.Tab == tab && l.Row is { Button.Length: > 0 }).Select(l => l.Row!.Button)];
                char[] letters = [.. labels.Concat(buttons).Append(Strings.ButtonReset).Append(Strings.KeepPreview)
                    .Select(l => char.ToUpperInvariant(l[l.IndexOf('&') + 1]))];
                Assert.Equal(letters.Length, letters.Distinct().Count());
            }
            Assert.All(lines.Where(l => l.Row is not null), l => Assert.Equal(l.Row!.Label, l.Text.Replace("&", "")));
            // a link takes no mnemonic
            Assert.All(lines.Where(l => l.Extra is not null), l => Assert.Equal(l.Extra!.Text, l.Text));
        }
    }

    [Theory]
    [InlineData("Opacity", "25", 25)]
    [InlineData("Opacity", "025", 25)]
    [InlineData("Opacity", "0", 0)]
    [InlineData("Opacity", "100", 100)]
    [InlineData("Opacity", "101", null)]
    [InlineData("Opacity", "", null)]
    [InlineData("Opacity", "2 5", null)]
    [InlineData("Opacity", "-5", null)]
    [InlineData("Opacity", "9999999999", null)]
    [InlineData("DurationMs", "80", null)]
    [InlineData("DurationMs", "800", 800)]
    [InlineData("FlagSize", "7", null)]
    [InlineData("FlagSize", "8", 8)]
    public void AnEditsTextIsAValueOnlyWithinTheLimits(string name, string text, int? value) =>
        Assert.Equal(value, SettingsForm.FromText(Row(name), text));

    [Fact]
    public void AListHoldsOnlyTheChoicesThisBuildOffers()
    {
        SettingChoice[] entries = SettingsForm.Entries(Row("Indicator"), IndicatorChoice.Center);
        Assert.Equal([Strings.IndicatorCenter, Strings.IndicatorNever], entries.Select(e => e.Label));
        Assert.Equal(1, SettingsForm.IndexOf(entries, IndicatorChoice.Never));
        Assert.Equal(-1, SettingsForm.IndexOf(entries, IndicatorChoice.CaretOnly));
        Assert.Equal(IndicatorChoice.Never, SettingsForm.FromIndex(entries, 1));
        Assert.Null(SettingsForm.FromIndex(entries, -1));
        Assert.Null(SettingsForm.FromIndex(entries, 2));
    }

    [Fact]
    public void TheColorsListEndsWithCustomWhoseColorRowsFollowIt()
    {
        Assert.Equal(["Dark", "Light", "Follow Windows", "Custom"],
            SettingsForm.Entries(Row("Theme"), ThemeChoice.Custom).Select(e => e.Label));
        Assert.Equal(["Off", "Side bar", "Tinted background", "Colored border"],
            SettingsForm.Entries(Row("LanguageColor"), 0).Select(e => e.Label));
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        int theme = Array.FindIndex(lines, l => l.Row?.Name == "Theme");
        Assert.Equal(["BackgroundColor", "TextColor", "LanguageColor"], lines[(theme + 1)..(theme + 4)].Select(l => l.Row!.Name));
    }

    // value; whether "Automatic" is checked; the color the swatch shows
    [Theory]
    [InlineData(-1, true, 0xFFFFFF)]
    [InlineData(0x123456, false, 0x123456)]
    public void TheTextColorIsAutomaticAtMinusOneAndShowsTheColorItStandsFor(int value, bool automatic, int shown)
    {
        SettingRow text = Row("TextColor");
        var settings = new Settings.Settings { Theme = ThemeChoice.Custom, BackgroundColor = 0x202020, TextColor = value };
        Assert.Equal(automatic, value == -1);
        Assert.Equal(shown, SettingsForm.Shown(text, settings));
        // a light background makes the automatic text dark
        Assert.Equal(0x1E1E1E, SettingsForm.Shown(text, new Settings.Settings { BackgroundColor = 0xF0F0F0 }));
        // the background has no automatic color
        Assert.Null(Row("BackgroundColor").AutoColor);
        Assert.Equal(0, Row("BackgroundColor").Min);
        Assert.Equal(-1, text.Min);
    }

    [Theory]
    [InlineData(ThemeChoice.Dark, false)]
    [InlineData(ThemeChoice.Light, false)]
    [InlineData(ThemeChoice.MatchWindows, false)]
    [InlineData(ThemeChoice.Custom, true)]
    public void TheColorRowsAreUsedWithCustomOnly(int theme, bool used)
    {
        var settings = new Settings.Settings { Theme = theme };
        Assert.Equal(used, SettingsForm.Enabled(Row("BackgroundColor"), settings));
        Assert.Equal(used, SettingsForm.Enabled(Row("TextColor"), settings));
        Assert.True(SettingsForm.Enabled(Row("LanguageColor"), settings));
    }

    [Fact]
    public void AColorsButtonAndItsAutomaticAreItsEdits()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        int Index(string name) => Array.IndexOf(Schema.Rows, Row(name));
        int Line(string name) => Array.FindIndex(lines, l => l.Row?.Name == name);
        Assert.Equal(Line("TextColor"), SettingsForm.Changed(lines, SettingsForm.IdFirst + Index("TextColor"), BN_CLICKED));
        Assert.Equal(Line("TextColor"), SettingsForm.Changed(lines, SettingsForm.IdButtonFirst + Index("TextColor"), BN_CLICKED));
        Assert.Equal(Line("BackgroundColor"),
            SettingsForm.Changed(lines, SettingsForm.IdFirst + Index("BackgroundColor"), BN_CLICKED));
        // the background has no "Automatic", and a color applies at once
        Assert.Equal(-1, SettingsForm.Changed(lines, SettingsForm.IdButtonFirst + Index("BackgroundColor"), BN_CLICKED));
        Assert.False(SettingsForm.Delayed(lines, SettingsForm.IdFirst + Index("TextColor"), BN_CLICKED));
        Assert.Equal("TextColor auto -> #FFFFFF", Schema.Changes(new Settings.Settings(),
            SettingsForm.With(new Settings.Settings(), Row("TextColor"), 0xFFFFFF)!));
    }

    [Fact]
    public void EveryChoiceOfAListGoesToItsEntryAndBack()
    {
        foreach (SettingRow row in Schema.Rows.Where(r => r.Kind == SettingKind.Choice))
        {
            SettingChoice[] entries = SettingsForm.Entries(row, row.Default);
            Assert.Equal(row.Choices.Where(c => c.Available), entries);
            foreach (SettingChoice choice in entries)
                Assert.Equal(choice.Value, SettingsForm.FromIndex(entries, SettingsForm.IndexOf(entries, choice.Value)));
        }
    }

    [Fact]
    public void ANumberOfDaysTheListDoesNotNameGetsItsOwnEntryInOrder()
    {
        SettingRow row = Row("UpdateCheckDays");
        Assert.Equal(4, SettingsForm.Entries(row, 7).Length);
        SettingChoice[] entries = SettingsForm.Entries(row, 14);
        Assert.Equal([0, 1, 7, 14, 30], entries.Select(e => e.Value));
        Assert.Equal("Every 14 days", entries[3].Label);
        Assert.Equal(14, SettingsForm.FromIndex(entries, SettingsForm.IndexOf(entries, 14)));
        Assert.Equal([0, 1, 7, 30, 45], SettingsForm.Entries(row, 45).Select(e => e.Value));
    }

    [Theory]
    [InlineData(ContentChoice.FlagAndCode, true, true)]
    [InlineData(ContentChoice.CodeOnly, false, true)]
    [InlineData(ContentChoice.FlagOnly, true, false)]
    public void ASizeThatShowsNothingIsDisabled(int content, bool flagSize, bool textSize)
    {
        var settings = new Settings.Settings { Content = content };
        Assert.Equal(flagSize, SettingsForm.Enabled(Row("FlagSize"), settings));
        Assert.Equal(textSize, SettingsForm.Enabled(Row("TextSize"), settings));
        // the color rows wait for Custom
        Assert.All(Schema.Rows.Where(r => r.Name is not ("FlagSize" or "TextSize") && r.Kind != SettingKind.Color),
            r => Assert.True(SettingsForm.Enabled(r, settings)));
    }

    [Fact]
    public void ResetGivesTheDefaultsButLeavesAutostart()
    {
        var settings = new Settings.Settings
        {
            Opacity = 25, Content = ContentChoice.CodeOnly, DurationMs = 2000, Autostart = 1,
        };
        Settings.Settings reset = Schema.Reset(settings);
        Assert.Equal("Start with Windows=1", Schema.Describe(reset));
        // the settings in force stay as they are until the change is applied
        Assert.Equal(25, settings.Opacity);
    }

    [Fact]
    public void AHintTakesOneLineUnderItsRowAndPushesTheNextGroupDown()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        int tray = Array.FindIndex(lines, l => l.Row?.Name == "TrayStyle");
        Assert.Equal(Strings.HintTrayIcon, lines[tray].Row!.Hint);
        Assert.Equal(23 + 4 + 17, lines[tray].Height);
        // the next group's title, a group gap below the hint
        Assert.Null(lines[tray + 1].Row);
        Assert.Equal(lines[tray].Y + lines[tray].Height + 12, lines[tray + 1].Y);
        Assert.All(lines.Where(l => l.Row is not null && l.Row.Hint.Length == 0), l => Assert.Equal(23, l.Height));
    }

    // a hidden icon is reached by starting the app again; the others by the taskbar settings' link
    [Theory]
    [InlineData(TrayChoice.Hidden, Strings.HintTrayHidden)]
    [InlineData(TrayChoice.Flag, Strings.HintTrayIcon)]
    [InlineData(TrayChoice.Code, Strings.HintTrayIcon)]
    public void TheTrayHintFollowsTheTrayStyle(int style, string hint)
    {
        SettingRow tray = Row("TrayStyle");
        Assert.Equal(hint, tray.HintOf(new Settings.Settings { TrayStyle = style }));
        // the control starts as a link, so that the link works once it shows
        Assert.True(tray.HintLinks);
        Assert.DoesNotContain("<a>", Strings.HintTrayHidden);
        Assert.Equal("Start LangBlink again to open the settings.", Strings.HintTrayHidden);
    }

    [Fact]
    public void ARowsButtonKeepsItsMnemonicAndReportsItsPress()
    {
        SettingRow log = Row("DiagnosticLog");
        int index = Array.IndexOf(Schema.Rows, log);
        Assert.Equal(Strings.ButtonOpenLogFolder, log.Button);
        Assert.NotNull(log.Press);
        FormLine[] lines = SettingsForm.Plan(autostart: true, Strings.ButtonReset);
        char letter = char.ToUpperInvariant(log.Button[log.Button.IndexOf('&') + 1]);
        Assert.DoesNotContain(lines.Where(l => l.Tab == 3 && l.Row is not null),
            l => char.ToUpperInvariant(l.Text[l.Text.IndexOf('&') + 1]) == letter);
        // BN_CLICKED is 0
        Assert.Same(log, SettingsForm.Pressed(SettingsForm.IdButtonFirst + index, 0));
        Assert.Null(SettingsForm.Pressed(SettingsForm.IdButtonFirst + index, 1));
        Assert.Null(SettingsForm.Pressed(SettingsForm.IdButtonFirst + index - 1, 0));
        Assert.Null(SettingsForm.Pressed(SettingsForm.IdFirst + index, 0));
        Assert.Null(SettingsForm.Pressed(SettingsForm.IdButtonFirst + Schema.Rows.Length, 0));
    }

    [Fact]
    public void TheUpdateCheckHasCheckNowWithAMnemonicOfItsOwn()
    {
        SettingRow check = Row("UpdateCheckDays");
        int index = Array.IndexOf(Schema.Rows, check);
        Assert.Equal(Strings.ButtonCheckNow, check.Button);
        Assert.NotNull(check.Press);
        FormLine[] lines = SettingsForm.Plan(autostart: true, Strings.ButtonReset);
        char letter = char.ToUpperInvariant(check.Button[check.Button.IndexOf('&') + 1]);
        Assert.DoesNotContain(lines.Where(l => l.Tab == 3 && l.Row is not null && l.Text.Contains('&')),
            l => char.ToUpperInvariant(l.Text[l.Text.IndexOf('&') + 1]) == letter);
        Assert.Same(check, SettingsForm.Pressed(SettingsForm.IdButtonFirst + index, 0));
    }

    [Fact]
    public void OnlyAControlsOwnChangeMessageIsAnEdit()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        int Id(string name) => SettingsForm.IdFirst + Array.IndexOf(Schema.Rows, Row(name));
        int Line(string name) => Array.FindIndex(lines, l => l.Row?.Name == name);
        Assert.Equal(Line("Opacity"), SettingsForm.Changed(lines, Id("Opacity"), EN_CHANGE));
        Assert.Equal(Line("Content"), SettingsForm.Changed(lines, Id("Content"), CBN_SELCHANGE));
        Assert.Equal(Line("DiagnosticLog"), SettingsForm.Changed(lines, Id("DiagnosticLog"), BN_CLICKED));
        // another kind's message, or the edit losing the focus
        Assert.Equal(-1, SettingsForm.Changed(lines, Id("Opacity"), BN_CLICKED));
        Assert.Equal(-1, SettingsForm.Changed(lines, Id("Opacity"), EN_KILLFOCUS));
        Assert.Equal(-1, SettingsForm.Changed(lines, Id("Content"), EN_CHANGE));
        Assert.Equal(-1, SettingsForm.Changed(lines, Id("DiagnosticLog"), CBN_SELCHANGE));
        // a row's button, the Reset button, and a row a profile does not have
        Assert.Equal(-1, SettingsForm.Changed(lines, Id("DiagnosticLog") - SettingsForm.IdFirst + SettingsForm.IdButtonFirst,
            BN_CLICKED));
        Assert.Equal(-1, SettingsForm.Changed(lines, SettingsWindow.IdReset, BN_CLICKED));
        int autostart = SettingsForm.IdFirst + Array.FindIndex(Schema.Rows, r => !r.Stored);
        Assert.Equal(-1, SettingsForm.Changed(SettingsForm.Plan(autostart: false), autostart, BN_CLICKED));
        Assert.NotEqual(-1, SettingsForm.Changed(lines, autostart, BN_CLICKED));
    }

    [Fact]
    public void AnEditGivesACopyWithTheOneValueChanged()
    {
        var current = new Settings.Settings { Opacity = 85 };
        Settings.Settings next = SettingsForm.With(current, Row("Opacity"), 40)!;
        Assert.NotSame(current, next);
        Assert.Equal(85, current.Opacity);
        Assert.Equal("Opacity 85 -> 40", Schema.Changes(current, next));
        // an edit halfway through a number
        Assert.Null(SettingsForm.With(current, Row("Opacity"), null));
    }

    [Fact]
    public void TheTrayIconsHintLinksToTheTaskbarSettings()
    {
        SettingRow tray = Row("TrayStyle");
        int index = Array.IndexOf(Schema.Rows, tray);
        Assert.True(tray.HintLinks);
        Assert.Equal("Not in view? <a>Taskbar settings › Other system tray icons</a>", tray.Hint);
        Assert.NotNull(tray.Press);
        Assert.Single(Schema.Rows, r => r.HintLinks);
        // NM_CLICK, for a click and for Enter
        const uint Click = unchecked((uint)-2), Return = unchecked((uint)-4);
        Assert.Same(tray, SettingsForm.Linked(SettingsForm.IdButtonFirst + index, Click));
        Assert.Null(SettingsForm.Linked(SettingsForm.IdButtonFirst + index, Return));
        Assert.Null(SettingsForm.Linked(SettingsForm.IdButtonFirst + index + 1, Click));
        Assert.Null(SettingsForm.Linked(SettingsForm.IdFirst + index, Click));
        // a button's row is pressed through Pressed, not as a link
        Assert.Null(SettingsForm.Pressed(SettingsForm.IdButtonFirst + index, 0));
    }

    // the stored value; whether the box shows checked; the value a check gives, and an uncheck
    [Theory]
    [InlineData(IndicatorChoice.Center, true)]
    [InlineData(IndicatorChoice.Never, false)]
    public void ShowTheIndicatorIsACheckBoxThatKeepsTheRegistrysMeaning(int stored, bool on)
    {
        SettingRow row = Row("Indicator");
        Assert.True(row.CheckBox);
        Assert.Equal(SettingKind.Choice, row.Kind);
        Assert.Equal(on, row.Checked(stored));
        Assert.Equal(IndicatorChoice.Center, row.FromCheck(true));
        Assert.Equal(IndicatorChoice.Never, row.FromCheck(false));
        // only the two choices this build offers, so the box says all there is
        Assert.Equal([IndicatorChoice.Center, IndicatorChoice.Never], SettingsForm.Entries(row, stored).Select(e => e.Value));
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        int id = SettingsForm.IdFirst + Array.IndexOf(Schema.Rows, row);
        Assert.Equal(Array.FindIndex(lines, l => l.Row == row), SettingsForm.Changed(lines, id, BN_CLICKED));
        Assert.Equal(-1, SettingsForm.Changed(lines, id, CBN_SELCHANGE));
    }

    [Fact]
    public void ASwitchIsZeroOrOne()
    {
        SettingRow row = Row("DiagnosticLog");
        Assert.True(row.CheckBox);
        Assert.Equal(1, row.FromCheck(true));
        Assert.Equal(0, row.FromCheck(false));
        Assert.True(row.Checked(1));
        Assert.False(row.Checked(0));
        Assert.All(Schema.Rows.Where(r => r.Kind != SettingKind.Switch && r.Name != "Indicator"), r => Assert.False(r.CheckBox));
    }

    [Fact]
    public void OnlyTypingInANumberWaitsForAPause()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        int Id(string name) => SettingsForm.IdFirst + Array.IndexOf(Schema.Rows, Row(name));
        Assert.True(SettingsForm.Delayed(lines, Id("Opacity"), EN_CHANGE));
        Assert.True(SettingsForm.Delayed(lines, Id("DurationMs"), EN_CHANGE));
        Assert.False(SettingsForm.Delayed(lines, Id("Opacity"), EN_KILLFOCUS));
        Assert.False(SettingsForm.Delayed(lines, Id("Content"), CBN_SELCHANGE));
        Assert.False(SettingsForm.Delayed(lines, Id("Indicator"), BN_CLICKED));
        Assert.False(SettingsForm.Delayed(lines, Id("DiagnosticLog"), BN_CLICKED));
        Assert.False(SettingsForm.Delayed(lines, SettingsWindow.IdKeepPreview, BN_CLICKED));
        Assert.Equal(400u, Tuning.EditApplyMs);
    }
}
