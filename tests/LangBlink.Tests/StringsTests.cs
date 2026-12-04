namespace LangBlink.Tests;

public class StringsTests
{
    [Theory]
    [InlineData("EN", "English (United States)", "US", "LangBlink: English (United States)\nUS")]
    [InlineData("JA", "Japanese (Japan)", "Japanese (Japan)", "LangBlink: Japanese (Japan)")]
    [InlineData("2C00", "", "", "LangBlink: 2C00")]
    public void TheTooltipNamesTheLanguageThenTheLayout(string code, string language, string layout, string tip) =>
        Assert.Equal(tip, Strings.Tooltip(code, language, layout));
}
