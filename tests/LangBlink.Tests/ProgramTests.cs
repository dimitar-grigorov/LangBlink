namespace LangBlink.Tests;

public class ProgramTests
{
    [Fact]
    public void MainReturnsZero() => Assert.Equal(0, Program.Main());
}
