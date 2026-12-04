namespace LangBlink.Tests;

// On a scratch key of its own, never the user's settings or the test profile's.
public sealed class RegistryTests : IDisposable
{
    const string Key = @"Software\LangBlink.unit-tests";

    public void Dispose() => Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Key, throwOnMissingSubKey: false);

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
}
