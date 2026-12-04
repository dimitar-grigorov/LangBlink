namespace LangBlink;

// Every text the user sees.
internal static class Strings
{
    // The caption of message boxes, and the tray icon's tooltip until it names the language.
    public const string Title = "LangBlink";

    public const string MenuExit = "Exit";

    // --profile is left out on purpose: it is for tests.
    public const string Usage =
        "LangBlink shows the keyboard language for a moment when it changes.\n\n" +
        "LangBlink.exe [--settings | --exit] [--log [file]]\n\n" +
        "--settings\tOpen the settings, starting LangBlink if needed\n" +
        "--exit\t\tClose the running LangBlink\n" +
        "--log [file]\tWrite a diagnostic log, by default to\n" +
        "\t\t%LOCALAPPDATA%\\LangBlink\\LangBlink.log";

    public static string UnknownArgument(string argument) => $"Unknown argument: {argument}\n\n{Usage}";
}
