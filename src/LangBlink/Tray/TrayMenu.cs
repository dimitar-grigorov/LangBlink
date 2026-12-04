using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Tray;

internal enum MenuCommand : uint { None, Exit, ToggleIndicator, ToggleAutostart }

// The tray icon's menu.
internal static class TrayMenu
{
    // Shows the menu at a screen point; returns the chosen command, None when the menu was dismissed. autostart is
    // null where there is none to switch, and its item is left out.
    public static unsafe MenuCommand Show(HWND owner, int x, int y, bool indicator, bool? autostart)
    {
        HMENU menu = CreatePopupMenu();
        AppendMenu(menu, Checked(indicator), (nuint)MenuCommand.ToggleIndicator, Strings.MenuShowIndicator);
        if (autostart is bool on)
            AppendMenu(menu, Checked(on), (nuint)MenuCommand.ToggleAutostart, Strings.MenuAutostart);
        AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, null);
        AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, (nuint)MenuCommand.Exit, Strings.MenuExit);
        // without this the menu does not close when the user clicks elsewhere
        SetForegroundWindow(owner);
        const TRACK_POPUP_MENU_FLAGS flags = TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON
            | TRACK_POPUP_MENU_FLAGS.TPM_NONOTIFY;
        var command = (MenuCommand)(int)TrackPopupMenu(menu, flags, x, y, 0, owner, null);
        // the documented companion of SetForegroundWindow above: lets a second right click open the menu again
        PostMessage(owner, WM_NULL, default, default);
        DestroyMenu(menu);
        return command;
    }

    static MENU_ITEM_FLAGS Checked(bool on) =>
        MENU_ITEM_FLAGS.MF_STRING | (on ? MENU_ITEM_FLAGS.MF_CHECKED : MENU_ITEM_FLAGS.MF_UNCHECKED);
}
