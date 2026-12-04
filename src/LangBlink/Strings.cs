namespace LangBlink;

// Every text the user sees.
internal static class Strings
{
    // The caption of message boxes, and the tray icon's tooltip until it names the language.
    public const string Title = "LangBlink";

    public const string MenuExit = "Exit";

    // --profile, --simulate, --every, --count and --dump are left out on purpose: they are for tests.
    public const string Usage =
        "LangBlink shows the keyboard language for a moment when it changes.\n\n" +
        "LangBlink.exe [--settings | --exit] [--log [file]]\n\n" +
        "--settings\tOpen the settings, starting LangBlink if needed\n" +
        "--exit\t\tClose the running LangBlink\n" +
        "--log [file]\tWrite a diagnostic log, by default to\n" +
        "\t\t%LOCALAPPDATA%\\LangBlink\\LangBlink.log";

    public static string UnknownArgument(string argument) => $"Unknown argument: {argument}\n\n{Usage}";

    // The tray icon's tooltip: the language, then the layout when its name says more, as the Windows indicator does.
    public static string Tooltip(string code, string language, string layout)
    {
        string text = $"{Title}: {(language.Length > 0 ? language : code)}";
        return layout.Length > 0 && layout != language ? $"{text}\n{layout}" : text;
    }
}
