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

    [Theory]
    [InlineData("https://example.com/update.json", false)]
    [InlineData("https://127.0.0.1.example.com/update.json", false)]
    [InlineData("http://127.0.0.1:8765/update.json", true)]
    [InlineData("http://LOCALHOST/update.json", true)]
    [InlineData("https://localhost:8443/update.json", true)]
    [InlineData("http://[::1]:8765/update.json", true)]
    public void KnowsAManifestOnThisMachine(string url, bool local) => Assert.Equal(local, UpdateSource.Url(url)!.IsLocal);

    // Plain http to this machine is for a manifest on this machine: no other host's manifest or redirect may name it.
    [Theory]
    [InlineData("http://127.0.0.1:9/x.exe")]
    [InlineData("http://localhost/x.exe")]
    [InlineData("http://[::1]:9/x.exe")]
    public void PlainHttpToThisMachineIsOnlyForAManifestOnThisMachine(string url)
    {
        Assert.True(UpdateSource.IsAllowedUrl(url, localHttp: true));
        Assert.False(UpdateSource.IsAllowedUrl(url, localHttp: false));
        Assert.False(UpdateSource.IsAllowedUrl("http://example.com/x.exe", localHttp: true));
        Assert.True(UpdateSource.IsAllowedUrl("https://example.com/x.exe", localHttp: false));
    }

    [Theory]
    [InlineData("https://example.com/update.json", "https://cdn.example.com/update.json", true)]
    [InlineData("https://example.com/update.json", "http://127.0.0.1:9/update.json", false)]
    [InlineData("https://example.com/update.json", "http://localhost/update.json", false)]
    [InlineData("https://example.com/update.json", "http://example.com/update.json", false)]
    [InlineData("http://127.0.0.1:8765/update.json", "http://127.0.0.1:8765/redirected/update.json", true)]
    [InlineData("http://127.0.0.1:8765/update.json", "http://localhost:9/update.json", true)]
    [InlineData("http://127.0.0.1:8765/update.json", "http://127.0.0.2:8765/update.json", false)]
    [InlineData("http://127.0.0.1:8765/update.json", "https://example.com/update.json", true)]
    public void ARedirectGoesToPlainHttpOnlyFromThisMachine(string from, string to, bool allowed) =>
        Assert.Equal(allowed, UpdateSource.IsAllowedRedirect(from, to));
}
