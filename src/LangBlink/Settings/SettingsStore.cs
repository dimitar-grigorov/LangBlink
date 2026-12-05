using LangBlink.Platform;

namespace LangBlink.Settings;

// The settings in one key under HKEY_CURRENT_USER, each language's in Languages\<tag> below it. Only values that differ
// from the defaults are stored, so a default changed by a later version reaches everyone who never set that value.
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
            loaded.Add(language);
        }
        return [.. loaded];
    }

    // A stored language that is gone from the list was reset. A key left without values goes; one that keeps a value
    // of a newer version stays.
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
        ISettingsBag values = languages.Child(language.Tag);
        bool ok = true;
        foreach (LanguageRow row in Schema.LanguageRows)
        {
            row.Fix(fixedCopy);
            ok &= row.Write(values, fixedCopy);
        }
        if (values.Names().Length == 0 && values.ChildNames().Length == 0)
            ok &= languages.DeleteChild(language.Tag);
        return ok;
    }

    void Migrate(List<string>? notes) =>
        Migrations.Run(new RegistryBag(new Registry(key)), new RegistryBag(new Registry(BackupKey)), Migrations.Steps,
            notes);
}
