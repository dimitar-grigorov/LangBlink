using LangBlink.Settings;

namespace LangBlink.Tests;

public class AppTests
{
    [Theory]
    [InlineData(true, true, 5, false)]
    [InlineData(false, false, 5, false)]
    [InlineData(true, false, 5, false)]
    [InlineData(false, true, 5, true)]
    [InlineData(true, false, 0, true)]
    public void TheRetriesEndWhenTheIconAndTheLockMessagesAreInOrAfterTheLastTry(bool trayMissing, bool lockMessages,
        int left, bool done) =>
        Assert.Equal(done, App.RetriesDone(trayMissing, lockMessages, left));

    [Theory]
    [InlineData(0, 0, 0, 0, true, false, false, false, false)]
    [InlineData(0, 0, 0, 1, true, false, false, false, false)]
    [InlineData(1, 0, 0, 0, true, true, false, false, false)]
    [InlineData(1, 0, 0, 0, false, false, true, false, false)]
    [InlineData(0, 1, 0, 0, true, false, false, true, false)]
    [InlineData(0, 0, 1, 0, false, false, false, false, true)]
    [InlineData(1, 1, 1, 1, true, true, false, true, true)]
    [InlineData(1, 1, 1, 1, false, false, true, true, true)]
    public void SettingsChangesRequestOnlyTheAffectedAppServices(int autostartChanged, int logChanged, int trayChanged,
        int opacityChanged, bool autostart, bool setAutostart, bool putBackAutostart, bool switchLog, bool restyleTray)
    {
        var before = new Settings.Settings();
        Settings.Settings next = before.Copy();
        next.Autostart ^= autostartChanged;
        next.DiagnosticLog ^= logChanged;
        next.TrayStyle = trayChanged != 0 ? TrayChoice.Hidden : before.TrayStyle;
        next.Opacity -= 5 * opacityChanged;
        SettingsEffects effects = SettingsEffects.Of(before, next, autostart);
        Assert.Equal(setAutostart, effects.SetAutostart);
        Assert.Equal(putBackAutostart, effects.PutBackAutostart);
        Assert.Equal(switchLog, effects.SwitchLog);
        Assert.Equal(restyleTray, effects.RestyleTray);
    }
}
