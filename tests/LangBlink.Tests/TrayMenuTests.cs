using LangBlink.Tray;

namespace LangBlink.Tests;

public class TrayMenuTests
{
    static readonly MenuItem Install = new(Strings.MenuInstall("0.2.0"), MenuCommand.InstallUpdate);

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TheTrayMenuOffersTheIndicatorToggleSettingsAndAnyWaitingUpdate(bool indicator, bool waiting)
    {
        MenuItem[] items = TrayMenu.Items(indicator, waiting ? Install : null);
        MenuItem[] commands = [.. items.Where(item => item.Text is not null)];
        MenuCommand[] expected = waiting
            ? [MenuCommand.ToggleIndicator, MenuCommand.OpenSettings, MenuCommand.InstallUpdate, MenuCommand.Exit]
            : [MenuCommand.ToggleIndicator, MenuCommand.OpenSettings, MenuCommand.Exit];

        Assert.Equal(expected, commands.Select(item => item.Command));
        Assert.Equal(Strings.MenuShowIndicator, commands[0].Text);
        Assert.Equal(indicator, commands[0].Check);
        if (waiting)
            Assert.Equal(Install.Text, commands[2].Text);
        Assert.DoesNotContain(commands, item => item.Text!.StartsWith(Strings.Title, StringComparison.Ordinal));
        for (int i = 1; i < items.Length; i++)
            Assert.False(items[i].Text is null && items[i - 1].Text is null);
    }
}
