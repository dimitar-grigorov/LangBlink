using LangBlink.Platform;
using LangBlink.Settings;

namespace LangBlink.Tests;

public class WelcomeTests
{
    // the command line, split at spaces; shown before; whether this start shows it
    [Theory]
    // the first start the user makes: the setup's "Launch LangBlink now", the Start menu
    [InlineData("", false, true)]
    [InlineData("", true, false)]
    // --settings opens the window anyway, so it carries the welcome
    [InlineData("--settings", false, true)]
    [InlineData("--settings", true, false)]
    // the start at sign-in, from the Run value
    [InlineData("--autostart", false, false)]
    [InlineData("--autostart --settings", false, false)]
    // a profile has its own flag and is otherwise the same, so tests see the welcome
    [InlineData("--profile test", false, true)]
    [InlineData("--profile test", true, false)]
    [InlineData("--profile test --autostart", false, false)]
    [InlineData("--profile test --log", false, true)]
    // a scripted or dumping test run opens no window
    [InlineData("--profile test --simulate bg-BG,en-US", false, false)]
    [InlineData("--profile test --dump bin", false, false)]
    // the process an update started: the user did not start it
    [InlineData("--restarted", false, false)]
    [InlineData("--profile test --update-url http://127.0.0.1:8765/update.json --restarted", false, false)]
    public void OnlyTheFirstStartTheUserMakesShowsTheWelcome(string arguments, bool shown, bool due)
    {
        CommandLine cmd = CommandLine.Parse(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Assert.Null(cmd.Error);
        Assert.Equal(due, Welcome.Due(cmd, shown));
    }
}
