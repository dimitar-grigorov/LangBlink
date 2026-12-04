using LangBlink.Platform;
using LangBlink.Settings;
using Microsoft.Win32;

namespace LangBlink.Tests;

// On a scratch key of its own, never the user's settings or the test profile's.
public sealed class SettingsStoreTests : IDisposable
{
    const string Version = Migrations.VersionName;

    readonly ScratchKey scratch = new("SettingsStore");
    readonly SettingsStore store;

    public SettingsStoreTests() => store = new(scratch.Path);

    public void Dispose() => scratch.Dispose();

    [Fact]
    public void AMissingKeyGivesTheDefaultsAndIsStamped()
    {
        Assert.Equal("defaults", Schema.Describe(store.Load()));
        Assert.Equal([Version], scratch.Names());
        Assert.Equal(Migrations.Steps.Length, scratch.Value(Version));
        Assert.False(scratch.Exists("Backup"));
    }

    [Fact]
    public void StoredValuesLoadOverTheDefaults()
    {
        using (RegistryKey key = scratch.Open())
        {
            key.SetValue("Opacity", 25, RegistryValueKind.DWord);
            key.SetValue("Theme", ThemeChoice.Light, RegistryValueKind.DWord);
            key.SetValue("ShowOnWindowChange", 0, RegistryValueKind.DWord);
        }
        Settings.Settings s = store.Load();
        Assert.Equal(25, s.Opacity);
        Assert.Equal(ThemeChoice.Light, s.Theme);
        Assert.Equal(0, s.ShowOnWindowChange);
        Assert.Equal("Theme=1 Opacity=25 ShowOnWindowChange=0", Schema.Describe(s));
    }

    [Fact]
    public void LoadedValuesAreClampedAndBadOnesIgnored()
    {
        using (RegistryKey key = scratch.Open())
        {
            key.SetValue("Opacity", 500, RegistryValueKind.DWord);
            key.SetValue("DurationMs", 1, RegistryValueKind.DWord);
            // past the largest int
            key.SetValue("FadeOutMs", unchecked((int)0xFFFFFFFF), RegistryValueKind.DWord);
            // the wrong type: the default stays
            key.SetValue("TextSize", "40");
            key.SetValue("Indicator", IndicatorChoice.CaretOnly, RegistryValueKind.DWord);
        }
        Settings.Settings s = store.Load();
        Assert.Equal(100, s.Opacity);
        Assert.Equal(200, s.DurationMs);
        Assert.Equal(2000, s.FadeOutMs);
        Assert.Equal(18, s.TextSize);
        Assert.Equal(IndicatorChoice.Centre, s.Indicator);
    }

    [Fact]
    public void OnlyValuesThatDifferFromTheDefaultsAreWritten()
    {
        // Start with Windows is not stored here
        var s = new Settings.Settings { Opacity = 25, DurationMs = 2000, Autostart = 1 };
        Assert.True(store.Save(s));
        Assert.Equal(["DurationMs", "Opacity", Version], scratch.Names());
        Assert.Equal(25, scratch.Value("Opacity"));
        Settings.Settings loaded = store.Load();
        Assert.Equal(25, loaded.Opacity);
        Assert.Equal(2000, loaded.DurationMs);
        Assert.Equal(0, loaded.Autostart);

        // back to the default removes the value, so a later default applies
        s.DurationMs = new Settings.Settings().DurationMs;
        Assert.True(store.Save(s));
        Assert.Equal(["Opacity", Version], scratch.Names());

        Assert.True(store.Save(new()));
        Assert.Equal([Version], scratch.Names());
    }

    [Fact]
    public void SaveWritesValuesWithinTheirLimits()
    {
        var s = new Settings.Settings { Opacity = 500, PositionX = -5 };
        Assert.True(store.Save(s));
        Assert.Equal(100, scratch.Value("Opacity"));
        Assert.Equal(0, scratch.Value("PositionX"));
        // the caller's object is not touched
        Assert.Equal(500, s.Opacity);
    }

