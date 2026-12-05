using System.Drawing;
using System.Runtime.InteropServices;
using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Settings;

// The settings window: a plain window, not a dialog. A change applies at once; OK keeps it, Cancel puts back what was
// there when the window opened. It exists only while open, its fonts and icons with it; the first Open loads the
// common controls DLL.
internal sealed unsafe class SettingsWindow : Window
{
    public const string ClassName = BuildInfo.Name + ".Settings";

    // Control ids, which tools/WinTest addresses the controls by. OK is IDOK, which IsDialogMessage sends for Enter.
    public const int IdOk = 1, IdTabs = 100, IdReset = 101, IdCancel = 104, IdKeepPreview = 105;

    const WINDOW_STYLE Style = WINDOW_STYLE.WS_OVERLAPPED | WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_SYSMENU
        | WINDOW_STYLE.WS_MINIMIZEBOX;
    // lets IsDialogMessage walk the controls with Tab
    const WINDOW_EX_STYLE ExStyle = WINDOW_EX_STYLE.WS_EX_CONTROLPARENT;

    // At 96 DPI.
    const int Margin = 8, PagePadding = 12, ButtonWidth = 75, ButtonHeight = 23;

    // IDCANCEL, which IsDialogMessage sends for Escape: the same as the X, which keeps the changes
    const int IdEscape = 2;
    const nuint TimerEdit = 1, TimerLayouts = 2;

    HWND tabs, reset, keep, ok, cancel, focus;
    HFONT font, titleFont;
    // None without a visual style, where the page has the window's color.
    HBRUSH pageBrush;
    COLORREF pageText;
    SettingsForm? form;
    LanguagesPage? languages;
    // Only while the welcome shows.
    WelcomeBar? welcome;
    Settings current = new(), opened = new();
    Func<Settings, Settings>? apply;
    Action<bool>? preview;
    HICON bigIcon, smallIcon;
    uint dpi;
    // The monitor's work area, which the window must fit into.
    RECT work;
    // The number field whose typing waits for a pause; 0 for none.
    int pendingEdit;
    // "Keep preview shown" as ticked, and whether the window is on the screen: not minimized, not hidden.
    bool keepTicked, onScreen;
    // The reset button's and the check box's width, measured in the window's font, at 96 DPI.
    int resetWidth = ButtonWidth, keepWidth = ButtonWidth;

    public bool IsOpen => !Hwnd.IsNull;

    // The color picker or a message box shows over it, which disables it until it closes.
    public bool Modal => IsOpen && !IsWindowEnabled(Hwnd);

    // A window opened again starts on the tab it was closed on.
    public int Tab { get; private set; }

    // "Keep preview shown": the bubble stays beside the window while it is ticked and the window is on the screen.
    public bool KeepPreview => Kept(keepTicked, onScreen);

    public static bool Kept(bool ticked, bool onScreen) => ticked && onScreen;

    // What the kept preview does when the window is minimized, restored, hidden or shown: true shows it, false hides
    // it, null leaves it.
    public static bool? KeptAfter(bool ticked, bool wasOnScreen, bool onScreen) =>
        ticked && wasOnScreen != onScreen ? onScreen : null;

    // The language selected on the Languages tab while that shows, which the preview takes; null for the current one.
    public InputLayout? Previewed => Tab == LanguagesPage.Tab ? languages?.Selected?.Layout : null;

    // rowsHeight is at 96 DPI.
    public static Size PageSize(int rowsHeight, uint dpi) =>
        new(Dpi.Scale(SettingsForm.PageWidth + 2 * PagePadding, dpi), Dpi.Scale(rowsHeight + 2 * PagePadding, dpi));

    public static Point RowsCorner(Point page, uint dpi) =>
        new(page.X + Dpi.Scale(PagePadding, dpi), page.Y + Dpi.Scale(PagePadding, dpi));

    // A margin down, and below the welcome while it shows; welcomeHeight is in pixels.
    public static int TabsTop(int welcomeHeight, uint dpi) =>
        Dpi.Scale(Margin, dpi) + (welcomeHeight > 0 ? welcomeHeight + Dpi.Scale(Margin, dpi) : 0);

