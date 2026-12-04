using System.Runtime.InteropServices;
using static AppUpdate.Tests.Manifests;

namespace AppUpdate.Tests;

// The rows of UPDATE-PROTOCOL.md, "What a check decides", with the manifest modes of the fake server's table named
// where they apply. badhash and badsize are download checks, ratelimit a transport one.
public class CheckResultTests
{
    static readonly AppVersion Running = new(0, 1, 0);

    static CheckResult Check(byte[] manifest, string kind = "exe", string os = "windows", string arch = "x64") =>
        CheckResult.FromManifest(manifest, "LangBlink", Running, kind, os, arch);

    static void AssertFailed(CheckResult result, UpdateError error)
    {
        Assert.Equal((CheckStatus.Failed, error), (result.Status, result.Error));
        Assert.NotNull(result.Detail);
        Assert.Null(result.Manifest);
        Assert.Null(result.Asset);
        Assert.Null(result.RetryAt);
    }

    static void AssertPageOnly(CheckResult result)
    {
        Assert.Equal((CheckStatus.Available, UpdateError.None), (result.Status, result.Error));
        Assert.Null(result.Asset);
        Assert.Equal(Page, result.Manifest!.Page);
        Assert.Equal(Page, result.Page);
    }

    // 1. The manifest parses, app matches, protocol is supported, otherwise: failed, with the reason.
    [Fact]
    public void FailsWithTheReason()
    {
        AssertFailed(Check(Bytes("garbage")), UpdateError.NotJson);
        AssertFailed(Check(With(json => json["app"] = "OtherApp")), UpdateError.WrongApp);
        AssertFailed(Check(With(json => Asset(json, 0).Remove("sha256"))), UpdateError.InvalidManifest);
        AssertFailed(Check(With(json => json["protocol"] = 0)), UpdateError.InvalidManifest);
        AssertFailed(Check(new byte[UpdateManifest.MaxBytes + 1]), UpdateError.TooLarge);
    }

    // 2. version is not newer than the running one: up to date (modes same and older).
    [Theory]
    [InlineData("0.1.0")]
    [InlineData("0.0.9")]
    public void IsUpToDateWhenTheVersionIsNotNewer(string version)
    {
        CheckResult result = Check(With(json => json["version"] = version));
        Assert.Equal((CheckStatus.UpToDate, UpdateError.None), (result.Status, result.Error));
        Assert.Equal(AppVersion.Parse(version), result.Manifest!.Version);
        Assert.Null(result.Asset);
    }

    // 3. No asset matches the client's kind, operating system and architecture: available, cannot install, offer page
    // (mode noasset).
    [Fact]
    public void OffersThePageWhenNoAssetFits()
    {
        AssertPageOnly(Check(With(json =>
        {
            Asset(json, 0)["arch"] = "arm64";
            json["assets"]!.AsArray().RemoveAt(1);
        })));
        AssertPageOnly(Check(Bytes(Example), kind: "archive"));
        AssertPageOnly(Check(Bytes(Example), os: "linux"));
        AssertPageOnly(Check(Bytes(Example), arch: "x86"));
        AssertPageOnly(Check(With(json => json.Remove("assets"))));
    }

    // A higher protocol installs nothing and offers the page (mode protocol2).
    [Fact]
    public void OffersOnlyThePageUnderANewerProtocol()
    {
        CheckResult result = Check(With(json => json["protocol"] = 2));
        AssertPageOnly(result);
        Assert.Equal(2, result.Manifest!.Protocol);
        Assert.Equal(CheckStatus.UpToDate, Check(With(json => { json["protocol"] = 2; json["version"] = "0.1.0"; })).Status);
    }

    // 4. Otherwise: available (mode good).
    [Fact]
    public void OffersTheAssetOfThisKindForThisMachine()
    {
        CheckResult result = Check(Bytes(Example));
        Assert.Equal((CheckStatus.Available, UpdateError.None), (result.Status, result.Error));
        Assert.Equal(new AppVersion(0, 2, 0), result.Manifest!.Version);
        Assert.Same(result.Manifest.Assets[0], result.Asset);
        Assert.Null(result.Detail);
        CheckResult setup = Check(Bytes(Example), kind: "setup");
        Assert.Same(setup.Manifest!.Assets[1], setup.Asset);
    }

    [Fact]
    public void MatchesTheRunningProcess()
    {
        Assert.Equal("x64", CheckResult.ArchName(Architecture.X64));
        Assert.Equal("arm64", CheckResult.ArchName(Architecture.Arm64));
        Assert.Equal("x86", CheckResult.ArchName(Architecture.X86));
        Assert.Equal("", CheckResult.ArchName(Architecture.Arm));
        Assert.Equal("windows", CheckResult.ProcessOs());
        // without os and arch the process's own are used; the example has x64 assets only
        bool x64 = RuntimeInformation.ProcessArchitecture == Architecture.X64;
        Assert.Equal(x64, CheckResult.FromManifest(Bytes(Example), "LangBlink", Running).Asset is not null);
    }

    [Fact]
    public void ARateLimitedFailureNamesTheTime()
    {
        var until = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        CheckResult result = CheckResult.Failed(UpdateError.RateLimited, "HTTP 429", until);
        Assert.Equal((CheckStatus.Failed, UpdateError.RateLimited, until), (result.Status, result.Error, result.RetryAt));
    }

    // A result that is not a failure always has a page to offer: the manifest's, else the app's own.
    [Fact]
    public void OffersTheAppsOwnPageWhenTheManifestNamesNone()
    {
        const string own = "https://github.com/dimitar-grigorov/LangBlink/releases";
        CheckResult Check(byte[] manifest) =>
            CheckResult.FromManifest(manifest, "LangBlink", Running, "exe", "windows", "x64", page: own);

        CheckResult newer = Check(With(json => { json["protocol"] = 2; json.Remove("page"); }));
        Assert.Equal((CheckStatus.Available, (UpdateAsset?)null, own), (newer.Status, newer.Asset, newer.Page));
        Assert.Equal(own, Check(With(json => json.Remove("page"))).Page);
        Assert.Equal(own, Check(With(json => { json["version"] = "0.1.0"; json.Remove("page"); })).Page);
        Assert.Equal(Page, Check(Bytes(Example)).Page);
        Assert.Null(Check(Bytes("garbage")).Page);
    }
}
