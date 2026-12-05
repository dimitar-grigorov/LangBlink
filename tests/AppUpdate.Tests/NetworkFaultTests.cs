using System.Diagnostics;

namespace AppUpdate.Tests;

// The network's faults of UPDATE-PROTOCOL.md, "Testing a client", through the real WinHttpTransport with a deadline
// of seconds: each ends in time with the error and detail the client reports, and leaves the installed exe alone.
public sealed class NetworkFaultTests(ServerFixture fixture) : IClassFixture<ServerFixture>, IDisposable
{
    static readonly AppVersion Running = new(0, 1, 0);
    // in place of the client's 30 s for the manifest and 10 minutes for the file
    static readonly TimeSpan Short = TimeSpan.FromSeconds(2);
    // WinHTTP notices a timeout up to about 2 s late, a busy CI runner later still; far below the real deadlines
    static readonly TimeSpan Late = TimeSpan.FromSeconds(6);
    // for a fault that must end long before any deadline; a refused connection to loopback takes Windows 2 s
    static readonly TimeSpan Long = TimeSpan.FromSeconds(10), AtOnce = TimeSpan.FromSeconds(4);
    readonly ExeFolder folder = new();

    FakeUpdateServer Server => fixture.Server;

    public void Dispose() => folder.Dispose();

    UpdateClient Client(string manifestUrl, TimeSpan deadline) =>
        new("LangBlink", Running, UpdateSource.Url(manifestUrl)!, Server.Url("/releases"),
            new Deadline(new WinHttpTransport("LangBlink/0.1.0"), deadline));

    // A check that fails as the row says, asks for no file and leaves the exe as it was.
    (CheckResult Result, TimeSpan Took) CheckFails(string manifestUrl, TimeSpan deadline, UpdateError error, string detail)
    {
        int before = Server.Requests.Length;
        var clock = Stopwatch.StartNew();
        CheckResult result = Client(manifestUrl, deadline).Check();
        TimeSpan took = clock.Elapsed;
        Assert.Equal((CheckStatus.Failed, error), (result.Status, result.Error));
        Assert.Matches(detail, result.Detail);
        Assert.DoesNotContain(Server.Requests[before..], r => r.StartsWith("GET /LangBlink.exe", StringComparison.Ordinal));
        folder.AssertUnchanged();
        return (result, took);
    }

    // The check finds 0.2.0; the download in the same mode then fails as the row says, leaves no .new and swaps
    // nothing.
    TimeSpan DownloadFails(string mode, UpdateError error, string detail)
    {
        UpdateClient client = Client(Server.ManifestUrl(mode), Short);
        CheckResult check = client.Check();
        Assert.Equal((CheckStatus.Available, UpdateError.None), (check.Status, check.Error));
        var clock = Stopwatch.StartNew();
        TransferResult download = client.Download(check.Asset!, folder.Exe);
        TimeSpan took = clock.Elapsed;
        Assert.Equal(error, download.Error);
        Assert.Matches(detail, download.Detail);
        folder.AssertUnchanged();
        return took;
    }

    [Fact]
    public void AManifestThatNeverAnswersEndsAtTheDeadline()
    {
        // WinHttpSendRequest itself waits for the reply, and the next step finds no time left
        (_, TimeSpan took) = CheckFails(Server.ManifestUrl("noanswer"), Short, UpdateError.Network,
            "^the transfer ran out of time$");
        Assert.InRange(took, Short, Short + Late);
    }

    [Theory]
    // ERROR_WINHTTP_CONNECTION_ERROR
    [InlineData("reset", UpdateError.Network, @"^WinHttpReceiveResponse: .+ \(12030\)$")]
    // ERROR_WINHTTP_CANNOT_CONNECT, after the redirect to the port where nothing listens
    [InlineData("refused", UpdateError.Network, @"^WinHttpSendRequest: .+ \(12029\)$")]
    [InlineData("http500", UpdateError.HttpStatus, "^HTTP 500$")]
    [InlineData("http503", UpdateError.HttpStatus, "^HTTP 503$")]
    // by its Content-Length, before a byte of the body
    [InlineData("bigmanifest", UpdateError.TooLarge, "^65537 bytes$")]
    public void AManifestFaultIsReportedAtOnce(string mode, UpdateError error, string detail)
    {
        (CheckResult result, TimeSpan took) = CheckFails(Server.ManifestUrl(mode), Long, error, detail);
        Assert.Null(result.RetryAt);
        Assert.InRange(took, TimeSpan.Zero, AtOnce);
    }

