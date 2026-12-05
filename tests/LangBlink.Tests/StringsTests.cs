namespace LangBlink.Tests;

public class StringsTests
{
    [Theory]
    [InlineData("EN", "English (United States)", "US", "LangBlink: English (United States)\nUS")]
    [InlineData("JA", "Japanese (Japan)", "Japanese (Japan)", "LangBlink: Japanese (Japan)")]
    [InlineData("2C00", "", "", "LangBlink: 2C00")]
    public void TheTooltipNamesTheLanguageThenTheLayout(string code, string language, string layout, string tip) =>
        Assert.Equal(tip, Strings.Tooltip(code, language, layout));

    // a notification's text holds 255 characters
    [Fact]
    public void TheWelcomeFitsANotificationAndSaysWhereTheIconIs()
    {
        Assert.InRange(Strings.WelcomeText.Length, 1, 255);
        Assert.Contains("^", Strings.WelcomeText);
    }

    [Theory]
    [InlineData("pho", "Leave empty for pho")]
    [InlineData("", "Leave empty for none")]
    public void ALayoutsHintNamesItsShortText(string automatic, string hint) =>
        Assert.Equal(hint, Strings.HintLayoutText(automatic));

    [Theory]
    [InlineData("0.1.0", new string[0], "Updated from version 0.1.0.")]
    [InlineData("0.1.0", new[] { "Sizes are in points now.", "The border moved." },
        "Updated from version 0.1.0. Sizes are in points now. The border moved.")]
    public void TheUpdateNoticeNamesTheOldVersionThenTheMigrationNotes(string from, string[] notes, string text)
    {
        Assert.Equal(text, Strings.UpdatedText(from, notes));
        Assert.Equal("LangBlink 0.2.0", Strings.UpdatedTitle("0.2.0"));
    }
}
