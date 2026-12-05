namespace AppUpdate.Tests;

// Check and install through the public client, with loopback or a controlled transport.
public sealed class UpdateClientTests(ServerFixture fixture) : IClassFixture<ServerFixture>, IDisposable
{
    static readonly AppVersion Running = new(0, 1, 0);
    readonly ExeFolder folder = new();

    FakeUpdateServer Server => fixture.Server;

    public void Dispose() => folder.Dispose();

    // The app's own releases page, on the fake server like the manifest.
    string OwnPage => Server.Url("/releases");

    UpdateClient Client(string mode, long maxDownloadBytes = UpdateClient.DefaultMaxDownloadBytes) =>
        new("LangBlink", Running, UpdateSource.Url(Server.ManifestUrl(mode))!, OwnPage, maxDownloadBytes: maxDownloadBytes);

    // A client of a release host elsewhere that answers every request with this manifest.
    static UpdateClient Elsewhere(FixedTransport transport) =>
        new("LangBlink", Running, UpdateSource.Url("https://example.com/update.json")!, Manifests.Page + "s", transport);

    // The requests a test made, without the User-Agent.
    string[] RequestsSince(int count) => Server.Requests[count..].Select(r => r[..r.LastIndexOf(' ')]).ToArray();

    static UpdateAsset Available(CheckResult result)
    {
        Assert.Equal((CheckStatus.Available, UpdateError.None), (result.Status, result.Error));
        Assert.Equal(new AppVersion(0, 2, 0), result.Manifest!.Version);
        return Assert.IsType<UpdateAsset>(result.Asset);
    }

    static void Failed(CheckResult result, UpdateError error)
    {
        Assert.Equal((CheckStatus.Failed, error), (result.Status, result.Error));
        Assert.NotNull(result.Detail);
    }

    [Fact]
    public void ANewerReleaseIsVerifiedAndReplacesTheInstalledExe()
    {
        int before = Server.Requests.Length;
        UpdateClient client = Client("good");
        UpdateAsset asset = Available(client.Check());
        var progress = new List<long>();
        TransferResult download = client.Download(asset, folder.Exe, progress: progress.Add);
        Assert.True(download.Succeeded, download.Detail);
        Assert.Equal(ServerFixture.NewExe, File.ReadAllBytes(folder.New));
        Assert.Equal(asset.Size, progress[^1]);
        Assert.Equal(progress.Order(), progress);
        Assert.True(ExeSwap.Apply(folder.Exe, out string? error), error);
        folder.AssertInstalled(ServerFixture.NewExe);
        Assert.Collection(Server.Requests[before..],
            request => Assert.StartsWith("GET /update.json", request),
            request => Assert.StartsWith("GET /LangBlink.exe", request));
        Assert.All(Server.Requests[before..], request => Assert.EndsWith(" LangBlink/0.1.0", request));
    }

    [Theory]
    [InlineData("same", "0.1.0")]
    [InlineData("older", "0.0.0")]
    public void SameAndOlderAreUpToDate(string mode, string version)
    {
        CheckResult result = Client(mode).Check();
        Assert.Equal((CheckStatus.UpToDate, UpdateError.None), (result.Status, result.Error));
        Assert.Equal(AppVersion.Parse(version), result.Manifest!.Version);
    }

    [Theory]
    [InlineData("badhash", UpdateError.HashMismatch)]
    [InlineData("badsize", UpdateError.SizeMismatch)]
    public void InvalidDownloadsLeaveTheInstalledExeAlone(string mode, UpdateError expected)
    {
        UpdateClient client = Client(mode);
        TransferResult download = client.Download(Available(client.Check()), folder.Exe);

        Assert.Equal(expected, download.Error);
        Assert.False(string.IsNullOrWhiteSpace(download.Detail));
        folder.AssertUnchanged();
    }

    [Theory]
    [InlineData("nohash", UpdateError.InvalidManifest, "assets[0].sha256")]
    [InlineData("wrongapp", UpdateError.WrongApp, "SomeOtherApp")]
    [InlineData("garbage", UpdateError.NotJson, null)]
    public void InvalidManifestRepliesAreReportedByTheClient(string mode, UpdateError expected, string? detail)
    {
        CheckResult result = Client(mode).Check();
        Failed(result, expected);
        if (detail is not null)
            Assert.Equal(detail, result.Detail);
    }

