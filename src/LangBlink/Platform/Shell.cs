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
    // Explorer's command line for a folder: both paths quoted, as either may hold a space.
    public static string ExplorerCommand(string windows, string folder) => $"\"{windows}\\explorer.exe\" \"{folder}\"";

    // Opens a folder in Explorer; false when there is none or Explorer did not start.
    public static bool OpenFolder(string? folder)
    {
        if (folder is null)
        {
            Log.Line("no folder to open");
            return false;
        }
        HRESULT found = SHGetKnownFolderPath(FOLDERID_Windows, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, default, out PWSTR path);
        string? windows = found.Succeeded ? path.ToString() : null;
        CoTaskMemFree(path.Value);
        if (windows is null)
            return false;
        // CreateProcess may write into the command line
        char[] command = [.. ExplorerCommand(windows, folder), '\0'];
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
        Log.Line(started ? $"opened the folder {folder}" : $"folder not opened, error {Marshal.GetLastPInvokeError()}");
        return started;
    }
}
