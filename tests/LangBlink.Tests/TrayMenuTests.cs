using LangBlink.Tray;

namespace LangBlink.Tests;

public class TrayMenuTests
{
    static readonly MenuItem Install = new(Strings.MenuInstall("0.2.0"), MenuCommand.InstallUpdate);

    [Fact]
    public void WithNothingWaitingTheMenuIsTheSwitchTheSettingsAndExit()
    {
        MenuItem[] items = TrayMenu.Items(indicator: true, update: null);
        Assert.Equal([Strings.MenuShowIndicator, null, Strings.MenuSettings, null, Strings.MenuExit],
            items.Select(i => i.Text));
        Assert.Equal([MenuCommand.ToggleIndicator, MenuCommand.None, MenuCommand.OpenSettings, MenuCommand.None,
            MenuCommand.Exit], items.Select(i => i.Command));
        Assert.Equal([true, null, null, null, null], items.Select(i => i.Check));
    }

    [Fact]
    public void AWaitingUpdateComesAfterTheSettings()
    {
        MenuItem[] items = TrayMenu.Items(indicator: false, update: Install);
        Assert.Equal([Strings.MenuShowIndicator, null, Strings.MenuSettings, Strings.MenuInstall("0.2.0"), null,
            Strings.MenuExit], items.Select(i => i.Text));
        Assert.False(items[0].Check);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoLineIsGreyedAndNoTwoSeparatorsMeet(bool update)
    {
        MenuItem[] items = TrayMenu.Items(indicator: true, update: update ? Install : null);
        Assert.All(items.Where(i => i.Text is not null), i => Assert.NotEqual(MenuCommand.None, i.Command));
        for (int i = 1; i < items.Length; i++)
            Assert.False(items[i].Text is null && items[i - 1].Text is null);
        Assert.DoesNotContain(items, i => i.Text is not null && i.Text.StartsWith(Strings.Title, StringComparison.Ordinal));
    }
}