    [Theory]
    [InlineData("protocol2", 2)]
    [InlineData("noasset", 1)]
    public void ANewerProtocolOrNoAssetOffersThePage(string mode, int protocol)
    {
        CheckResult result = Client(mode).Check();
        Assert.Equal((CheckStatus.Available, UpdateError.None), (result.Status, result.Error));
        Assert.Null(result.Asset);
        Assert.Equal(protocol, result.Manifest!.Protocol);
        Assert.Equal(Server.Url("/release"), result.Manifest.Page);
        Assert.Equal(Server.Url("/release"), result.Page);
    }

    [Fact]
    public void CancelingAfterProgressLeavesTheInstalledExeAlone()
    {
        UpdateClient client = Client("slow");
        UpdateAsset asset = Available(client.Check());
        var cancel = new CancelFlag();
        var progress = new List<long>();
        TransferResult download = client.Download(asset, folder.Exe, cancel, received =>
        {
            progress.Add(received);
            if (progress.Count == 2)
                cancel.Set();
        });
        Assert.Equal(UpdateError.Cancelled, download.Error);
        Assert.Equal(2, progress.Count);
        Assert.InRange(progress[0], 1, progress[1] - 1);
        Assert.True(progress[^1] < asset.Size);
        folder.AssertUnchanged();
    }

    [Fact]
    public void RedirectsAreFollowed()
    {
        int before = Server.Requests.Length;
        UpdateClient client = Client("redirect");
        Assert.True(client.Download(Available(client.Check()), folder.Exe).Succeeded);
        Assert.True(ExeSwap.Apply(folder.Exe, out string? error), error);
        folder.AssertInstalled(ServerFixture.NewExe);
        Assert.Equal(
            [
                "GET /update.json?mode=redirect", "GET /redirected/update.json?mode=redirect",
                "GET /LangBlink.exe?mode=redirect", "GET /redirected/LangBlink.exe",
            ],
            RequestsSince(before));
    }

    [Fact]
    public void ARedirectToPlainHttpElsewhereIsNotFollowed()
    {
        int before = Server.Requests.Length;
        CheckResult result = Client("badredirect").Check();
        // HttpStatus, not Network: the client never tried 127.0.0.2
        Failed(result, UpdateError.HttpStatus);
        Assert.Contains("http://127.0.0.2:", result.Detail);
        Assert.Equal(["GET /update.json?mode=badredirect"], RequestsSince(before));
    }

    [Fact]
    public void RateLimitNamesTheTimeToWait()
    {
        DateTimeOffset before = DateTimeOffset.UtcNow;
        CheckResult result = Client("ratelimit").Check();
        Failed(result, UpdateError.RateLimited);
        Assert.Equal("HTTP 429", result.Detail);
        TimeSpan wait = TimeSpan.FromSeconds(FakeUpdateServer.RetryAfterSeconds), slack = TimeSpan.FromSeconds(2);
        Assert.InRange(result.RetryAt!.Value, before + wait - slack, DateTimeOffset.UtcNow + wait + slack);
    }

    [Fact]
    public void AFolderItCannotWriteInstallsNothingAndOffersThePage()
    {
        int before = Server.Requests.Length;
        // CreateFile on a directory fails with access denied, as it does in Program Files
        Directory.CreateDirectory(folder.New);
        UpdateClient client = Client("good");
        CheckResult result = client.Check();
        TransferResult download = client.Download(Available(result), folder.Exe);
        Assert.Equal(UpdateError.NoWriteAccess, download.Error);
        Assert.Equal(Server.Url("/release"), result.Manifest!.Page);
        Assert.Equal(ExeFolder.OldExe, File.ReadAllBytes(folder.Exe));
        // nothing was downloaded
        Assert.Equal(["GET /update.json?mode=good"], RequestsSince(before));
    }

