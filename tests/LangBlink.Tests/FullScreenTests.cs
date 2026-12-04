using LangBlink.Indicator;
using Windows.Win32.UI.Shell;

namespace LangBlink.Tests;

public class FullScreenTests
{
    // the values of QUERY_USER_NOTIFICATION_STATE in shellapi.h
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)] // QUNS_NOT_PRESENT: locked, or the screen saver
    [InlineData(2, false)] // QUNS_BUSY: a window that covers the monitor
    [InlineData(3, true)]  // QUNS_RUNNING_D3D_FULL_SCREEN
    [InlineData(4, true)]  // QUNS_PRESENTATION_MODE
    [InlineData(5, false)] // QUNS_ACCEPTS_NOTIFICATIONS
    [InlineData(6, false)] // QUNS_QUIET_TIME
    [InlineData(7, false)] // QUNS_APP: a full-screen Store app
    public void OnlyAGameOrAPresentationHides(int state, bool hides) =>
        Assert.Equal(hides, FullScreen.Hides((QUERY_USER_NOTIFICATION_STATE)state));

    [Fact]
    public void TheNamesHaveTheirDocumentedValues()
    {
        Assert.Equal(3, (int)QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN);
        Assert.Equal(4, (int)QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE);
    }
}
