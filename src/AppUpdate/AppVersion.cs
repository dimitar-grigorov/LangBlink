namespace AppUpdate;

// A release's major.minor.patch, compared as numbers. Without a 'v', a suffix or leading zeros there is one text per
// version, so a stored version reads back as the same text.
public readonly struct AppVersion : IEquatable<AppVersion>, IComparable<AppVersion>
{
    public AppVersion(int major, int minor, int patch)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(major);
        ArgumentOutOfRangeException.ThrowIfNegative(minor);
        ArgumentOutOfRangeException.ThrowIfNegative(patch);
        Major = major;
        Minor = minor;
        Patch = patch;
    }

    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }

    public static bool TryParse(ReadOnlySpan<char> text, out AppVersion version)
    {
        version = default;
        Span<Range> parts = stackalloc Range[4];
        if (text.Split(parts, '.') != 3 || !TryNumber(text[parts[0]], out int major) ||
            !TryNumber(text[parts[1]], out int minor) || !TryNumber(text[parts[2]], out int patch))
            return false;
        version = new AppVersion(major, minor, patch);
        return true;
    }

    public static AppVersion Parse(string text) =>
        TryParse(text, out AppVersion version) ? version : throw new FormatException("not major.minor.patch: " + text);

    public int CompareTo(AppVersion other) =>
        Major != other.Major ? Major.CompareTo(other.Major) :
        Minor != other.Minor ? Minor.CompareTo(other.Minor) : Patch.CompareTo(other.Patch);

    public bool Equals(AppVersion other) => Major == other.Major && Minor == other.Minor && Patch == other.Patch;

    public override bool Equals(object? obj) => obj is AppVersion other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch);

    public override string ToString() => $"{Major}.{Minor}.{Patch}";

    public static bool operator ==(AppVersion a, AppVersion b) => a.Equals(b);
    public static bool operator !=(AppVersion a, AppVersion b) => !a.Equals(b);
    public static bool operator <(AppVersion a, AppVersion b) => a.CompareTo(b) < 0;
    public static bool operator >(AppVersion a, AppVersion b) => a.CompareTo(b) > 0;
    public static bool operator <=(AppVersion a, AppVersion b) => a.CompareTo(b) <= 0;
    public static bool operator >=(AppVersion a, AppVersion b) => a.CompareTo(b) >= 0;

    // ASCII digits only: char.IsDigit would also take other scripts' digits.
    static bool TryNumber(ReadOnlySpan<char> digits, out int value)
    {
        value = 0;
        if (digits.IsEmpty || (digits[0] == '0' && digits.Length > 1))
            return false;
        foreach (char c in digits)
        {
            if (!char.IsAsciiDigit(c) || value > (int.MaxValue - (c - '0')) / 10)
                return false;
            value = value * 10 + (c - '0');
        }
        return true;
    }
}
