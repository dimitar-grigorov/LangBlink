using LangBlink.Layouts;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Tray;

// Shell_NotifyIcon, which a test replaces to drive the tray icon's state.
internal delegate bool NotifyIconCall(NOTIFY_ICON_MESSAGE message, in NOTIFYICONDATAW data);

// Explorer forgets the icon when it restarts, so App adds it again on TaskbarCreated and on a timer. The icon handles
// live as long as the tray icon: Windows drops a notification whose icon is gone. A new look or size replaces the
// icon, and the old one goes once Explorer has its copy of the new.
internal sealed unsafe class TrayIcon(HWND owner, uint callbackMessage, NotifyIconCall? notifyIcon = null)
{
    readonly NotifyIconCall shell = notifyIcon ?? ((NOTIFY_ICON_MESSAGE message, in NOTIFYICONDATAW data) =>
        Shell_NotifyIcon(message, in data));
    HICON icon, noticeIcon;
    // icon is ours to destroy, not the system's shared one
    bool ownIcon;
    TrayLook look = TrayLook.App, drawn = TrayLook.App;
    int drawnSide;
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

    public bool Missing => !hidden && !Added;

    // The exe had no icon and the system's application icon stands in.
    public bool StandIn { get; private set; }

    // The handle Explorer was last given; for the tests.
    public HICON Icon => icon;

    public bool Added { get; private set; }

    // False while there is no taskbar to take the icon, or Explorer is too busy to answer.
    public bool Add()
    {
        if (hidden)
            return true;
        HICON old = Draw();
        // an add that timed out on a busy Explorer can still land, and a second add of the same icon fails
        Added = Send(NOTIFY_ICON_MESSAGE.NIM_ADD) || Send(NOTIFY_ICON_MESSAGE.NIM_MODIFY);
        Free(old);
        if (!Added)
            return false;
        NOTIFYICONDATAW nid = Data();
        nid.Anonymous.uVersion = NOTIFYICON_VERSION_4;
        shell(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, in nid);
        if (noticeTitle is not null)
            Notify(noticeTitle, noticeText!);
        return true;
    }

    // Without the icon the notification waits for the next Add.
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
        bool shown = shell(NOTIFY_ICON_MESSAGE.NIM_MODIFY, in nid);
        Log.Line(shown ? $"notice shown: {text}" : $"notice not taken by the taskbar, it waits: {text}");
        if (shown)
            noticeTitle = noticeText = null;
        return shown;
    }

    // The language in the tooltip and the look of the icon. False when the icon was never added or Explorer lost it
    // without a TaskbarCreated; the next Add shows both.
    public bool Update(InputLayout layout, TrayLook next)
    {
        tip = Strings.Tooltip(layout.Code, layout.LanguageName, layout.LayoutName);
        look = next;
        if (hidden)
            return true;
        if (icon.IsNull)
            return false;
        HICON old = Draw();
        bool sent = Send(NOTIFY_ICON_MESSAGE.NIM_MODIFY);
        Free(old);
        return sent;
    }

    public void Remove()
    {
        NOTIFYICONDATAW nid = Data();
        shell(NOTIFY_ICON_MESSAGE.NIM_DELETE, in nid);
        Free(ownIcon ? icon : default);
        if (!noticeIcon.IsNull)
            DestroyIcon(noticeIcon);
        icon = noticeIcon = default;
        ownIcon = false;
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
        return shell(message, in nid);
    }

    // The icon for the look at the small icon size of the taskbar's DPI, made only when either changed; returns the
    // replaced icon for the caller to free after Explorer took the new one. A look GDI cannot draw shows the app icon.
    HICON Draw()
    {
        int side = GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, Dpi.ForPrimary());
        if (!icon.IsNull && side == drawnSide && look.Same(drawn))
            return default;
        HICON old = ownIcon ? icon : default;
        (drawn, drawnSide) = (look, side);
        icon = TrayRenderer.Icon(look, side);
        if (!icon.IsNull)
        {
            ownIcon = true;
            return old;
        }
        icon = Window.AppIcon(side);
        ownIcon = !icon.IsNull;
        StandIn = !ownIcon;
        // a shared icon, never destroyed
        if (StandIn)
            icon = LoadIcon(default, IDI_APPLICATION);
        return old;
    }

    static void Free(HICON old)
    {
        if (!old.IsNull)
            DestroyIcon(old);
    }
}
