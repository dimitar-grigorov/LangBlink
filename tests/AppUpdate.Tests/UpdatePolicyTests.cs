using static AppUpdate.Tests.Manifests;

namespace AppUpdate.Tests;

// UPDATE-PROTOCOL.md, "Asking": a version is announced once; "Install updates without asking" skips the question.
// Ported from the predecessor's UpdateFlow::OnResult and Announce, which had no tests.
public class UpdatePolicyTests
{
    static readonly AppVersion Running = new(0, 1, 0);

    static CheckResult Found(string version, bool withAsset = true) =>
        CheckResult.FromManifest(With(json =>
        {
            json["version"] = version;
            if (!withAsset)
                json.Remove("assets");
        }), "LangBlink", Running, "exe", "windows", "x64");

    [Fact]
    public void UpToDateOrFailedLeadsToNothing()
    {
        Assert.Equal(UpdateAction.Nothing, UpdatePolicy.Decide(Found("0.1.0"), null, installWithoutAsking: false, null));
        Assert.Equal(UpdateAction.Nothing, UpdatePolicy.Decide(Found("0.1.0"), null, installWithoutAsking: true, null));
        Assert.Equal(UpdateAction.Nothing, UpdatePolicy.Decide(CheckResult.Failed(UpdateError.Network), null, true, null));
        CheckResult limited = CheckResult.Failed(UpdateError.RateLimited, "HTTP 429", DateTimeOffset.UnixEpoch);
        Assert.Equal(UpdateAction.Nothing, UpdatePolicy.Decide(limited, null, false, null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AVersionIsAnnouncedOnce(bool withAsset)
    {
        var state = new MemoryState();
        int announced = 0;
        for (int check = 0; check < 5; check++)
        {
            if (UpdatePolicy.Decide(Found("0.2.0", withAsset), state.NotifiedVersion, false, null) != UpdateAction.Announce)
                continue;
            announced++;
            state.NotifiedVersion = new AppVersion(0, 2, 0);
        }
        Assert.Equal(1, announced);
        Assert.Equal(UpdateAction.Announce, UpdatePolicy.Decide(Found("0.3.0", withAsset), state.NotifiedVersion, false, null));
    }

    [Fact]
    public void InstallsWithoutAskingWhenSetTo()
    {
        Assert.Equal(UpdateAction.Install, UpdatePolicy.Decide(Found("0.2.0"), null, installWithoutAsking: true, null));
        // also a version announced before the setting was switched on
        Assert.Equal(UpdateAction.Install, UpdatePolicy.Decide(Found("0.2.0"), new AppVersion(0, 2, 0), true, null));
    }

    [Fact]
    public void AsksInsteadWhenThereIsNothingToInstall()
    {
        CheckResult pageOnly = Found("0.2.0", withAsset: false);
        Assert.Equal(UpdateAction.Announce, UpdatePolicy.Decide(pageOnly, null, true, null));
        Assert.Equal(UpdateAction.Nothing, UpdatePolicy.Decide(pageOnly, new AppVersion(0, 2, 0), true, null));
    }

    // Without this a version that cannot be installed (no write access, a wrong hash) is downloaded at every due check.
    [Fact]
    public void AVersionThatFailedToInstallIsAnnouncedOnceInstead()
    {
        var failed = new AppVersion(0, 2, 0);
        Assert.Equal(UpdateAction.Announce, UpdatePolicy.Decide(Found("0.2.0"), null, true, failed));
        Assert.Equal(UpdateAction.Nothing, UpdatePolicy.Decide(Found("0.2.0"), failed, true, failed));
        // the next version is tried again
        Assert.Equal(UpdateAction.Install, UpdatePolicy.Decide(Found("0.3.0"), failed, true, failed));
    }
}
