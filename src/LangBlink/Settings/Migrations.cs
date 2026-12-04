using LangBlink.Platform;

namespace LangBlink.Settings;

// The stored values by name, as a migration step sees them: the registry key, or a dictionary in a test.
internal interface ISettingsBag
{
    bool TryRead(string name, out uint value);
    void Write(string name, uint value);
    void Delete(string name);
    string[] Names();
}

// Upgrades the stored values by one version. Data where it can be, so that a step reads as what it does; safe to
// run twice, since a crash can come between a step and its stamp.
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

    // Runs the steps after the stamped version, stamping after each, and adds their notes. Values without a stamp
    // are version 1, as set by hand; no values at all are stamped with the current version. A newer stamp is left
    // alone. Before the first step the values are copied to backup, one generation.
    public static void Run(ISettingsBag values, ISettingsBag backup, ReadOnlySpan<MigrationStep> steps,
        List<string>? notes = null)
    {
        uint current = (uint)steps.Length;
        if (!values.TryRead(VersionName, out uint stored))
        {
            if (values.Names().Length == 0)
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

    static void Copy(ISettingsBag values, ISettingsBag backup, uint version)
    {
        foreach (string name in backup.Names())
            backup.Delete(name);
        foreach (string name in values.Names())
            if (values.TryRead(name, out uint value))
                backup.Write(name, value);
        backup.Write(VersionName, version);
        // last, so a copy that was cut short is made again
        backup.Write(PendingName, 1);
    }
}

// A registry key as a bag of DWORD values; a value of another type reads as missing.
internal sealed class RegistryBag(Registry key) : ISettingsBag
{
    public bool TryRead(string name, out uint value) => key.TryRead(name, out value);
    public void Write(string name, uint value) => key.Write(name, value);
    public void Delete(string name) => key.Delete(name);
    public string[] Names() => key.ValueNames();
}
