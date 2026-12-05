using LangBlink.Indicator;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;

namespace LangBlink.Tests;

public class FullScreenTests
{
    // Handle 1 holds the window in front, handle 2 is another monitor.
    static readonly Anchor[] Two =
    [
        new(new RECT { right = 1920, bottom = 1080 }, 96, (HMONITOR)(nint)1, primary: true),
        new(new RECT { left = 1920, right = 3840, bottom = 1080 }, 144, (HMONITOR)(nint)2),
    ];

    static int[] Uncovered(Anchor[] targets, int state, int game) =>
        Array.ConvertAll(FullScreen.Uncovered(targets, (QUERY_USER_NOTIFICATION_STATE)state, (HMONITOR)(nint)game),
            m => (int)(nint)m.Handle);

    // the values of QUERY_USER_NOTIFICATION_STATE in shellapi.h; the bubble on the full-screen app's monitor alone
    [Theory]
    [InlineData(0, true)]  // not asked, as with HideInFullScreen off
    [InlineData(1, true)]  // QUNS_NOT_PRESENT: locked, or the screen saver
    [InlineData(2, true)]  // QUNS_BUSY: a window that covers the monitor
    [InlineData(3, false)] // QUNS_RUNNING_D3D_FULL_SCREEN
    [InlineData(4, false)] // QUNS_PRESENTATION_MODE
    [InlineData(5, true)]  // QUNS_ACCEPTS_NOTIFICATIONS
    [InlineData(6, true)]  // QUNS_QUIET_TIME
    [InlineData(7, true)]  // QUNS_APP: a full-screen Store app
    public void OnlyAGameOrAPresentationHides(int state, bool shows) =>
        Assert.Equal(shows ? [1] : [], Uncovered([Two[0]], state, 1));

    // All monitors: a game keeps the bubble off its own monitor only; presentation mode is for the whole session
    [Theory]
    [InlineData(3, 1, new[] { 2 })]
    [InlineData(3, 2, new[] { 1 })]
    // the game's monitor could not be read
    [InlineData(3, 0, new int[0])]
    [InlineData(4, 1, new int[0])]
    [InlineData(2, 1, new[] { 1, 2 })]
    public void EachMonitorIsDecidedOnItsOwn(int state, int game, int[] shown) =>
        Assert.Equal(shown, Uncovered(Two, state, game));

    // The pointer's or the primary monitor while a game holds the other one: the bubble shows there.
    [Fact]
    public void AGameOnAnotherMonitorLeavesTheTargetAlone() =>
        Assert.Equal([2], Uncovered([Two[1]], 3, 1));

    [Fact]
    public void TheNamesHaveTheirDocumentedValues()
    {
        Assert.Equal(3, (int)QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN);
        Assert.Equal(4, (int)QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE);
    }
}
