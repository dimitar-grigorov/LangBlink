using LangBlink.Platform;
using static Windows.Win32.PInvoke;

namespace LangBlink.Settings;

// Start with Windows through the per-user Run key, the entry Task Manager's Startup apps page lists and can
// disable. The keys are parameters so that tests work on scratch keys.
internal sealed class Autostart(string runKey, string approvedKey, string name, string exePath)
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    const string Name = BuildInfo.Name;

    readonly Registry run = new(runKey), approved = new(approvedKey);

    // Null under a profile, which never touches the user's autostart.
    public static Autostart? ForApp(string? profile, string exePath) =>
        profile is null ? new(RunKey, ApprovedKey, Name, exePath) : null;

    // What the value holds: the quoted exe and the argument that tells a start at sign-in from one the user makes. The
    // installer writes and compares the same form.
    internal string Command => "\"" + exePath + "\" --autostart";

    // A LangBlink starts with Windows: the Run value exists and Task Manager has not disabled it.
    public bool Enabled => run.TryReadString(name, out _) && !DisabledInTaskManager;

    // The Run value starts this exe and not another copy.
    public bool PointsHere =>
        run.TryReadString(name, out string command) && IsThisExe(Target(command));

    // Task Manager keeps its own switch beside the Run value: the first byte is odd while the entry is disabled.
    bool DisabledInTaskManager
    {
        get
        {
            Span<byte> data = stackalloc byte[16];
            return approved.TryReadBinary(name, data, out int size) && size > 0 && (data[0] & 1) != 0;
        }
    }

    // On points the entry at this exe, also when it named another copy.
    public bool Set(bool on)
    {
        bool ok;
        if (on)
        {
            // a switch the user flips here also clears Task Manager's, which would otherwise keep it off
            approved.Delete(name);
            ok = run.WriteString(name, Command);
        }
        else
        {
            ok = run.Delete(name);
        }
        Log.Line(on ? (ok ? "autostart on" : "autostart on failed") : (ok ? "autostart off" : "autostart off failed"));
        return ok;
    }

    // An entry naming an exe that is gone, as after moving the folder, points here; another existing copy keeps it.
    // One naming this exe in another form, as the older one without --autostart, gets this form.
    public bool Repair()
    {
        if (!run.TryReadString(name, out string command))
            return false;
        string target = Target(command);
        if (IsThisExe(target))
        {
            if (string.Equals(command, Command, StringComparison.OrdinalIgnoreCase))
                return false;
            Log.Line($"autostart rewritten from {command} to {Command}");
            return run.WriteString(name, Command);
        }
        if (OnNetwork(target, static root => GetDriveType(root) == DRIVE_REMOTE)
            || GetFileAttributes(target) != INVALID_FILE_ATTRIBUTES)
            return false;
        Log.Line($"autostart moved from {target} to {exePath}");
        return run.WriteString(name, Command);
    }

    // A network path counts as existing without a look, since an unreachable server could hold the start for seconds.
    internal static bool OnNetwork(string path, Func<string, bool> remoteDrive) =>
        path.StartsWith(@"\\") || path.StartsWith("//") || path is [_, ':', ..] && remoteDrive(path[..2] + @"\");

    bool IsThisExe(string path) => string.Equals(path, exePath, StringComparison.OrdinalIgnoreCase);

    // The exe of a command line: the quoted part, or all of it when it has no quotes.
    internal static string Target(string command)
    {
        if (!command.StartsWith('"'))
            return command;
        int end = command.IndexOf('"', 1);
        return end < 0 ? command[1..] : command[1..end];
    }
}