    // Under the tabs "Restore defaults" and "Keep preview shown" at the left, OK and Cancel at the right; the check box
    // stops a margin before OK. resetWidth and keepWidth are at 96 DPI.
    public static Rectangle[] ButtonBounds(Size tabs, int top, uint dpi, int resetWidth, int keepWidth)
    {
        int margin = Dpi.Scale(Margin, dpi), y = top + tabs.Height + margin, height = Dpi.Scale(ButtonHeight, dpi);
        int width = Dpi.Scale(ButtonWidth, dpi), right = margin + tabs.Width;
        var cancelBox = new Rectangle(right - width, y, width, height);
        var okBox = new Rectangle(cancelBox.X - margin - width, y, width, height);
        var resetBox = new Rectangle(margin, y, Dpi.Scale(Math.Max(resetWidth, ButtonWidth), dpi), height);
        int keepX = resetBox.Right + 2 * margin;
        return [resetBox, okBox, cancelBox,
            new Rectangle(keepX, y, Math.Min(Dpi.Scale(keepWidth, dpi), okBox.X - margin - keepX), height)];
    }

    public static Size ClientSize(Size tabs, int top, uint dpi) =>
        new(tabs.Width + 2 * Dpi.Scale(Margin, dpi),
            top + tabs.Height + 2 * Dpi.Scale(Margin, dpi) + Dpi.Scale(ButtonHeight, dpi));

    // A window larger than the work area starts at its corner, so the title bar stays in reach.
    public static Point Center(RECT work, Size window) =>
        new(Math.Max(work.left, (work.left + work.right - window.Width) / 2),
            Math.Max(work.top, (work.top + work.bottom - window.Height) / 2));

    public static int NextTab(int tab, int count, bool back) => (tab + (back ? count - 1 : 1)) % count;

    // What Cancel applies: the settings from when the window opened, autostart and languages included; null when
    // nothing differs.
    public static Settings? Restore(Settings opened, Settings current) =>
        Schema.Changes(current, opened).Length == 0 ? null : opened.Copy();

    // Of the two system text colors the one that stands out more on the page: under a contrast theme it need not be
    // the window text. Colors are COLORREFs, red in the low byte.
    public static uint TextOn(uint page, uint windowText, uint buttonText) =>
        Contrast(page, windowText) >= Contrast(page, buttonText) ? windowText : buttonText;

    static double Contrast(uint a, uint b) =>
        BubbleStyle.Contrast(WindowsTheme.SwapRedBlue(a), WindowsTheme.SwapRedBlue(b));

    // On the pointer's monitor. apply takes the settings after each change and returns the ones then in force;
    // preview(true) shows the preview bubble, kept while KeepPreview is on, and preview(false) hides it.
    public bool Open(Settings settings, bool autostart, Func<Settings, Settings> apply, Action<bool> preview,
        bool welcome = false)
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
                | INITCOMMONCONTROLSEX_ICC.ICC_UPDOWN_CLASS | INITCOMMONCONTROLSEX_ICC.ICC_LINK_CLASS
                | INITCOMMONCONTROLSEX_ICC.ICC_LISTVIEW_CLASSES,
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
        work = info.rcWork;
        dpi = Dpi.ForMonitor(monitor);

