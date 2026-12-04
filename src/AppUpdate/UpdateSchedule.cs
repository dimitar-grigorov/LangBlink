namespace AppUpdate;

// When the next automatic check is due (UPDATE-PROTOCOL.md, "When to check"). The app's timer asks: 1 to 5 minutes
// after start, at random, then once an hour.
public static class UpdateSchedule
{
    internal const int MaxDays = 60;

    // Null for never; a time not after now means a check is due. lastCheck is the stamp of IUpdateState.LastCheck.
    // lastAttempt, failures and retryAt describe this process's automatic checks that failed in a row, retryAt the
    // time a rate-limited reply named; a manual check does not count.
    public static DateTimeOffset? NextCheck(int intervalDays, DateTimeOffset? lastCheck, DateTimeOffset? lastAttempt,
        int failures, DateTimeOffset? retryAt, DateTimeOffset now)
    {
        if (intervalDays <= 0)
            return null;
        TimeSpan interval = TimeSpan.FromDays(Math.Min(intervalDays, MaxDays));
        if (failures > 0 && lastAttempt is { } attempt)
        {
            // a time from the future means the clock went back
            if (attempt > now)
                return now;
            // 2^16 hours is past any interval, and the shift cannot overflow
            TimeSpan backOff = TimeSpan.FromHours(1 << Math.Min(failures - 1, 16));
            DateTimeOffset due = attempt + (backOff < interval ? backOff : interval);
            // the server's time when it is later, but never past one interval, should the header be nonsense
            if (retryAt is { } named && named > due)
                due = named < attempt + interval ? named : attempt + interval;
            return due;
        }
        if (lastCheck is not { } last || last > now)
            return now;
        return last + interval;
    }

    // Once at start: a new install has no stamp yet and counts as checked now, so its first automatic check waits
    // one full interval. Writes nothing when there is a stamp.
    public static void StampFirstStart(IUpdateState state, DateTimeOffset now) => state.LastCheck ??= now;
}