    [Fact]
    public void ValuesOfOtherVersionsAreKept()
    {
        using (RegistryKey key = scratch.Open())
        {
            key.SetValue(Version, 9, RegistryValueKind.DWord);
            key.SetValue("FromTheFuture", 7, RegistryValueKind.DWord);
            key.SetValue("Opacity", 25, RegistryValueKind.DWord);
        }
        Settings.Settings s = store.Load();
        Assert.Equal(25, s.Opacity);
        s.Opacity = 30;
        Assert.True(store.Save(s));
        // a newer stamp is not lowered
        Assert.Equal(9, scratch.Value(Version));
        Assert.Equal(7, scratch.Value("FromTheFuture"));
        Assert.Equal(30, scratch.Value("Opacity"));
        Assert.False(scratch.Exists("Backup"));
    }

    [Fact]
    public void ValuesSetByHandWithoutAStampAreReadAndStamped()
    {
        using (RegistryKey key = scratch.Open())
            key.SetValue("Opacity", 25, RegistryValueKind.DWord);
        Assert.Equal(25, store.Load().Opacity);
        Assert.Equal(["Opacity", Version], scratch.Names());
        Assert.Equal(1, scratch.Value(Version));
    }

    [Fact]
    public void StateLivesInItsOwnSubkey()
    {
        Assert.Equal(scratch.Path + @"\State", store.StateKey);
        Assert.True(store.State.Write("Counter", 3));
        Assert.Equal(3, scratch.Value("Counter", "State"));
        Assert.True(store.State.TryRead("Counter", out uint value));
        Assert.Equal(3u, value);
        // a record there is not a setting: the key above still counts as fresh
        store.Load();
        Assert.Equal([Version], scratch.Names());
        Assert.True(store.Save(new() { Opacity = 25 }));
        Assert.Equal(["Counter"], scratch.Names("State"));
    }

    [Fact]
    public void AProfileHasItsOwnKey()
    {
        Assert.Equal(@"Software\LangBlink", SettingsStore.ForApp(Paths.AppName(null)).Key);
        SettingsStore test = SettingsStore.ForApp(Paths.AppName("test"));
        Assert.Equal(@"Software\LangBlink.test", test.Key);
        Assert.Equal(@"Software\LangBlink.test\State", test.StateKey);
        Assert.Equal(@"Software\LangBlink.test\Backup", test.BackupKey);
    }

    // Made-up steps on the registry itself: the bag, the stamp and the backup subkey.
    [Fact]
    public void AMigrationOnTheRegistryStampsAndBacksUp()
    {
        using (RegistryKey key = scratch.Open())
        {
            key.SetValue(Version, 1, RegistryValueKind.DWord);
            key.SetValue("HoldS", 2, RegistryValueKind.DWord);
            key.SetValue("Gone", 1, RegistryValueKind.DWord);
            key.SetValue("Text", "not a setting");
        }
        var values = new RegistryBag(new Platform.Registry(scratch.Path));
        var backup = new RegistryBag(new Platform.Registry(store.BackupKey));
        Assert.Equal(["Gone", "HoldS", Version, "Text"], values.Names().Order(StringComparer.Ordinal));
        MigrationStep[] steps =
        [
            MigrationStep.None(), MigrationStep.Convert("HoldS", "HoldMs", s => s * 1000), MigrationStep.Remove("Gone"),
        ];
        Migrations.Run(values, backup, steps);
        Assert.Equal(["HoldMs", Version, "Text"], scratch.Names());
        Assert.Equal(2000, scratch.Value("HoldMs"));
        Assert.Equal(3, scratch.Value(Version));
        Assert.Equal(["Gone", "HoldS", Version], scratch.Names("Backup"));
        Assert.Equal(1, scratch.Value(Version, "Backup"));
        Assert.Equal(2, scratch.Value("HoldS", "Backup"));
    }
}
