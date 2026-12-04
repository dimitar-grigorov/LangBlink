using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

internal static unsafe class Paths
{
    // LangBlink, or LangBlink.<profile>: the registry key, the instance and the log folder carry it, so a profile
    // shares none of them with the user's own LangBlink.
    public static string AppName(string? profile) => profile is null ? "LangBlink" : "LangBlink." + profile;

    // %LOCALAPPDATA%\<app name>\LangBlink.log, its folder created when missing; null, which keeps the log off,
    // when that fails.
    public static string? DefaultLogFile(string appName)
    {
        HRESULT found = SHGetKnownFolderPath(FOLDERID_LocalAppData, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, default,
            out PWSTR local);
        string? folder = found.Succeeded ? local.ToString() + @"\" + appName : null;
        // freed on failure too, as the function's contract asks
        CoTaskMemFree(local.Value);
        if (folder is null)
            return null;
        if (!CreateDirectory(folder, null) && (WIN32_ERROR)Marshal.GetLastPInvokeError() != WIN32_ERROR.ERROR_ALREADY_EXISTS)
            return null;
        return folder + @"\LangBlink.log";
    }
}
