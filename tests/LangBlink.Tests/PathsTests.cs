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
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LangBlink.unit-tests");
        try
        {
            Assert.Equal(Path.Combine(folder, "LangBlink.log"), Paths.DefaultLogFile("LangBlink.unit-tests"));
            Assert.True(Directory.Exists(folder));
        }
        finally
        {
            Directory.Delete(folder);
        }
    }
}
