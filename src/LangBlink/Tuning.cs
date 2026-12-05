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

    // A longer log line is cut to this many characters.
    public const int LogMaxChars = 500;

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

    // A number typed into the settings window applies after this pause, so 25 does not apply 2 first.
    public const uint EditApplyMs = 400;

    // Scaled flags kept, one per country and size; a settings preview that tries more sizes starts the list over.
    public const int FlagCacheSize = 16;

    // Retries for the tray icon and the lock messages (App.StartRetries): a minute in all.
    public const uint RetryEveryMs = 5000;
    public const int RetryCount = 12;

    // How long a process started by an update waits for the one it replaces (UPDATE-PROTOCOL.md, "Installing").
    public const uint RestartWaitMs = 10_000;

    // The first automatic update check comes this long after the start plus up to the spread, at random, so that
    // machines started together do not ask together; then the timer looks once an hour whether one is due.
    public const uint UpdateFirstMs = 60_000;
    public const uint UpdateSpreadMs = 240_000;
    public const uint UpdateTickMs = 3_600_000;

    // While an update installed without asking waits for the user to be away, it looks this often; so does a question
    // that waits for a pause in the input.
    public const uint UpdateAwayTickMs = 60_000;

    // With the tray icon hidden, an update's question opens on its own only after this long without input, so that it
    // does not catch keys typed for another window.
    public const uint UpdateAskIdleMs = 10_000;

    // The update worker's stack: WinHTTP's calls and the hash, nothing deep.
    public const int WorkerStackBytes = 256 * 1024;

    // The release notes in the update question are cut to this many characters; the page has them all.
    public const int NotesShownChars = 600;
}
