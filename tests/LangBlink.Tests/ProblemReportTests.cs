using LangBlink.Settings;

namespace LangBlink.Tests;

public class ProblemReportTests
{
    [Fact]
    public void TheInfoNamesTheVersionWindowsTheScaleAndTheLayouts() =>
        Assert.Equal(
            "LangBlink 0.3.1\nWindows 10.0.26100\nDisplay scale 175 % (168 dpi)\nKeyboard layouts: EN-US 04090409, BG-BG F0030402",
            ProblemReport.Text("0.3.1", "10.0.26100", 168, ["EN-US 04090409", "BG-BG F0030402"]));

    [Theory]
    [InlineData("EN", "US", 0x04090409, "EN-US 04090409")]
    // a variant layout's handle is sign-extended on x64; its low 32 bits name it
    [InlineData("BG", "BG", unchecked((int)0xF0030402), "BG-BG F0030402")]
    // a region instead of a country
    [InlineData("ES", "", 0x580A080A, "ES 580A080A")]
    public void ALayoutIsItsCodeCountryAndHandle(string code, string country, int hkl, string text) =>
        Assert.Equal(text, ProblemReport.Layout(code, country, hkl));

    [Theory]
    [InlineData(96, "100 %")]
    [InlineData(120, "125 %")]
    [InlineData(144, "150 %")]
    [InlineData(168, "175 %")]
    [InlineData(192, "200 %")]
    public void TheScaleIsInPercent(uint dpi, string percent) =>
        Assert.StartsWith($"Display scale {percent}", Strings.ReportScale(dpi));

    [Theory]
    [InlineData("abc-XYZ_0.9~", "abc-XYZ_0.9~")]
    [InlineData("a b\n", "a%20b%0A")]
    [InlineData("&?=#%+", "%26%3F%3D%23%25%2B")]
    [InlineData("БГ ·", "%D0%91%D0%93%20%C2%B7")]
    public void TheUrlEscapesAllButTheUnreservedCharactersAsUtf8(string text, string escaped) =>
        Assert.Equal(escaped, ProblemReport.Escape(text));

    [Fact]
    public void TheIssueUrlOpensANewIssueWithAnEmptyTitleAndTheInfoInItsBody()
    {
        string url = ProblemReport.IssueUrl("LangBlink 0.3.1\nWindows 10.0.26100");
        Assert.StartsWith("https://github.com/dimitar-grigorov/LangBlink/issues/new?title=&body=", url);
        string body = Uri.UnescapeDataString(url[(url.IndexOf("body=", StringComparison.Ordinal) + 5)..]);
        Assert.StartsWith(Strings.ReportPrompt, body);
        Assert.Contains($"### {Strings.ReportHeading}\n\n```\nLangBlink 0.3.1\nWindows 10.0.26100\n```", body);
        // one argument for explorer.exe and the browser: nothing that ends or splits it
        Assert.DoesNotContain(url, c => c is '"' or ' ' or '\n' or '#');
    }
}
