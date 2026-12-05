namespace LangBlink.Layouts;

// A keyboard layout as the user sees it, read once per layout by LayoutNames.
internal sealed class InputLayout(nint hkl, string code, string country, string tag, string languageName,
    string layoutName, string klid = "")
{
    // As Windows hands it out: the language id in the low word, the layout in the high one, sign-extended on x64.
    public nint Hkl => hkl;

    public ushort LanguageId => (ushort)hkl;

    // ISO 639 in capitals: EN, BG, HAW where there is no two-letter code; the language id in hex when Windows has none.
    public string Code => code;

    // ISO 3166 of the language's locale: US for en-US, a number such as 419 for a region; empty when there is none.
    public string Country => country;

    // The locale name, bg-BG, which keys the language's own settings; lcid-0402 when Windows has no name for it.
    public string Tag => tag;

    // "Bulgarian (Bulgaria)" in the language of the Windows interface; empty when Windows has none.
    public string LanguageName => languageName;

    // "Bulgarian (Phonetic Traditional)" from the layout's registry entry; empty when it has none.
    public string LayoutName => layoutName;

    // Its key under Keyboard Layouts, 00040402, which keys its settings; empty for a language not installed.
    public string Klid => klid;
}

internal enum ChangeReason
{
    // The user switched the layout in the window in front.
    Switched,
    // Another window with another layout came to the front.
    WindowChanged,
    // The settings window shows what a change would look like.
    Preview,
}

// Not a C# record: its generated members would box the enum, about 69 KB of NativeAOT exe.
internal sealed class LayoutChange(InputLayout previous, InputLayout current, ChangeReason reason)
{
    public InputLayout Previous => previous;
    public InputLayout Current => current;
    public ChangeReason Reason => reason;

    // For the log; a switch, since formatting the enum itself would box it.
    public string ReasonText => reason switch
    {
        ChangeReason.Switched => "switched",
        ChangeReason.WindowChanged => "window changed",
        _ => "preview",
    };
}
