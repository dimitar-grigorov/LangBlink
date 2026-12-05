using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.System.Diagnostics.Debug;
using static Windows.Win32.PInvoke;

namespace AppUpdate;

// What the library's Win32 calls share: the error text for Detail.
static unsafe class Win32
{
    public static int LastError => Marshal.GetLastPInvokeError();

    // "<what>: <the system's message> (<code>)", in English where Windows has it.
    public static string Describe(string what, int error)
    {
        // WinHTTP keeps its messages in its own module, not in the system's table
        HMODULE module = error is >= 12000 and < 13000 ? GetModuleHandle("winhttp.dll") : default;
        FORMAT_MESSAGE_OPTIONS from = FORMAT_MESSAGE_OPTIONS.FORMAT_MESSAGE_FROM_SYSTEM |
            FORMAT_MESSAGE_OPTIONS.FORMAT_MESSAGE_IGNORE_INSERTS |
            (module.IsNull ? 0 : FORMAT_MESSAGE_OPTIONS.FORMAT_MESSAGE_FROM_HMODULE);
        char* text = stackalloc char[256];
        // US English first, then whatever language Windows finds
        uint n = FormatMessage(from, module, (uint)error, 0x0409, text, 256, null);
        if (n == 0)
            n = FormatMessage(from, module, (uint)error, 0, text, 256, null);
        var message = new ReadOnlySpan<char>(text, (int)n).TrimEnd("\r\n .");
        return message.IsEmpty ? what + " failed with error " + error : what + ": " + message.ToString() + " (" + error + ")";
    }
}
