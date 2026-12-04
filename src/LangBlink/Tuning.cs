namespace LangBlink;

// Internal constants, not settings: changing one is a code change.
internal static class Tuning
{
    // How long --exit waits for the running instance to close.
    public const uint ExitWaitMs = 5000;

    // How long a later start waits for the main window of an instance that is still starting, and how often it looks.
    public const uint StartWaitMs = 5000;
    public const uint StartPollMs = 50;

    // Past this size the log moves to <file>.old and starts over.
    public const long LogMaxBytes = 1 << 20;

    // The layout is read this often while the user gives input.
    public const uint ActivePollMs = 50;

    // After this long without input only the time of the last input is read, this often: the first switch after a
    // pause shows up to one such period late.
    public const uint IdleAfterMs = 60_000;
    public const uint IdlePollMs = 250;

    // A newly focused thread can report a stale layout for a moment after another window came to the front.
    public const uint SettleAfterWindowChangeMs = 300;

    // Equal readings in a row before a different layout counts.
    public const int StableReadings = 2;

    // --simulate without --every: room for a bubble and its fade between two changes.
    public const uint ScriptEveryMs = 1200;

    // The shortest --every: time for the stable readings at the active pace, with a timer that comes late.
    public const uint ScriptMinEveryMs = 4 * ActivePollMs;

    // The fade lowers the bubble's opacity this often, about one tick of Windows' default 15.6 ms timer resolution.
    public const uint FadeStepMs = 15;

    // Scaled flags kept, one per country and size; a settings preview that tries more sizes starts the list over.
    public const int FlagCacheSize = 16;

    // A tray icon that a busy Explorer did not take, or lock messages asked for before Remote Desktop Services were up
    // after sign-in, are tried again this often, this many times: a minute in all.
    public const uint RetryEveryMs = 5000;
    public const int RetryCount = 12;
}
