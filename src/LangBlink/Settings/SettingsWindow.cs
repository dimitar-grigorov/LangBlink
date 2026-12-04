using System.Drawing;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Settings;

// The settings window: a plain top-level window with a tab control. It exists only while open: Open creates it with
// its font and icons, closing destroys them, and the common controls DLL is loaded by the first Open.
internal sealed unsafe class SettingsWindow : Window
{
    public const string ClassName = "LangBlink.Settings";

    // Control ids, which tools/WinTest addresses the controls by.
    public const int IdTabs = 100;

    const WINDOW_STYLE Style = WINDOW_STYLE.WS_OVERLAPPED | WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_SYSMENU
        | WINDOW_STYLE.WS_MINIMIZEBOX;
    // lets IsDialogMessage walk the controls with Tab
    const WINDOW_EX_STYLE ExStyle = WINDOW_EX_STYLE.WS_EX_CONTROLPARENT;

    // The client area and the room around the tab control, at 96 DPI.
    const int Width = 440, Height = 480, Margin = 8;

    // IDCANCEL, which IsDialogMessage sends for Escape
    const int IdCancel = 2;

    static readonly string[] TabNames = [Strings.TabBasic, Strings.TabAdvanced];

    HWND tabs, focus;
    HFONT font;
    HICON bigIcon, smallIcon;
    uint dpi;

    public bool IsOpen => !Hwnd.IsNull;

    // The tab in front; a window opened again starts on the one it was closed on.
    public int Tab { get; private set; }

    public static Size ClientSize(uint dpi) => new(Dpi.Scale(Width, dpi), Dpi.Scale(Height, dpi));

    // The tab control inside the client area.
    public static Rectangle TabsBounds(uint dpi)
    {
        Size client = ClientSize(dpi);
        int margin = Dpi.Scale(Margin, dpi);
        return new Rectangle(margin, margin, client.Width - 2 * margin, client.Height - 2 * margin);
    }

    // The window's corner when centred in a work area; a window larger than the area starts at its corner, so the
    // title bar stays in reach.
    public static Point Centre(RECT work, Size window) =>
        new(Math.Max(work.left, (work.left + work.right - window.Width) / 2),
            Math.Max(work.top, (work.top + work.bottom - window.Height) / 2));

    // Opens the window on the monitor with the mouse pointer, or brings the open one to the front. False when it
    // could not be created.
    public bool Open()
    {
        if (IsOpen)
        {
            if (IsIconic(Hwnd))
                ShowWindow(Hwnd, SHOW_WINDOW_CMD.SW_RESTORE);
            SetForegroundWindow(Hwnd);
            return true;
        }
        // comctl32's first call, which loads it: the manifest makes that version 6, with the themed controls
        var classes = new INITCOMMONCONTROLSEX
        {
            dwSize = (uint)sizeof(INITCOMMONCONTROLSEX),
            dwICC = INITCOMMONCONTROLSEX_ICC.ICC_TAB_CLASSES | INITCOMMONCONTROLSEX_ICC.ICC_STANDARD_CLASSES
                | INITCOMMONCONTROLSEX_ICC.ICC_UPDOWN_CLASS,
        };
        if (!InitCommonControlsEx(in classes))
            Log.Line("settings window: the common controls did not start");
        Register(ClassName, LoadCursor(default, IDC_ARROW), GetSysColorBrush(SYS_COLOR_INDEX.COLOR_BTNFACE));
        if (!Create(ClassName, Strings.SettingsTitle, Style, ExStyle))
            return false;

        GetCursorPos(out Point pointer);
        HMONITOR monitor = MonitorFromPoint(pointer, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        GetMonitorInfo(monitor, ref info);
        dpi = Dpi.ForMonitor(monitor);

        tabs = CreateWindowEx(0, WC_TABCONTROL, "", WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE
            | WINDOW_STYLE.WS_TABSTOP | WINDOW_STYLE.WS_CLIPSIBLINGS, 0, 0, 0, 0, Hwnd, (HMENU)(nint)IdTabs, Module, null);
        for (int i = 0; i < TabNames.Length; i++)
            fixed (char* name = TabNames[i])
            {
                var item = new TCITEMW { mask = TCITEMHEADERA_MASK.TCIF_TEXT, pszText = name };
                SendMessage(tabs, TCM_INSERTITEMW, (nuint)i, (nint)(&item));
            }
        SendMessage(tabs, TCM_SETCURSEL, (nuint)Tab, 0);
        bigIcon = AppIcon(GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXICON, dpi));
        smallIcon = AppIcon(GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, dpi));
        SendMessage(Hwnd, WM_SETICON, ICON_BIG, (nint)bigIcon.Value);
        SendMessage(Hwnd, WM_SETICON, ICON_SMALL, (nint)smallIcon.Value);
        SetFont();
        Size size = Layout();
        Point at = Centre(info.rcWork, size);
        // on a monitor with another DPI than the one the window was made on this sends WM_DPICHANGED for the DPI
        // set above, which is then ignored
        SetWindowPos(Hwnd, default, at.X, at.Y, size.Width, size.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        ShowWindow(Hwnd, SHOW_WINDOW_CMD.SW_SHOW);
        SetForegroundWindow(Hwnd);
        Log.Line($"settings window opened at {at.X},{at.Y}, {size.Width}x{size.Height}, {dpi} dpi");
        return true;
    }

