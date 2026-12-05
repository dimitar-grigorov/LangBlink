namespace AppUpdate;

// When the next automatic check is due (UPDATE-PROTOCOL.md): 1 to 5 minutes after start at random, then hourly.
public static class UpdateSchedule
{
    internal const int MaxDays = 60;

    // Null for never; a time not after now is due; the failure fields count automatic checks only, not manual ones.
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

    // A new install counts as checked now, so its first automatic check waits one full interval.
    public static void StampFirstStart(IUpdateState state, DateTimeOffset now) => state.LastCheck ??= now;
}
