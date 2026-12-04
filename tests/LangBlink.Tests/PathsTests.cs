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
}
