namespace LangBlink.Tests;

// On a scratch key of its own, never the user's settings or the test profile's.
public sealed class RegistryTests : IDisposable
{
    readonly ScratchKey scratch = new("Registry");

    string Key => scratch.Path;

    public void Dispose() => scratch.Dispose();

    [Fact]
    public void WritesReadsAndDeletesADword()
    {
        var key = new Platform.Registry(Key);
        Assert.False(key.TryRead("Opacity", out _));
        // the key does not exist yet
        Assert.True(key.Write("Opacity", 25));
        Assert.True(key.TryRead("Opacity", out uint value));
        Assert.Equal(25u, value);
        Assert.True(key.Delete("Opacity"));
        Assert.False(key.TryRead("Opacity", out _));
        Assert.True(key.Delete("Opacity"));
    }

    [Fact]
    public void ReadsOnlyDwords()
    {
        using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key))
            k.SetValue("Opacity", "25");
        Assert.False(new Platform.Registry(Key).TryRead("Opacity", out uint value));
        Assert.Equal(0u, value);
    }

    [Fact]
    public void ReadsTheMachineKeyWhenAsked()
    {
        var version = new Platform.Registry(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", machine: true);
        Assert.True(version.TryReadString("CurrentBuildNumber", out string build));
        Assert.True(int.Parse(build) >= 10240);
        Assert.True(version.TryRead("CurrentMajorVersionNumber", out uint major));
        Assert.Equal(10u, major);
        Assert.False(new Platform.Registry(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion").TryReadString("CurrentBuildNumber", out _));
    }
}
