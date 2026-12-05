using System.Drawing;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Settings;

// The welcome on top of the settings window at the first start: the text, and the buttons "Taskbar settings › Other
// system tray icons" and "Got it" under it at the right. It lies on the window's colour, outside the tabs.
internal sealed unsafe class WelcomeBar
{
    // Control ids, which tools/WinTest addresses the buttons by.
    public const int IdTaskbar = 102, IdOk = 103;

    // At 96 DPI.
    const int ButtonGap = 8, TaskbarWidth = 250, OkWidth = 75, ButtonHeight = 23;

    readonly HWND text, taskbar, ok;

    // Made before the rows, so that the bar comes first in the tab order.
    public WelcomeBar(HWND parent)
    {
        text = Child(parent, "STATIC", Strings.WelcomeText, 0, 0);
        taskbar = Child(parent, "BUTTON", Strings.ButtonTaskbarSettings, WINDOW_STYLE.WS_TABSTOP, IdTaskbar);
        ok = Child(parent, "BUTTON", Strings.ButtonGotIt, WINDOW_STYLE.WS_TABSTOP, IdOk);
    }

    // Where the focus starts, so that Enter or Space takes the welcome as read.
    public HWND Ok => ok;

    // The text, "Taskbar settings" and "Got it", in pixels; the text's height is of the wrapped text.
    public static Rectangle[] Place(Point corner, int width, int textHeight, uint dpi)
    {
        var textBox = new Rectangle(corner.X, corner.Y, width, textHeight);
        int gap = Dpi.Scale(ButtonGap, dpi), y = textBox.Bottom + gap, height = Dpi.Scale(ButtonHeight, dpi);
        var okBox = new Rectangle(corner.X + width - Dpi.Scale(OkWidth, dpi), y, Dpi.Scale(OkWidth, dpi), height);
        int taskbarWidth = Dpi.Scale(TaskbarWidth, dpi);
        var taskbarBox = new Rectangle(okBox.X - gap - taskbarWidth, y, taskbarWidth, height);
        return [textBox, taskbarBox, okBox];
    }

    // Returns the bar's height; the font is the one the window just gave its controls.
    public int Layout(Point corner, int width, uint dpi, HFONT font)
    {
        Rectangle[] boxes = Place(corner, width, TextHeight(Strings.WelcomeText, font, width), dpi);
        HWND[] controls = [text, taskbar, ok];
        for (int i = 0; i < controls.Length; i++)
            SetWindowPos(controls[i], default, boxes[i].X, boxes[i].Y, boxes[i].Width, boxes[i].Height,
                SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        return boxes[^1].Bottom - corner.Y;
    }

    public bool Owns(HWND control) => control == text;

    // Hidden controls drop out of the tab order; the window destroys them with itself.
    public void Hide()
    {
        foreach (HWND control in (ReadOnlySpan<HWND>)[text, taskbar, ok])
            ShowWindow(control, SHOW_WINDOW_CMD.SW_HIDE);
    }

    static HWND Child(HWND parent, string className, string text, WINDOW_STYLE style, int id) =>
        CreateWindowEx(0, className, text, WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | style, 0, 0, 0, 0, parent,
            (HMENU)(nint)id, Window.Module, null);

    // As a static control wraps it.
    static int TextHeight(string s, HFONT font, int width)
    {
        HDC dc = CreateCompatibleDC(default);
        HGDIOBJ old = SelectObject(dc, font);
        var box = new RECT { right = width };
        fixed (char* p = s)
            DrawText(dc, p, s.Length, &box, DRAW_TEXT_FORMAT.DT_CALCRECT | DRAW_TEXT_FORMAT.DT_WORDBREAK);
        SelectObject(dc, old);
        DeleteDC(dc);
        return box.bottom - box.top;
    }
}
