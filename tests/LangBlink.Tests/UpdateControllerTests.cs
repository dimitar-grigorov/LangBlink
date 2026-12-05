using AppUpdate;
using LangBlink.Updates;

namespace LangBlink.Tests;

public class UpdateControllerTests
{
    // A test profile without --update-url never reaches the release host, not even by "Check now".
    [Theory]
    [InlineData("0.1.0", true, null)]
    [InlineData("0.1.0", false, Strings.UpdatesOffProfile)]
    [InlineData("0.0.0", true, Strings.UpdatesOff)]
    [InlineData("0.0.0", false, Strings.UpdatesOff)]
    public void ChecksOnlyWithAVersionAndOnline(string version, bool online, string? off)
    {
        if (!AppVersion.TryParse(version, out AppVersion running))
            running = default;
        Assert.Equal(off, UpdateController.Off(running, online));
    }
}
