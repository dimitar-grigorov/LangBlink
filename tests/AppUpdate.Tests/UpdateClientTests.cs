using System.Diagnostics;

namespace AppUpdate.Tests;

// The client against every mode of the fake server, with the results of the table in UPDATE-PROTOCOL.md, "Testing a
// client", and the install steps of "Installing".
public sealed class UpdateClientTests(ServerFixture fixture) : IClassFixture<ServerFixture>, IDisposable
{
    static readonly AppVersion Running = new(0, 1, 0);
    readonly ExeFolder folder = new();

    FakeUpdateServer Server => fixture.Server;

    public void Dispose() => folder.Dispose();

    UpdateClient Client(string mode) => new("LangBlink", Running, UpdateSource.Url(Server.ManifestUrl(mode))!);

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

    // The new exe in place, the old one beside it as .old, no .new.
    void AssertInstalled()
    {
        Assert.Equal(ServerFixture.NewExe, File.ReadAllBytes(folder.Exe));
        Assert.Equal(ExeFolder.OldExe, File.ReadAllBytes(folder.Old));
        Assert.False(File.Exists(folder.New));
    }

    [Fact]
    public void GoodIsOfferedAndInstalled()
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
        AssertInstalled();
        Assert.All(Server.Requests[before..], r => Assert.EndsWith(" LangBlink/0.1.0", r));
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

    [Fact]
    public void BadHashInstallsNothing()
    {
        UpdateClient client = Client("badhash");
        TransferResult download = client.Download(Available(client.Check()), folder.Exe);
        Assert.Equal(UpdateError.HashMismatch, download.Error);
        Assert.Contains(new string('0', 64), download.Detail);
        folder.AssertUnchanged();
    }

    [Fact]
    public void BadSizeInstallsNothing()
    {
        UpdateClient client = Client("badsize");
        TransferResult download = client.Download(Available(client.Check()), folder.Exe);
        Assert.Equal(UpdateError.SizeMismatch, download.Error);
        folder.AssertUnchanged();
    }

    [Fact]
    public void NoHashIsRejected()
    {
        CheckResult result = Client("nohash").Check();
        Failed(result, UpdateError.InvalidManifest);
        Assert.Equal("assets[0].sha256", result.Detail);
    }

    [Fact]
    public void WrongAppIsRejected()
    {
        CheckResult result = Client("wrongapp").Check();
        Failed(result, UpdateError.WrongApp);
        Assert.Equal("SomeOtherApp", result.Detail);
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
    }

    [Fact]
    public void SlowShowsProgressAndCanBeCancelled()
    {
        UpdateClient client = Client("slow");
        UpdateAsset asset = Available(client.Check());
        var cancel = new CancelFlag();
        var progress = new List<long>();
        var clock = Stopwatch.StartNew();
        TransferResult download = client.Download(asset, folder.Exe, cancel, received =>
        {
            progress.Add(received);
            if (progress.Count == 2)
                cancel.Set();
        });
        Assert.Equal(UpdateError.Cancelled, download.Error);
        // the transfer stops at its next step, long before the 5 s the whole file takes
        Assert.Equal(2, progress.Count);
        Assert.InRange(progress[0], 1, progress[1] - 1);
        Assert.InRange(clock.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(3));
        folder.AssertUnchanged();
    }

    [Fact]
    public void RedirectsAreFollowed()
    {
        int before = Server.Requests.Length;
        UpdateClient client = Client("redirect");
        Assert.True(client.Download(Available(client.Check()), folder.Exe).Succeeded);
        Assert.True(ExeSwap.Apply(folder.Exe, out string? error), error);
        AssertInstalled();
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
    public void GarbageIsAnUnexpectedReply() => Failed(Client("garbage").Check(), UpdateError.NotJson);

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

    // UPDATE-PROTOCOL.md, "Installing", steps 2 and 3, in their order.
    [Fact]
    public void ADownloadIsKeptOnlyWhenItMatches()
    {
        string sha = new('a', 64);
        var asset = new UpdateAsset("exe", "windows", "x64", "https://example.com/LangBlink.exe", 3, sha);
        UpdateError Verify(TransferResult transfer, long written, string? digest, string? writeError = null, bool cancelled = false) =>
            UpdateClient.Verify(transfer, writeError, written, digest, asset, cancelled).Error;

        Assert.Equal(UpdateError.None, Verify(TransferResult.Done, 3, sha));
        Assert.Equal(UpdateError.Network, Verify(TransferResult.Failed(UpdateError.Network, "no route"), 1, sha));
        Assert.Equal(UpdateError.Cancelled, Verify(TransferResult.Failed(UpdateError.Cancelled), 1, sha));
        // the transport's cap was the declared size
        Assert.Equal(UpdateError.SizeMismatch, Verify(TransferResult.Failed(UpdateError.TooLarge, "4 bytes"), 0, sha));
        Assert.Equal(UpdateError.SizeMismatch, Verify(TransferResult.Done, 2, sha));
        Assert.Equal(UpdateError.HashMismatch, Verify(TransferResult.Done, 3, new string('b', 64)));
        Assert.Equal(UpdateError.HashMismatch, Verify(TransferResult.Done, 3, null));
        Assert.Equal(UpdateError.WriteFailed, Verify(TransferResult.Failed(UpdateError.WriteFailed), 1, sha, "Write: disk full"));
        // a cancel after the last byte still keeps the file from being installed
        Assert.Equal(UpdateError.Cancelled, Verify(TransferResult.Done, 3, sha, cancelled: true));
    }
}
