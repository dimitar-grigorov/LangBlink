using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;
using static Windows.Win32.PInvoke;

namespace LangBlink.Indicator;

// Windows' own test for a game or a presentation, the one it holds notifications back by.
internal static class FullScreen
{
    // game: the monitor of the window in front, which a game in exclusive full screen holds.
    public static QUERY_USER_NOTIFICATION_STATE Now(out HMONITOR game)
    {
        game = default;
        if (SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE state).Failed)
            return default;
        if (state == QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN)
            game = MonitorFromWindow(GetForegroundWindow(), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONULL);
        return state;
    }

    // Targets a bubble may show on: exclusive full screen blocks its monitor, presentation mode all; "busy" is any cover.
    internal static Anchor[] Uncovered(Anchor[] targets, QUERY_USER_NOTIFICATION_STATE state, HMONITOR game) =>
        state switch
        {
            QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE => [],
            QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN =>
                game.IsNull ? [] : Array.FindAll(targets, target => target.Handle != game),
            _ => targets,
        };
}
