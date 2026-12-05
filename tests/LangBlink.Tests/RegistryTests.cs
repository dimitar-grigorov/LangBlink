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
        using (var k = scratch.Open())
            k.SetValue("Opacity", "25");
        Assert.False(new Platform.Registry(Key).TryRead("Opacity", out uint value));
        Assert.Equal(0u, value);
    }

    [Fact]
    public void ReadsTheMachineKeyWhenAsked()
    {
        const string path = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        const string name = "CurrentBuildNumber";
        using var machine = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(path);
        string expected = Assert.IsType<string>(machine?.GetValue(name));
        Assert.True(new Platform.Registry(path, machine: true).TryReadString(name, out string build));
        Assert.Equal(expected, build);
    }
}
