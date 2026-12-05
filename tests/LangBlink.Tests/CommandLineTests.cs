using LangBlink.Platform;

namespace LangBlink.Tests;

// Ported from the predecessor's tests/command_line_test.cpp. --profile stands in for --update-url; --restarted and the restart
// arguments come with the updater.
public class CommandLineTests
{
    [Fact]
    public void DefaultsToRun() => Assert.Equivalent(new CommandLine(), CommandLine.Parse([]), strict: true);

    [Fact]
    public void ReadsActionsAndValues()
    {
        Assert.Equivalent(new CommandLine { Action = CommandAction.OpenSettings, Log = true, Profile = "test" },
            CommandLine.Parse(["--log", "--settings", "--profile", "test"]), strict: true);
        Assert.Equivalent(new CommandLine { Action = CommandAction.Exit, Log = true, LogPath = @"C:\temp\lb.log" },
            CommandLine.Parse(["--log", @"C:\temp\lb.log", "--exit"]), strict: true);
        Assert.Equivalent(new CommandLine { Autostart = true }, CommandLine.Parse(["--autostart"]), strict: true);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("/?")]
    public void ReadsHelp(string argument) => Assert.Equal(CommandAction.Help, CommandLine.Parse([argument]).Action);

    [Fact]
    public void ReportsTheFirstUnknownArgument()
    {
        Assert.Equivalent(new CommandLine { Error = "--frobnicate" }, CommandLine.Parse(["--frobnicate", "--settings"]),
            strict: true);
        Assert.Equal("--profile", CommandLine.Parse(["--profile"]).Error);
        Assert.Equal("--profile", CommandLine.Parse(["--profile", "--exit"]).Error);
    }

    [Fact]
    public void ReadsASimulation() =>
        Assert.Equivalent(new CommandLine { Simulate = [0x0402, 0x0409], EveryMs = 300, Count = 20 },
            CommandLine.Parse(["--simulate", "bg-BG,en-US", "--every", "300", "--count", "20"]), strict: true);

    [Theory]
    // one language cannot change, and each step must be a change
    [InlineData("bg-BG")]
    [InlineData("bg-BG,bg-BG")]
    [InlineData("bg-BG,en-US,bg-BG")]
    [InlineData("bg-BG,,en-US")]
    // a name Windows does not know
    [InlineData("xx-YY,en-US")]
    public void ASimulationNeedsKnownLanguagesThatEachChange(string languages) =>
        Assert.Equal("--simulate", CommandLine.Parse(["--simulate", languages]).Error);

    [Fact]
    public void EveryAndCountNeedAUsableValueAndASimulation()
    {
        string tooOften = $"{Tuning.ScriptMinEveryMs - 1}";
        Assert.Equal("--every", CommandLine.Parse(["--simulate", "bg-BG,en-US", "--every", tooOften]).Error);
        Assert.Equal("--every", CommandLine.Parse(["--simulate", "bg-BG,en-US", "--every", "fast"]).Error);
        Assert.Equal("--count", CommandLine.Parse(["--simulate", "bg-BG,en-US", "--count", "0"]).Error);
        Assert.Equal("--count", CommandLine.Parse(["--simulate", "bg-BG,en-US", "--count", "-1"]).Error);
        Assert.Equal("--every", CommandLine.Parse(["--every", "300"]).Error);
        Assert.Equal("--count", CommandLine.Parse(["--count", "3"]).Error);
    }

    [Fact]
    public void ReadsADumpFolder()
    {
        Assert.Equal(@"bin\dump", CommandLine.Parse(["--dump", @"bin\dump"]).Dump);
        Assert.Equal("--dump", CommandLine.Parse(["--dump"]).Error);
        Assert.Equal("--dump", CommandLine.Parse(["--dump", "--log"]).Error);
    }

    [Theory]
    [InlineData("test", true)]
    [InlineData("look-2_B", true)]
    [InlineData("", false)]
    [InlineData(@"a\b", false)]
    [InlineData("a b", false)]
    [InlineData("a.b", false)]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456", false)]
    public void TakesProfileNamesThatFitAKeyAMutexAndAFolder(string name, bool valid)
    {
        CommandLine c = CommandLine.Parse(["--profile", name]);
        Assert.Equal(valid ? name : null, c.Profile);
        Assert.Equal(valid ? null : "--profile", c.Error);
    }
}
