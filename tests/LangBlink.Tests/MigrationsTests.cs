using LangBlink.Settings;

namespace LangBlink.Tests;

// Made-up steps on bags in memory; the real list is at the end.
public class MigrationsTests
{
    const string Version = Migrations.VersionName, Pending = Migrations.PendingName;

    readonly MemoryBag values = new(), backup = new();
    readonly int[] runs = new int[5];

    // Version 2 renames, 3 converts seconds to milliseconds under a new name, 4 removes.
    MigrationStep[] Steps() =>
    [
        MigrationStep.None(),
        MigrationStep.Rename("Old", "New", "renamed"),
        MigrationStep.Convert("HoldS", "HoldMs", s => s * 1000),
        MigrationStep.Remove("Gone", "removed"),
    ];

    MigrationStep Counted(int version) => MigrationStep.Custom(_ => runs[version]++);

    [Fact]
    public void RenameMovesTheValue()
    {
        values["Old"] = 4;
        values["Other"] = 1;
        var step = MigrationStep.Rename("Old", "New");
        step.Run(values);
        Assert.Equal(new Dictionary<string, uint> { ["New"] = 4, ["Other"] = 1 }, values.Values);
        step.Run(values);
        Assert.Equal(new Dictionary<string, uint> { ["New"] = 4, ["Other"] = 1 }, values.Values);
    }

    [Fact]
    public void RenameOfAMissingValueKeepsWhatIsThere()
    {
        values["New"] = 7;
        MigrationStep.Rename("Old", "New").Run(values);
        Assert.Equal(new Dictionary<string, uint> { ["New"] = 7 }, values.Values);
    }

    [Fact]
    public void ConvertWritesTheNewUnitUnderTheNewName()
    {
        values["HoldS"] = 2;
        var step = MigrationStep.Convert("HoldS", "HoldMs", s => s * 1000);
        step.Run(values);
        Assert.Equal(new Dictionary<string, uint> { ["HoldMs"] = 2000 }, values.Values);
        // a second run must not convert the converted value
        step.Run(values);
        Assert.Equal(new Dictionary<string, uint> { ["HoldMs"] = 2000 }, values.Values);
    }

    [Fact]
    public void ConvertRepeatedAfterACrashBeforeTheOldValueWentGivesTheSame()
    {
        values["HoldS"] = 2;
        values["HoldMs"] = 2000;
        MigrationStep.Convert("HoldS", "HoldMs", s => s * 1000).Run(values);
        Assert.Equal(new Dictionary<string, uint> { ["HoldMs"] = 2000 }, values.Values);
    }

    [Fact]
    public void RemoveDeletesTheValue()
    {
        values["Gone"] = 1;
        values["Stays"] = 2;
        var step = MigrationStep.Remove("Gone");
        step.Run(values);
        step.Run(values);
        Assert.Equal(new Dictionary<string, uint> { ["Stays"] = 2 }, values.Values);
    }

    [Fact]
    public void AFreshKeyIsStampedWithoutSteps()
    {
        Migrations.Run(values, backup, [MigrationStep.None(), Counted(2), Counted(3)]);
        Assert.Equal(new Dictionary<string, uint> { [Version] = 3 }, values.Values);
        Assert.Equal([0, 0, 0, 0, 0], runs);
        Assert.Empty(backup.Values);
    }

    [Fact]
    public void ValuesWithoutAStampAreVersionOne()
    {
        values["Old"] = 4;
        Migrations.Run(values, backup, [MigrationStep.None(), Counted(2), Counted(3)]);
        Assert.Equal([0, 0, 1, 1, 0], runs);
        Assert.Equal(new Dictionary<string, uint> { ["Old"] = 4, [Version] = 3 }, values.Values);

        var alone = new MemoryBag { ["Opacity"] = 25 };
        Migrations.Run(alone, backup, [MigrationStep.None()]);
        Assert.Equal(new Dictionary<string, uint> { ["Opacity"] = 25, [Version] = 1 }, alone.Values);
    }

