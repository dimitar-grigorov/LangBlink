using LangBlink.Platform;

namespace LangBlink.Tests;

public class PathsTests
{
    [Fact]
    public void AProfileGetsNamesOfItsOwn()
    {
        Assert.Equal("LangBlink", Paths.AppName(null));
        Assert.Equal("LangBlink.test", Paths.AppName("test"));
        Assert.Equal(@"Software\LangBlink.test", Platform.Registry.ForApp(Paths.AppName("test")).Key);
    }

    [Fact]
    public void TheDefaultLogLivesInLocalAppDataAndItsFolderIsCreated()
    {
        // the process id keeps it apart from the same test running from another folder
        string name = $"LangBlink.unit-tests.{Environment.ProcessId}";
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name);
        try
        {
            Assert.Equal(Path.Combine(folder, "LangBlink.log"), Paths.DefaultLogFile(name));
            Assert.True(Directory.Exists(folder));
        }
        finally
        {
            Directory.Delete(folder);
        }
    }

    [Theory]
    [InlineData(false, null, false, null)]
    [InlineData(false, null, true, "default")]
    [InlineData(true, null, false, "default")]
    [InlineData(true, null, true, "default")]
    [InlineData(true, "asked", false, "asked")]
    [InlineData(true, "asked", true, "asked")]
    public void TheCommandLinesLogWinsOverTheSetting(bool commandLine, string? path, bool setting, string? target) =>
        Assert.Equal(target, Log.Target(commandLine, path, setting, () => "default"));

    [Fact]
    public void TheDefaultLogFileIsNotAskedForWhileTheLogIsOff()
    {
        Assert.Null(Log.Target(false, null, false, () => throw new InvalidOperationException()));
        Assert.Equal("asked", Log.Target(true, "asked", true, () => throw new InvalidOperationException()));
    }

    [Fact]
    public void ExplorerGetsTheFolderOrThePageInQuotes()
    {
        Assert.Equal(@"""C:\Windows\explorer.exe"" ""C:\Users\A B\AppData\Local\LangBlink""",
            Shell.ExplorerCommand(@"C:\Windows", @"C:\Users\A B\AppData\Local\LangBlink"));
        Assert.Equal(@"""C:\Windows\explorer.exe"" ""ms-settings:taskbar""",
            Shell.ExplorerCommand(@"C:\Windows", Shell.TaskbarSettings));
    }
}
