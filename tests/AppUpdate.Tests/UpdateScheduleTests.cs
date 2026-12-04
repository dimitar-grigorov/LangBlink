namespace AppUpdate.Tests;

// UPDATE-PROTOCOL.md, "When to check". Ported from the predecessor's tests/schedule_test.cpp, which knew daily and weekly only.
public class UpdateScheduleTests
{
    static readonly DateTimeOffset T = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
    static readonly TimeSpan Hour = TimeSpan.FromHours(1), Day = TimeSpan.FromDays(1);

    [Fact]
    public void ZeroDaysMeansNever()
    {
        Assert.Null(UpdateSchedule.NextCheck(0, T, null, 0, null, T + 400 * Day));
        Assert.Null(UpdateSchedule.NextCheck(0, null, T, 3, null, T + Hour));
        Assert.Null(UpdateSchedule.NextCheck(-1, T, null, 0, null, T + 400 * Day));
    }

    // Daily, weekly and monthly from the settings, 45 as a value only the registry holds.
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(30)]
    [InlineData(45)]
    public void ChecksOneIntervalAfterTheLastSuccess(int days) =>
        Assert.Equal(T + days * Day, UpdateSchedule.NextCheck(days, T, null, 0, null, T + Hour));

    [Fact]
    public void TheIntervalIsAtMost60Days()
    {
        Assert.Equal(T + 60 * Day, UpdateSchedule.NextCheck(60, T, null, 0, null, T + Hour));
        Assert.Equal(T + 60 * Day, UpdateSchedule.NextCheck(61, T, null, 0, null, T + Hour));
        Assert.Equal(T + 60 * Day, UpdateSchedule.NextCheck(1000, T, null, 0, null, T + Hour));
    }

    [Fact]
    public void ANewInstallWaitsOneFullInterval()
    {
        var state = new MemoryState();
        UpdateSchedule.StampFirstStart(state, T);
        Assert.Equal(T, state.LastCheck);
        Assert.Equal(T + 7 * Day, UpdateSchedule.NextCheck(7, state.LastCheck, null, 0, null, T + TimeSpan.FromMinutes(5)));
        // a later start keeps the stamp
        UpdateSchedule.StampFirstStart(state, T + 2 * Day);
        Assert.Equal(T, state.LastCheck);
    }

    [Fact]
    public void WithoutAStampACheckIsDueNow() => Assert.Equal(T, UpdateSchedule.NextCheck(7, null, null, 0, null, T));

    [Fact]
    public void BacksOffAfterFailedChecks()
    {
        DateTimeOffset attempt = T + 3 * Day;
        Assert.Equal(attempt + Hour, UpdateSchedule.NextCheck(7, T, attempt, 1, null, attempt));
        Assert.Equal(attempt + 2 * Hour, UpdateSchedule.NextCheck(7, T, attempt, 2, null, attempt));
        Assert.Equal(attempt + 4 * Hour, UpdateSchedule.NextCheck(7, T, attempt, 3, null, attempt));
        Assert.Equal(attempt + 8 * Hour, UpdateSchedule.NextCheck(7, T, attempt, 4, null, attempt));
        Assert.Equal(attempt + 128 * Hour, UpdateSchedule.NextCheck(7, T, attempt, 8, null, attempt));
    }

    [Fact]
    public void BackOffNeverPassesOneInterval()
    {
        DateTimeOffset attempt = T + 3 * Day;
        Assert.Equal(attempt + 7 * Day, UpdateSchedule.NextCheck(7, T, attempt, 9, null, attempt));
        Assert.Equal(attempt + Day, UpdateSchedule.NextCheck(1, T, attempt, 6, null, attempt));
        // also for absurd counts
        Assert.Equal(attempt + Day, UpdateSchedule.NextCheck(1, T, attempt, 1000, null, attempt));
        Assert.Equal(attempt + 45 * Day, UpdateSchedule.NextCheck(45, T, attempt, int.MaxValue, null, attempt));
    }

    [Fact]
    public void ASuccessEndsTheBackOff() =>
        Assert.Equal(T + 7 * Day, UpdateSchedule.NextCheck(7, T, T - Hour, 0, null, T + Hour));

    [Fact]
    public void AStampFromTheFutureMeansTheClockWentBack()
    {
        DateTimeOffset now = T + 3 * Day;
        Assert.Equal(now, UpdateSchedule.NextCheck(7, now + 2 * Day, null, 0, null, now));
        Assert.Equal(now, UpdateSchedule.NextCheck(7, T, now + Hour, 2, null, now));
    }

    [Fact]
    public void ARateLimitedFailureWaitsUntilTheNamedTime()
    {
        DateTimeOffset attempt = T + 3 * Day;
        Assert.Equal(attempt + 5 * Hour, UpdateSchedule.NextCheck(7, T, attempt, 1, attempt + 5 * Hour, attempt));
        Assert.Equal(attempt + 5 * Hour, UpdateSchedule.NextCheck(7, T, attempt, 2, attempt + 5 * Hour, attempt + Hour));
        // a sooner time does not shorten the back-off, a later one does not stretch it past the interval
        DateTimeOffset soon = attempt + TimeSpan.FromMinutes(10);
        Assert.Equal(attempt + Hour, UpdateSchedule.NextCheck(7, T, attempt, 1, soon, attempt));
        Assert.Equal(attempt + Day, UpdateSchedule.NextCheck(1, T, attempt, 1, attempt + 30 * Day, attempt));
    }
}
