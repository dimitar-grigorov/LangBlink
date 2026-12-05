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
        ProblemInfo expected = ProblemReport.Info("0.3.1", "10.0.26100", 168, ["EN-US 04090409", "BG-BG F0030402"]);
        string url = ProblemReport.IssueUrl(expected);
        var issue = new Uri(url);
        Dictionary<string, string> fields = IssueFields(issue);

        Assert.Equal(new Uri("https://github.com/dimitar-grigorov/LangBlink/issues/new"), new Uri(issue.GetLeftPart(UriPartial.Path)));
        Assert.Equal("bug.yml", fields["template"]);
        Assert.Equal(expected.Version, fields["version"]);
        Assert.Equal(expected.Windows, fields["windows"]);
        Assert.Equal(expected.Scale, fields["scale"]);
        Assert.Equal(expected.Layouts, fields["layouts"]);
        Assert.DoesNotContain(url, c => c is '"' or ' ' or '\n' or '#');
    }

    // The fields the URL fills are the form's own, by id.
    [Fact]
    public void TheBugFormHasTheFieldsTheUrlFills()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "global.json")))
            root = root.Parent;
        Assert.NotNull(root);

        var issue = new Uri(ProblemReport.IssueUrl(ProblemReport.Info("0.3.1", "10.0.26100", 168, [])));
        Dictionary<string, string> fields = IssueFields(issue);
        string form = File.ReadAllText(Path.Combine(root.FullName, ".github", "ISSUE_TEMPLATE", fields["template"]));
        foreach (string field in fields.Keys.Where(key => key != "template"))
            Assert.Contains($"id: {field}", form.Split('\n').Select(line => line.Trim()));
    }

    static Dictionary<string, string> IssueFields(Uri issue) => issue.Query[1..].Split('&')
        .Select(field => field.Split('=', 2))
        .ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]), StringComparer.Ordinal);
}
