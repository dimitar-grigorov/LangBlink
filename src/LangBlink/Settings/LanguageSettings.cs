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

    // 0xRRGGBB, -1 for the language's automatic color.
    public int Color = -1;
    // Shown in place of the code, as БГ; empty for the code.
    public string Text = "";
    public int Flag = FlagChoice.Auto;
    // Two capital letters, for FlagChoice.Other.
    public string FlagCountry = "";
    public int Hide;

    public LanguageSettings Copy() => (LanguageSettings)MemberwiseClone();

    public bool IsDefault()
    {
        foreach (LanguageRow row in Schema.LanguageRows)
            if (!row.IsDefault(this))
                return false;
        return true;
    }

    // A copy of the settings with one language changed and clamped; a language left with only defaults drops out,
    // the others stay sorted by tag.
    public static Settings With(Settings current, string tag, Action<LanguageSettings> edit)
    {
        Settings next = current.Copy();
        LanguageSettings language = next.Language(tag) ?? new LanguageSettings(tag);
        edit(language);
        foreach (LanguageRow row in Schema.LanguageRows)
            row.Fix(language);
        var list = new List<LanguageSettings>();
        bool placed = language.IsDefault();
        foreach (LanguageSettings other in next.Languages)
        {
            if (other == language)
                continue;
            if (!placed && string.Compare(tag, other.Tag, StringComparison.OrdinalIgnoreCase) < 0)
            {
                list.Add(language);
                placed = true;
            }
            list.Add(other);
        }
        if (!placed)
            list.Add(language);
        next.Languages = [.. list];
        return next;
    }

    // "Reset this language".
    public static Settings Without(Settings current, string tag)
    {
        Settings next = current.Copy();
        var list = new List<LanguageSettings>();
        foreach (LanguageSettings language in next.Languages)
            if (!string.Equals(language.Tag, tag, StringComparison.OrdinalIgnoreCase))
                list.Add(language);
        next.Languages = [.. list];
        return next;
    }

    // "Reset all languages": every language back to its defaults, the other settings kept.
    public static Settings WithoutAny(Settings current)
    {
        Settings next = current.Copy();
        next.Languages = [];
        return next;
    }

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
