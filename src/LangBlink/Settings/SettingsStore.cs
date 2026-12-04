using LangBlink.Platform;

namespace LangBlink.Settings;

// The settings in one key under HKEY_CURRENT_USER. Only values that differ from the defaults are stored, so a
// default changed by a later version reaches everyone who never set that value.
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

    // Stored values over the defaults, clamped, after migrating what an older version stored; notes collects what
    // to tell the user. A value of the wrong type reads as missing and keeps the default.
    public Settings Load(List<string>? notes = null)
    {
        Migrate(notes);
        var values = new Registry(key);
        var settings = new Settings();
        foreach (SettingRow row in Schema.Rows)
            if (row.Stored && values.TryRead(row.Name, out uint value))
                row.Field(settings) = (int)Math.Min(value, int.MaxValue);
        Schema.Clamp(settings);
        return settings;
    }

    // Writes what differs from the defaults and removes the rest; values of other versions stay. False when a
    // value could not be written.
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
        if (!ok)
            Log.Line("settings: some values were not saved");
        return ok;
    }

    void Migrate(List<string>? notes) =>
        Migrations.Run(new RegistryBag(new Registry(key)), new RegistryBag(new Registry(BackupKey)), Migrations.Steps,
            notes);
}
