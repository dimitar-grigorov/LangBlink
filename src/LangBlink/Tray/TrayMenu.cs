using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Tray;

internal enum MenuCommand : uint { None, Exit, ToggleIndicator, ToggleAutostart, OpenSettings }

// One line of the tray menu; a separator has no text.
internal sealed class MenuItem(string? text, MenuCommand command = MenuCommand.None, bool? check = null)
{
    public string? Text => text;
    // None for a line that only informs, which is greyed.
    public MenuCommand Command => command;
    // Null for a line without a check mark.
    public bool? Check => check;
}

// The tray icon's menu.
internal static class TrayMenu
{
    // The menu from the top down. autostart is null where there is none to switch, and its line is left out.
    public static MenuItem[] Items(string version, bool indicator, bool? autostart)
    {
        var items = new List<MenuItem>
        {
            new(Strings.MenuVersion(version)),
            new(null),
            new(Strings.MenuShowIndicator, MenuCommand.ToggleIndicator, indicator),
        };
        if (autostart is bool on)
            items.Add(new(Strings.MenuAutostart, MenuCommand.ToggleAutostart, on));
        items.Add(new(null));
        items.Add(new(Strings.MenuSettings, MenuCommand.OpenSettings));
        items.Add(new(null));
        items.Add(new(Strings.MenuExit, MenuCommand.Exit));
        return [.. items];
    }

    // Shows the menu at a screen point; returns the chosen command, None when the menu was dismissed.
    public static unsafe MenuCommand Show(HWND owner, int x, int y, MenuItem[] items)
    {
        HMENU menu = CreatePopupMenu();
        foreach (MenuItem item in items)
        {
            MENU_ITEM_FLAGS flags = item.Text is null ? MENU_ITEM_FLAGS.MF_SEPARATOR
                : item.Command == MenuCommand.None ? MENU_ITEM_FLAGS.MF_GRAYED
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
