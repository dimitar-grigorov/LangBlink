namespace LangBlink;

// Internal constants, not settings: changing one is a code change.
internal static class Tuning
{
    // How long --exit waits for the running instance to close.
    public const uint ExitWaitMs = 5000;

    // Past this size the log moves to <file>.old and starts over.
    public const long LogMaxBytes = 1 << 20;
}
