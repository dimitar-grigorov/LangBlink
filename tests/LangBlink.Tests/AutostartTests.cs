using LangBlink.Settings;
using Microsoft.Win32;

namespace LangBlink.Tests;

// On scratch keys in place of Run and StartupApproved\Run, never the real ones.
public sealed class AutostartTests : IDisposable
{
    const string Name = "LangBlink";
    const string Exe = @"C:\Somewhere\LangBlink.exe";

    readonly ScratchKey scratch = new("Autostart");
    readonly Autostart autostart;

    public AutostartTests() => autostart = Make(Exe);

    public void Dispose() => scratch.Dispose();

    Autostart Make(string exe) => new(scratch.Path + @"\Run", scratch.Path + @"\Approved", Name, exe);

    // What Task Manager writes: 2 or 3 in the first byte, then a time.
    void Approve(byte first)
    {
        using RegistryKey key = scratch.Open("Approved");
        key.SetValue(Name, new byte[] { first, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 }, RegistryValueKind.Binary);
    }

    void Run(string command)
    {
        using RegistryKey key = scratch.Open("Run");
        key.SetValue(Name, command);
    }

    // The Run value starts this exe and not another copy.
    bool PointsHere => scratch.Value(Name, "Run") is string command
        && string.Equals(Autostart.Target(command), Exe, StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void OffUntilSwitchedOn()
    {
        Assert.False(autostart.Enabled);
        Assert.False(PointsHere);
        Assert.False(autostart.Repair());
        Assert.False(scratch.Exists("Run"));
    }

    // the installer writes and compares the same form
    const string Command = "\"" + Exe + "\" --autostart";

    [Fact]
    public void OnWritesTheQuotedExeThatStartsAtSignIn()
    {
        Assert.True(autostart.Set(true));
        Assert.True(autostart.Enabled);
        Assert.True(PointsHere);
        Assert.Equal(Command, scratch.Value(Name, "Run"));
        Assert.Equal(Command, autostart.Command);
        using RegistryKey run = scratch.Open("Run");
        Assert.Equal(RegistryValueKind.String, run.GetValueKind(Name));
    }

    [Fact]
    public void OffRemovesTheValue()
    {
        Assert.True(autostart.Set(true));
        Assert.True(autostart.Set(false));
        Assert.False(autostart.Enabled);
        Assert.Empty(scratch.Names("Run"));
        // off again is not a failure
        Assert.True(autostart.Set(false));
    }

    [Fact]
    public void SwitchedOffInTaskManagerIsOff()
    {
        Assert.True(autostart.Set(true));
        Approve(3);
        Assert.False(autostart.Enabled);
        // the entry itself is still this exe's
        Assert.True(PointsHere);

        Approve(2);
        Assert.True(autostart.Enabled);
    }

    [Fact]
    public void OnAlsoClearsTaskManagersSwitch()
    {
        Assert.True(autostart.Set(true));
        Approve(3);
        Assert.True(autostart.Set(true));
        Assert.True(autostart.Enabled);
        Assert.Empty(scratch.Names("Approved"));
    }

    [Fact]
    public void ARunValueForAnotherExeThatExistsIsKept()
    {
        string other = Environment.ProcessPath!;
        Run($"\"{other}\" --log");
        // a LangBlink does start with Windows, only not this copy
        Assert.True(autostart.Enabled);
        Assert.False(PointsHere);
        Assert.False(autostart.Repair());
        Assert.Equal($"\"{other}\" --log", scratch.Value(Name, "Run"));

        // switching it on here takes the entry over
        Assert.True(autostart.Set(true));
        Assert.True(PointsHere);
    }

    [Fact]
    public void ARunValueForAnExeThatIsGoneIsRepaired()
    {
        Run(@"""C:\Gone\LangBlink.unit-tests\LangBlink.exe""");
        Assert.True(autostart.Enabled);
        Assert.False(PointsHere);
        Assert.True(autostart.Repair());
        Assert.True(PointsHere);
        Assert.Equal(Command, scratch.Value(Name, "Run"));
        Assert.False(autostart.Repair());
    }

    [Fact]
    public void TheSameExeInAnotherCaseIsThisOne()
    {
        Run(Command.ToUpperInvariant());
        Assert.True(PointsHere);
        Assert.False(autostart.Repair());
    }

    // values written before the welcome, and one written by hand
    [Theory]
    [InlineData("\"" + Exe + "\"")]
    [InlineData(Exe)]
    [InlineData("\"" + Exe + "\" --log")]
    public void ThisExeInAnotherFormGetsTheArgumentAndKeepsTaskManagersSwitch(string command)
    {
        Run(command);
        Approve(3);
        Assert.True(autostart.Repair());
        Assert.Equal(Command, scratch.Value(Name, "Run"));
        Assert.False(autostart.Enabled);
        Assert.False(autostart.Repair());
    }

    [Fact]
    public void ARunValueThatIsNotTextIsNoEntry()
    {
        using (RegistryKey key = scratch.Open("Run"))
            key.SetValue(Name, 1, RegistryValueKind.DWord);
        Assert.False(autostart.Enabled);
        Assert.False(PointsHere);
    }

    [Theory]
    [InlineData(@"""C:\a b\x.exe""", @"C:\a b\x.exe")]
    [InlineData(@"""C:\a b\x.exe"" --log", @"C:\a b\x.exe")]
    [InlineData(@"C:\a\x.exe", @"C:\a\x.exe")]
    [InlineData(@"""C:\a\x.exe", @"C:\a\x.exe")]
    [InlineData("", "")]
    public void TheTargetIsTheQuotedPart(string command, string target) =>
        Assert.Equal(target, Autostart.Target(command));

    // path, the drive is remote, on the network; the drive root asked, "" for none
    [Theory]
    [InlineData(@"\\server\share\LangBlink.exe", true, true, "")]
    [InlineData(@"//server/share/LangBlink.exe", true, true, "")]
    [InlineData(@"Z:\Apps\LangBlink.exe", true, true, @"Z:\")]
    [InlineData(@"C:\Apps\LangBlink.exe", false, false, @"C:\")]
    [InlineData(@"LangBlink.exe", true, false, "")]
    public void ANetworkPathIsNotLookedAt(string path, bool remote, bool network, string root)
    {
        string asked = "";
        Assert.Equal(network, Autostart.OnNetwork(path, r => { asked = r; return remote; }));
        Assert.Equal(root, asked);
    }

    [Fact]
    public void AProfileHasNoAutostart()
    {
        Assert.Null(Autostart.ForApp("test", Exe));
        Assert.NotNull(Autostart.ForApp(null, Exe));
    }
}
