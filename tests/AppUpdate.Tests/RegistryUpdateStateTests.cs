using Microsoft.Win32;

namespace AppUpdate.Tests;

// On a scratch key of its own: never an app's real key, nor the one LangBlink.Tests uses at the same time, nor that of
// another run of these tests in another folder, hence the process id.
public sealed class RegistryUpdateStateTests : IDisposable
{
    static readonly string Root = @"Software\AppUpdate.unit-tests-" + Environment.ProcessId, Key = Root + @"\State";

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(Root, throwOnMissingSubKey: false);

    [Fact]
    public void RoundTripsInTheProtocolsForm()
    {
        var state = new RegistryUpdateState(Key);
        // the key does not exist yet
        Assert.Null(state.LastCheck);
        Assert.Null(state.NotifiedVersion);
        Assert.Null(state.LastVersion);

        var time = new DateTimeOffset(2026, 12, 20, 9, 30, 15, TimeSpan.Zero);
        state.LastCheck = time.AddMilliseconds(999);
        state.NotifiedVersion = new AppVersion(0, 2, 0);
        state.LastVersion = new AppVersion(10, 20, 30);
        // whole seconds
        Assert.Equal(time, state.LastCheck);
        Assert.Equal(new AppVersion(0, 2, 0), state.NotifiedVersion);
        Assert.Equal(new AppVersion(10, 20, 30), state.LastVersion);

        // UPDATE-PROTOCOL.md, "State the client keeps": Unix seconds in a QWORD, versions as text
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(Key)!;
        Assert.Equal(RegistryValueKind.QWord, key.GetValueKind("LastUpdateCheck"));
        Assert.Equal(time.ToUnixTimeSeconds(), key.GetValue("LastUpdateCheck"));
        Assert.Equal(RegistryValueKind.String, key.GetValueKind("NotifiedVersion"));
        Assert.Equal("0.2.0", key.GetValue("NotifiedVersion"));
        Assert.Equal(RegistryValueKind.String, key.GetValueKind("LastVersion"));
        Assert.Equal("10.20.30", key.GetValue("LastVersion"));
    }

    [Fact]
    public void NullDeletesTheValue()
    {
        var state = new RegistryUpdateState(Key);
        state.LastCheck = DateTimeOffset.UnixEpoch;
        state.NotifiedVersion = state.LastVersion = new AppVersion(0, 1, 0);
        state.LastCheck = null;
        state.NotifiedVersion = state.LastVersion = null;
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Key)!)
            Assert.Empty(key.GetValueNames());
        // what is not there is deleted already
        state.LastCheck = null;
        Assert.Null(state.LastCheck);
    }

    [Fact]
    public void ATimeBefore1970IsStoredAs1970()
    {
        var state = new RegistryUpdateState(Key) { LastCheck = DateTimeOffset.UnixEpoch.AddDays(-1) };
        Assert.Equal(DateTimeOffset.UnixEpoch, state.LastCheck);
    }

    // A damaged value reads as never written: it costs one check, not a crash.
    [Theory]
    [InlineData("LastUpdateCheck", "1767225600", RegistryValueKind.String)]
    [InlineData("LastUpdateCheck", 1767225600, RegistryValueKind.DWord)]
    [InlineData("LastUpdateCheck", -1L, RegistryValueKind.QWord)]
    [InlineData("NotifiedVersion", "v0.2.0", RegistryValueKind.String)]
    [InlineData("NotifiedVersion", 2, RegistryValueKind.DWord)]
    [InlineData("LastVersion", "0.2", RegistryValueKind.String)]
    [InlineData("LastVersion", "0.2.0.1", RegistryValueKind.String)]
    [InlineData("LastVersion", "0.2.0 and then more text than any version has", RegistryValueKind.String)]
    public void AValueNotInItsFormReadsAsNull(string name, object value, RegistryValueKind kind)
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Key))
            key.SetValue(name, value, kind);
        var state = new RegistryUpdateState(Key);
        object? read = name switch
        {
            "LastUpdateCheck" => state.LastCheck,
            "NotifiedVersion" => state.NotifiedVersion,
            _ => state.LastVersion,
        };
        Assert.Null(read);
    }
}
