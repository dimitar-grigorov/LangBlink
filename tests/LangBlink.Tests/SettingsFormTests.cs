using LangBlink.Settings;
using static Windows.Win32.PInvoke;

namespace LangBlink.Tests;

public class SettingsFormTests
{
    static SettingRow Row(string name) => Schema.Rows.Single(r => r.Name == name);

    [Fact]
    public void TheLinesAreTheSchemaRowsInOrderUnderTheirGroupTitles()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        Assert.Equal(Schema.Rows, lines.Where(l => l.Row is not null).Select(l => l.Row!));
        Assert.Equal(
        [
            Strings.GroupIndicator, Strings.GroupPosition, Strings.GroupLook, Strings.GroupGeneral, Strings.GroupTiming,
            Strings.GroupBehaviour, Strings.GroupTray, Strings.GroupUpdates, Strings.GroupDiagnostics,
        ], lines.Where(l => l.Row is null).Select(l => l.Text));
        Assert.All(lines.Where(l => l.Row is not null), l => Assert.Same(Schema.Rows[l.Index], l.Row));
        // a title comes right before its group's first row
        for (int i = 0; i < lines.Length; i++)
            if (lines[i].Row is null)
                Assert.Equal(lines[i].Text, lines[i + 1].Row!.Group);
    }

    [Fact]
    public void EachTabHoldsItsRowsFromTheTopDown()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        Assert.All(lines.Where(l => l.Row is not null),
            l => Assert.Equal(l.Row!.Tab == Strings.TabBasic ? 0 : 1, l.Tab));
        foreach (int tab in new[] { 0, 1 })
        {
            int[] tops = [.. lines.Where(l => l.Tab == tab).Select(l => l.Y)];
            Assert.Equal(0, tops[0]);
            // no line starts before the one above it ends; a title is the lower of the two kinds
            for (int i = 1; i < tops.Length; i++)
                Assert.True(tops[i] >= tops[i - 1] + 22, $"tab {tab}, line {i}");
        }
    }

    [Fact]
    public void AProfileHasNoStartWithWindows()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: false);
        Assert.DoesNotContain(lines, l => l.Row is not null && !l.Row.Stored);
        Assert.Equal(Schema.Rows.Length - 1, lines.Count(l => l.Row is not null));
        // its group keeps the other row
        Assert.Contains(lines, l => l.Row is null && l.Text == Strings.GroupGeneral);
        Assert.True(SettingsForm.PageHeight(lines) < SettingsForm.PageHeight(SettingsForm.Plan(autostart: true)));
    }

    [Fact]
    public void ThePageIsAsHighAsItsTallerTab()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        Assert.Equal(lines.Max(l => l.Y) + 23, SettingsForm.PageHeight(lines));
        Assert.Equal(0, lines.MaxBy(l => l.Y)!.Tab);
    }

    [Fact]
    public void AMnemonicIsAWordsFirstFreeLetterThenAnyFreeLetter() =>
        Assert.Equal(["&Content", "C&olours", "&Flag size", "Check for &updates", "Co&lours"],
            SettingsForm.Mnemonics(["Content", "Colours", "Flag size", "Check for updates", "Colours"]));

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
            FormLine[] lines = SettingsForm.Plan(autostart, Strings.ButtonReset);
            foreach (int tab in new[] { 0, 1 })
            {
                string[] labels = [.. lines.Where(l => l.Tab == tab && l.Row is not null).Select(l => l.Text)];
                Assert.All(labels, l => Assert.Single(l, c => c == '&'));
                char[] letters = [.. labels.Append(Strings.ButtonReset)
                    .Select(l => char.ToUpperInvariant(l[l.IndexOf('&') + 1]))];
                Assert.Equal(letters.Length, letters.Distinct().Count());
            }
            Assert.All(lines.Where(l => l.Row is not null), l => Assert.Equal(l.Row!.Label, l.Text.Replace("&", "")));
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
        SettingChoice[] entries = SettingsForm.Entries(Row("Indicator"), IndicatorChoice.Centre);
        Assert.Equal([Strings.IndicatorCentre, Strings.IndicatorNever], entries.Select(e => e.Label));
        Assert.Equal(1, SettingsForm.IndexOf(entries, IndicatorChoice.Never));
        Assert.Equal(-1, SettingsForm.IndexOf(entries, IndicatorChoice.CaretOnly));
        Assert.Equal(IndicatorChoice.Never, SettingsForm.FromIndex(entries, 1));
        Assert.Null(SettingsForm.FromIndex(entries, -1));
        Assert.Null(SettingsForm.FromIndex(entries, 2));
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
        Assert.All(Schema.Rows.Where(r => r.Name is not ("FlagSize" or "TextSize")),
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
    public void AHintTakesThreeLinesUnderItsRowAndPushesTheNextGroupDown()
    {
        FormLine[] lines = SettingsForm.Plan(autostart: true);
        int tray = Array.FindIndex(lines, l => l.Row?.Name == "TrayStyle");
        Assert.Equal(Strings.HintTrayIcon, lines[tray].Row!.Hint);
        Assert.Equal(23 + 4 + 48, lines[tray].Height);
        // the next group's title, a group gap below the hint
        Assert.Null(lines[tray + 1].Row);
        Assert.Equal(lines[tray].Y + lines[tray].Height + 12, lines[tray + 1].Y);
        Assert.All(lines.Where(l => l.Row is not null && l.Row.Hint.Length == 0), l => Assert.Equal(23, l.Height));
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
        Assert.DoesNotContain(lines.Where(l => l.Tab == 1 && l.Row is not null),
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
        Assert.DoesNotContain(lines.Where(l => l.Tab == 0 && l.Row is not null && l.Text.Contains('&')),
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
        Assert.Contains("<a>Open taskbar settings</a>", tray.Hint);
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
}
