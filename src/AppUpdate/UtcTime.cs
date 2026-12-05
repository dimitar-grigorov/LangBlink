using static Windows.Win32.PInvoke;

namespace AppUpdate;

// The clock and the time forms of the protocol and of HTTP, without the parts of DateTimeOffset that pull in
// TimeZoneInfo or leap-second code.
public static class UtcTime
{
    // 1601-01-01, where FILETIME counts from, in DateTime ticks.
    const long FileTimeEpoch = 504_911_232_000_000_000;
    // 9999-12-31T23:59:59Z, the last second DateTimeOffset holds.
    internal const long MaxUnixSeconds = 253_402_300_799;

    // DateTimeOffset.UtcNow pulls about 54 KB into a NativeAOT exe.
    public static DateTimeOffset Now
    {
        get
        {
            GetSystemTimeAsFileTime(out System.Runtime.InteropServices.ComTypes.FILETIME t);
            long fileTime = (long)(uint)t.dwHighDateTime << 32 | (uint)t.dwLowDateTime;
            return new DateTimeOffset(fileTime + FileTimeEpoch, TimeSpan.Zero);
        }
    }

    // The protocol's form only, 2026-12-20T09:30:00Z. JsonElement.TryGetDateTimeOffset also reads a local time, which
    // brings TimeZoneInfo and about 210 KB into a NativeAOT exe.
    internal static bool TryParseUtc(ReadOnlySpan<char> s, out DateTimeOffset time)
    {
        time = default;
        return s.Length == 20 && s[4] == '-' && s[7] == '-' && s[10] == 'T' && s[13] == ':' && s[16] == ':' && s[19] == 'Z' &&
            Digits(s[..4], out long year) && Digits(s[5..7], out long month) && Digits(s[8..10], out long day) &&
            Digits(s[11..13], out long hour) && Digits(s[14..16], out long minute) && Digits(s[17..19], out long second) &&
            TryCreate(year, month, day, hour, minute, second, out time);
    }

    // RFC 9110's IMF-fixdate, "Sun, 06 Nov 1994 08:49:37 GMT"; the obsolete forms are not read.
    internal static bool TryParseHttpDate(ReadOnlySpan<char> s, out DateTimeOffset time)
    {
        time = default;
        if (s.Length != 29 || s[3] != ',' || s[4] != ' ' || s[7] != ' ' || s[11] != ' ' || s[16] != ' ' || s[19] != ':' ||
            s[22] != ':' || !s.EndsWith(" GMT", StringComparison.Ordinal))
            return false;
        int month = "JanFebMarAprMayJunJulAugSepOctNovDec".AsSpan().IndexOf(s.Slice(8, 3), StringComparison.Ordinal);
        return month >= 0 && month % 3 == 0 && Digits(s.Slice(5, 2), out long day) && Digits(s.Slice(12, 4), out long year) &&
            Digits(s.Slice(17, 2), out long hour) && Digits(s.Slice(20, 2), out long minute) &&
            Digits(s.Slice(23, 2), out long second) && TryCreate(year, month / 3 + 1, day, hour, minute, second, out time);
    }

    // False for a time that does not exist. A date-only DateTime plus ticks keeps the leap-second code of the other
    // constructors out.
    static bool TryCreate(long year, long month, long day, long hour, long minute, long second, out DateTimeOffset time)
    {
        time = default;
        if (year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth((int)year, (int)month) ||
            hour > 23 || minute > 59 || second > 59)
            return false;
        long ticks = new DateTime((int)year, (int)month, (int)day).Ticks + hour * TimeSpan.TicksPerHour +
            minute * TimeSpan.TicksPerMinute + second * TimeSpan.TicksPerSecond;
        time = new DateTimeOffset(ticks, TimeSpan.Zero);
        return true;
    }

    // 1 to 18 ASCII digits, so the value fits a long.
    internal static bool Digits(ReadOnlySpan<char> s, out long value)
    {
        value = 0;
        if (s.IsEmpty || s.Length > 18)
            return false;
        foreach (char c in s)
        {
            if (!char.IsAsciiDigit(c))
                return false;
            value = value * 10 + (c - '0');
        }
        return true;
    }
}
