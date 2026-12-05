namespace LangBlink.Settings;

internal static class FlagChoice
{
    public const int Auto = 0, None = 1, Other = 2;
}

// Keyed by the tag, not the layout, so a new layout moves nothing and another PC reads it.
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

    // The layouts with a setting of their own. A property, so the fields stay the schema's.
    public LayoutSettings[] Layouts { get; set; } = [];

    public LanguageSettings Copy()
    {
        var copy = (LanguageSettings)MemberwiseClone();
        copy.Layouts = new LayoutSettings[Layouts.Length];
        for (int i = 0; i < Layouts.Length; i++)
            copy.Layouts[i] = Layouts[i].Copy();
        return copy;
    }

    public bool IsDefault()
    {
        foreach (LanguageRow row in Schema.LanguageRows)
            if (!row.IsDefault(this))
                return false;
        return Layouts.Length == 0;
    }

    // Null when the layout has only defaults; a KLID ignores case, as its registry key does.
    public LayoutSettings? Layout(string klid)
    {
        foreach (LayoutSettings layout in Layouts)
            if (string.Equals(layout.Klid, klid, StringComparison.OrdinalIgnoreCase))
                return layout;
        return null;
    }

    // Clamped, and a layout left with only defaults dropped.
    public void Fix()
    {
        foreach (LanguageRow row in Schema.LanguageRows)
            row.Fix(this);
        var kept = new List<LayoutSettings>();
        foreach (LayoutSettings layout in Layouts)
        {
            foreach (LayoutRow row in Schema.LayoutRows)
                row.Fix(layout);
            if (!layout.IsDefault())
                kept.Add(layout);
        }
        if (kept.Count != Layouts.Length)
            Layouts = [.. kept];
    }

    // A copy of the settings with one layout of a language changed, as With.
    public static Settings WithLayout(Settings current, string tag, string klid, Action<LayoutSettings> edit) =>
        With(current, tag, language =>
        {
            LayoutSettings? layout = language.Layout(klid);
            if (layout is null)
            {
                layout = new LayoutSettings(klid);
                language.Layouts = [.. language.Layouts, layout];
            }
            edit(layout);
        });

    // A copy, clamped; a language left with only defaults drops out, the rest stay sorted by tag.
    public static Settings With(Settings current, string tag, Action<LanguageSettings> edit)
    {
        Settings next = current.Copy();
        LanguageSettings language = next.Language(tag) ?? new LanguageSettings(tag);
        edit(language);
        language.Fix();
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

// Within its language, since one layout can serve two, as US under English and under Bulgarian.
internal sealed class LayoutSettings(string klid)
{
    public string Klid => klid;

    // After the code in place of the automatic short name, as "pho"; empty for that.
    public string Text = "";

    public LayoutSettings Copy() => (LayoutSettings)MemberwiseClone();

    public bool IsDefault()
    {
        foreach (LayoutRow row in Schema.LayoutRows)
            if (!row.IsDefault(this))
                return false;
        return true;
    }

    // Eight hex digits, as Windows names a layout's key: 00040402, E0010411.
    public static bool IsKlid(string name)
    {
        if (name.Length != 8)
            return false;
        foreach (char c in name)
            if (!char.IsAsciiHexDigit(c))
                return false;
        return true;
    }
}