        tabs = CreateWindowEx(0, WC_TABCONTROL, "", WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE
            | WINDOW_STYLE.WS_TABSTOP | WINDOW_STYLE.WS_CLIPSIBLINGS, 0, 0, 0, 0, Hwnd, (HMENU)(nint)IdTabs, Module, null);
        for (int i = 0; i < Schema.Tabs.Length; i++)
            fixed (char* name = Schema.Tabs[i])
            {
                var item = new TCITEMW { mask = TCITEMHEADERA_MASK.TCIF_TEXT, pszText = name };
                SendMessage(tabs, TCM_INSERTITEMW, (nuint)i, (nint)(&item));
            }
        SendMessage(tabs, TCM_SETCURSEL, (nuint)Tab, 0);
        ReadColors();
        current = opened = settings;
        this.apply = apply;
        this.preview = preview;
        if (welcome)
        {
            this.welcome = new WelcomeBar(Hwnd);
            focus = this.welcome.Ok;
        }
        const string Others = Strings.ButtonReset + Strings.KeepPreview + Strings.ButtonTaskbarSettings
            + Strings.ButtonGotIt;
        form = new SettingsForm(Hwnd, autostart, Others);
        languages = new LanguagesPage(Hwnd, Others);
        reset = Button(Strings.ButtonReset, IdReset, 0);
        keep = Button(Strings.KeepPreview, IdKeepPreview, (WINDOW_STYLE)BS_AUTOCHECKBOX);
        ok = Button(Strings.ButtonOk, IdOk, (WINDOW_STYLE)BS_DEFPUSHBUTTON);
        cancel = Button(Strings.ButtonCancel, IdCancel, 0);
        // below the rows, which are its siblings, so that it does not paint over them. That makes it the last in the
        // tab order, and since the order is a ring and the focus starts on it, the rows still follow it.
        SetWindowPos(tabs, HWND.HWND_BOTTOM, 0, 0, 0, 0, SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
            | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        SetIcons();
        SetFont();
        Size size = Fit();
        LoadPages();
        ShowTab();
        Point at = Center(work, size);
        // on a monitor with another DPI than the one the window was made on this sends WM_DPICHANGED for the DPI
        // set above, which is then ignored
        SetWindowPos(Hwnd, default, at.X, at.Y, size.Width, size.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        ShowWindow(Hwnd, SHOW_WINDOW_CMD.SW_SHOW);
        SetForegroundWindow(Hwnd);
        SetTimer(Hwnd, TimerLayouts, Tuning.LayoutListCheckMs, null);
        Log.Line($"settings window opened{(welcome ? " with the welcome" : "")} at {at.X},{at.Y}, {size.Width}x{size.Height}, {dpi} dpi, work area {work.bottom - work.top} high");
        return true;
    }

    HWND Button(string text, int id, WINDOW_STYLE style) =>
        CreateWindowEx(0, "BUTTON", text, WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_TABSTOP | style,
            0, 0, 0, 0, Hwnd, (HMENU)(nint)id, Module, null);

    public void Close()
    {
        if (IsOpen)
            DestroyWindow(Hwnd);
    }

    // Ctrl+Tab and Ctrl+Page Down/Up switch tabs as in a property sheet; a plain window gets none of that for free.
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
        SendMessage(tabs, TCM_SETCURSEL, (nuint)NextTab(Tab, Schema.Tabs.Length, back), 0);
        TabChanged();
        return true;
    }

    // The kept preview turns to the selected language on the Languages tab, and back on the others.
    void TabChanged()
    {
        ApplyPending();
        Tab = Math.Clamp((int)SendMessage(tabs, TCM_GETCURSEL, 0, 0).Value, 0, Schema.Tabs.Length - 1);
        ShowTab();
        Log.Line($"settings window: tab {Schema.Tabs[Tab]}");
        if (KeepPreview)
            preview?.Invoke(true);
    }

    // Hidden controls drop out of the tab order.
    void ShowTab()
    {
        form?.ShowTab(Tab);
        languages?.Show(Tab == LanguagesPage.Tab);
    }

    void LoadPages()
    {
        form?.Load(current);
        languages?.Load(current);
    }

    void ReadColors()
    {
        if (!pageBrush.IsNull)
            DeleteObject(pageBrush);
        pageBrush = PageBrush(tabs, out uint page);
        pageText = new COLORREF(TextOn(page, GetSysColor(SYS_COLOR_INDEX.COLOR_WINDOWTEXT),
            GetSysColor(SYS_COLOR_INDEX.COLOR_BTNTEXT)));
        Log.Line(pageBrush.IsNull ? "settings window: no visual style, the system's colors"
            : $"settings window: page color {page:X6}, text {pageText.Value:X6}");
    }

