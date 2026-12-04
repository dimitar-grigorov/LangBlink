using System.Drawing;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Settings;

// The settings window: a plain top-level window with a tab control, the rows of SettingsForm on it and "Reset all to
// defaults" below. A change is applied at once. It exists only while open: Open creates it with its fonts and icons,
// closing destroys them, and the common controls DLL is loaded by the first Open.
internal sealed unsafe class SettingsWindow : Window
{
    public const string ClassName = "LangBlink.Settings";

    // Control ids, which tools/WinTest addresses the controls by.
    public const int IdTabs = 100, IdReset = 101;

    const WINDOW_STYLE Style = WINDOW_STYLE.WS_OVERLAPPED | WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_SYSMENU
        | WINDOW_STYLE.WS_MINIMIZEBOX;
    // lets IsDialogMessage walk the controls with Tab
    const WINDOW_EX_STYLE ExStyle = WINDOW_EX_STYLE.WS_EX_CONTROLPARENT;

    // At 96 DPI: the room around the tab control and the button, the room around the rows inside a tab, the button.
    const int Margin = 8, PagePadding = 12, ButtonWidth = 160, ButtonHeight = 23;

    // IDCANCEL, which IsDialogMessage sends for Escape
    const int IdCancel = 2;

    static readonly string[] TabNames = [Strings.TabBasic, Strings.TabAdvanced];

    HWND tabs, reset, focus;
    HFONT font, titleFont;
    // The colour of a tab's page in the visual style; none without a style, where the page has the window's colour.
    HBRUSH pageBrush;
    COLORREF pageText;
    SettingsForm? form;
    Settings current = new();
    Func<Settings, Settings>? apply;
    HICON bigIcon, smallIcon;
    uint dpi;

    public bool IsOpen => !Hwnd.IsNull;

    // The tab in front; a window opened again starts on the one it was closed on.
    public int Tab { get; private set; }

    // The inside of a tab that holds rows of this height at 96 DPI.
    public static Size PageSize(int rowsHeight, uint dpi) =>
        new(Dpi.Scale(SettingsForm.PageWidth + 2 * PagePadding, dpi), Dpi.Scale(rowsHeight + 2 * PagePadding, dpi));

    // The rows' corner in a page.
    public static Point RowsCorner(Point page, uint dpi) =>
        new(page.X + Dpi.Scale(PagePadding, dpi), page.Y + Dpi.Scale(PagePadding, dpi));

    // The reset button, below a tab control of this size.
    public static Rectangle ResetBounds(Size tabs, uint dpi)
    {
        int margin = Dpi.Scale(Margin, dpi);
        return new Rectangle(margin, 2 * margin + tabs.Height, Dpi.Scale(ButtonWidth, dpi), Dpi.Scale(ButtonHeight, dpi));
    }

    // The client area around a tab control of this size and the button.
    public static Size ClientSize(Size tabs, uint dpi) =>
        new(tabs.Width + 2 * Dpi.Scale(Margin, dpi), ResetBounds(tabs, dpi).Bottom + Dpi.Scale(Margin, dpi));

    // The window's corner when centred in a work area; a window larger than the area starts at its corner, so the
    // title bar stays in reach.
    public static Point Centre(RECT work, Size window) =>
        new(Math.Max(work.left, (work.left + work.right - window.Width) / 2),
            Math.Max(work.top, (work.top + work.bottom - window.Height) / 2));

    // The tab after this one, or before it; the last and the first follow each other.
    public static int NextTab(int tab, int count, bool back) => (tab + (back ? count - 1 : 1)) % count;

    // The colour of text on a tab's page: of the two system text colours the one that stands out more against it,
    // which under a contrast theme need not be the window text. Colours are COLORREFs, red in the low byte.
    public static uint TextOn(uint page, uint windowText, uint buttonText) =>
        Math.Abs(Luma(page) - Luma(windowText)) >= Math.Abs(Luma(page) - Luma(buttonText)) ? windowText : buttonText;

