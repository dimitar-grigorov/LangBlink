using LangBlink.Platform;

namespace LangBlink.Settings;

// The registry key, or a dictionary in a test. Values are DWORDs unless the method says text (REG_SZ).
internal interface ISettingsBag
{
    bool TryRead(string name, out uint value);
    bool Write(string name, uint value);
    bool TryReadText(string name, out string value);
    bool WriteText(string name, string value);
    // True when the value is gone afterwards.
    bool Delete(string name);
    // Of any type.
    string[] Names();
    // A subkey, made by its first write.
    ISettingsBag Child(string name);
    string[] ChildNames();
    // With everything under it; true when it is gone afterwards.
    bool DeleteChild(string name);
}

// Data where it can be, so a step reads as what it does; safe to run twice, as a crash can come before its stamp.
internal sealed class MigrationStep
{
    string? from, to;
    Func<uint, uint>? convert;
    Action<ISettingsBag>? run;

    // One line for the user, shown once in the "updated from" notice; null for none.
    public string? Note { get; private init; }

    // The first stored layout: nothing to upgrade from.
    public static MigrationStep None() => new();

    public static MigrationStep Rename(string from, string to, string? note = null) =>
        new() { from = from, to = to, Note = note };

    // A new unit or meaning: the converted value goes under a new name.
    public static MigrationStep Convert(string from, string to, Func<uint, uint> convert, string? note = null) =>
        new() { from = from, to = to, convert = convert, Note = note };

    public static MigrationStep Remove(string name, string? note = null) => new() { from = name, Note = note };

    public static MigrationStep Custom(Action<ISettingsBag> run, string? note = null) =>
        new() { run = run, Note = note };

    // A step on each language's values, under the one version stamp of the key above them.
    public static MigrationStep EachLanguage(MigrationStep step) => new()
    {
        run = values =>
        {
            ISettingsBag languages = values.Child(Schema.LanguagesKey);
            foreach (string tag in languages.ChildNames())
                if (LanguageSettings.IsTag(tag))
                    step.Run(languages.Child(tag));
        },
        Note = step.Note,
    };

    public void Run(ISettingsBag values)
    {
        run?.Invoke(values);
        if (from is null)
            return;
        // the new value before the old one goes: a crash between the two repeats the step with the same result
        if (to is not null && values.TryRead(from, out uint value))
            values.Write(to, convert is null ? value : convert(value));
        values.Delete(from);
    }
}

internal static class Migrations
{
    // Stamps the settings key, and in the backup tells which version the copied values had.
    public const string VersionName = "SettingsVersion";

    // In the backup only, while steps are still to run on the values it was copied from.
    public const string PendingName = "MigrationPending";

    // Steps[v - 1] brings the stored values from version v - 1 to v; the current version is the length of the list.
    // Append only: a value name is never reused, so a changed unit, type or meaning is a new name and a step here.
    public static readonly MigrationStep[] Steps =
    [
        MigrationStep.None(), // 1: the first stored layout
    ];

    // Values without a stamp are version 1, as set by hand; no values and no languages get the current version; a
    // newer stamp is left alone. One backup generation, copied before the first step.
    public static void Run(ISettingsBag values, ISettingsBag backup, ReadOnlySpan<MigrationStep> steps,
        List<string>? notes = null)
    {
        uint current = (uint)steps.Length;
        if (!values.TryRead(VersionName, out uint stored))
        {
            if (values.Names().Length == 0 && values.Child(Schema.LanguagesKey).ChildNames().Length == 0)
            {
                values.Write(VersionName, current);
                return;
            }
            stored = 1;
            values.Write(VersionName, stored);
        }
        if (stored >= current)
            return;

        Log.Line($"settings: migrating from version {stored} to {current}");
        // still pending: an earlier run stopped half way, and its backup holds the values from before the first step
        if (!backup.TryRead(PendingName, out _))
            Copy(values, backup, stored);
        for (uint v = stored + 1; v <= current; v++)
        {
            MigrationStep step = steps[(int)v - 1];
            step.Run(values);
            if (step.Note is not null)
                notes?.Add(step.Note);
            values.Write(VersionName, v);
        }
        backup.Delete(PendingName);
    }

    // The key's values and the languages' subkeys; State and the backup itself are not settings.
    static void Copy(ISettingsBag values, ISettingsBag backup, uint version)
    {
        foreach (string name in backup.Names())
            backup.Delete(name);
        backup.DeleteChild(Schema.LanguagesKey);
        CopyValues(values, backup);
        ISettingsBag languages = values.Child(Schema.LanguagesKey), copies = backup.Child(Schema.LanguagesKey);
        foreach (string tag in languages.ChildNames())
            CopyValues(languages.Child(tag), copies.Child(tag));
        backup.Write(VersionName, version);
        // last, so a copy that was cut short is made again
        backup.Write(PendingName, 1);
    }

    static void CopyValues(ISettingsBag from, ISettingsBag to)
    {
        foreach (string name in from.Names())
            if (from.TryRead(name, out uint value))
                to.Write(name, value);
            else if (from.TryReadText(name, out string text))
                to.WriteText(name, text);
    }
}

// A registry key as a bag; a value of another type than asked reads as missing.
internal sealed class RegistryBag(Registry key) : ISettingsBag
{
    public bool TryRead(string name, out uint value) => key.TryRead(name, out value);
    public bool Write(string name, uint value) => key.Write(name, value);
    public bool TryReadText(string name, out string value) => key.TryReadString(name, out value);
    public bool WriteText(string name, string value) => key.WriteString(name, value);
    public bool Delete(string name) => key.Delete(name);
    public string[] Names() => key.ValueNames();
    public ISettingsBag Child(string name) => new RegistryBag(new Registry(key.Key + @"\" + name));
    public string[] ChildNames() => key.SubkeyNames();
    public bool DeleteChild(string name) => new Registry(key.Key + @"\" + name).DeleteTree();
}
