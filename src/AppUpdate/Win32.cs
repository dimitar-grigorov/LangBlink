using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.System.Diagnostics.Debug;
using static Windows.Win32.PInvoke;

namespace AppUpdate;

// What the library's Win32 calls share: the error text for Detail and the clock.
static unsafe class Win32
{
    // 1601-01-01, where FILETIME counts from, in DateTime ticks.
    const long FileTimeEpoch = 504_911_232_000_000_000;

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

    // DateTimeOffset.UtcNow cost a NativeAOT probe 54 KB beside step 10's code and 3.5 KB beside step 11's (2026-12-04).
    public static DateTimeOffset UtcNow()
    {
        GetSystemTimeAsFileTime(out System.Runtime.InteropServices.ComTypes.FILETIME t);
        long fileTime = (long)(uint)t.dwHighDateTime << 32 | (uint)t.dwLowDateTime;
        return new DateTimeOffset(fileTime + FileTimeEpoch, TimeSpan.Zero);
    }
}
