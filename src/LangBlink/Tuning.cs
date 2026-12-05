namespace LangBlink;

// Internal constants, not settings: changing one is a code change.
internal static class Tuning
{
    public const uint ExitWaitMs = 5000;

    // For the main window of an instance that holds the mutex but is still starting.
    public const uint StartWaitMs = 5000;
    public const uint StartPollMs = 50;

    // Past this size the log moves to <file>.old and starts over.
    public const long LogMaxBytes = 1 << 20;
    public const int LogMaxChars = 500;

    // While the user gives input.
    public const uint ActivePollMs = 50;

    // After a minute without input the first switch shows up to one IdlePollMs late.
    public const uint IdleAfterMs = 60_000;
    public const uint IdlePollMs = 250;

    // A newly focused thread can report a stale layout for a moment after another window came to the front.
    public const uint SettleAfterWindowChangeMs = 300;

    // Equal readings in a row before a different layout counts.
    public const int StableReadings = 2;

    // --simulate without --every: room for a bubble and its fade between two changes.
    public const uint ScriptEveryMs = 1200;

    // Time for the stable readings at the active pace, with a timer that comes late.
    public const uint ScriptMinEveryMs = 4 * ActivePollMs;

    // About one tick of Windows' default 15.6 ms timer resolution.
    public const uint FadeStepMs = 15;

    // So that typing 25 does not apply 2 first.
    public const uint EditApplyMs = 400;

    // How often the open settings window reads Windows' input languages again: no message tells of a change to the list.
    public const uint LayoutListCheckMs = 1000;

    // How often the update dialog looks whether the color picker or a message box over the settings window closed.
    public const uint DialogWaitMs = 250;

    // One per country and size; a settings preview that tries more sizes starts the list over.
    public const int FlagCacheSize = 16;

    // For the tray icon and the lock messages: a minute in all.
    public const uint RetryEveryMs = 5000;
    public const int RetryCount = 12;

    // How long a process started by an update waits for the one it replaces (UPDATE-PROTOCOL.md, "Installing").
    public const uint RestartWaitMs = 10_000;

    // The spread keeps machines started together from asking together; then an hourly look whether a check is due.
    public const uint UpdateFirstMs = 60_000;
    public const uint UpdateSpreadMs = 240_000;
    public const uint UpdateTickMs = 3_600_000;

    // How often an update installed without asking looks whether the user is away, and a question whether input paused.
    public const uint UpdateAwayTickMs = 60_000;

    // With the tray icon hidden the update question waits for this long without input, so it catches no keys.
    public const uint UpdateAskIdleMs = 10_000;

    // WinHTTP's calls and the hash, nothing deep.
    public const int WorkerStackBytes = 256 * 1024;

    // By the icon's side: the predecessor's tile corner, a flag corner less round than the bubble's, letters that do not touch.
    public const int TrayTileRadiusOf32 = 6;
    public const int TrayFlagRadiusEvery = 12;
    public const int TrayLetterSpacingEvery = 16;

    // In the update question; the page has the whole notes.
    public const int NotesShownChars = 600;
}
