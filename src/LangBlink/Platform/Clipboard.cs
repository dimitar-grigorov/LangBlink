using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.System.Memory;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

internal static unsafe class Clipboard
{
    const uint UnicodeText = 13; // CF_UNICODETEXT

    // False when another program holds the clipboard open.
    public static bool SetText(HWND owner, string text)
    {
        if (!OpenClipboard(owner))
        {
            Log.Line($"clipboard not opened, error {Marshal.GetLastPInvokeError()}");
            return false;
        }
        bool done = false;
        EmptyClipboard();
        HGLOBAL memory = GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, (nuint)(text.Length + 1) * sizeof(char));
        if (!memory.IsNull)
        {
            char* target = (char*)GlobalLock(memory);
            if (target is not null)
            {
                text.AsSpan().CopyTo(new Span<char>(target, text.Length));
                target[text.Length] = '\0';
                GlobalUnlock(memory);
                // the clipboard owns the memory once this succeeds
                done = !SetClipboardData(UnicodeText, (HANDLE)memory.Value).IsNull;
            }
            if (!done)
                GlobalFree(memory);
        }
        CloseClipboard();
        Log.Line(done ? $"copied {text.Length} characters to the clipboard" : "the clipboard did not take the text");
        return done;
    }
}
