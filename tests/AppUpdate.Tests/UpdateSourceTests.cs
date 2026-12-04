namespace AppUpdate.Tests;

// UPDATE-PROTOCOL.md, "Publishing a release" and "Requests": the fixed URL, https, plain http to loopback for tests.
public class UpdateSourceTests
{
    [Fact]
    public void GitHubIsTheLatestReleaseDownload() =>
        Assert.Equal("https://github.com/dimitar-grigorov/LangBlink/releases/latest/download/update.json",
            UpdateSource.GitHub("dimitar-grigorov", "LangBlink").ManifestUrl);

    [Theory]
    [InlineData("", "LangBlink")]
    [InlineData("dimitar-grigorov", "")]
    [InlineData("dimitar-grigorov/LangBlink", "x")]
    [InlineData("dimitar-grigorov", "..")]
    [InlineData("dimitar-grigorov", "LangBlink?mode=good")]
    [InlineData("dimitar grigorov", "LangBlink")]
    public void GitHubRefusesANameThatChangesTheUrl(string owner, string repo) =>
        Assert.Throws<ArgumentException>(() => UpdateSource.GitHub(owner, repo));

    [Theory]
    [InlineData("https://example.com/update.json")]
    [InlineData("https://example.com:8443/app/update.json?channel=stable")]
    [InlineData("HTTPS://EXAMPLE.COM/update.json")]
    [InlineData("https://gitlab.example.com/group/project/-/releases/permalink/latest/downloads/update.json")]
    [InlineData("http://127.0.0.1:8765/update.json?mode=good")]
    [InlineData("http://127.0.0.1/update.json")]
    [InlineData("http://localhost:8765/update.json")]
    [InlineData("http://[::1]:8765/update.json")]
    public void UrlTakesHttpsAndPlainHttpToThisMachine(string url) =>
        Assert.Equal(url, UpdateSource.Url(url)?.ManifestUrl);

    [Theory]
    [InlineData("")]
    [InlineData("http://example.com/update.json")]
    [InlineData("http://127.0.0.1.example.com/update.json")]
    [InlineData("http://127.0.0.1@example.com/update.json")]
    [InlineData("http://[::1]x/update.json")]
    [InlineData("https://user@example.com/update.json")]
    [InlineData("ftp://example.com/update.json")]
    [InlineData("file:///C:/update.json")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://")]
    [InlineData("https:///update.json")]
    [InlineData("https://:443/update.json")]
    [InlineData("https://example.com:/update.json")]
    [InlineData("https://example.com:https/update.json")]
    [InlineData("https://exa mple.com/update.json")]
    [InlineData("https://example.com\\@evil.example/")]
    [InlineData("https://exämple.com/update.json")]
    [InlineData("https://example.com/\nupdate.json")]
    public void UrlRefusesTheRest(string url) => Assert.Null(UpdateSource.Url(url));
}
