using LangBlink.Platform;

namespace LangBlink.Tests;

public class ShellTests
{
    [Fact]
    public void ExplorerGetsTheFolderOrThePageInQuotes()
    {
        Assert.Equal(@"""C:\Windows\explorer.exe"" ""C:\Users\A B\AppData\Local\LangBlink""",
            Shell.ExplorerCommand(@"C:\Windows", @"C:\Users\A B\AppData\Local\LangBlink"));
        Assert.Equal(@"""C:\Windows\explorer.exe"" ""ms-settings:taskbar""",
            Shell.ExplorerCommand(@"C:\Windows", Shell.TaskbarSettings));
    }
}
