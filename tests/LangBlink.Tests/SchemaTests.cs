using System.Reflection;
using LangBlink.Indicator;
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
            "Indicator", "Content", "PositionX", "PositionY", "Theme", "Opacity", "FlagSize", "TextSize", "BorderWidth",
            "", "UpdateCheckDays", "DurationMs", "FadeOutMs", "ShowOnWindowChange", "HideInFullScreen", "TrayStyle",
            "UpdateAutomatically", "DiagnosticLog",
        ], Schema.Rows.Select(r => r.Name));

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
            UpdateCheckDays = 100,
        };
        Schema.Clamp(s);
        Assert.Equal(100, s.Opacity);
        Assert.Equal(200, s.DurationMs);
        Assert.Equal(0, s.PositionX);
        Assert.Equal(4, s.BorderWidth);
        Assert.Equal(ThemeChoice.MatchWindows, s.Theme);
        Assert.Equal(1, s.HideInFullScreen);
        Assert.Equal(60, s.UpdateCheckDays);
    }

    [Fact]
    public void AChoiceThisBuildDoesNotOfferBecomesTheDefault()
    {
        var s = new Settings.Settings
        {
            Indicator = IndicatorChoice.CaretOnly, TrayStyle = TrayChoice.Flag, Content = ContentChoice.FlagOnly,
        };
        Schema.Clamp(s);
        Assert.Equal(IndicatorChoice.Centre, s.Indicator);
        Assert.Equal(TrayChoice.AppIcon, s.TrayStyle);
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
    }

    [Fact]
    public void TheDefaultsAreTheBubblesOwn()
    {
        BubbleStyle style = new Settings.Settings().Style(windowsLight: true), dark = BubbleStyle.Dark;
        Assert.Equal(dark.Background, style.Background);
        Assert.Equal(dark.Text, style.Text);
        Assert.Equal(dark.Opacity, style.Opacity);
        Assert.Equal(dark.TextSize, style.TextSize);
        Assert.Equal(dark.BorderWidth, style.BorderWidth);
        Assert.Equal(dark.PositionX, style.PositionX);
        Assert.Equal(dark.PositionY, style.PositionY);
        Assert.Equal(dark.DurationMs, style.DurationMs);
        Assert.Equal(dark.FadeOutMs, style.FadeOutMs);
    }
}
