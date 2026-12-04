using System.Text;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// The diagnostic log. Each line opens, appends to and closes the file with plain Win32 calls: System.IO streams kept
// buffers in the process, and a closed file can be read, moved or deleted while LangBlink runs.
internal static unsafe class Log
{
    const int MaxChars = 500;
    static readonly Lock gate = new();
    static string? file;

    // The app whose default log file takes a crash while the log is off.
    public static string? App { get; set; }

    // Starts writing to path, or stops with null. Past Tuning.LogMaxBytes the file moves to <path>.old and starts over.
    public static void Enable(string? path)
    {
        lock (gate)
            file = path;
    }

    // Where the log goes, null for nowhere: the command line decides when it asks for a log, else the setting, which
    // writes to the default file.
    public static string? Target(bool commandLine, string? commandLinePath, bool setting, Func<string?> defaultFile) =>
        commandLine ? commandLinePath ?? defaultFile() : setting ? defaultFile() : null;

    // The folder of the log file, or of the default one while the log is off; null when there is none.
    public static string? Folder()
    {
        string? path;
        lock (gate)
            path = file;
        path ??= App is null ? null : Paths.DefaultLogFile(App);
        return path is null ? null : Path.GetDirectoryName(Path.GetFullPath(path));
    }

    // The last line before the process ends, written while the log is off too: then to the default log file.
    public static void Crash(string text)
    {
        lock (gate)
            file ??= App is null ? null : Paths.DefaultLogFile(App);
        Line(text);
    }

    // One line after the local time; nothing while the log is off. Never pass text the user typed.
    public static void Line(string text)
    {
        if (file is null)
            return;
        GetLocalTime(out SYSTEMTIME t);
        string line =
            $"{t.wYear:D4}-{t.wMonth:D2}-{t.wDay:D2} {t.wHour:D2}:{t.wMinute:D2}:{t.wSecond:D2}.{t.wMilliseconds:D3} {text}";
        Span<byte> bytes = stackalloc byte[MaxChars * 3 + 2];
        int n = Encoding.UTF8.GetBytes(line.AsSpan(0, Math.Min(line.Length, MaxChars)), bytes);
        bytes[n++] = (byte)'\r';
        bytes[n++] = (byte)'\n';

        lock (gate)
        {
            if (file is null)
                return;
            HANDLE f = Open(file);
            if (f != HANDLE.INVALID_HANDLE_VALUE && GetFileSizeEx(f, out long size) && size > Tuning.LogMaxBytes)
            {
                CloseHandle(f);
                MoveFileEx(file, file + ".old", MOVE_FILE_FLAGS.MOVEFILE_REPLACE_EXISTING);
                f = Open(file);
            }
            if (f != HANDLE.INVALID_HANDLE_VALUE)
            {
                WriteFile(f, bytes[..n]);
                CloseHandle(f);
            }
        }
    }

    static HANDLE Open(string path) =>
        CreateFile(path, (uint)FILE_ACCESS_RIGHTS.FILE_APPEND_DATA,
            FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE, null,
            FILE_CREATION_DISPOSITION.OPEN_ALWAYS, FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_NORMAL, default);
}
