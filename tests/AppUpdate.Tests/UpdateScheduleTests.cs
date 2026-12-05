namespace AppUpdate.Tests;

// UPDATE-PROTOCOL.md, "When to check".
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

    [Theory]
    [InlineData(1, 1)]
    [InlineData(7, 7)]
    [InlineData(30, 30)]
    [InlineData(45, 45)]
    [InlineData(60, 60)]
    [InlineData(61, 60)]
    public void ChecksAfterTheConfiguredIntervalUpToSixtyDays(int configuredDays, int intervalDays) =>
        Assert.Equal(T + intervalDays * Day, UpdateSchedule.NextCheck(configuredDays, T, null, 0, null, T + Hour));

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

    [Theory]
    [InlineData(7, 1, 1)]
    [InlineData(7, 2, 2)]
    [InlineData(7, 3, 4)]
    [InlineData(7, 8, 128)]
    [InlineData(7, 9, 168)]
    [InlineData(1, 6, 24)]
    [InlineData(45, int.MaxValue, 1080)]
    public void FailureBackoffDoublesUntilTheConfiguredInterval(int days, int failures, int hours)
    {
        DateTimeOffset attempt = T + 3 * Day;
        Assert.Equal(attempt + hours * Hour, UpdateSchedule.NextCheck(days, T, attempt, failures, null, attempt));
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

    [Theory]
    [InlineData(7, 1, 300, 300)]
    [InlineData(7, 2, 300, 300)]
    [InlineData(7, 1, 10, 60)]
    [InlineData(1, 1, 2880, 1440)]
    public void RetryAfterExtendsBackoffUpToTheConfiguredInterval(int days, int failures, int retryMinutes, int waitMinutes)
    {
        DateTimeOffset attempt = T + 3 * Day;
        Assert.Equal(attempt.AddMinutes(waitMinutes),
            UpdateSchedule.NextCheck(days, T, attempt, failures, attempt.AddMinutes(retryMinutes), attempt.AddSeconds(5)));
    }
}
