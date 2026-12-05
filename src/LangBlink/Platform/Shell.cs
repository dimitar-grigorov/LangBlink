using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Shell;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// What the app asks the shell to show; Explorer runs as a process, as ShellExecute would load shell DLLs into the UI thread.
internal static unsafe class Shell
{
    // The Settings page where the user turns a tray icon on; only the user can (Microsoft's notification guidelines).
    public const string TaskbarSettings = "ms-settings:taskbar";

    // Both quoted, as either may hold a space.
    public static string ExplorerCommand(string windows, string target) => $"\"{windows}\\explorer.exe\" \"{target}\"";

    public static bool OpenFolder(string? folder)
    {
        if (folder is null)
        {
            Log.Line("no folder to open");
            return false;
        }
        return Explorer(folder, $"the folder {folder}");
    }

    // Explorer hands the URI to its protocol handler, as the Run box does.
    public static bool OpenTaskbarSettings() => Explorer(TaskbarSettings, TaskbarSettings);

    // A release's page in the browser; web addresses only, as explorer.exe also opens files, and a quote ends the argument.
    public static bool OpenPage(string? url) =>
        url is not null && !url.Contains('"') && (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("http://127.0.0.1:", StringComparison.Ordinal))
            ? Explorer(url, $"the page {url}")
            : Fail($"not a web page, not opened: {url}");

    // An exe with its arguments, which start with a space; not waited for.
    public static bool Run(string exe, string arguments) => Start(exe, $"\"{exe}\"{arguments}", $"{exe}{arguments}");

    static bool Fail(string why)
    {
        Log.Line(why);
        return false;
    }

    static bool Explorer(string target, string what)
    {
        HRESULT found = SHGetKnownFolderPath(FOLDERID_Windows, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, default, out PWSTR path);
        string? windows = found.Succeeded ? path.ToString() : null;
        CoTaskMemFree(path.Value);
        return windows is not null && Start(null, ExplorerCommand(windows, target), what);
    }

    // exe null: the first word of the command line names it.
    static bool Start(string? exe, string commandLine, string what)
    {
        // CreateProcess may write into the command line
        char[] command = [.. commandLine, '\0'];
        var start = new STARTUPINFOW { cb = (uint)sizeof(STARTUPINFOW) };
        bool started;
        PROCESS_INFORMATION process;
        fixed (char* application = exe)
        fixed (char* text = command)
            started = CreateProcess(application, text, null, null, false, 0, null, null, &start, &process);
        if (started)
        {
            CloseHandle(process.hThread);
            CloseHandle(process.hProcess);
        }
        Log.Line(started ? $"opened {what}" : $"{what} not opened, error {Marshal.GetLastPInvokeError()}");
        return started;
    }
}
