using System.Text.Json.Nodes;
using static AppUpdate.Tests.Manifests;

namespace AppUpdate.Tests;

// UPDATE-PROTOCOL.md, "The manifest": the field table, the size and notes limits, unknown fields, a newer protocol.
public class UpdateManifestTests
{
    static UpdateManifest Read(byte[] bytes)
    {
        UpdateManifest? manifest = UpdateManifest.Parse(bytes, "LangBlink", out UpdateError error, out string? detail);
        Assert.Equal((UpdateError.None, (string?)null), (error, detail));
        return Assert.IsType<UpdateManifest>(manifest);
    }

    static void Refused(byte[] bytes, UpdateError error, string? detail = null)
    {
        Assert.Null(UpdateManifest.Parse(bytes, "LangBlink", out UpdateError e, out string? d));
        Assert.Equal(error, e);
        Assert.NotNull(d);
        if (detail is not null)
            Assert.Equal(detail, d);
    }

    [Fact]
    public void ReadsEveryField()
    {
        UpdateManifest m = Read(Bytes(Example));
        Assert.Equal(1, m.Protocol);
        Assert.Equal("LangBlink", m.App);
        Assert.Equal(new AppVersion(0, 2, 0), m.Version);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 9, 30, 0, TimeSpan.Zero), m.Published);
        Assert.Equal(Page, m.Page);
        Assert.Equal("Flags next to the language code.", m.Notes);
        Assert.Equal(2, m.Assets.Count);
        UpdateAsset exe = m.Assets[0];
        Assert.Equal(("exe", "windows", "x64"), (exe.Kind, exe.Os, exe.Arch));
        Assert.Equal("https://github.com/dimitar-grigorov/LangBlink/releases/download/v0.2.0/LangBlink.exe", exe.Url);
        Assert.Equal(1433600, exe.Size);
        Assert.Equal("9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08", exe.Sha256);
        Assert.Equal("setup", m.Assets[1].Kind);
    }

    [Fact]
    public void IgnoresFieldsItDoesNotKnow()
    {
        UpdateManifest m = Read(With(json =>
        {
            json["attestation"] = "https://example.com/attestation.json";
            json["channels"] = new JsonObject { ["beta"] = new JsonArray(1, 2) };
            Asset(json, 0)["signature"] = new JsonObject { ["by"] = "someone" };
        }));
        Assert.Equal(new AppVersion(0, 2, 0), m.Version);
        Assert.Equal(2, m.Assets.Count);
    }

    [Theory]
    [InlineData("published")]
    [InlineData("page")]
    [InlineData("notes")]
    [InlineData("assets")]
    public void OptionalFieldsMayBeMissingOrNull(string field)
    {
        foreach (byte[] bytes in new[] { With(json => json.Remove(field)), With(json => json[field] = null) })
        {
            UpdateManifest m = Read(bytes);
            Assert.True(field switch
            {
                "published" => m.Published is null,
                "page" => m.Page is null,
                "notes" => m.Notes is null,
                _ => m.Assets.Count == 0,
            });
        }
    }

    [Fact]
    public void TakesAtMost64KB()
    {
        string padded = Example + new string(' ', 64 * 1024 - Example.Length);
        Assert.Equal(new AppVersion(0, 2, 0), Read(Bytes(padded)).Version);
        Refused(Bytes(padded + " "), UpdateError.TooLarge, "65537 bytes");
    }

    [Fact]
    public void SkipsAByteOrderMark() => Assert.Equal("LangBlink", Read([0xEF, 0xBB, 0xBF, .. Bytes(Example)]).App);

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("<!DOCTYPE html><html><body>Sign in to the network</body></html>")]
    [InlineData("[]")]
    [InlineData("\"LangBlink\"")]
    [InlineData("{\"protocol\": 1, \"app\": \"LangBlink\",")]
    [InlineData("{\"protocol\": 1} {\"protocol\": 2}")]
    [InlineData("{\"app\": \"OtherApp\", \"app\": \"LangBlink\", \"protocol\": 1, \"version\": \"0.2.0\"}")]
    public void ReportsAReplyThatIsNotOneJsonObject(string reply) => Refused(Bytes(reply), UpdateError.NotJson);

    [Theory]
    [InlineData("app")]
    [InlineData("protocol")]
    [InlineData("version")]
    public void RequiresAppProtocolAndVersion(string field)
    {
        Refused(With(json => json.Remove(field)), UpdateError.InvalidManifest, field);
        Refused(With(json => json[field] = null), UpdateError.InvalidManifest, field);
    }

    [Fact]
    public void RefusesTheManifestOfAnotherApp()
    {
        Refused(With(json => json["app"] = "OtherApp"), UpdateError.WrongApp, "OtherApp");
        Refused(With(json => json["app"] = "langblink"), UpdateError.WrongApp, "langblink");
        Refused(With(json => json["app"] = ""), UpdateError.InvalidManifest, "app");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("\"1\"")]
    [InlineData("true")]
    [InlineData("4294967297")]
    public void ProtocolIsAWholeNumberFromOne(string value) =>
        Refused(With(json => json["protocol"] = JsonNode.Parse(value)), UpdateError.InvalidManifest, "protocol");

    [Theory]
    [InlineData("\"v0.2.0\"")]
    [InlineData("\"0.2\"")]
    [InlineData("\"0.2.0-rc1\"")]
    [InlineData("\"\"")]
    [InlineData("2")]
    public void VersionIsMajorMinorPatch(string value) =>
        Refused(With(json => json["version"] = JsonNode.Parse(value)), UpdateError.InvalidManifest, "version");

    [Fact]
    public void NotesHoldAtMost2000Characters()
    {
        Assert.Equal(2000, Read(With(json => json["notes"] = new string('x', 2000))).Notes!.Length);
        Refused(With(json => json["notes"] = new string('x', 2001)), UpdateError.InvalidManifest, "notes");
        Refused(With(json => json["notes"] = 5), UpdateError.InvalidManifest, "notes");
    }

    [Fact]
    public void NotesAreTextAsTheyCame()
    {
        const string notes = "<b>Flags</b>\nnext to the code";
        Assert.Equal(notes, Read(With(json => json["notes"] = notes)).Notes);
        // an escaped lone surrogate is not text
        Refused(Bytes("""{"protocol": 1, "app": "LangBlink", "version": "0.2.0", "notes": "\ud800"}"""),
            UpdateError.InvalidManifest, "notes");
    }

    [Theory]
    [InlineData("\"http://example.com/releases/tag/v0.2.0\"")]
    [InlineData("\"javascript:alert(1)\"")]
    [InlineData("\"file:///C:/Windows/notepad.exe\"")]
    [InlineData("\"\"")]
    [InlineData("5")]
    public void PageIsHttps(string value) =>
        Refused(With(json => json["page"] = JsonNode.Parse(value)), UpdateError.InvalidManifest, "page");

    [Theory]
    [InlineData("\"yesterday\"")]
    [InlineData("\"2026-12-20T11:30:00+02:00\"")]
    [InlineData("1766223000")]
    public void PublishedIsATime(string value) =>
        Refused(With(json => json["published"] = JsonNode.Parse(value)), UpdateError.InvalidManifest, "published");

    [Theory]
    [InlineData("2026-12-20T09:30:00Z", 2026, 12, 20, 9, 30, 0)]
    [InlineData("2028-02-29T23:59:59Z", 2028, 2, 29, 23, 59, 59)]
    [InlineData("0001-01-01T00:00:00Z", 1, 1, 1, 0, 0, 0)]
    public void PublishedIsInUtc(string text, int year, int month, int day, int hour, int minute, int second)
    {
        Assert.True(UpdateManifest.TryParseUtc(text, out DateTimeOffset time));
        Assert.Equal(new DateTimeOffset(year, month, day, hour, minute, second, TimeSpan.Zero), time);
        Assert.Equal(TimeSpan.Zero, time.Offset);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2026-12-20")]
    [InlineData("2026-12-20T09:30Z")]
    [InlineData("2026-12-20T09:30:00")]
    [InlineData("2026-12-20T09:30:00.5Z")]
    [InlineData("2026-12-20 09:30:00Z")]
    [InlineData("2026-12-20t09:30:00z")]
    [InlineData("2026-12-20T09:30:00+00:00")]
    [InlineData("0000-01-01T00:00:00Z")]
    [InlineData("2026-00-20T09:30:00Z")]
    [InlineData("2026-13-20T09:30:00Z")]
    [InlineData("2026-02-29T09:30:00Z")]
    [InlineData("2026-12-32T09:30:00Z")]
    [InlineData("2026-12-20T24:00:00Z")]
    [InlineData("2026-12-20T09:60:00Z")]
    [InlineData("2026-12-20T09:30:60Z")]
    [InlineData("2026-12-2OT09:30:00Z")]
    [InlineData("+026-12-20T09:30:00Z")]
    public void PublishedRefusesOtherForms(string text) => Assert.False(UpdateManifest.TryParseUtc(text, out _));

    // The fake server's nohash mode is the sha256 row.
    [Theory]
    [InlineData("kind")]
    [InlineData("os")]
    [InlineData("arch")]
    [InlineData("url")]
    [InlineData("size")]
    [InlineData("sha256")]
    public void EveryAssetFieldIsRequired(string field) =>
        Refused(With(json => Asset(json, 1).Remove(field)), UpdateError.InvalidManifest, "assets[1]." + field);

    [Theory]
    [InlineData("kind", "\"\"")]
    [InlineData("arch", "64")]
    [InlineData("url", "\"http://example.com/LangBlink.exe\"")]
    [InlineData("url", "\"LangBlink.exe\"")]
    [InlineData("size", "0")]
    [InlineData("size", "-1")]
    [InlineData("size", "1.5")]
    [InlineData("size", "\"1433600\"")]
    [InlineData("sha256", "\"9F86D081884C7D659A2FEAA0C55AD015A3BF4F1B2B0B822CD15D6C15B0F00A08\"")]
    [InlineData("sha256", "\"9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a0g\"")]
    [InlineData("sha256", "\"f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08\"")]
    [InlineData("sha256", "\"9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a080\"")]
    public void AssetFieldsKeepTheirForm(string field, string value) =>
        Refused(With(json => Asset(json, 0)[field] = JsonNode.Parse(value)), UpdateError.InvalidManifest,
            "assets[0]." + field);

    [Fact]
    public void AssetsAreAListOfObjects()
    {
        Assert.Empty(Read(With(json => json["assets"] = new JsonArray())).Assets);
        Refused(With(json => json["assets"] = new JsonObject()), UpdateError.InvalidManifest, "assets");
        Refused(With(json => json["assets"] = new JsonArray(1)), UpdateError.InvalidManifest, "assets[0]");
    }

    [Fact]
    public void FindsAnAssetByKindOsAndArch()
    {
        UpdateManifest m = Read(With(json =>
        {
            JsonObject arm = Asset(json, 0).DeepClone().AsObject();
            arm["arch"] = "arm64";
            json["assets"]!.AsArray().Insert(0, arm);
            json["assets"]!.AsArray().Add(Asset(json, 1).DeepClone());
        }));
        Assert.Same(m.Assets[0], m.Find("exe", "windows", "arm64"));
        // the first of the two that fit
        Assert.Same(m.Assets[1], m.Find("exe", "windows", "x64"));
        Assert.Same(m.Assets[2], m.Find("setup", "windows", "x64"));
        Assert.Null(m.Find("archive", "windows", "x64"));
        Assert.Null(m.Find("setup", "windows", "x86"));
        Assert.Null(m.Find("exe", "linux", "x64"));
    }

    [Fact]
    public void ANewerProtocolReadsOnlyAppVersionAndPage()
    {
        UpdateManifest m = Read(With(json =>
        {
            json["protocol"] = 2;
            json["assets"] = "a shape this client cannot know";
            json["notes"] = new JsonObject { ["en"] = "Flags" };
            json["published"] = "soon";
        }));
        Assert.Equal((2, new AppVersion(0, 2, 0), Page), (m.Protocol, m.Version, m.Page));
        Assert.Empty(m.Assets);
        Assert.Null(m.Notes);
        Assert.Null(m.Published);
        Refused(With(json => { json["protocol"] = 2; json.Remove("version"); }), UpdateError.InvalidManifest, "version");
        Refused(With(json => { json["protocol"] = 2; json["app"] = "OtherApp"; }), UpdateError.WrongApp, "OtherApp");
    }

    // A release host must not point the client at a service on the user's machine.
    [Theory]
    [InlineData("http://127.0.0.1:9/x.exe")]
    [InlineData("http://localhost:9/x.exe")]
    [InlineData("http://[::1]:9/x.exe")]
    public void PlainHttpToThisMachineIsReadOnlyFromAManifestOnThisMachine(string url)
    {
        byte[] inUrl = With(json => Asset(json, 0)["url"] = url), inPage = With(json => json["page"] = url);
        Refused(inUrl, UpdateError.InvalidManifest, "assets[0].url");
        Refused(inPage, UpdateError.InvalidManifest, "page");
        UpdateManifest local = UpdateManifest.Parse(inUrl, "LangBlink", out _, out _, localHttp: true)!;
        Assert.Equal(url, local.Assets[0].Url);
        Assert.Equal(url, UpdateManifest.Parse(inPage, "LangBlink", out _, out _, localHttp: true)!.Page);
    }

    // The 64 KB a check downloads are parsed where they are, not copied first.
    [Fact]
    public void ParsesTheBufferWithoutCopyingIt()
    {
        byte[] large = With(json => json["padding"] = new string('x', 60_000));
        // the first call fills the pools JsonDocument rents from
        Read(large);
        long before = GC.GetAllocatedBytesForCurrentThread();
        UpdateManifest.Parse(large, "LangBlink", out _, out _);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 30_000);
    }
}
