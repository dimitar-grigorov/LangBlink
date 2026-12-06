using AppUpdate;
using LangBlink.Platform;

namespace LangBlink.Updates;

// The copy Inno Setup installed: its uninstall entry names the version, which winget reads and a self-update keeps right.
internal static class InstalledCopy
{
    // The AppId in installer/LangBlink.iss.
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + BuildInfo.Name + "_is1";

    // key: only a test passes another one, so it never touches the real uninstall entry.
    public static void Record(AppVersion running, string exePath, string key = UninstallKey)
    {
        var uninstall = new Registry(key);
        if (!uninstall.TryReadString("InstallLocation", out string folder) || !Matches(folder, exePath))
            return;
        if (uninstall.TryReadString("DisplayVersion", out string shown) && shown == running.ToString())
            return;
        Log.Line(uninstall.WriteString("DisplayVersion", running.ToString())
            ? $"uninstall entry now names version {running}" : "uninstall entry not updated");
    }

    // The installer's folder, with or without its trailing backslash, against the exe's.
    internal static bool Matches(string installLocation, string exePath)
    {
        string folder = installLocation.TrimEnd('\\');
        int slash = exePath.LastIndexOf('\\');
        return folder.Length > 0 && slash > 0 && exePath.AsSpan(0, slash).Equals(folder, StringComparison.OrdinalIgnoreCase);
    }
}
