using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlinkProto;

// Port of LangCue's LayoutWatcher (src/detect/watcher.cpp) without the caret lookup.
sealed unsafe class LayoutWatcher
{
    const ulong SettleAfterFocusMs = 300;  // a newly focused thread can report its stale layout for a moment
    const int StableTicks = 2;

    public nint Current { get; private set; }
    HWND lastForeground;
    ulong foregroundSince;
    nint candidate;
    int candidateTicks;

    public void Start()
    {
        Current = ReadFocusedLayout(out _);
        // no foreground window, as while locked: fall back to this thread's layout
        if (Current == 0)
            Current = (nint)GetKeyboardLayout(0).Value;
    }

    public bool Poll()
    {
        nint hkl = ReadFocusedLayout(out HWND foreground);
        ulong now = GetTickCount64();
        if (foreground != lastForeground)
        {
            lastForeground = foreground;
            foregroundSince = now;
            candidateTicks = 0;
            return false;
        }
        if (hkl == 0 || hkl == Current)
        {
            candidateTicks = 0;
            return false;
        }
        if (now - foregroundSince < SettleAfterFocusMs)
            return false;
        if (hkl != candidate)
        {
            candidate = hkl;
            candidateTicks = 1;
        }
        else
        {
            candidateTicks++;
        }
        if (candidateTicks < StableTicks)
            return false;
        Current = hkl;
        candidateTicks = 0;
        return true;
    }

    static unsafe nint ReadFocusedLayout(out HWND foreground)
    {
        foreground = GetForegroundWindow();
        if (foreground.IsNull)
            return 0;
        uint tid = GetWindowThreadProcessId(foreground);
        Span<char> cls = stackalloc char[24];
        int n = GetClassName(foreground, cls);
        if (cls[..n].SequenceEqual("ConsoleWindowClass"))
        {
            // a console reports its client program's thread; the IME window belongs to conhost, which has the layout
            HWND ime = ImmGetDefaultIMEWnd(foreground);
            if (!ime.IsNull)
                tid = GetWindowThreadProcessId(ime);
        }
        else
        {
            // hosted controls (UWP frames, WebView) keep focus on a different thread than the frame
            GUITHREADINFO info = new() { cbSize = (uint)sizeof(GUITHREADINFO) };
            if (GetGUIThreadInfo(tid, ref info) && !info.hwndFocus.IsNull)
                tid = GetWindowThreadProcessId(info.hwndFocus);
        }
        return (nint)GetKeyboardLayout(tid).Value;
    }

    // ISO 639 code of the layout's language in capitals, such as EN or BG.
    public static unsafe string Code(nint hkl)
    {
        ushort lang = (ushort)(hkl & 0xFFFF);
        char* locale = stackalloc char[(int)LOCALE_NAME_MAX_LENGTH];
        char* iso = stackalloc char[9];
        if (LCIDToLocaleName(lang, locale, (int)LOCALE_NAME_MAX_LENGTH, 0) > 0
            && GetLocaleInfoEx(locale, LOCALE_SISO639LANGNAME, iso, 9) > 1)
        {
            var code = new Span<char>(iso, 3);
            int len = code.IndexOf('\0') is var z and >= 0 ? z : 3;
            for (int i = 0; i < len; i++)
                code[i] = char.ToUpperInvariant(code[i]);
            return new string(code[..len]);
        }
        return lang.ToString("X4");
    }
}
