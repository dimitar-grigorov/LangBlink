using LangBlink.Platform;

namespace LangBlink.Tests;

public class PathsTests
{
    [Fact]
    public void AProfileGetsNamesOfItsOwn()
    {
        Assert.Equal("LangBlink", Paths.AppName(null));
        Assert.Equal("LangBlink.test", Paths.AppName("test"));
    }

    [Fact]
    public void TheDefaultLogLivesInLocalAppDataAndItsFolderIsCreated()
    {
        string name = $"LangBlink.unit-tests.{Guid.NewGuid():N}";
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name);
        try
        {
            Assert.Equal(Path.Combine(folder, "LangBlink.log"), Paths.DefaultLogFile(name));
            Assert.True(Directory.Exists(folder));
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder);
        }
    }
}