    // corner is where Windows wants the window after a DPI change, null to stay.
    void Restyle(RECT* corner)
    {
        HMONITOR monitor = corner is null ? MonitorFromWindow(Hwnd, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST)
            : MonitorFromRect(corner, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (GetMonitorInfo(monitor, ref info))
            work = info.rcWork;
        ReadColors();
        SetFont();
        Size size = Fit();
        LoadPages();
        // an up-down told its buddy a second time hides itself
        ShowTab();
        SetWindowPos(Hwnd, default, corner is null ? 0 : corner->left, corner is null ? 0 : corner->top, size.Width,
            size.Height, SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
            | (corner is null ? SET_WINDOW_POS_FLAGS.SWP_NOMOVE : 0));
        RedrawWindow(Hwnd, null, default, REDRAW_WINDOW_FLAGS.RDW_INVALIDATE | REDRAW_WINDOW_FLAGS.RDW_ERASE
            | REDRAW_WINDOW_FLAGS.RDW_ALLCHILDREN);
        Log.Line($"settings window: {dpi} dpi, {size.Width}x{size.Height}");
    }

    // The window shrinks by the bar and keeps its corner; the focus leaves the bar before it is hidden.
    void CloseWelcome()
    {
        focus = tabs;
        SetFocus(tabs);
        welcome!.Hide();
        welcome = null;
        Log.Line("settings window: welcome closed");
        Restyle(null);
    }

    // The page is drawn and read back: the style's fill color property names another color (244 for 249, Windows 11).
    static HBRUSH PageBrush(HWND tabs, out uint color)
    {
        const int Side = 16;
        color = GetSysColor(SYS_COLOR_INDEX.COLOR_BTNFACE);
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
                color = WindowsTheme.SwapRedBlue(((uint*)bits)[Side / 2 * Side + Side / 2] & 0xFFFFFF);
                brush = CreateSolidBrush(new COLORREF(color));
            }
            SelectObject(dc, old);
            DeleteObject(bitmap);
        }
        DeleteDC(dc);
        CloseThemeData(theme);
        return brush;
    }

    // A language added to Windows or removed shows on the Languages tab; the kept preview follows its selection.
    void RefreshLanguages()
    {
        if (languages is null || !languages.Refresh())
            return;
        Log.Line("settings window: Windows' input languages changed");
        // a text being typed applies first, or the list's load would put the stored one back
        ApplyPending();
        languages.Load(current);
        if (KeepPreview && Tab == LanguagesPage.Tab)
            preview?.Invoke(true);
    }

    // The settings changed outside the window, as from the tray menu.
    public void Show(Settings settings)
    {
        current = settings;
        LoadPages();
    }

    // At the window's DPI; the window does not own its icons, so the old ones go once the new ones are set.
    void SetIcons()
    {
        HICON big = AppIcon(GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXICON, dpi));
        HICON small = AppIcon(GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, dpi));
        SendMessage(Hwnd, WM_SETICON, ICON_BIG, (nint)big.Value);
        SendMessage(Hwnd, WM_SETICON, ICON_SMALL, (nint)small.Value);
        FreeIcons();
        (bigIcon, smallIcon) = (big, small);
    }

    void FreeIcons()
    {
        if (!bigIcon.IsNull)
            DestroyIcon(bigIcon);
        if (!smallIcon.IsNull)
            DestroyIcon(smallIcon);
        bigIcon = smallIcon = default;
    }

    // The message font at the window's DPI, in bold for the group titles.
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

    // The normal spacing, or the compact one when the window would be taller than the work area. The Languages page
    // fills the height of the tallest other tab.
    Size Fit()
    {
        Measure();
        form!.Space(compact: false);
        languages!.Space(form.PageHeight(), compact: false);
        Size size = Layout();
        if (size.Height <= work.bottom - work.top)
            return size;
        form.Space(compact: true);
        languages.Space(form.PageHeight(), compact: true);
        size = Layout();
        Log.Line($"settings window: compact spacing, {size.Height} px high for a work area of {work.bottom - work.top}");
        return size;
    }

    // The texts' widths in the font just set, for the label columns, the lists and the controls under the tabs.
    void Measure()
    {
        HDC dc = CreateCompatibleDC(default);
        HGDIOBJ old = SelectObject(dc, font);
        int Width(string text)
        {
            var extent = new SIZE();
            fixed (char* p = text)
                GetTextExtentPoint32W(dc, p, text.Length, &extent);
            return Dpi.FromPixels(extent.cx, dpi);
        }
        form!.Measure(Width);
        languages!.Measure(Width);
        resetWidth = Width(Strings.ButtonReset.Replace("&", "")) + SettingsForm.ButtonPadding;
        keepWidth = Width(Strings.KeepPreview.Replace("&", "")) + SettingsForm.CheckChrome;
        SelectObject(dc, old);
        DeleteDC(dc);
    }

    // Returns the window's size with its frame, which the rows of the tallest tab decide.
    Size Layout()
    {
        int margin = Dpi.Scale(Margin, dpi);
        Size page = PageSize(form!.PageHeight(), dpi);
        // from the page to the tab control around it, which adds its tabs in the font just set
        var around = new RECT { right = page.Width, bottom = page.Height };
        SendMessage(tabs, TCM_ADJUSTRECT, 1, (nint)(&around));
        var tabsSize = new Size(around.right - around.left, around.bottom - around.top);
        // the welcome as wide as the tabs, its text wrapped to that
        int top = TabsTop(welcome?.Layout(new Point(margin, margin), tabsSize.Width, dpi, font) ?? 0, dpi);
        SetWindowPos(tabs, default, margin, top, tabsSize.Width, tabsSize.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        Point corner = RowsCorner(new Point(margin - around.left, top - around.top), dpi);
        form.Layout(dpi, corner);
        languages!.Layout(dpi, corner);
        Rectangle[] buttons = ButtonBounds(tabsSize, top, dpi, resetWidth, keepWidth);
        HWND[] controls = [reset, ok, cancel, keep];
        for (int i = 0; i < controls.Length; i++)
            SetWindowPos(controls[i], default, buttons[i].X, buttons[i].Y, buttons[i].Width, buttons[i].Height,
                SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        Size client = ClientSize(tabsSize, top, dpi);
        var frame = new RECT { right = client.Width, bottom = client.Height };
        AdjustWindowRectExForDpi(ref frame, Style, false, ExStyle, dpi);
        return new Size(frame.right - frame.left, frame.bottom - frame.top);
    }

    // The typed number or text applies now: before a close, another tab, an arrow of its up-down, or leaving the field.
    void ApplyPending()
    {
        if (pendingEdit == 0 || form is null || languages is null || apply is null)
            return;
        KillTimer(Hwnd, TimerEdit);
        int id = pendingEdit;
        pendingEdit = 0;
        if ((form.Edited(id, EN_CHANGE, current) ?? languages.Edited(id, EN_CHANGE)) is { } edit)
        {
            current = apply(edit(current));
            LoadPages();
        }
    }

    // ok: keep what is in force, as the X and Escape do; else put back the settings from when the window opened.
    void Finish(bool ok)
    {
        if (ok)
            ApplyPending();
        else
        {
            KillTimer(Hwnd, TimerEdit);
            pendingEdit = 0;
        }
        Settings? restore = ok ? null : Restore(opened, current);
        Func<Settings, Settings>? put = apply;
        Log.Line(ok ? "settings window: OK" : restore is null ? "settings window: Cancel, nothing to put back"
            : "settings window: Cancel puts back the settings from when it opened");
        DestroyWindow(Hwnd);
        // after the window is gone, so that no preview shows for it
        if (restore is not null)
            put?.Invoke(restore);
    }

    void Reset()
    {
        ApplyPending();
        // owned by the window, so it stays in front of it and the window waits
        if (MessageBox(Hwnd, Strings.ResetQuestion, Strings.Title, MESSAGEBOX_STYLE.MB_OKCANCEL
            | MESSAGEBOX_STYLE.MB_ICONQUESTION | MESSAGEBOX_STYLE.MB_DEFBUTTON2) != MESSAGEBOX_RESULT.IDOK)
        {
            Log.Line("settings window: reset declined");
            return;
        }
        if (apply is null)
            return;
        current = apply(Schema.Reset(current));
        LoadPages();
    }

    // A minimized or hidden window takes the kept preview with it, and brings it back when it shows again.
    void ScreenChanged(bool now)
    {
        bool? show = KeptAfter(keepTicked, onScreen, now);
        onScreen = now;
        if (show is not bool on)
            return;
        Log.Line($"settings window: {(on ? "on the screen again, the kept preview back" : "off the screen, the kept preview hidden")}");
        preview?.Invoke(on);
    }

    // A link of the window's own lines, by its id and the link's place in its text.
    void Follow(int id, int link)
    {
        if (id == SettingsForm.IdAbout)
            Shell.OpenPage(ProblemReport.ProjectPage);
        else if (link == 0)
            Shell.OpenPage(ProblemReport.IssueUrl(ProblemReport.Collect(dpi)));
        else
            Clipboard.SetText(Hwnd, ProblemReport.Collect(dpi).Text);
    }

    protected override LRESULT OnMessage(uint msg, WPARAM wp, LPARAM lp)
    {
        switch (msg)
        {
            case WM_COMMAND when (wp.Value & 0xFFFF) is IdOk or IdEscape or IdCancel
                && (wp.Value >> 16 & 0xFFFF) == BN_CLICKED:
                Finish(ok: (wp.Value & 0xFFFF) != IdCancel);
                return default;
            case WM_CLOSE:
                Finish(ok: true);
                return default;
            case WM_COMMAND when welcome is not null && (wp.Value >> 16 & 0xFFFF) == BN_CLICKED
                && (wp.Value & 0xFFFF) is WelcomeBar.IdTaskbar or WelcomeBar.IdOk:
                if ((wp.Value & 0xFFFF) == WelcomeBar.IdTaskbar)
                    Shell.OpenTaskbarSettings();
                else
                    CloseWelcome();
                return default;
            case WM_COMMAND when (wp.Value & 0xFFFF) == IdKeepPreview && (wp.Value >> 16 & 0xFFFF) == BN_CLICKED:
                ApplyPending();
                keepTicked = SendMessage(keep, BM_GETCHECK, 0, 0) != 0;
                Log.Line($"settings window: keep preview shown {(keepTicked ? "on" : "off")}");
                preview?.Invoke(KeepPreview);
                return default;
            case WM_SHOWWINDOW:
                ScreenChanged(wp.Value != 0 && !IsIconic(Hwnd));
                break;
            case WM_SIZE:
                ScreenChanged(wp.Value != SIZE_MINIMIZED && IsWindowVisible(Hwnd));
                break;
            case WM_COMMAND when (wp.Value & 0xFFFF) == IdReset && (wp.Value >> 16 & 0xFFFF) == BN_CLICKED:
                Reset();
                return default;
            case WM_COMMAND when form is not null && languages is not null && apply is not null:
                int id = (int)(wp.Value & 0xFFFF);
                uint code = (uint)(wp.Value >> 16 & 0xFFFF);
                if (SettingsForm.Pressed(id, code) is SettingRow pressed)
                {
                    ApplyPending();
                    pressed.Press?.Invoke();
                    return default;
                }
                if (form.Delayed(id, code) || languages.Delayed(id, code))
                {
                    // another field's typing applies before this one's waits
                    if (pendingEdit != id)
                        ApplyPending();
                    pendingEdit = id;
                    SetTimer(Hwnd, TimerEdit, Tuning.EditApplyMs, null);
                    return default;
                }
                if (code == EN_KILLFOCUS)
                {
                    ApplyPending();
                    // an edit left with a text that is no value shows the value
                    LoadPages();
                    return default;
                }
                // a color's button opens the picker from here; what was typed applies before it
                if (code == BN_CLICKED)
                    ApplyPending();
                // after the picker's modal loop, in which the tray may have changed the settings
                Func<Settings, Settings>? edit = form.Edited(id, code, current) ?? languages.Edited(id, code);
                if (edit is not null)
                {
                    ApplyPending();
                    current = apply(edit(current));
                    // what was not taken shows again
                    LoadPages();
                }
                return default;
            case WM_TIMER when wp.Value == TimerEdit:
                ApplyPending();
                return default;
            case WM_TIMER when wp.Value == TimerLayouts:
                RefreshLanguages();
                return default;
            // the kept preview follows the window to where it was dragged
            case WM_EXITSIZEMOVE when KeepPreview:
                preview?.Invoke(true);
                break;
            // an up-down's arrow, by mouse or arrow key, set its edit's text just before: that applies at once
            case WM_VSCROLL when form is not null && form.IsSpin((HWND)lp.Value):
                ApplyPending();
                return default;
            // a text or a check box on a tab's page takes the page's color, not the window's
            case WM_CTLCOLORSTATIC when !pageBrush.IsNull && form is not null && languages is not null
                && (form.OnPage((HWND)lp.Value) || languages.OnPage((HWND)lp.Value)):
                SetBkMode((HDC)(nint)wp.Value, BACKGROUND_MODE.TRANSPARENT);
                SetTextColor((HDC)(nint)wp.Value, pageText);
                return (LRESULT)(nint)pageBrush.Value;
            // the welcome and the check box under the tabs lie on the window's color, where a contrast theme may make
            // the window text unreadable
            case WM_CTLCOLORSTATIC when (HWND)lp.Value == keep || welcome is not null && welcome.Owns((HWND)lp.Value):
                uint face = GetSysColor(SYS_COLOR_INDEX.COLOR_BTNFACE);
                SetBkMode((HDC)(nint)wp.Value, BACKGROUND_MODE.TRANSPARENT);
                SetTextColor((HDC)(nint)wp.Value, new COLORREF(TextOn(face, GetSysColor(SYS_COLOR_INDEX.COLOR_WINDOWTEXT),
                    GetSysColor(SYS_COLOR_INDEX.COLOR_BTNTEXT))));
                return (LRESULT)(nint)GetSysColorBrush(SYS_COLOR_INDEX.COLOR_BTNFACE).Value;
            case WM_NOTIFY when ((NMHDR*)lp.Value)->hwndFrom == tabs && ((NMHDR*)lp.Value)->code == TCN_SELCHANGE:
                TabChanged();
                return default;
            // another language selected shows its detail and previews its bubble
            case WM_NOTIFY when ((NMHDR*)lp.Value)->idFrom == LanguagesPage.IdList && languages is not null:
                LRESULT result = languages.Notify((NMHDR*)lp.Value, out bool chosen);
                if (chosen)
                {
                    ApplyPending();
                    languages.Load(current);
                    Log.Line($"settings window: language {languages.Selected?.Tag}");
                    preview?.Invoke(true);
                }
                return result;
            case WM_NOTIFY when SettingsForm.Linked((int)((NMHDR*)lp.Value)->idFrom, ((NMHDR*)lp.Value)->code) is SettingRow linked:
                linked.Press?.Invoke();
                return default;
            case WM_NOTIFY when ((NMHDR*)lp.Value)->code == NM_CLICK
                && (int)((NMHDR*)lp.Value)->idFrom is SettingsForm.IdProblemLinks or SettingsForm.IdAbout:
                Follow((int)((NMHDR*)lp.Value)->idFrom, ((NMLINK*)lp.Value)->item.iLink);
                return default;
            // a plain window does not give the focus back to its control as a dialog does
            case WM_ACTIVATE when (wp.Value & 0xFFFF) == WA_INACTIVE:
                HWND had = GetFocus();
                if (IsChild(Hwnd, had))
                    focus = had;
                break;
            // back from Windows' language settings, perhaps
            case WM_ACTIVATE:
                RefreshLanguages();
                break;
            case WM_SETFOCUS:
                SetFocus(focus.IsNull ? tabs : focus);
                return default;
            case WM_DPICHANGED when (uint)(wp.Value >> 16 & 0xFFFF) != dpi:
                dpi = (uint)(wp.Value >> 16 & 0xFFFF);
                SetIcons();
                // the corner Windows suggests keeps the window under the pointer that drags it
                Restyle((RECT*)lp.Value);
                return default;
            case WM_DPICHANGED:
                return default;
            // a contrast theme switched on or off, another visual style, another message font
            case WM_THEMECHANGED or WM_SYSCOLORCHANGE or WM_SETTINGCHANGE when form is not null
                && (msg != WM_SETTINGCHANGE || wp.Value == (uint)SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETNONCLIENTMETRICS):
                // the common controls learn of new system colors only from their parent
                if (msg == WM_SYSCOLORCHANGE)
                    for (HWND child = GetWindow(Hwnd, GET_WINDOW_CMD.GW_CHILD); !child.IsNull;
                         child = GetWindow(child, GET_WINDOW_CMD.GW_HWNDNEXT))
                        SendMessage(child, msg, wp, lp);
                Restyle(null);
                break;
            // Windows' light or dark mode, which the Languages tab's automatic colors follow under "Follow Windows"
            case WM_SETTINGCHANGE when form is not null && lp.Value != 0
                && MemoryMarshal.CreateReadOnlySpanFromNullTerminated((char*)lp.Value).SequenceEqual("ImmersiveColorSet"):
                LoadPages();
                break;
            case WM_NCDESTROY:
                KillTimer(Hwnd, TimerEdit);
                KillTimer(Hwnd, TimerLayouts);
                pendingEdit = 0;
                // DestroyWindow hides the window first, which took a kept preview with it already
                bool kept = KeepPreview;
                keepTicked = onScreen = false;
                if (kept)
                    preview?.Invoke(false);
                form?.Free();
                languages?.Free();
                // the controls are gone by now, so nothing uses the font any more
                if (!font.IsNull)
                    DeleteObject(font);
                if (!titleFont.IsNull)
                    DeleteObject(titleFont);
                if (!pageBrush.IsNull)
                    DeleteObject(pageBrush);
                pageBrush = default;
                FreeIcons();
                font = titleFont = default;
                tabs = reset = keep = ok = cancel = focus = default;
                form = null;
                languages = null;
                welcome = null;
                apply = null;
                preview = null;
                Log.Line("settings window closed");
                // each open leaves about 12 KB of garbage in fresh pages; left alone the GC first runs after 2.6 MB
                GC.Collect();
                break;
        }
        return DefWindowProc(Hwnd, msg, wp, lp);
    }
}
