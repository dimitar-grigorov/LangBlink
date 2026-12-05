using LangBlink.Settings;

namespace LangBlink.Tests;

public class ProblemReportTests
{
    [Fact]
    public void TheInfoNamesTheVersionWindowsTheScaleAndTheLayouts()
    {
        ProblemInfo info = ProblemReport.Info("0.3.1", "10.0.26100", 168, ["EN-US 04090409", "BG-BG F0030402"]);
        Assert.Equal(["LangBlink 0.3.1", "Windows 10.0.26100", "175 % (168 dpi)", "EN-US 04090409, BG-BG F0030402"],
            [info.Version, info.Windows, info.Scale, info.Layouts]);
        // what "Copy diagnostic info" copies
        Assert.Equal(
            "LangBlink 0.3.1\nWindows 10.0.26100\nDisplay scale 175 % (168 dpi)\nKeyboard layouts: EN-US 04090409, BG-BG F0030402",
            info.Text);
    }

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
        Assert.StartsWith($"{percent} ({dpi} dpi)", Strings.ReportScale(dpi));

    [Theory]
    [InlineData("abc-XYZ_0.9~", "abc-XYZ_0.9~")]
    [InlineData("a b\n", "a%20b%0A")]
    [InlineData("&?=#%+", "%26%3F%3D%23%25%2B")]
    [InlineData("БГ ·", "%D0%91%D0%93%20%C2%B7")]
    public void TheUrlEscapesAllButTheUnreservedCharactersAsUtf8(string text, string escaped) =>
        Assert.Equal(escaped, ProblemReport.Escape(text));

    [Fact]
    public void TheIssueUrlOpensTheBugFormWithTheInfoInItsFields()
    {
        string url = ProblemReport.IssueUrl(ProblemReport.Info("0.3.1", "10.0.26100", 168, ["EN-US 04090409", "BG-BG F0030402"]));
        Assert.Equal("https://github.com/dimitar-grigorov/LangBlink/issues/new?template=bug.yml" +
            "&version=LangBlink%200.3.1&windows=Windows%2010.0.26100&scale=175%20%25%20%28168%20dpi%29" +
            "&layouts=EN-US%2004090409%2C%20BG-BG%20F0030402", url);
        // one argument for explorer.exe and the browser: nothing that ends or splits it
        Assert.DoesNotContain(url, c => c is '"' or ' ' or '\n' or '#');
    }

    // The fields the URL fills are the form's own, by id.
    [Fact]
    public void TheBugFormHasTheFieldsTheUrlFills()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "LangBlink.slnx")))
            root = Path.GetDirectoryName(root)!;
        string form = File.ReadAllText(Path.Combine(root, ".github", "ISSUE_TEMPLATE", "bug.yml"));
        foreach (string id in new[] { "version", "windows", "scale", "layouts" })
            Assert.Contains($"id: {id}\n", form.Replace("\r", ""));
    }

}
