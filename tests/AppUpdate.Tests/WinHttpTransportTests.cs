using System.Diagnostics;
using System.Globalization;

namespace AppUpdate.Tests;

// UPDATE-PROTOCOL.md, "Requests": the limits, the cancel flag and the failures against the fake server, and the
// transport's pure parts. The modes themselves are UpdateClientTests'.
public sealed class WinHttpTransportTests(ServerFixture fixture) : IClassFixture<ServerFixture>
{
    static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    readonly WinHttpTransport transport = new("Probe/1.2.3");

    FakeUpdateServer Server => fixture.Server;

    (TransferResult Result, byte[] Body) Get(string url, long maxBytes = 1 << 20, TimeSpan? limit = null,
        CancelFlag? cancel = null)
    {
        var body = new MemoryStream();
        TransferResult result = transport.Get(url, maxBytes, limit ?? Limit, data =>
        {
            body.Write(data);
            return true;
        }, cancel);
        return (result, body.ToArray());
    }

    static DateTimeOffset Utc(string time) =>
        DateTimeOffset.Parse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    [Fact]
    public void SendsTheUserAgentAndReadsTheWholeBody()
    {
        var body = new MemoryStream();
        var progress = new List<long>();
        TransferResult result = transport.Get(Server.Url("/LangBlink.exe"), ServerFixture.NewExe.Length, Limit, data =>
        {
            body.Write(data);
            return true;
        }, progress: progress.Add);
        Assert.True(result.Succeeded, result.Detail);
        Assert.Equal(ServerFixture.NewExe, body.ToArray());
        Assert.Equal(ServerFixture.NewExe.Length, progress[^1]);
        Assert.Equal("GET /LangBlink.exe Probe/1.2.3", Server.Requests[^1]);
    }

    [Fact]
    public void RefusesALongerBodyByItsLength()
    {
        (TransferResult result, byte[] body) = Get(Server.Url("/LangBlink.exe"), ServerFixture.NewExe.Length - 1);
        Assert.Equal((UpdateError.TooLarge, "200000 bytes"), (result.Error, result.Detail));
        Assert.Empty(body);
    }

