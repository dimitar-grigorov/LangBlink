using LangBlink.Indicator;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;
using static Windows.Win32.UI.Shell.QUERY_USER_NOTIFICATION_STATE;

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

    [Theory]
    [InlineData(0, true)]
    [InlineData((int)QUNS_NOT_PRESENT, true)]
    [InlineData((int)QUNS_BUSY, true)]
    [InlineData((int)QUNS_RUNNING_D3D_FULL_SCREEN, false)]
    [InlineData((int)QUNS_PRESENTATION_MODE, false)]
    [InlineData((int)QUNS_ACCEPTS_NOTIFICATIONS, true)]
    [InlineData((int)QUNS_QUIET_TIME, true)]
    [InlineData((int)QUNS_APP, true)]
    public void TheIndicatorHidesForGamesAndPresentations(int state, bool shows) =>
        Assert.Equal(shows ? [1] : [], Uncovered([Two[0]], state, 1));

    // All monitors: a game keeps the bubble off its own monitor only; presentation mode is for the whole session
    [Theory]
    [InlineData((int)QUNS_RUNNING_D3D_FULL_SCREEN, 1, new[] { 2 })]
    [InlineData((int)QUNS_RUNNING_D3D_FULL_SCREEN, 2, new[] { 1 })]
    // the game's monitor could not be read
    [InlineData((int)QUNS_RUNNING_D3D_FULL_SCREEN, 0, new int[0])]
    [InlineData((int)QUNS_PRESENTATION_MODE, 1, new int[0])]
    [InlineData((int)QUNS_BUSY, 1, new[] { 1, 2 })]
    public void EachMonitorIsDecidedOnItsOwn(int state, int game, int[] shown) =>
        Assert.Equal(shown, Uncovered(Two, state, game));

    // The pointer's or the primary monitor while a game holds the other one: the bubble shows there.
    [Fact]
    public void AGameOnAnotherMonitorLeavesTheTargetAlone() =>
        Assert.Equal([2], Uncovered([Two[1]], (int)QUNS_RUNNING_D3D_FULL_SCREEN, 1));
}
