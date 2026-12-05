using LangBlink.Platform;

namespace LangBlink.Settings;

// The settings in one key under HKCU, a language's in Languages\<tag>, a layout's in Languages\<tag>\Layouts\<KLID>.
// Only values off their default are stored, so a later version's new default reaches everyone who never set it.
internal sealed class SettingsStore(string key)
{
    // HKCU\Software\LangBlink, or HKCU\Software\LangBlink.<profile> under a profile.
    public static SettingsStore ForApp(string appName) => new(@"Software\" + appName);

    public string Key => key;

    // Records that are not settings, such as the time of the last update check.
    public string StateKey => key + @"\State";
    public Registry State => new(StateKey);

    // The values as they were before the last migration.
    public string BackupKey => key + @"\Backup";

    // A value of the wrong type reads as missing and keeps the default.
    public Settings Load(List<string>? notes = null)
    {
        Migrate(notes);
        var values = new Registry(key);
        var settings = new Settings();
        foreach (SettingRow row in Schema.Rows)
            if (row.Stored && values.TryRead(row.Name, out uint value))
                row.Field(settings) = (int)Math.Min(value, int.MaxValue);
        settings.Languages = LoadLanguages(new RegistryBag(values).Child(Schema.LanguagesKey));
        Schema.Clamp(settings);
        return settings;
    }

    // Values of other versions stay.
    public bool Save(Settings settings)
    {
        // an older version's values are upgraded first, or the stamp would cover values no step has seen
        Migrate(null);
        var values = new Registry(key);
        bool ok = true;
        foreach (SettingRow row in Schema.Rows)
        {
            if (!row.Stored)
                continue;
            int value = row.Fix(row.Field(settings));
            ok &= value == row.Default ? values.Delete(row.Name) : values.Write(row.Name, (uint)value);
        }
        ok &= SaveLanguages(new RegistryBag(values).Child(Schema.LanguagesKey), settings.Languages);
        if (!ok)
            Log.Line("settings: some values were not saved");
        return ok;
    }

    // A subkey that is not shaped like a tag is not the app's and stays out.
    public static LanguageSettings[] LoadLanguages(ISettingsBag languages)
    {
        var loaded = new List<LanguageSettings>();
        foreach (string tag in languages.ChildNames())
        {
            if (!LanguageSettings.IsTag(tag))
                continue;
            var language = new LanguageSettings(tag);
            ISettingsBag values = languages.Child(tag);
            foreach (LanguageRow row in Schema.LanguageRows)
                row.Read(values, language);
            language.Layouts = LoadLayouts(values.Child(Schema.LayoutsKey));
            loaded.Add(language);
        }
        return [.. loaded];
    }

    // A subkey that is not shaped like a KLID stays out, as a language's.
    static LayoutSettings[] LoadLayouts(ISettingsBag layouts)
    {
        var loaded = new List<LayoutSettings>();
        foreach (string klid in layouts.ChildNames())
        {
            if (!LayoutSettings.IsKlid(klid))
                continue;
            var layout = new LayoutSettings(klid);
            ISettingsBag values = layouts.Child(klid);
            foreach (LayoutRow row in Schema.LayoutRows)
                row.Read(values, layout);
            loaded.Add(layout);
        }
        return [.. loaded];
    }

    // A language gone from the list was reset; its key goes unless it keeps a newer version's value.
    public static bool SaveLanguages(ISettingsBag languages, LanguageSettings[] list)
    {
        bool ok = true;
        foreach (string tag in languages.ChildNames())
            if (LanguageSettings.IsTag(tag) && LanguageSettings.Find(list, tag) is null)
                ok &= SaveLanguage(languages, new LanguageSettings(tag));
        foreach (LanguageSettings language in list)
            if (LanguageSettings.IsTag(language.Tag))
                ok &= SaveLanguage(languages, language);
        return ok;
    }

    static bool SaveLanguage(ISettingsBag languages, LanguageSettings language)
    {
        LanguageSettings fixedCopy = language.Copy();
        fixedCopy.Fix();
        ISettingsBag values = languages.Child(language.Tag);
        bool ok = true;
        foreach (LanguageRow row in Schema.LanguageRows)
            ok &= row.Write(values, fixedCopy);
        ok &= SaveLayouts(values, fixedCopy.Layouts);
        if (values.Names().Length == 0 && values.ChildNames().Length == 0)
            ok &= languages.DeleteChild(language.Tag);
        return ok;
    }

    // As the languages: a stored layout gone from the list was reset, and an empty key goes, Layouts too.
    static bool SaveLayouts(ISettingsBag language, LayoutSettings[] list)
    {
        if (list.Length == 0 && Array.IndexOf(language.ChildNames(), Schema.LayoutsKey) < 0)
            return true;
        ISettingsBag layouts = language.Child(Schema.LayoutsKey);
        bool ok = true;
        foreach (string klid in layouts.ChildNames())
            if (LayoutSettings.IsKlid(klid) && Find(list, klid) is null)
                ok &= SaveLayout(layouts, new LayoutSettings(klid));
        foreach (LayoutSettings layout in list)
            if (LayoutSettings.IsKlid(layout.Klid))
                ok &= SaveLayout(layouts, layout);
        if (layouts.Names().Length == 0 && layouts.ChildNames().Length == 0)
            ok &= language.DeleteChild(Schema.LayoutsKey);
        return ok;
    }

    static bool SaveLayout(ISettingsBag layouts, LayoutSettings layout)
    {
        ISettingsBag values = layouts.Child(layout.Klid);
        bool ok = true;
        foreach (LayoutRow row in Schema.LayoutRows)
            ok &= row.Write(values, layout);
        if (values.Names().Length == 0 && values.ChildNames().Length == 0)
            ok &= layouts.DeleteChild(layout.Klid);
        return ok;
    }

    static LayoutSettings? Find(LayoutSettings[] list, string klid)
    {
        foreach (LayoutSettings layout in list)
            if (string.Equals(layout.Klid, klid, StringComparison.OrdinalIgnoreCase))
                return layout;
        return null;
    }

    void Migrate(List<string>? notes) =>
        Migrations.Run(new RegistryBag(new Registry(key)), new RegistryBag(new Registry(BackupKey)), Migrations.Steps,
            notes);
}