    static int Luma(uint colour) =>
        (int)((colour & 0xFF) * 299 + (colour >> 8 & 0xFF) * 587 + (colour >> 16 & 0xFF) * 114);

    // Opens the window on the monitor with the mouse pointer, or brings the open one to the front. False when it
    // could not be created. autostart: whether "Start with Windows" has a row; apply takes the settings after each
    // change and returns the ones then in force.
    public bool Open(Settings settings, bool autostart, Func<Settings, Settings> apply)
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
        ReadColours();
        current = settings;
        this.apply = apply;
        form = new SettingsForm(Hwnd, autostart, Strings.ButtonReset);
        reset = CreateWindowEx(0, "BUTTON", Strings.ButtonReset, WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE
            | WINDOW_STYLE.WS_TABSTOP, 0, 0, 0, 0, Hwnd, (HMENU)(nint)IdReset, Module, null);
        // below the rows, which are its siblings, so that it does not paint over them. That makes it the last in the
        // tab order, and since the order is a ring and the focus starts on it, the rows still follow it.
        SetWindowPos(tabs, HWND.HWND_BOTTOM, 0, 0, 0, 0, SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
            | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        bigIcon = AppIcon(GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXICON, dpi));
        smallIcon = AppIcon(GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, dpi));
        SendMessage(Hwnd, WM_SETICON, ICON_BIG, (nint)bigIcon.Value);
        SendMessage(Hwnd, WM_SETICON, ICON_SMALL, (nint)smallIcon.Value);
        SetFont();
        Size size = Layout();
        form.Load(current);
        form.ShowTab(Tab);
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

    // Ctrl+Tab and Ctrl+Page Down go to the next tab, with Shift or as Ctrl+Page Up to the one before, as in a
    // property sheet. True when the message was such a key for this window.
    public bool Shortcut(in MSG msg)
    {
        if (msg.message != WM_KEYDOWN || msg.hwnd != Hwnd && !IsChild(Hwnd, msg.hwnd)
            || GetKeyState((int)VIRTUAL_KEY.VK_CONTROL) >= 0)
            return false;
        var key = (VIRTUAL_KEY)(ushort)msg.wParam.Value;
        if (key is not (VIRTUAL_KEY.VK_TAB or VIRTUAL_KEY.VK_NEXT or VIRTUAL_KEY.VK_PRIOR))
            return false;
        bool back = key == VIRTUAL_KEY.VK_PRIOR || key == VIRTUAL_KEY.VK_TAB && GetKeyState((int)VIRTUAL_KEY.VK_SHIFT) < 0;
        // the focus leaves a row before the row is hidden
        SetFocus(tabs);
        SendMessage(tabs, TCM_SETCURSEL, (nuint)NextTab(Tab, TabNames.Length, back), 0);
        TabChanged();
        return true;
    }

    // The tab control shows another tab: its rows follow.
    void TabChanged()
    {
        Tab = Math.Clamp((int)SendMessage(tabs, TCM_GETCURSEL, 0, 0).Value, 0, TabNames.Length - 1);
        form?.ShowTab(Tab);
        Log.Line($"settings window: tab {TabNames[Tab]}");
    }

    // The page's brush and text colour for the visual style and the system colours of the moment.
    void ReadColours()
    {
        if (!pageBrush.IsNull)
            DeleteObject(pageBrush);
        pageBrush = PageBrush(tabs, out uint page);
        pageText = new COLORREF(TextOn(page, GetSysColor(SYS_COLOR_INDEX.COLOR_WINDOWTEXT),
            GetSysColor(SYS_COLOR_INDEX.COLOR_BTNTEXT)));
        Log.Line(pageBrush.IsNull ? "settings window: no visual style, the system's colours"
            : $"settings window: page colour {page:X6}, text {pageText.Value:X6}");
    }

    // The window again after its colours, style or font changed, or for another DPI; corner is where Windows wants
    // it then, null to stay.
    void Restyle(RECT* corner)
    {
        ReadColours();
        SetFont();
        Size size = Layout();
        form?.Load(current);
        // an up-down told its buddy a second time hides itself
        form?.ShowTab(Tab);
        SetWindowPos(Hwnd, default, corner is null ? 0 : corner->left, corner is null ? 0 : corner->top, size.Width,
            size.Height, SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
            | (corner is null ? SET_WINDOW_POS_FLAGS.SWP_NOMOVE : 0));
        RedrawWindow(Hwnd, null, default, REDRAW_WINDOW_FLAGS.RDW_INVALIDATE | REDRAW_WINDOW_FLAGS.RDW_ERASE
            | REDRAW_WINDOW_FLAGS.RDW_ALLCHILDREN);
        Log.Line($"settings window: {dpi} dpi, {size.Width}x{size.Height}");
    }

    // A brush in the colour the visual style fills a tab's page with, and that colour; none without a style, and
    // then the colour of the window. The page is drawn into a small bitmap and read back: the style's fill colour
    // property names another colour (244 for 249, Windows 11).
    static HBRUSH PageBrush(HWND tabs, out uint colour)
    {
        const int Side = 16;
        colour = GetSysColor(SYS_COLOR_INDEX.COLOR_BTNFACE);
        HTHEME theme = OpenThemeData(tabs, "TAB");
        if (theme.IsNull)
            return default;
        HBRUSH brush = default;
        HDC dc = CreateCompatibleDC(default);
        var info = new BITMAPINFO();
        info.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth = Side;
        info.bmiHeader.biHeight = -Side;
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        void* bits;
        HBITMAP bitmap = CreateDIBSection(dc, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, default, 0);
        if (!bitmap.IsNull)
        {
            HGDIOBJ old = SelectObject(dc, bitmap);
            var box = new RECT { right = Side, bottom = Side };
            if (DrawThemeBackground(theme, dc, (int)TABPARTS.TABP_PANE, 0, in box, null).Succeeded)
            {
                GdiFlush();
                uint pixel = ((uint*)bits)[Side / 2 * Side + Side / 2];
                // the bitmap has blue in the low byte, a COLORREF red
                colour = (pixel & 0xFF) << 16 | pixel & 0xFF00 | pixel >> 16 & 0xFF;
                brush = CreateSolidBrush(new COLORREF(colour));
            }
            SelectObject(dc, old);
            DeleteObject(bitmap);
        }
        DeleteDC(dc);
        CloseThemeData(theme);
        return brush;
    }

    // The settings changed outside the window, as from the tray menu.
    public void Show(Settings settings)
    {
        current = settings;
        form?.Load(current);
    }

    // The message font at the window's DPI for every control, in bold for the group titles; the fonts before go.
    void SetFont()
    {
        var metrics = new NONCLIENTMETRICSW { cbSize = (uint)sizeof(NONCLIENTMETRICSW) };
        HFONT next = default, nextTitle = default;
        if (SystemParametersInfoForDpi((uint)SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETNONCLIENTMETRICS, metrics.cbSize,
            &metrics, 0, dpi))
        {
            next = CreateFontIndirect(in metrics.lfMessageFont);
            metrics.lfMessageFont.lfWeight = (int)FONT_WEIGHT.FW_BOLD;
            nextTitle = CreateFontIndirect(in metrics.lfMessageFont);
        }
        for (HWND child = GetWindow(Hwnd, GET_WINDOW_CMD.GW_CHILD); !child.IsNull;
             child = GetWindow(child, GET_WINDOW_CMD.GW_HWNDNEXT))
            SendMessage(child, WM_SETFONT, (nuint)next.Value, 0);
        form?.SetTitleFont(nextTitle);
        if (!font.IsNull)
            DeleteObject(font);
        if (!titleFont.IsNull)
            DeleteObject(titleFont);
        font = next;
        titleFont = nextTitle;
    }

    // Places the controls for the window's DPI; returns the window's size with its frame, which follows from the
    // rows of the taller tab.
    Size Layout()
    {
        int margin = Dpi.Scale(Margin, dpi);
        Size page = PageSize(form!.PageHeight(), dpi);
        // from the page to the tab control around it, which adds its tabs in the font just set
        var around = new RECT { right = page.Width, bottom = page.Height };
        SendMessage(tabs, TCM_ADJUSTRECT, 1, (nint)(&around));
        var tabsSize = new Size(around.right - around.left, around.bottom - around.top);
        SetWindowPos(tabs, default, margin, margin, tabsSize.Width, tabsSize.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        form.Layout(dpi, RowsCorner(new Point(margin - around.left, margin - around.top), dpi));
        Rectangle button = ResetBounds(tabsSize, dpi);
        SetWindowPos(reset, default, button.X, button.Y, button.Width, button.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        Size client = ClientSize(tabsSize, dpi);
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
            case WM_COMMAND when form is not null && apply is not null:
                int id = (int)(wp.Value & 0xFFFF);
                uint code = (uint)(wp.Value >> 16 & 0xFFFF);
                if (SettingsForm.Pressed(id, code) is SettingRow pressed)
                {
                    pressed.Press?.Invoke();
                    return default;
                }
                Settings? next = id == IdReset && code == BN_CLICKED ? Schema.Reset(current)
                    : form.Edited(id, code, current);
                if (next is not null)
                    current = apply(next);
                // what was not taken shows again, and an edit left with a text that is no value shows the value
                if (next is not null || code == EN_KILLFOCUS)
                    form.Load(current);
                return default;
            // a text or a check box on a tab's page takes the page's colour, not the window's
            case WM_CTLCOLORSTATIC when !pageBrush.IsNull && form is not null && form.OnPage((HWND)lp.Value):
                SetBkMode((HDC)(nint)wp.Value, BACKGROUND_MODE.TRANSPARENT);
                SetTextColor((HDC)(nint)wp.Value, pageText);
                return (LRESULT)(nint)pageBrush.Value;
            case WM_NOTIFY when ((NMHDR*)lp.Value)->hwndFrom == tabs && ((NMHDR*)lp.Value)->code == TCN_SELCHANGE:
                TabChanged();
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
                // the corner Windows suggests keeps the window under the pointer that drags it
                Restyle((RECT*)lp.Value);
                return default;
            case WM_DPICHANGED:
                return default;
            // a contrast theme switched on or off, another visual style, another message font
            case WM_THEMECHANGED or WM_SYSCOLORCHANGE or WM_SETTINGCHANGE when form is not null
                && (msg != WM_SETTINGCHANGE || wp.Value == (uint)SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETNONCLIENTMETRICS):
                // the common controls learn of new system colours only from their parent
                if (msg == WM_SYSCOLORCHANGE)
                    for (HWND child = GetWindow(Hwnd, GET_WINDOW_CMD.GW_CHILD); !child.IsNull;
                         child = GetWindow(child, GET_WINDOW_CMD.GW_HWNDNEXT))
                        SendMessage(child, msg, wp, lp);
                Restyle(null);
                break;
            case WM_NCDESTROY:
                // the controls are gone by now, so nothing uses the font any more
                if (!font.IsNull)
                    DeleteObject(font);
                if (!titleFont.IsNull)
                    DeleteObject(titleFont);
                if (!pageBrush.IsNull)
                    DeleteObject(pageBrush);
                pageBrush = default;
                if (!bigIcon.IsNull)
                    DestroyIcon(bigIcon);
                if (!smallIcon.IsNull)
                    DestroyIcon(smallIcon);
                font = titleFont = default;
                bigIcon = smallIcon = default;
                tabs = reset = focus = default;
                form = null;
                apply = null;
                Log.Line("settings window closed");
                break;
        }
        return DefWindowProc(Hwnd, msg, wp, lp);
    }
}