    [Fact]
    public void PendingStepsRunInOrderAndStamp()
    {
        values[Version] = 1;
        values["Old"] = 4;
        values["HoldS"] = 2;
        values["Gone"] = 1;
        values["Opacity"] = 25;
        var notes = new List<string>();
        Migrations.Run(values, backup, Steps(), notes);
        Assert.Equal(new Dictionary<string, uint> { [Version] = 4, ["New"] = 4, ["HoldMs"] = 2000, ["Opacity"] = 25 },
            values.Values);
        Assert.Equal(["renamed", "removed"], notes);
    }

    [Fact]
    public void OnlyTheStepsAfterTheStampRun()
    {
        values[Version] = 3;
        values["Old"] = 4;
        values["Gone"] = 1;
        var notes = new List<string>();
        Migrations.Run(values, backup, Steps(), notes);
        // the rename belongs to version 2, which the stamp says is done
        Assert.Equal(new Dictionary<string, uint> { [Version] = 4, ["Old"] = 4 }, values.Values);
        Assert.Equal(["removed"], notes);

        notes.Clear();
        Migrations.Run(values, backup, Steps(), notes);
        Assert.Empty(notes);
    }

    [Fact]
    public void AStepIsNotRepeatedAfterACrash()
    {
        values[Version] = 1;
        values["Opacity"] = 25;
        bool crash = true;
        MigrationStep[] steps =
        [
            MigrationStep.None(),
            Counted(2),
            MigrationStep.Custom(bag =>
            {
                runs[3]++;
                bag.Write("Half", 1);
                if (crash)
                    throw new InvalidOperationException("crash");
            }),
            Counted(4),
        ];
        Assert.Throws<InvalidOperationException>(() => Migrations.Run(values, backup, steps));
        Assert.Equal(2u, values[Version]);
        Assert.Equal([0, 0, 1, 1, 0], runs);

        crash = false;
        Migrations.Run(values, backup, steps);
        Assert.Equal(4u, values[Version]);
        Assert.Equal([0, 0, 1, 2, 1], runs);
        // the backup is from before the first step, not from the restart
        Assert.Equal(new Dictionary<string, uint> { [Version] = 1, ["Opacity"] = 25 }, backup.Values);
    }

    [Fact]
    public void ANewerStampIsLeftAlone()
    {
        values[Version] = 9;
        values["Old"] = 4;
        values["FromTheFuture"] = 7;
        var notes = new List<string>();
        Migrations.Run(values, backup, Steps(), notes);
        Assert.Equal(new Dictionary<string, uint> { [Version] = 9, ["Old"] = 4, ["FromTheFuture"] = 7 }, values.Values);
        Assert.Empty(notes);
        Assert.Empty(backup.Values);
    }

    [Fact]
    public void TheBackupIsWrittenOnceBeforeTheFirstStep()
    {
        values[Version] = 1;
        values["Old"] = 4;
        values["Gone"] = 1;
        backup["Stale"] = 3;
        int copies = 0;
        backup.BeforeWrite = name => copies += name == Pending ? 1 : 0;
        MigrationStep[] steps = Steps();
        // the backup must be complete when the first step starts
        steps[1] = MigrationStep.Custom(_ =>
            Assert.Equal(new Dictionary<string, uint> { [Version] = 1, ["Old"] = 4, ["Gone"] = 1, [Pending] = 1 },
                backup.Values));
        Migrations.Run(values, backup, steps);
        Assert.Equal(1, copies);
        Assert.Equal(new Dictionary<string, uint> { [Version] = 1, ["Old"] = 4, ["Gone"] = 1 }, backup.Values);

        // nothing pending: no new backup
        Migrations.Run(values, backup, steps);
        Assert.Equal(1, copies);
    }

