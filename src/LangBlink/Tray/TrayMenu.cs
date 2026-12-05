using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Tray;

internal enum MenuCommand : uint { None, Exit, ToggleIndicator, OpenSettings, InstallUpdate }

// One line of the tray menu; a separator has no text.
internal sealed class MenuItem(string? text, MenuCommand command = MenuCommand.None, bool? check = null)
{
    public string? Text => text;
    public MenuCommand Command => command;
    // Null for a line without a check mark.
    public bool? Check => check;
}

// Short, as Microsoft's notification area guidelines ask: what the icon is for, the settings, and a waiting update.
// The version, "Start with Windows" and "Check now" are in the settings window.
internal static class TrayMenu
{
    // update: the updater's line, null while no version waits.
    public static MenuItem[] Items(bool indicator, MenuItem? update)
    {
        var items = new List<MenuItem>
        {
            new(Strings.MenuShowIndicator, MenuCommand.ToggleIndicator, indicator),
            new(null),
            new(Strings.MenuSettings, MenuCommand.OpenSettings),
        };
        if (update is not null)
            items.Add(update);
        items.Add(new(null));
        items.Add(new(Strings.MenuExit, MenuCommand.Exit));
        return [.. items];
    }

    // None when the menu was dismissed.
    public static unsafe MenuCommand Show(HWND owner, int x, int y, MenuItem[] items)
    {
        HMENU menu = CreatePopupMenu();
        foreach (MenuItem item in items)
        {
            MENU_ITEM_FLAGS flags = item.Text is null ? MENU_ITEM_FLAGS.MF_SEPARATOR
                : item.Check == true ? MENU_ITEM_FLAGS.MF_CHECKED : MENU_ITEM_FLAGS.MF_STRING;
            AppendMenu(menu, flags, (nuint)item.Command, item.Text);
        }
        // in bold, as what a click on the icon does
        SetMenuDefaultItem(menu, (uint)MenuCommand.OpenSettings, 0);
        // without this the menu does not close when the user clicks elsewhere
        SetForegroundWindow(owner);
        const TRACK_POPUP_MENU_FLAGS track = TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON
            | TRACK_POPUP_MENU_FLAGS.TPM_NONOTIFY;
        var command = (MenuCommand)(int)TrackPopupMenu(menu, track, x, y, 0, owner, null);
        // the documented companion of SetForegroundWindow above: lets a second right click open the menu again
        PostMessage(owner, WM_NULL, default, default);
        DestroyMenu(menu);
        return command;
    }
}
