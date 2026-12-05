using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Shell;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// What the app asks the Windows shell to show. Explorer is started as a process and not waited for: ShellExecute would
// do the work inside this process, on the UI thread, and leave the shell's DLLs loaded in it.
internal static unsafe class Shell
{
    // The Settings app's page where the user turns a tray icon on; only the user can, no program (Microsoft's
    // notification area guidelines).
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

    static bool Explorer(string target, string what)
    {
        HRESULT found = SHGetKnownFolderPath(FOLDERID_Windows, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, default, out PWSTR path);
        string? windows = found.Succeeded ? path.ToString() : null;
        CoTaskMemFree(path.Value);
        if (windows is null)
            return false;
        // CreateProcess may write into the command line
        char[] command = [.. ExplorerCommand(windows, target), '\0'];
        var start = new STARTUPINFOW { cb = (uint)sizeof(STARTUPINFOW) };
        bool started;
        PROCESS_INFORMATION process;
        fixed (char* text = command)
            started = CreateProcess(null, text, null, null, false, 0, null, null, &start, &process);
        if (started)
        {
            CloseHandle(process.hThread);
            CloseHandle(process.hProcess);
        }
        Log.Line(started ? $"opened {what}" : $"{what} not opened, error {Marshal.GetLastPInvokeError()}");
        return started;
    }
}