    [Fact]
    public void ALaterMigrationReplacesTheBackup()
    {
        values[Version] = 1;
        values["Old"] = 4;
        Migrations.Run(values, backup, Steps()[..2]);
        Assert.Equal(new Dictionary<string, uint> { [Version] = 1, ["Old"] = 4 }, backup.Values);
        Migrations.Run(values, backup, Steps());
        Assert.Equal(new Dictionary<string, uint> { [Version] = 2, ["New"] = 4 }, backup.Values);
    }

    [Fact]
    public void ABackupCutShortIsMadeAgain()
    {
        values[Version] = 1;
        values["Old"] = 4;
        // copied values but no pending mark: the copy did not finish
        backup["Half"] = 1;
        Migrations.Run(values, backup, Steps());
        Assert.Equal(new Dictionary<string, uint> { [Version] = 1, ["Old"] = 4 }, backup.Values);
    }

    MemoryBag Language(string tag) => (MemoryBag)values.Child(Schema.LanguagesKey).Child(tag);

    [Fact]
    public void ALanguageStepRunsInEachLanguagesKeyUnderTheOneStamp()
    {
        values[Version] = 1;
        values["Opacity"] = 25;
        Language("bg-BG").Write("Hidden", 1);
        Language("bg-BG").WriteText("Text", "БГ");
        Language("ru-RU").Write("Hidden", 0);
        var notes = new List<string>();
        Migrations.Run(values, backup,
            [MigrationStep.None(), MigrationStep.EachLanguage(MigrationStep.Rename("Hidden", "Hide", "renamed"))], notes);
        Assert.Equal(new Dictionary<string, uint> { ["Hide"] = 1 }, Language("bg-BG").Values);
        Assert.Equal(new Dictionary<string, string> { ["Text"] = "БГ" }, Language("bg-BG").Texts);
        Assert.Equal(new Dictionary<string, uint> { ["Hide"] = 0 }, Language("ru-RU").Values);
        Assert.Equal(new Dictionary<string, uint> { [Version] = 2, ["Opacity"] = 25 }, values.Values);
        Assert.Equal(["renamed"], notes);
    }

    [Fact]
    public void ALanguageStepLeavesASubkeyThatIsNoTagAlone()
    {
        values[Version] = 1;
        Language("bg-BG").Write("Hidden", 1);
        Language("not a tag").Write("Hidden", 1);
        Migrations.Run(values, backup, [MigrationStep.None(), MigrationStep.EachLanguage(MigrationStep.Remove("Hidden"))]);
        Assert.Empty(Language("bg-BG").Values);
        Assert.Equal(new Dictionary<string, uint> { ["Hidden"] = 1 }, Language("not a tag").Values);
    }

    [Fact]
    public void LanguagesWithoutAStampAreVersionOne()
    {
        Language("bg-BG").Write("Hidden", 1);
        Migrations.Run(values, backup,
            [MigrationStep.None(), MigrationStep.EachLanguage(MigrationStep.Rename("Hidden", "Hide"))]);
        Assert.Equal(new Dictionary<string, uint> { ["Hide"] = 1 }, Language("bg-BG").Values);
        Assert.Equal(2u, values[Version]);
    }

    [Fact]
    public void TheBackupHoldsTheLanguagesToo()
    {
        values[Version] = 1;
        Language("bg-BG").Write("Hidden", 1);
        Language("bg-BG").WriteText("Text", "БГ");
        // a stale copy of a language goes with the old backup
        ((MemoryBag)backup.Child(Schema.LanguagesKey).Child("de-DE")).Write("Hide", 1);
        Migrations.Run(values, backup, [MigrationStep.None(), MigrationStep.EachLanguage(MigrationStep.Remove("Hidden"))]);
        MemoryBag languages = backup.Children[Schema.LanguagesKey];
        Assert.Equal(["bg-BG"], languages.ChildNames());
        Assert.Equal(new Dictionary<string, uint> { ["Hidden"] = 1 }, languages.Children["bg-BG"].Values);
        Assert.Equal(new Dictionary<string, string> { ["Text"] = "БГ" }, languages.Children["bg-BG"].Texts);
        Assert.Empty(Language("bg-BG").Values);
    }
}
