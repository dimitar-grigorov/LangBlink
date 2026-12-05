namespace LangBlink.Tests;

public class AppTests
{
    [Theory]
    [InlineData(true, true, 5, false)]
    [InlineData(false, false, 5, false)]
    [InlineData(true, false, 5, false)]
    [InlineData(false, true, 5, true)]
    [InlineData(true, false, 0, true)]
    public void TheRetriesEndWhenTheIconAndTheLockMessagesAreInOrAfterTheLastTry(bool trayMissing, bool lockMessages,
        int left, bool done) =>
        Assert.Equal(done, App.RetriesDone(trayMissing, lockMessages, left));
}