    public void Close()
    {
        if (IsOpen)
            DestroyWindow(Hwnd);
    }

    // The message font at the window's DPI, for every control; the font before it goes.
    void SetFont()
    {
        var metrics = new NONCLIENTMETRICSW { cbSize = (uint)sizeof(NONCLIENTMETRICSW) };
        HFONT next = SystemParametersInfoForDpi((uint)SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETNONCLIENTMETRICS, metrics.cbSize,
            &metrics, 0, dpi) ? CreateFontIndirect(in metrics.lfMessageFont) : default;
        for (HWND child = GetWindow(Hwnd, GET_WINDOW_CMD.GW_CHILD); !child.IsNull;
             child = GetWindow(child, GET_WINDOW_CMD.GW_HWNDNEXT))
            SendMessage(child, WM_SETFONT, (nuint)next.Value, 0);
        if (!font.IsNull)
            DeleteObject(font);
        font = next;
    }

    // Places the controls for the window's DPI; returns the window's size with its frame.
    Size Layout()
    {
        Rectangle at = TabsBounds(dpi);
        SetWindowPos(tabs, default, at.X, at.Y, at.Width, at.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        Size client = ClientSize(dpi);
        var frame = new RECT { right = client.Width, bottom = client.Height };
        AdjustWindowRectExForDpi(ref frame, Style, false, ExStyle, dpi);
        return new Size(frame.right - frame.left, frame.bottom - frame.top);
    }

    protected override LRESULT OnMessage(uint msg, WPARAM wp, LPARAM lp)
    {
        switch (msg)
        {
            case WM_COMMAND when (wp.Value & 0xFFFF) == IdCancel:
                DestroyWindow(Hwnd);
                return default;
            case WM_NOTIFY when ((NMHDR*)lp.Value)->hwndFrom == tabs && ((NMHDR*)lp.Value)->code == TCN_SELCHANGE:
                Tab = Math.Clamp((int)SendMessage(tabs, TCM_GETCURSEL, 0, 0).Value, 0, TabNames.Length - 1);
                Log.Line($"settings window: tab {TabNames[Tab]}");
                return default;
            // a plain window does not give the focus back to its control as a dialog does
            case WM_ACTIVATE when (wp.Value & 0xFFFF) == WA_INACTIVE:
                HWND had = GetFocus();
                if (IsChild(Hwnd, had))
                    focus = had;
                break;
            case WM_SETFOCUS:
                SetFocus(focus.IsNull ? tabs : focus);
                return default;
            case WM_DPICHANGED when (uint)(wp.Value >> 16 & 0xFFFF) != dpi:
                dpi = (uint)(wp.Value >> 16 & 0xFFFF);
                SetFont();
                Size size = Layout();
                // the corner Windows suggests keeps the window under the pointer that drags it
                var suggested = (RECT*)lp.Value;
                SetWindowPos(Hwnd, default, suggested->left, suggested->top, size.Width, size.Height,
                    SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
                Log.Line($"settings window: {dpi} dpi, {size.Width}x{size.Height}");
                return default;
            case WM_DPICHANGED:
                return default;
            case WM_NCDESTROY:
                // the controls are gone by now, so nothing uses the font any more
                if (!font.IsNull)
                    DeleteObject(font);
                if (!bigIcon.IsNull)
                    DestroyIcon(bigIcon);
                if (!smallIcon.IsNull)
                    DestroyIcon(smallIcon);
                font = default;
                bigIcon = smallIcon = default;
                tabs = focus = default;
                Log.Line("settings window closed");
                break;
        }
        return DefWindowProc(Hwnd, msg, wp, lp);
    }
}
