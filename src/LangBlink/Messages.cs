using static Windows.Win32.PInvoke;

namespace LangBlink;

// The hidden window's own messages and timer ids, in one table so that no two parts share one.
internal static class Messages
{
    public const uint WM_APP_TRAY = WM_APP + 1, WM_APP_UPDATE = WM_APP + 2, WM_APP_PROGRESS = WM_APP + 3,
        WM_APP_DIALOG = WM_APP + 4;
    public const nuint TimerPoll = 1, TimerRetry = 2, TimerUpdate = 3, TimerDialog = 4;
}
