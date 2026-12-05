using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Layouts;

// Reads which window is in front and the layout of the thread that owns keyboard focus, nothing else. None of these
// calls sends a message to the other process, so a hung window cannot block the UI thread.
internal static unsafe class LayoutReader
{
    // 0 when no window is in front, as while the session is locked.
    public static nint ReadFocused(out nint foreground)
    {
        HWND window = GetForegroundWindow();
        foreground = (nint)window.Value;
        if (window.IsNull)
            return 0;
        uint thread = GetWindowThreadProcessId(window);
        if (IsConsole(window))
        {
            // a console window reports the thread of its client program; its IME window belongs to conhost, which has
            // the layout
            HWND ime = ImmGetDefaultIMEWnd(window);
            if (!ime.IsNull)
                thread = GetWindowThreadProcessId(ime);
        }
        else
        {
            // hosted controls (UWP frames, WebView) keep focus on another thread than the frame
            var info = new GUITHREADINFO { cbSize = (uint)sizeof(GUITHREADINFO) };
            if (GetGUIThreadInfo(thread, ref info) && !info.hwndFocus.IsNull)
                thread = GetWindowThreadProcessId(info.hwndFocus);
        }
        // the window died between the calls; thread 0 would read our own layout
        return thread == 0 ? 0 : (nint)GetKeyboardLayout(thread).Value;
    }

    // This thread's layout, which stands in while no window is in front.
    public static nint OwnThread() => (nint)GetKeyboardLayout(0).Value;

    static bool IsConsole(HWND window)
    {
        Span<char> name = stackalloc char[24];
        int length = GetClassName(window, name);
        return name[..length].SequenceEqual("ConsoleWindowClass");
    }
}
