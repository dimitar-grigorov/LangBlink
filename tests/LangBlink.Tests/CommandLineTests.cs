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
