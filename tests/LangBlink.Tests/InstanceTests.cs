using LangBlink.Platform;

namespace LangBlink.Tests;

public sealed class InstanceTests
{
    [Fact]
    public void AFoundWindowIsSentToWhateverElseHolds()
    {
        Assert.Equal(SignalStep.Send, Instance.Next(windowFound: true, firstGone: false, waitedMs: 0));
        Assert.Equal(SignalStep.Send, Instance.Next(windowFound: true, firstGone: true, waitedMs: Tuning.StartWaitMs));
    }

    [Fact]
    public void AStartingInstanceIsWaitedFor()
    {
        Assert.Equal(SignalStep.Wait, Instance.Next(windowFound: false, firstGone: false, waitedMs: 0));
        Assert.Equal(SignalStep.Wait,
            Instance.Next(windowFound: false, firstGone: false, waitedMs: Tuning.StartWaitMs - Tuning.StartPollMs));
    }

    [Fact]
    public void NoInstanceOrOneThatLeftEndsTheWaitAtOnce() =>
        Assert.Equal(SignalStep.GiveUp, Instance.Next(windowFound: false, firstGone: true, waitedMs: 0));

    [Fact]
    public void AnInstanceThatNeverShowsItsWindowIsGivenUpAfterTheLimit() =>
        Assert.Equal(SignalStep.GiveUp, Instance.Next(windowFound: false, firstGone: false, waitedMs: Tuning.StartWaitMs));
}
