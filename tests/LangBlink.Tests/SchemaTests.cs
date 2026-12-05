using System.Reflection;
using LangBlink.Settings;

namespace LangBlink.Tests;

public class SchemaTests
{
    [Fact]
    public void EveryFieldHasExactlyOneRow()
    {
        FieldInfo[] fields = typeof(Settings.Settings).GetFields(BindingFlags.Public | BindingFlags.Instance);
        Assert.Equal(fields.Length, Schema.Rows.Length);
        var seen = new HashSet<string>();
        foreach (SettingRow row in Schema.Rows)
        {
            var settings = new Settings.Settings();
            row.Field(settings) = 12345;
            FieldInfo[] changed = [.. fields.Where(f => (int)f.GetValue(settings)! == 12345)];
            Assert.Single(changed);
            Assert.True(seen.Add(changed[0].Name), changed[0].Name);
            // the registry value carries the field's name
            if (row.Stored)
                Assert.Equal(changed[0].Name, row.Name);
        }
    }

    [Fact]
    public void TheRegistryNamesAreTheDocumentedOnes() =>
        Assert.Equal(
        [
            "Indicator", "Content", "ShowOn", "PositionX", "PositionY", "DurationMs", "FadeOutMs",
            "ShowOnWindowChange", "HideInFullScreen", "Theme", "BackgroundColor", "TextColor", "LanguageColor",
            "Opacity", "BorderWidth", "FlagSize", "TextSize", "Padding", "", "TrayStyle", "UpdateCheckDays", "UpdateAutomatically",
            "DiagnosticLog",
        ], Schema.Rows.Select(r => r.Name));

    [Fact]
    public void EveryLanguageFieldHasExactlyOneRowNamedAfterIt()
    {
        FieldInfo[] fields = typeof(LanguageSettings).GetFields(BindingFlags.Public | BindingFlags.Instance);
        Assert.Equal(["Color", "Text", "Flag", "FlagCountry"], Schema.LanguageRows.Select(r => r.Name));
        Assert.Equal(fields.Length, Schema.LanguageRows.Length);
        var defaults = new LanguageSettings("bg-BG");
        foreach (LanguageRow row in Schema.LanguageRows)
        {
            var language = new LanguageSettings("bg-BG");
            if (row.Text is null)
                row.Field!(language) = 12345;
            else
                row.Text(language) = "changed";
            FieldInfo[] changed = [.. fields.Where(f => !Equals(f.GetValue(language), f.GetValue(defaults)))];
            Assert.Equal(row.Name, Assert.Single(changed).Name);
            Assert.True(row.IsDefault(defaults), row.Name);
            Assert.Equal(row.Kind is SettingKind.Text or SettingKind.Country, row.Text is not null);
        }
    }

    [Fact]
    public void EveryLayoutFieldHasExactlyOneRowNamedAfterItWhichTheLanguagesTextRowEdits()
    {
        FieldInfo[] fields = typeof(LayoutSettings).GetFields(BindingFlags.Public | BindingFlags.Instance);
        Assert.Equal(["Text"], Schema.LayoutRows.Select(r => r.Name));
        Assert.Equal(fields.Length, Schema.LayoutRows.Length);
        var layout = new LayoutSettings("00040402");
        Assert.True(Schema.LayoutRows[0].IsDefault(layout));
        Schema.LayoutRows[0].Text(layout) = "  ABCDEFGH ";
        Schema.LayoutRows[0].Fix(layout);
        Assert.Equal("ABCDEF", layout.Text);
        Assert.Same(Schema.LayoutRows[0], Schema.LanguageRows.Single(r => r.Name == "Text").OfLayout);
        Assert.All(Schema.LanguageRows.Where(r => r.Name != "Text"), r => Assert.Null(r.OfLayout));
    }

    // row, value, what Fix leaves
    [Theory]
    [InlineData("Text", "БГ", "БГ")]
    [InlineData("Text", "  bg ", "bg")]
    [InlineData("Text", "ABCDEFGH", "ABCDEF")]
    // not between the halves of an emoji
    [InlineData("Text", "ABCDE\U0001F600", "ABCDE")]
    [InlineData("FlagCountry", "de", "DE")]
    [InlineData("FlagCountry", "DEU", "")]
    [InlineData("FlagCountry", "4X", "")]
    [InlineData("FlagCountry", "", "")]
    public void ALanguagesTextIsCutToWhatTheBubbleCanUse(string name, string value, string fixedText)
    {
        LanguageRow row = Schema.LanguageRows.Single(r => r.Name == name);
        var language = new LanguageSettings("bg-BG");
        row.Text!(language) = value;
        row.Fix(language);
        Assert.Equal(fixedText, row.Text(language));
    }

    [Fact]
    public void AFieldFindsItsRow()
    {
        Assert.Equal("DiagnosticLog", Schema.Of(s => ref s.DiagnosticLog).Name);
        foreach (SettingRow row in Schema.Rows)
            Assert.Same(row, Schema.Of(row.Field));
    }

