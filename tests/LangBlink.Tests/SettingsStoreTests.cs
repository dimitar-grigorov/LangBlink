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
        Assert.Equal("ShowOnWindowChange=0 Theme=1 Opacity=25", Schema.Describe(s));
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
        Assert.Equal(IndicatorChoice.Center, s.Indicator);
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

    // In memory: the Languages subkey with a subkey per tag.
    [Fact]
    public void LanguagesGoUnderTheirTagWithOnlyWhatDiffers()
    {
        var languages = new MemoryBag();
        LanguageSettings[] list =
        [
            new("bg-BG") { Color = 0x33AA55, Text = "БГ", Flag = FlagChoice.Other, FlagCountry = "EU" },
            new("ru-RU") { Flag = FlagChoice.None },
            // only defaults: no key
            new("de-DE"),
        ];
        Assert.True(SettingsStore.SaveLanguages(languages, list));
        Assert.Equal(["bg-BG", "ru-RU"], languages.ChildNames().Order(StringComparer.Ordinal));
        MemoryBag bulgarian = languages.Children["bg-BG"];
        Assert.Equal(new Dictionary<string, uint> { ["Color"] = 0x33AA55, ["Flag"] = FlagChoice.Other }, bulgarian.Values);
        Assert.Equal(new Dictionary<string, string> { ["Text"] = "БГ", ["FlagCountry"] = "EU" }, bulgarian.Texts);
        Assert.Equal(new Dictionary<string, uint> { ["Flag"] = FlagChoice.None }, languages.Children["ru-RU"].Values);

        LanguageSettings[] loaded = SettingsStore.LoadLanguages(languages);
        Assert.Equal(@"bg-BG\Color=#33AA55 bg-BG\Text=""БГ"" bg-BG\Flag=2 bg-BG\FlagCountry=""EU"" ru-RU\Flag=1",
            Schema.Describe(new Settings.Settings { Languages = loaded }));
    }

    [Fact]
    public void ALanguageBackToItsDefaultsLosesItsKeyUnlessANewerVersionKeepsAValueThere()
    {
        var languages = new MemoryBag();
        Assert.True(SettingsStore.SaveLanguages(languages, [new("bg-BG") { Text = "БГ" }, new("ru-RU") { Flag = FlagChoice.None }]));
        languages.Children["ru-RU"].Write("FromTheFuture", 7);
        // ru-RU left the list, as Reset all does; bg-BG is back to its defaults
        Assert.True(SettingsStore.SaveLanguages(languages, [new("bg-BG")]));
        Assert.Equal(["ru-RU"], languages.ChildNames());
        Assert.Equal(new Dictionary<string, uint> { ["FromTheFuture"] = 7 }, languages.Children["ru-RU"].Values);
        Assert.Empty(SettingsStore.LoadLanguages(languages)[0].Text);
    }

    [Fact]
    public void LoadIgnoresWhatIsNotTheAppsAndFixesTheRest()
    {
        var languages = new MemoryBag();
        languages.Child("not a tag").Write("Hide", 1);
        languages.Child(@"bg-BG\x").Write("Hide", 1);
        ISettingsBag russian = languages.Child("ru-RU"), bulgarian = languages.Child("bg-BG");
        // of the wrong type, so missing
        russian.WriteText("Flag", "1");
        russian.Write("Text", 5);
        russian.WriteText("FlagCountry", "rus");
        bulgarian.Write("Color", 0xFFFFFFFF);
        bulgarian.WriteText("Text", "Bulgarian");
        LanguageSettings[] loaded = SettingsStore.LoadLanguages(languages);
        var settings = new Settings.Settings { Languages = loaded };
        Schema.Clamp(settings);
        Assert.Equal(["bg-BG", "ru-RU"], loaded.Select(l => l.Tag).Order(StringComparer.Ordinal));
        Assert.Equal(@"bg-BG\Color=#FFFFFF bg-BG\Text=""Bulgar""", Schema.Describe(settings));
    }

    // A layout's text under Layouts\<KLID> in its language's key, which it keeps even with no value of its own.
    [Fact]
    public void ALayoutsTextGoesUnderItsLanguageByItsKlid()
    {
        var languages = new MemoryBag();
        LanguageSettings[] list =
        [
            new("bg-BG") { Layouts = [new("00040402") { Text = "фон" }, new("00000402")] },
            new("en-US") { Text = "АН", Layouts = [new("00000409") { Text = "us" }] },
        ];
        Assert.True(SettingsStore.SaveLanguages(languages, list));
        MemoryBag bulgarian = languages.Children["bg-BG"];
        Assert.Empty(bulgarian.Values);
        Assert.Empty(bulgarian.Texts);
        Assert.Equal([Schema.LayoutsKey], bulgarian.ChildNames());
        Assert.Equal(["00040402"], bulgarian.Children[Schema.LayoutsKey].ChildNames());
        Assert.Equal(new Dictionary<string, string> { ["Text"] = "фон" },
            bulgarian.Children[Schema.LayoutsKey].Children["00040402"].Texts);
        LanguageSettings[] loaded = SettingsStore.LoadLanguages(languages);
        Assert.Equal(@"bg-BG\Layouts\00040402\Text=""фон"" en-US\Text=""АН"" en-US\Layouts\00000409\Text=""us""",
            Schema.Describe(new Settings.Settings { Languages = [.. loaded.OrderBy(l => l.Tag, StringComparer.Ordinal)] }));

        // the layout's text cleared: its key goes, then Layouts, then the language's key that held nothing else
        Assert.True(SettingsStore.SaveLanguages(languages, [list[1]]));
        Assert.Equal(["en-US"], languages.ChildNames());
        list[1].Layouts = [];
        Assert.True(SettingsStore.SaveLanguages(languages, [list[1]]));
        Assert.Empty(languages.Children["en-US"].ChildNames());
    }

    [Fact]
    public void LoadIgnoresALayoutsKeyThatIsNoKlid()
    {
        var languages = new MemoryBag();
        ISettingsBag layouts = languages.Child("bg-BG").Child(Schema.LayoutsKey);
        layouts.Child("not a klid").WriteText("Text", "x");
        layouts.Child("00040402").Write("Text", 5);
        layouts.Child("00000402").WriteText("Text", "  typewriter ");
        var settings = new Settings.Settings { Languages = SettingsStore.LoadLanguages(languages) };
        Schema.Clamp(settings);
        Assert.Equal(@"bg-BG\Layouts\00000402\Text=""typewr""", Schema.Describe(settings));
    }

    [Fact]
    public void LanguagesRoundTripThroughTheRegistry()
    {
        var s = new Settings.Settings
        {
            Opacity = 25,
            Languages = [new("bg-BG") { Text = "БГ", Color = 0x33AA55, Layouts = [new("00040402") { Text = "фон" }] }],
        };
        Assert.True(store.Save(s));
        Assert.Equal(["Color", "Text"], scratch.Names(@"Languages\bg-BG"));
        Assert.Equal("фон", scratch.Value("Text", @"Languages\bg-BG\Layouts\00040402"));
        Assert.Equal("БГ", scratch.Value("Text", @"Languages\bg-BG"));
        Assert.Equal(0x33AA55, scratch.Value("Color", @"Languages\bg-BG"));
        Settings.Settings loaded = store.Load();
        Assert.Equal(Schema.Describe(s), Schema.Describe(loaded));

        Assert.True(store.Save(Schema.Reset(loaded)));
        Assert.False(scratch.Exists(@"Languages\bg-BG"));
        Assert.Equal([Version], scratch.Names());
    }

    // Made-up steps on the registry itself: the bag, the stamp and the backup subkey with the languages.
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
        using (RegistryKey key = scratch.Open(@"Languages\bg-BG"))
        {
            key.SetValue("Hidden", 1, RegistryValueKind.DWord);
            key.SetValue("Text", "БГ");
        }
        var values = new RegistryBag(new Platform.Registry(scratch.Path));
        var backup = new RegistryBag(new Platform.Registry(store.BackupKey));
        Assert.Equal(["Gone", "HoldS", Version, "Text"], values.Names().Order(StringComparer.Ordinal));
        MigrationStep[] steps =
        [
            MigrationStep.None(), MigrationStep.Convert("HoldS", "HoldMs", s => s * 1000), MigrationStep.Remove("Gone"),
            MigrationStep.EachLanguage(MigrationStep.Rename("Hidden", "Hide")),
        ];
        Migrations.Run(values, backup, steps);
        Assert.Equal(["HoldMs", Version, "Text"], scratch.Names());
        Assert.Equal(2000, scratch.Value("HoldMs"));
        Assert.Equal(4, scratch.Value(Version));
        Assert.Equal(["Hide", "Text"], scratch.Names(@"Languages\bg-BG"));
        Assert.Equal(["Gone", "HoldS", Version, "Text"], scratch.Names("Backup"));
        Assert.Equal(1, scratch.Value(Version, "Backup"));
        Assert.Equal(2, scratch.Value("HoldS", "Backup"));
        Assert.Equal(["Hidden", "Text"], scratch.Names(@"Backup\Languages\bg-BG"));
        Assert.Equal("БГ", scratch.Value("Text", @"Backup\Languages\bg-BG"));
    }
}
