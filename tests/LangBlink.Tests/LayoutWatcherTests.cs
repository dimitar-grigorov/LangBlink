using LangBlink.Layouts;

namespace LangBlink.Tests;

// Ported from the predecessor's tests/watcher_test.cpp. The settle time and the readings needed are constants now, and each
// change says why it happened.
public class LayoutWatcherTests
{
    const nint W1 = 1, W2 = 2;
    const nint L1 = 0x04090409, L2 = 0x04020402, L3 = 0x04070407;
    const ulong Settle = Tuning.SettleAfterWindowChangeMs;

    // Settled on layout 1 in window 1 before the tests' readings from t=1000.
    static LayoutWatcher Settled() => new(W1, L1, 0);

    [Fact]
    public void NeedsStableReadings()
    {
        LayoutWatcher w = Settled();
        Assert.False(w.Observe(W1, L2, 1000));
        Assert.True(w.Observe(W1, L2, 1050));
        Assert.Equal(L2, w.Current);
        Assert.Equal(L1, w.Previous);
        Assert.Equal(ChangeReason.Switched, w.Reason);
        Assert.False(w.Observe(W1, L2, 1100));
    }

    [Fact]
    public void IgnoresFlicker()
    {
        LayoutWatcher w = Settled();
        Assert.False(w.Observe(W1, L2, 1000));
        Assert.False(w.Observe(W1, L3, 1050));
        Assert.False(w.Observe(W1, 0, 1100));
        Assert.False(w.Observe(W1, L2, 1150));
        Assert.Equal(L1, w.Current);
    }

    [Fact]
    public void WaitsAfterAWindowChange()
    {
        LayoutWatcher w = Settled();
        Assert.False(w.Observe(W2, L2, 1000));
        Assert.False(w.Observe(W2, L2, 1000 + Settle - 1));
        Assert.False(w.Observe(W2, L2, 1000 + Settle));
        Assert.True(w.Observe(W2, L2, 1000 + Settle + 50));
        Assert.Equal(ChangeReason.WindowChanged, w.Reason);
    }

    [Fact]
    public void AStaleLayoutOfANewWindowDoesNotCount()
    {
        // window 2 has layout 1 but reports layout 2 for a moment after it came to the front
        LayoutWatcher w = Settled();
        Assert.False(w.Observe(W2, L2, 1000));
        Assert.False(w.Observe(W2, L2, 1100));
        Assert.False(w.Observe(W2, L1, 1200));
        Assert.False(w.Observe(W2, L1, 1000 + Settle));
        Assert.False(w.Observe(W2, L1, 1000 + Settle + 50));
        Assert.Equal(L1, w.Current);
    }

    [Fact]
    public void ASwitchInAWindowThatCameToTheFrontWithTheSameLayoutIsTheUsers()
    {
        LayoutWatcher w = Settled();
        Assert.False(w.Observe(W2, L1, 1000));
        Assert.False(w.Observe(W2, L1, 1000 + Settle));
        Assert.False(w.Observe(W2, L2, 2000));
        Assert.True(w.Observe(W2, L2, 2050));
        Assert.Equal(ChangeReason.Switched, w.Reason);
    }

    [Fact]
    public void GoingBackToTheFirstWindowIsAWindowChange()
    {
        LayoutWatcher w = Settled();
        Assert.False(w.Observe(W2, L2, 1000));
        Assert.False(w.Observe(W2, L2, 1000 + Settle));
        Assert.True(w.Observe(W2, L2, 1000 + Settle + 50));
        Assert.False(w.Observe(W1, L1, 2000));
        Assert.False(w.Observe(W1, L1, 2000 + Settle));
        Assert.True(w.Observe(W1, L1, 2000 + Settle + 50));
        Assert.Equal(L2, w.Previous);
        Assert.Equal(ChangeReason.WindowChanged, w.Reason);
    }

    [Fact]
    public void NoWindowInFrontReadsNothing()
    {
        LayoutWatcher w = Settled();
        Assert.False(w.Observe(0, 0, 1000));
        Assert.False(w.Observe(0, 0, 1000 + Settle));
        Assert.False(w.Observe(0, 0, 1000 + Settle + 50));
        Assert.Equal(L1, w.Current);
    }
}