    [Fact]
    public void StopsABodyWithoutALengthAtTheCap()
    {
        var clock = Stopwatch.StartNew();
        (TransferResult result, byte[] body) = Get(Server.Url("/LangBlink.exe?mode=slow"), 1000);
        Assert.Equal(UpdateError.TooLarge, result.Error);
        Assert.InRange(body.Length, 0, 1000);
        // at the first part, not after the 5 s of the whole file
        Assert.InRange(clock.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void StopsWhenTheTimeIsUp()
    {
        var clock = Stopwatch.StartNew();
        (TransferResult result, byte[] body) = Get(Server.Url("/LangBlink.exe?mode=slow"), limit: TimeSpan.FromSeconds(1));
        Assert.Equal(UpdateError.Network, result.Error);
        Assert.InRange(body.Length, 1, ServerFixture.NewExe.Length - 1);
        Assert.InRange(clock.Elapsed, TimeSpan.FromSeconds(0.9), TimeSpan.FromSeconds(3));
    }

    // A part every second never trips a step's timeout; WinHttpReadData alone would wait 16 s to fill its buffer.
    [Fact]
    public void StopsWhenTheTimeIsUpWhileBytesStillTrickle()
    {
        using var slow = new FakeUpdateServer(ServerFixture.NewExe, "LangBlink.exe", "0.2.0")
        {
            TrickleTime = TimeSpan.FromSeconds(200),
        };
        var clock = Stopwatch.StartNew();
        (TransferResult result, byte[] body) = Get(slow.Url("/LangBlink.exe?mode=trickle"), limit: TimeSpan.FromSeconds(1));
        Assert.Equal((UpdateError.Network, "the transfer ran out of time"), (result.Error, result.Detail));
        Assert.InRange(body.Length, 1, 4096);
        Assert.InRange(clock.Elapsed, TimeSpan.FromSeconds(0.9), TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void ACancelBeforeTheStartSendsNothing()
    {
        int before = Server.Requests.Length;
        var cancel = new CancelFlag();
        cancel.Set();
        Assert.Equal(UpdateError.Cancelled, Get(Server.ManifestUrl("good"), cancel: cancel).Result.Error);
        Assert.Equal(before, Server.Requests.Length);
    }

    [Fact]
    public void ASinkThatRefusesStopsTheTransfer()
    {
        int parts = 0;
        TransferResult result = transport.Get(Server.Url("/LangBlink.exe"), 1 << 20, Limit, _ => ++parts < 2);
        Assert.Equal(UpdateError.WriteFailed, result.Error);
        Assert.Equal(2, parts);
    }

    [Fact]
    public void AStatusOtherThan200NamingNoTimeIsAnHttpStatus()
    {
        TransferResult result = Get(Server.Url("/nothing")).Result;
        Assert.Equal((UpdateError.HttpStatus, "HTTP 404"), (result.Error, result.Detail));
        Assert.Null(result.RetryAt);
    }

    [Fact]
    public void NamesTheSystemsReasonWhenNothingAnswers()
    {
        int port;
        // a port that was free a moment ago refuses the connection
        using (var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
        }
        TransferResult result = Get($"http://127.0.0.1:{port}/update.json").Result;
        Assert.Equal(UpdateError.Network, result.Error);
        // ERROR_WINHTTP_CANNOT_CONNECT, with its text from winhttp.dll
        Assert.Matches(@"^WinHttpSendRequest: .+ \(12029\)$", result.Detail);
    }

    [Theory]
    [InlineData("http://example.com/update.json")]
    [InlineData("file:///C:/update.json")]
    public void RefusesAUrlTheProtocolDoesNotAllow(string url) =>
        Assert.Throws<ArgumentException>(() => transport.Get(url, 1, Limit, _ => true));

    [Theory]
    [InlineData("https://example.com", "/")]
    [InlineData("https://example.com/", "/")]
    [InlineData("https://example.com?a=1", "/?a=1")]
    [InlineData("https://example.com#top", "/")]
    [InlineData("http://127.0.0.1:8765/update.json?mode=good#top", "/update.json?mode=good")]
    public void TheTargetIsThePathAndTheQuery(string url, string target) => Assert.Equal(target, WinHttpTransport.Target(url));

    [Theory]
    [InlineData("https://example.com/a/update.json?a=1", "https://cdn.example.com/f.exe?sig=1", "https://cdn.example.com/f.exe?sig=1")]
    [InlineData("https://example.com/a/update.json?a=1", "//cdn.example.com/f.exe", "https://cdn.example.com/f.exe")]
    [InlineData("https://example.com/a/update.json?a=1", "/b/f.exe", "https://example.com/b/f.exe")]
    [InlineData("https://example.com/a/update.json?a=1", " /b/f.exe ", "https://example.com/b/f.exe")]
    [InlineData("https://example.com/a/update.json?a=1", "f.exe", "https://example.com/a/f.exe")]
    [InlineData("https://example.com/a/update.json?a=1", "../f.exe", "https://example.com/a/../f.exe")]
    [InlineData("https://example.com/a/update.json?a=1", "?b=2", "https://example.com/a/update.json?b=2")]
    [InlineData("https://example.com/a/update.json?a=1#x", "#top", "https://example.com/a/update.json?a=1#top")]
    [InlineData("https://example.com", "f.exe", "https://example.com/f.exe")]
    [InlineData("https://example.com?a=1", "f.exe", "https://example.com/f.exe")]
    [InlineData("http://127.0.0.1:8765/update.json?mode=redirect", "/redirected/update.json?mode=redirect",
        "http://127.0.0.1:8765/redirected/update.json?mode=redirect")]
    // absolute whatever the scheme: Get then refuses what the protocol does not allow
    [InlineData("https://example.com/", "http://example.com/f.exe", "http://example.com/f.exe")]
    [InlineData("https://example.com/", "javascript:alert(1)", "javascript:alert(1)")]
    public void ALocationIsReadAgainstTheUrlThatAnswered(string current, string location, string url) =>
        Assert.Equal(url, WinHttpTransport.Redirect(current, location));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AnEmptyLocationNamesNoUrl(string location) => Assert.Null(WinHttpTransport.Redirect("https://example.com/", location));

    [Theory]
    [InlineData("120", null, "2026-12-04T12:02:00Z")]
    [InlineData(" 120 ", null, "2026-12-04T12:02:00Z")]
    [InlineData("0", null, "2026-12-04T12:00:00Z")]
    // at most the schedule's longest interval, 60 days
    [InlineData("999999999999999999", null, "2027-02-02T12:00:00Z")]
    [InlineData("Sun, 06 Nov 1994 08:49:37 GMT", "1767225600", "1994-11-06T08:49:37Z")]
    // GitHub's form
    [InlineData(null, "1767225600", "2026-01-01T00:00:00Z")]
    [InlineData("soon", " 1767225600 ", "2026-01-01T00:00:00Z")]
    public void RetryAfterElseTheResetNamesTheTime(string? retryAfter, string? reset, string time) =>
        Assert.Equal(Utc(time), WinHttpTransport.RetryTime(retryAfter, reset, Now));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("-5", null)]
    [InlineData("1.5", null)]
    [InlineData("1234567890123456789", null)]
    [InlineData("Sunday, 06-Nov-94 08:49:37 GMT", null)]
    [InlineData(null, "-1")]
    // after 9999-12-31T23:59:59Z
    [InlineData(null, "253402300800")]
    public void NoReadableTimeIsNoRateLimit(string? retryAfter, string? reset) =>
        Assert.Null(WinHttpTransport.RetryTime(retryAfter, reset, Now));

    [Theory]
    [InlineData("Sun, 06 Nov 1994 08:49:37 GMT", "1994-11-06T08:49:37Z")]
    [InlineData("Thu, 29 Feb 2024 00:00:00 GMT", "2024-02-29T00:00:00Z")]
    [InlineData("Fri, 31 Dec 9999 23:59:59 GMT", "9999-12-31T23:59:59Z")]
    public void ReadsAnImfFixdate(string text, string time)
    {
        Assert.True(WinHttpTransport.TryParseHttpDate(text, out DateTimeOffset parsed));
        Assert.Equal(Utc(time), parsed);
    }

    [Theory]
    [InlineData("Sunday, 06-Nov-94 08:49:37 GMT")]
    [InlineData("Sun Nov  6 08:49:37 1994")]
    [InlineData("Sun, 06 Nov 1994 08:49:37 UTC")]
    [InlineData("Sun,  6 Nov 1994 08:49:37 GMT")]
    [InlineData("Sun, 06 nov 1994 08:49:37 GMT")]
    [InlineData("Sun, 06 anF 1994 08:49:37 GMT")]
    [InlineData("Sun, 31 Nov 1994 08:49:37 GMT")]
    [InlineData("Wed, 29 Feb 2023 08:49:37 GMT")]
    [InlineData("Sun, 06 Nov 1994 24:00:00 GMT")]
    [InlineData("Sun, 06 Nov 1994 08:49:60 GMT")]
    [InlineData("Sun, 06 Nov 0000 08:49:37 GMT")]
    public void ReadsNoOtherForm(string text) => Assert.False(WinHttpTransport.TryParseHttpDate(text, out _));
}
