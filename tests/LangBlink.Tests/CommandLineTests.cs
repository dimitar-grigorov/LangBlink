using System.Runtime.InteropServices;

namespace LangBlink.Tests;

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
        Assert.Equivalent(new CommandLine { Simulate = [0x0402, 0x0409], SimulateKlids = [0, 0], EveryMs = 300, Count = 20 },
            CommandLine.Parse(["--simulate", "bg-BG,en-US", "--every", "300", "--count", "20"]), strict: true);

    // two layouts of one language are a change, named by their KLIDs
    [Fact]
    public void ASimulationMayNameALayoutByItsKlid()
    {
        CommandLine cmd = CommandLine.Parse(["--simulate", "en-US,bg-BG:00040402,bg-BG:00000402"]);
        Assert.Null(cmd.Error);
        Assert.Equal([0x0409, 0x0402, 0x0402], cmd.Simulate!);
        Assert.Equal([0u, 0x00040402u, 0x00000402u], cmd.SimulateKlids);
    }

    [Theory]
    // one language cannot change, and each step must be a change
    [InlineData("bg-BG")]
    [InlineData("bg-BG,bg-BG")]
    [InlineData("bg-BG,en-US,bg-BG")]
    [InlineData("bg-BG,,en-US")]
    [InlineData("bg-BG:00040402,bg-BG:00040402")]
    [InlineData("bg-BG:0004040,en-US")]
    [InlineData("bg-BG:0004040X,en-US")]
    [InlineData("bg-BG:,en-US")]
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

    [Fact]
    public void ReadsARestartAndAnUpdateUrlUnderAProfile()
    {
        Assert.Equivalent(new CommandLine { Restarted = true }, CommandLine.Parse(["--restarted"]), strict: true);
        Assert.Equivalent(new CommandLine { Profile = "upd", UpdateUrl = "http://127.0.0.1:8765/update.json?mode=good" },
            CommandLine.Parse(["--update-url", "http://127.0.0.1:8765/update.json?mode=good", "--profile", "upd"]),
            strict: true);
        Assert.Equal("https://example.com/u.json",
            CommandLine.Parse(["--profile", "t", "--update-url", "https://example.com/u.json"]).UpdateUrl);
    }

    [Theory]
    // the user's own copy asks only the release host
    [InlineData("--update-url https://example.com/u.json")]
    // plain http only to this machine, and a URL is needed
    [InlineData("--profile t --update-url http://example.com/u.json")]
    [InlineData("--profile t --update-url file:///C:/u.json")]
    [InlineData("--profile t --update-url")]
    public void RefusesAnUpdateUrlItMustNotAsk(string arguments) =>
        Assert.Equal("--update-url", CommandLine.Parse(arguments.Split(' ')).Error);

    [Fact]
    public void TheRestartedProcessGetsTheProfileTheLogAndTheUpdateUrl()
    {
        Assert.Equal(" --restarted", CommandLine.Parse([]).RestartArguments());
        Assert.Equal(" --log --restarted", CommandLine.Parse(["--log", "--settings"]).RestartArguments());
        Assert.Equal(@" --profile ""upd"" --log ""C:\a b\x.log"" --update-url ""http://127.0.0.1:8765/update.json?mode=good"" --restarted",
            CommandLine.Parse(["--profile", "upd", "--log", @"C:\a b\x.log", "--autostart", "--update-url",
                "http://127.0.0.1:8765/update.json?mode=good"]).RestartArguments());
    }

    [Theory]
    [InlineData(@"C:\a b\x.log")]
    [InlineData(@"C:\folder\")]
    [InlineData(@"a""b")]
    [InlineData(@"a\""b\\")]
    [InlineData("")]
    public void AQuotedArgumentReadsBackAsItWas(string argument) =>
        Assert.Equal([argument], Split("x.exe " + CommandLine.Quote(argument)));

    // How Windows splits a command line for the runtime's args.
    static string[] Split(string commandLine)
    {
        nint argv = CommandLineToArgvW(commandLine, out int count);
        try
        {
            var args = new string[count - 1];
            for (int i = 1; i < count; i++)
                args[i - 1] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * nint.Size))!;
            return args;
        }
        finally
        {
            LocalFree(argv);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern nint CommandLineToArgvW(string commandLine, out int count);

    [DllImport("kernel32.dll")]
    static extern nint LocalFree(nint memory);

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
