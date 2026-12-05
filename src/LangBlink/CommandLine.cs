using System.Globalization;
using System.Text;
using AppUpdate;
using static Windows.Win32.PInvoke;

namespace LangBlink;

internal enum CommandAction { Run, OpenSettings, Exit, Help }

// What the command line asks for; Strings.Usage lists what a user needs of it. Not a C# record: its generated members
// box the enum, which pulls 69 KB of enum formatting and reflection metadata into the NativeAOT exe.
internal sealed class CommandLine
{
    public CommandAction Action { get; init; }
    // --autostart: the start at sign-in, which the Run value carries; it shows no welcome and opens no window.
    public bool Autostart { get; init; }
    public bool Log { get; init; }
    // Null for the default place.
    public string? LogPath { get; init; }
    // Null for the user's own settings and instance.
    public string? Profile { get; init; }
    // --simulate: the language ids that scripted readings go through in place of the real layouts; null without it.
    public ushort[]? Simulate { get; init; }
    // The KLID of each of them, as bg-BG:00040402 names it; 0 for the language's own layout. Empty without --simulate.
    public uint[] SimulateKlids { get; init; } = [];
    // --every: the time between scripted changes; 0 for the default.
    public uint EveryMs { get; init; }
    // --count: the number of scripted changes; 0 for one per language.
    public uint Count { get; init; }
    // --dump: the folder that gets each drawn bubble as a BMP file; null without it.
    public string? Dump { get; init; }
    // --restarted: started by an update, which waits for the process it replaces.
    public bool Restarted { get; init; }
    // --update-url: the manifest's URL in place of the release host's, https or this machine; under a profile only.
    public string? UpdateUrl { get; init; }
    // The first argument that could not be read.
    public string? Error { get; init; }

    // The arguments after the exe's name. A value is the next argument when it does not start with '-'.
    public static CommandLine Parse(ReadOnlySpan<string> args)
    {
        var action = CommandAction.Run;
        bool log = false, autostart = false, restarted = false;
        string? logPath = null, profile = null, dump = null, updateUrl = null, error = null;
        ushort[]? simulate = null;
        uint[] klids = [];
        uint every = 0, count = 0;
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
                case "--autostart":
                    autostart = true;
                    break;
                case "--log":
                    log = true;
                    if (hasValue)
                        logPath = args[++i];
                    break;
                case "--profile" when hasValue && IsProfileName(args[i + 1]):
                    profile = args[++i];
                    break;
                case "--simulate" when hasValue && TryLanguages(args[i + 1], out simulate, out klids):
                    i++;
                    break;
                case "--every" when hasValue && uint.TryParse(args[i + 1], out every) && every >= Tuning.ScriptMinEveryMs:
                    i++;
                    break;
                case "--count" when hasValue && uint.TryParse(args[i + 1], out count) && count > 0:
                    i++;
                    break;
                case "--dump" when hasValue:
                    dump = args[++i];
                    break;
                case "--restarted":
                    restarted = true;
                    break;
                case "--update-url" when hasValue && UpdateSource.Url(args[i + 1]) is not null:
                    updateUrl = args[++i];
                    break;
                default:
                    error = a;
                    break;
            }
        }
        // they only shape a simulation
        if (error is null && simulate is null && (every != 0 || count != 0))
            error = every != 0 ? "--every" : "--count";
        // the user's own copy asks only the release host
        if (error is null && updateUrl is not null && profile is null)
            error = "--update-url";
        return new()
        {
            Action = action, Autostart = autostart, Log = log, LogPath = logPath, Profile = profile, Simulate = simulate,
            SimulateKlids = klids, EveryMs = every,
            Count = count, Dump = dump, Restarted = restarted, UpdateUrl = updateUrl, Error = error,
        };
    }

    // What the process an update starts gets of this one's: the profile, the log and the update URL, then --restarted.
    public string RestartArguments()
    {
        var text = new StringBuilder();
        if (Profile is not null)
            text.Append(" --profile ").Append(Quote(Profile));
        if (Log)
        {
            text.Append(" --log");
            if (LogPath is not null)
                text.Append(' ').Append(Quote(LogPath));
        }
        if (UpdateUrl is not null)
            text.Append(" --update-url ").Append(Quote(UpdateUrl));
        return text.Append(" --restarted").ToString();
    }

    // As CommandLineToArgvW reads it back: quoted, with backslashes before a quote doubled.
    internal static string Quote(string argument)
    {
        var text = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in argument)
        {
            if (c == '\\')
            {
                slashes++;
                continue;
            }
            text.Append('\\', c == '"' ? 2 * slashes + 1 : slashes).Append(c);
            slashes = 0;
        }
        return text.Append('\\', 2 * slashes).Append('"').ToString();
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

    // bg-BG,en-US or bg-BG:00040402, each unlike the next and the last unlike the first, so every step is a change.
    static bool TryLanguages(string list, out ushort[]? languages, out uint[] klids)
    {
        languages = null;
        klids = [];
        string[] names = list.Split(',');
        if (names.Length < 2)
            return false;
        var ids = new ushort[names.Length];
        var layouts = new uint[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            string name = names[i];
            int colon = name.IndexOf(':');
            if (colon >= 0)
            {
                string klid = name[(colon + 1)..];
                if (klid.Length != 8 || !uint.TryParse(klid, NumberStyles.AllowHexSpecifier, null, out layouts[i])
                    || layouts[i] == 0)
                    return false;
                name = name[..colon];
            }
            // a name Windows does not know gives one of the custom locale ids
            uint lcid = name.Length == 0 ? 0 : LocaleNameToLCID(name, 0);
            if (lcid is 0 or LOCALE_CUSTOM_DEFAULT or LOCALE_CUSTOM_UNSPECIFIED)
                return false;
            ids[i] = (ushort)lcid;
        }
        for (int i = 0; i < ids.Length; i++)
        {
            int next = (i + 1) % ids.Length;
            if (ids[i] == ids[next] && layouts[i] == layouts[next])
                return false;
        }
        languages = ids;
        klids = layouts;
        return true;
    }
}
