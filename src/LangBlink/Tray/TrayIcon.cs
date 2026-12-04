using LangBlink.Layouts;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Tray;

// The notification area icon. Explorer forgets it when it restarts, so App adds it again on TaskbarCreated, and tries
// again on a timer when an add fails.
// The icon handles live as long as the tray icon: Windows drops a notification whose icon is gone.
internal sealed unsafe class TrayIcon(HWND owner, uint callbackMessage)
{
    HICON icon, noticeIcon;
    string tip = Strings.Title;
    // A notification that waits for the icon to carry it.
    string? noticeTitle, noticeText;
    bool hidden;

    // The user wants no icon: it goes, and Add adds none and reports success until this is false again.
    public bool Hidden
    {
        get => hidden;
        set
        {
            hidden = value;
            if (hidden)
                Remove();
        }
    }

    // The icon should be there and is not.
    public bool Missing => !hidden && !Added;

    // False when the exe had no icon and the system's application icon stands in.
    public bool FromExe { get; private set; }

    // True from an Add that put the icon there until Remove.
    public bool Added { get; private set; }

    // False while there is no taskbar to take the icon, or Explorer is too busy to answer.
    public bool Add()
    {
        if (hidden)
            return true;
        if (icon.IsNull)
            Load();
        // an add that timed out on a busy Explorer can still land, and a second add of the same icon fails
        Added = Send(NOTIFY_ICON_MESSAGE.NIM_ADD) || Send(NOTIFY_ICON_MESSAGE.NIM_MODIFY);
        if (!Added)
            return false;
        NOTIFYICONDATAW nid = Data();
        nid.Anonymous.uVersion = NOTIFYICON_VERSION_4;
        Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, in nid);
        if (noticeTitle is not null)
            Notify(noticeTitle, noticeText!);
        return true;
    }

    // Shows a notification from the icon; without the icon it waits for the next Add. False when it was not shown.
    public bool Notify(string title, string text)
    {
        (noticeTitle, noticeText) = (title, text);
        if (!Added)
        {
            Log.Line($"notice waits for the tray icon: {text}");
            return false;
        }
        if (noticeIcon.IsNull)
            noticeIcon = Window.AppIcon(GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXICON, Dpi.ForSystem()));
        NOTIFYICONDATAW nid = Data();
        nid.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_INFO;
        // the app icon, large; in quiet time Windows keeps the notification for later
        nid.dwInfoFlags = noticeIcon.IsNull ? NOTIFY_ICON_INFOTIP_FLAGS.NIIF_INFO
            : NOTIFY_ICON_INFOTIP_FLAGS.NIIF_USER | NOTIFY_ICON_INFOTIP_FLAGS.NIIF_LARGE_ICON;
        nid.dwInfoFlags |= NOTIFY_ICON_INFOTIP_FLAGS.NIIF_RESPECT_QUIET_TIME;
        nid.hBalloonIcon = noticeIcon;
        // the title holds 63 characters and a null, the text 255
        nid.szInfoTitle = title.AsSpan(0, Math.Min(title.Length, 63));
        nid.szInfo = text.AsSpan(0, Math.Min(text.Length, 255));
        bool shown = Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, in nid);
        Log.Line(shown ? $"notice shown: {text}" : $"notice not taken by the taskbar, it waits: {text}");
        if (shown)
            noticeTitle = noticeText = null;
        return shown;
    }

    // Names the layout in the tooltip. False when the icon is not there, as after Explorer lost it without a
    // TaskbarCreated; the next Add shows the new tooltip.
    public bool Update(InputLayout layout)
    {
        tip = Strings.Tooltip(layout.Code, layout.LanguageName, layout.LayoutName);
        return hidden || !icon.IsNull && Send(NOTIFY_ICON_MESSAGE.NIM_MODIFY);
    }

    public void Remove()
    {
        NOTIFYICONDATAW nid = Data();
        Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, in nid);
        if (FromExe)
            DestroyIcon(icon);
        if (!noticeIcon.IsNull)
            DestroyIcon(noticeIcon);
        icon = noticeIcon = default;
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
        icon = Window.AppIcon(size);
        FromExe = !icon.IsNull;
        // a shared icon, never destroyed
        if (!FromExe)
            icon = LoadIcon(default, IDI_APPLICATION);
    }
}
