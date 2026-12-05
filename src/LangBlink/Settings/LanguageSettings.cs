namespace LangBlink.Settings;

internal static class FlagChoice
{
    public const int Auto = 0, None = 1, Other = 2;
}

// One language's own look, kept under Languages\<tag> by the tag, not the layout, so adding a layout moves nothing and
// the settings survive a move to another PC. Every field has one row in Schema.LanguageRows.
internal sealed class LanguageSettings(string tag)
{
    public string Tag => tag;

    // 0xRRGGBB, -1 for the language's automatic colour.
    public int Colour = -1;
    // Shown in place of the code, as БГ; empty for the code.
    public string Text = "";
    public int Flag = FlagChoice.Auto;
    // Two capital letters, for FlagChoice.Other.
    public string FlagCountry = "";
    public int Hide;

    public LanguageSettings Copy() => (LanguageSettings)MemberwiseClone();

    // A registry key name ignores case, so the tag does too.
    public static LanguageSettings? Find(LanguageSettings[] languages, string tag)
    {
        foreach (LanguageSettings language in languages)
            if (string.Equals(language.Tag, tag, StringComparison.OrdinalIgnoreCase))
                return language;
        return null;
    }

    // Letters, digits and hyphens, at most a locale name's 85 characters: a subkey of another shape is not the app's.
    public static bool IsTag(string name)
    {
        if (name.Length is 0 or > 85)
            return false;
        foreach (char c in name)
            if (!char.IsAsciiLetterOrDigit(c) && c != '-')
                return false;
        return true;
    }
}
