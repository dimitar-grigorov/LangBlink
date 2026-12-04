using LangBlink.Layouts;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Tray;

// The notification area icon. Explorer forgets it when it restarts, so App adds it again on TaskbarCreated, and tries
// again on a timer when an add fails.
// The icon handle lives as long as the tray icon, which a balloon needs.
internal sealed unsafe class TrayIcon(HWND owner, uint callbackMessage)
{
    // The id the C# compiler gives the ApplicationIcon among the exe's resources.
    const ushort AppIconId = 32512;

    HICON icon;
    string tip = Strings.Title;

    // False when the exe had no icon and the system's application icon stands in.
    public bool FromExe { get; private set; }

    // True from an Add that worked until Remove.
    public bool Added { get; private set; }

    // False while there is no taskbar to take the icon, or Explorer is too busy to answer.
    public bool Add()
    {
        if (icon.IsNull)
            Load();
        // an add that timed out on a busy Explorer can still land, and a second add of the same icon fails
        Added = Send(NOTIFY_ICON_MESSAGE.NIM_ADD) || Send(NOTIFY_ICON_MESSAGE.NIM_MODIFY);
        if (!Added)
            return false;
        NOTIFYICONDATAW nid = Data();
        nid.Anonymous.uVersion = NOTIFYICON_VERSION_4;
        Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, in nid);
        return true;
    }

    // Names the layout in the tooltip. False when the icon is not there, as after Explorer lost it without a
    // TaskbarCreated; the next Add shows the new tooltip.
    public bool Update(InputLayout layout)
    {
        tip = Strings.Tooltip(layout.Code, layout.LanguageName, layout.LayoutName);
        return !icon.IsNull && Send(NOTIFY_ICON_MESSAGE.NIM_MODIFY);
    }

    public void Remove()
    {
        NOTIFYICONDATAW nid = Data();
        Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, in nid);
        if (FromExe)
            DestroyIcon(icon);
        icon = default;
        Added = false;
    }

    NOTIFYICONDATAW Data() => new() { cbSize = (uint)sizeof(NOTIFYICONDATAW), hWnd = owner, uID = 1 };

    bool Send(NOTIFY_ICON_MESSAGE message)
    {
        NOTIFYICONDATAW nid = Data();
        nid.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP
            | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP;
        nid.uCallbackMessage = callbackMessage;
        nid.hIcon = icon;
        // the tip holds 127 characters and a null
        nid.szTip = tip.AsSpan(0, Math.Min(tip.Length, 127));
        return Shell_NotifyIcon(message, in nid);
    }

    void Load()
    {
        int size = GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, Dpi.ForSystem());
        icon = (HICON)LoadImage(Window.Module, (char*)AppIconId, GDI_IMAGE_TYPE.IMAGE_ICON, size, size,
            IMAGE_FLAGS.LR_DEFAULTCOLOR).Value;
        FromExe = !icon.IsNull;
        // a shared icon, never destroyed
        if (!FromExe)
            icon = LoadIcon(default, IDI_APPLICATION);
    }
}