    [Fact]
    public void RowsAreConsistent()
    {
        var defaults = new Settings.Settings();
        foreach (SettingRow row in Schema.Rows)
        {
            Assert.True(row.Min <= row.Max, row.Label);
            Assert.Equal(row.Field(defaults), row.Default);
            Assert.Equal(row.Default, row.Fix(row.Default));
            Assert.True(row.Step >= 1, row.Label);
            Assert.NotEqual(Migrations.VersionName, row.Name);
            Assert.NotEqual(Migrations.PendingName, row.Name);
            Assert.NotEqual("", row.Label);
            if (row.Kind == SettingKind.Choice)
            {
                Assert.NotEmpty(row.Choices);
                Assert.Equal(row.Choices.Length, row.Choices.Select(c => c.Value).Distinct().Count());
                Assert.All(row.Choices, c => Assert.InRange(c.Value, row.Min, row.Max));
            }
            else
            {
                Assert.Empty(row.Choices);
            }
        }
        string[] stored = [.. Schema.Rows.Where(r => r.Stored).Select(r => r.Name)];
        Assert.Equal(stored.Length, stored.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        // only Start with Windows lives elsewhere
        Assert.Single(Schema.Rows, r => !r.Stored);
    }

    [Fact]
    public void ClampBringsValuesWithinTheirLimits()
    {
        var s = new Settings.Settings
        {
            Opacity = 500, DurationMs = 0, PositionX = -3, BorderWidth = 9, Theme = 99, HideInFullScreen = 7,
            UpdateCheckDays = 100, BackgroundColor = -5, TextColor = 0x1000000, LanguageColor = 9,
            Languages = [new("bg-BG") { Color = -7, Flag = 5, FlagCountry = "bgr", Layouts = [new("00040402") { Text = " " }] }],
        };
        Schema.Clamp(s);
        Assert.Equal(0, s.BackgroundColor);
        Assert.Equal(0xFFFFFF, s.TextColor);
        Assert.Equal(LanguageColorChoice.Border, s.LanguageColor);
        LanguageSettings bulgarian = s.Languages[0];
        Assert.Equal((-1, FlagChoice.Other, ""), (bulgarian.Color, bulgarian.Flag, bulgarian.FlagCountry));
        // a layout left with only defaults drops out
        Assert.Empty(bulgarian.Layouts);
        Assert.Equal(100, s.Opacity);
        Assert.Equal(200, s.DurationMs);
        Assert.Equal(0, s.PositionX);
        Assert.Equal(4, s.BorderWidth);
        Assert.Equal(ThemeChoice.Custom, s.Theme);
        Assert.Equal(1, s.HideInFullScreen);
        Assert.Equal(60, s.UpdateCheckDays);
    }

    // the stored numbers keep their meaning; only the default and the order changed
    [Fact]
    public void TheTrayIconShowsTheFlagByDefaultAndTheListStartsWithIt()
    {
        SettingRow tray = Schema.Rows.Single(r => r.Name == "TrayStyle");
        Assert.Equal(TrayChoice.Flag, new Settings.Settings().TrayStyle);
        Assert.Equal(TrayChoice.Flag, tray.Default);
        Assert.Equal([TrayChoice.Flag, TrayChoice.AppIcon, TrayChoice.CodeOnColor, TrayChoice.Code, TrayChoice.Hidden],
            tray.Choices.Select(c => c.Value));
        Assert.Equal((0, 1, 2, 3, 4),
            (TrayChoice.AppIcon, TrayChoice.Code, TrayChoice.Flag, TrayChoice.Hidden, TrayChoice.CodeOnColor));
    }

    [Fact]
    public void AChoiceThisBuildDoesNotOfferBecomesTheDefault()
    {
        var s = new Settings.Settings
        {
            Indicator = IndicatorChoice.CaretOnly, TrayStyle = TrayChoice.Flag, Content = ContentChoice.FlagOnly,
        };
        Schema.Clamp(s);
        Assert.Equal(IndicatorChoice.Center, s.Indicator);
        Assert.Equal(TrayChoice.Flag, s.TrayStyle);
        Assert.Equal(ContentChoice.FlagOnly, s.Content);

        s.Indicator = IndicatorChoice.Never;
        s.TrayStyle = TrayChoice.Hidden;
        Schema.Clamp(s);
        Assert.Equal(IndicatorChoice.Never, s.Indicator);
        Assert.Equal(TrayChoice.Hidden, s.TrayStyle);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(14, 14)]
    [InlineData(30, 30)]
    [InlineData(60, 60)]
    [InlineData(61, 60)]
    public void TheUpdateIntervalTakesAnyNumberOfDaysUpToSixty(int stored, int used)
    {
        var s = new Settings.Settings { UpdateCheckDays = stored };
        Schema.Clamp(s);
        Assert.Equal(used, s.UpdateCheckDays);
    }

    [Fact]
    public void DescribeListsWhatDiffersFromTheDefaults()
    {
        Assert.Equal("defaults", Schema.Describe(new()));
        Assert.Equal("Theme=1 Opacity=25 Start with Windows=1",
            Schema.Describe(new() { Opacity = 25, Theme = ThemeChoice.Light, Autostart = 1 }));
        // a color in hex, a language's values under its tag
        Assert.Equal(@"BackgroundColor=#102030 bg-BG\Color=#33AA55 bg-BG\Text=""БГ"" bg-BG\Layouts\00040402\Text=""фон"" ru-RU\Flag=1",
            Schema.Describe(new()
            {
                BackgroundColor = 0x102030,
                Languages =
                [
                    new("bg-BG") { Color = 0x33AA55, Text = "БГ", Layouts = [new("00040402") { Text = "фон" }] },
                    new("ru-RU") { Flag = FlagChoice.None },
                ],
            }));
    }
}