    [Theory]
    [InlineData(UpdateError.Network, 1, false, false, UpdateError.Network)]
    [InlineData(UpdateError.Cancelled, 1, false, false, UpdateError.Cancelled)]
    [InlineData(UpdateError.TooLarge, 0, false, false, UpdateError.SizeMismatch)]
    [InlineData(UpdateError.None, 2, false, false, UpdateError.SizeMismatch)]
    [InlineData(UpdateError.None, 3, false, false, UpdateError.HashMismatch)]
    [InlineData(UpdateError.WriteFailed, 1, false, false, UpdateError.WriteFailed)]
    [InlineData(UpdateError.None, 3, true, true, UpdateError.Cancelled)]
    [InlineData(UpdateError.None, 3, true, false, UpdateError.None)]
    public void VerificationReportsTheFailureThatPreventedInstallation(UpdateError transferError, long written,
        bool matchingHash, bool canceled, UpdateError expected)
    {
        string sha = new('a', 64);
        var asset = new UpdateAsset("exe", "windows", "x64", "https://example.com/LangBlink.exe", 3, sha);
        TransferResult transfer = transferError == UpdateError.None ? TransferResult.Done : TransferResult.Failed(transferError);
        string? writeError = transferError == UpdateError.WriteFailed ? "Write: disk full" : null;

        TransferResult verified = UpdateClient.Verify(transfer, writeError, written, matchingHash ? sha : null, asset, canceled);

        Assert.Equal(expected, verified.Error);
        if (writeError is not null)
            Assert.Equal(writeError, verified.Detail);
    }

    [Fact]
    public void AManifestElsewhereMayNotNameThisMachine()
    {
        const string here = "http://127.0.0.1:9/x.exe";
        CheckResult url = Elsewhere(new(Manifests.With(json => Manifests.Asset(json, 0)["url"] = here))).Check();
        Failed(url, UpdateError.InvalidManifest);
        Assert.Equal("assets[0].url", url.Detail);
        CheckResult page = Elsewhere(new(Manifests.With(json => json["page"] = here))).Check();
        Failed(page, UpdateError.InvalidManifest);
        Assert.Equal("page", page.Detail);
    }

    [Theory]
    [InlineData("https://example.com/update.json", "http://127.0.0.1:9/releases")]
    [InlineData("https://example.com/update.json", "http://example.com/releases")]
    [InlineData("http://127.0.0.1:9/update.json", "releases")]
    public void TheAppsOwnPageFollowsTheUrlRule(string manifest, string page) =>
        Assert.Throws<ArgumentException>(() => new UpdateClient("LangBlink", Running, UpdateSource.Url(manifest)!, page));

    [Fact]
    public void ASizeOverTheCapIsNotDownloaded()
    {
        var transport = new FixedTransport(Manifests.With(json => Manifests.Asset(json, 0)["size"] = 1L << 40));
        UpdateClient client = Elsewhere(transport);
        CheckResult result = client.Check();
        Assert.Equal(CheckStatus.Available, result.Status);
        UpdateAsset asset = result.Manifest!.Assets[0];
        TransferResult download = client.Download(asset, folder.Exe);
        Assert.Equal(UpdateError.TooLarge, download.Error);
        Assert.Contains(asset.Size.ToString(System.Globalization.CultureInfo.InvariantCulture), download.Detail);
        // the manifest only
        Assert.Single(transport.Urls);
        folder.AssertUnchanged();
    }

    [Fact]
    public void TheAppSetsTheCap()
    {
        int before = Server.Requests.Length;
        UpdateClient small = Client("good", ServerFixture.NewExe.Length - 1);
        Assert.Equal(UpdateError.TooLarge, small.Download(Available(small.Check()), folder.Exe).Error);
        Assert.Equal(["GET /update.json?mode=good"], RequestsSince(before));
        folder.AssertUnchanged();
        UpdateClient exact = Client("good", ServerFixture.NewExe.Length);
        Assert.True(exact.Download(Available(exact.Check()), folder.Exe).Succeeded);
    }

    [Fact]
    public void AReadOnlyDownloadLeftFromBeforeIsReplaced()
    {
        File.WriteAllBytes(folder.New, "half a download"u8.ToArray());
        File.SetAttributes(folder.New, FileAttributes.ReadOnly | FileAttributes.Hidden);
        UpdateClient client = Client("good");
        TransferResult download = client.Download(Available(client.Check()), folder.Exe);
        Assert.True(download.Succeeded, download.Detail);
        Assert.Equal(ServerFixture.NewExe, File.ReadAllBytes(folder.New));
    }

    [Fact]
    public void AProgressCallbackThatThrowsLeavesNoDownload()
    {
        UpdateClient client = Client("good");
        UpdateAsset asset = Available(client.Check());
        Assert.Throws<InvalidOperationException>(() =>
            client.Download(asset, folder.Exe, progress: _ => throw new InvalidOperationException("the window is gone")));
        folder.AssertUnchanged();
    }
}
