using LangBlink.Tray;

namespace LangBlink.Tests;

public class TrayMenuTests
{
    static readonly MenuItem Check = new(Strings.MenuCheckUpdates, MenuCommand.CheckUpdates);

    [Fact]
    public void TheMenuNamesTheVersionThenTheSwitchesTheSettingsTheUpdateAndExit()
    {
        MenuItem[] items = TrayMenu.Items("1.2.3", indicator: true, autostart: false, Check);
        Assert.Equal(["LangBlink 1.2.3", null, Strings.MenuShowIndicator, Strings.MenuAutostart, null,
            Strings.MenuSettings, Strings.MenuCheckUpdates, null, Strings.MenuExit], items.Select(i => i.Text));
        Assert.Equal([MenuCommand.None, MenuCommand.None, MenuCommand.ToggleIndicator, MenuCommand.ToggleAutostart,
            MenuCommand.None, MenuCommand.OpenSettings, MenuCommand.CheckUpdates, MenuCommand.None, MenuCommand.Exit],
            items.Select(i => i.Command));
        Assert.Equal([null, null, true, false, null, null, null, null, null], items.Select(i => i.Check));
    }

    [Fact]
    public void AProfileHasNoStartWithWindowsInTheMenu()
    {
        MenuItem[] items = TrayMenu.Items("1.2.3", indicator: false, autostart: null, Check);
        Assert.DoesNotContain(items, i => i.Command == MenuCommand.ToggleAutostart);
        Assert.False(items.Single(i => i.Command == MenuCommand.ToggleIndicator).Check);
        // no two separators meet where the line is left out
        for (int i = 1; i < items.Length; i++)
            Assert.False(items[i].Text is null && items[i - 1].Text is null);
    }
}
