using Windows.Win32.UI.Shell;
using static Windows.Win32.PInvoke;

namespace LangBlink.Indicator;

// Windows' own test for a game or a presentation, the one it holds notifications back by.
internal static class FullScreen
{
    public static bool Now() =>
        SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE state).Succeeded && Hides(state);

    // Exclusive full-screen Direct3D and presentation mode only: "busy" is any window that covers the monitor, such
    // as a browser in F11, where the user still wants to see the switch.
    internal static bool Hides(QUERY_USER_NOTIFICATION_STATE state) =>
        state is QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
            or QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE;
}
