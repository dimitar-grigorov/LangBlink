using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// The diagnostic log. Each line opens, appends to and closes the file with plain Win32 calls: System.IO streams kept
// buffers in the process, and a closed file can be read, moved or deleted while LangBlink runs.
internal static unsafe class Log
{
    static readonly Lock gate = new();
    static string? file;

    // The app whose default log file takes a crash while the log is off.
    public static string? App { get; set; }

    // Null stops it. Past Tuning.LogMaxBytes the file moves to <path>.old and starts over.
    public static void Enable(string? path)
    {
        lock (gate)
            file = path;
    }

    // The command line decides when it asks for a log, else the setting, which writes to the default file.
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

    // For an exception that reaches a window procedure, a callback or a worker thread: the runtime would end the
    // process without a word. The line goes to the default log file while the log is off.
    [DoesNotReturn]
    public static void FailFast(string where, Exception e)
    {
        string text = CrashText(where, e);
        lock (gate)
            file ??= App is null ? null : Paths.DefaultLogFile(App);
        Line(text);
        Environment.FailFast(text, e);
    }

    // The exe has no stack trace data, so the line names the code addresses the exception passed, as offsets into
    // the exe that the release's LangBlink.pdb turns into methods; the version names the release.
    public static string CrashText(string where, Exception e)
    {
        var frames = new List<(nint, nint)>();
        foreach (StackFrame frame in new StackTrace(e).GetFrames())
            frames.Add((frame.GetNativeIP(), frame.GetNativeImageBase()));
        return CrashText(where, BuildInfo.Version, $"{e.GetType()}: {e.Message}", frames);
    }

    // A frame outside any image keeps its absolute address.
    public static string CrashText(string where, string version, string exception, IEnumerable<(nint Ip, nint ImageBase)> frames)
    {
        var text = new StringBuilder($"crash in {where}, version {version}: {exception}; at");
        int count = 0;
        foreach ((nint ip, nint imageBase) in frames)
        {
            text.Append(imageBase == 0 ? $" 0x{ip:X}" : $" +0x{ip - imageBase:X}");
            count++;
        }
        return count == 0 ? text.Append(" no frames").ToString() : text.ToString();
    }

    // One line after the local time; nothing while the log is off. Never pass text the user typed.
    public static void Line(string text)
    {
        if (file is null)
            return;
        GetLocalTime(out SYSTEMTIME t);
        string line =
            $"{t.wYear:D4}-{t.wMonth:D2}-{t.wDay:D2} {t.wHour:D2}:{t.wMinute:D2}:{t.wSecond:D2}.{t.wMilliseconds:D3} {text}";
        Span<byte> bytes = stackalloc byte[Tuning.LogMaxChars * 3 + 2];
        int n = Encoding.UTF8.GetBytes(line.AsSpan(0, Math.Min(line.Length, Tuning.LogMaxChars)), bytes);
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
