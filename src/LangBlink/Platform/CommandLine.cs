namespace LangBlink.Platform;

internal enum CommandAction { Run, OpenSettings, Exit, Help }

// What the command line asks for; Strings.Usage lists what a user needs of it. Not a C# record: its generated members
// box the enum, which pulls 69 KB of enum formatting and reflection metadata into the NativeAOT exe.
internal sealed class CommandLine
{
    public CommandAction Action { get; init; }
    public bool Log { get; init; }
    // Null for the default place.
    public string? LogPath { get; init; }
    // Null for the user's own settings and instance.
    public string? Profile { get; init; }
    // The first argument that could not be read.
    public string? Error { get; init; }

    // The arguments after the exe's name. A value is the next argument when it does not start with '-'.
    public static CommandLine Parse(ReadOnlySpan<string> args)
    {
        var action = CommandAction.Run;
        bool log = false;
        string? logPath = null, profile = null, error = null;
        for (int i = 0; i < args.Length && error is null; i++)
        {
            string a = args[i];
            bool hasValue = i + 1 < args.Length && !args[i + 1].StartsWith('-');
            switch (a)
            {
                case "--settings":
                    action = CommandAction.OpenSettings;
                    break;
                case "--exit":
                    action = CommandAction.Exit;
                    break;
                case "--help" or "-h" or "/?":
                    action = CommandAction.Help;
                    break;
                case "--log":
                    log = true;
                    if (hasValue)
                        logPath = args[++i];
                    break;
                case "--profile" when hasValue && IsProfileName(args[i + 1]):
                    profile = args[++i];
                    break;
                default:
                    error = a;
                    break;
            }
        }
        return new() { Action = action, Log = log, LogPath = logPath, Profile = profile, Error = error };
    }

    // A profile names a registry key, a mutex and a folder, so it keeps to ASCII letters, digits, '-' and '_'.
    static bool IsProfileName(string name)
    {
        if (name.Length is 0 or > 32)
            return false;
        foreach (char c in name)
            if (!char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_')
                return false;
        return true;
    }
}