    // RFC 9110 defines Retry-After for 503, so it names the time to wait as a 429's does.
    [Fact]
    public void A503WithRetryAfterNamesTheTimeToWait()
    {
        DateTimeOffset before = DateTimeOffset.UtcNow;
        (CheckResult result, TimeSpan took) = CheckFails(Server.ManifestUrl("http503retry"), Long, UpdateError.RateLimited,
            "^HTTP 503$");
        TimeSpan wait = TimeSpan.FromSeconds(FakeUpdateServer.UnavailableRetrySeconds), slack = TimeSpan.FromSeconds(2);
        Assert.InRange(result.RetryAt!.Value, before + wait - slack, DateTimeOffset.UtcNow + wait + slack);
        Assert.InRange(took, TimeSpan.Zero, AtOnce);
    }

    [Fact]
    public void ACertificateNobodyTrustsIsRefused()
    {
        // ERROR_WINHTTP_SECURE_FAILURE; now and then WinHTTP reports the aborted handshake as CANNOT_CONNECT instead
        (_, TimeSpan took) = CheckFails(Server.TlsUrl("/update.json"), Long, UpdateError.Network,
            @"^WinHttpSendRequest: .+ \((12175|12029)\)$");
        Assert.InRange(took, TimeSpan.Zero, AtOnce);
    }

    [Fact]
    public void ADownloadThatStallsEndsAtTheDeadline()
    {
        // ERROR_WINHTTP_TIMEOUT
        TimeSpan took = DownloadFails("stall", UpdateError.Network, @"^WinHttpQueryDataAvailable: .+ \(12002\)$");
        Assert.InRange(took, Short, Short + Late);
    }

    [Fact]
    public void ADownloadResetHalfwayIsANetworkFailure() =>
        DownloadFails("resetfile", UpdateError.Network, @"^WinHttpQueryDataAvailable: .+ \(12030\)$");

    // WinHTTP reads the early close as the end of the body; the transport does not, so the user is told the
    // connection failed, not that the release's file is wrong.
    [Fact]
    public void ABodyShorterThanItsLengthIsANetworkFailure() =>
        DownloadFails("short", UpdateError.Network, "^the connection closed after 100000 of 200000 bytes$");

    // HTTP ends the body at its Content-Length: what follows is not part of the file.
    [Fact]
    public void BytesAfterTheLengthAreNotPartOfTheFile()
    {
        UpdateClient client = Client(Server.ManifestUrl("long"), Short);
        TransferResult download = client.Download(client.Check().Asset!, folder.Exe);
        Assert.True(download.Succeeded, download.Detail);
        Assert.Equal(ServerFixture.NewExe, File.ReadAllBytes(folder.New));
    }

    [Fact]
    public void ADownloadThatTricklesButEndsInTimeIsInstalled()
    {
        TimeSpan deadline = Server.TrickleTime + TimeSpan.FromSeconds(3);
        UpdateClient client = Client(Server.ManifestUrl("trickle"), deadline);
        var progress = new List<long>();
        var clock = Stopwatch.StartNew();
        TransferResult download = client.Download(client.Check().Asset!, folder.Exe, progress: progress.Add);
        Assert.True(download.Succeeded, download.Detail);
        Assert.InRange(clock.Elapsed, Server.TrickleTime - TimeSpan.FromSeconds(0.2), deadline);
        // read as the parts come, not 16 KB at a time
        Assert.InRange(progress.Count, 50, int.MaxValue);
        Assert.True(ExeSwap.Apply(folder.Exe, out string? error), error);
        Assert.Equal(ServerFixture.NewExe, File.ReadAllBytes(folder.Exe));
    }
}
