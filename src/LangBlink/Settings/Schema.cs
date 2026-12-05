using System.Runtime.CompilerServices;
using System.Text;
using LangBlink.Indicator;
using LangBlink.Platform;

namespace LangBlink.Settings;

// Color is 0xRRGGBB, -1 for automatic where the row allows it; Text and Country are REG_SZ, for languages only.
internal enum SettingKind { Switch, Number, Choice, Color, Text, Country }

internal delegate ref int SettingField(Settings settings);
internal delegate ref int LanguageField(LanguageSettings language);
internal delegate ref string LanguageText(LanguageSettings language);
internal delegate ref string LayoutText(LayoutSettings layout);

// A choice that is not available in this build keeps its number for a later one.
internal sealed class SettingChoice(int value, string label, bool available = true)
{
    public int Value => value;
    public string Label => label;
    public bool Available => available;
}

internal sealed class SettingRow
{
    // Never reused with another meaning, so an older version can read newer data; empty for one kept in the Run key.
    public required string Name { get; init; }
    public required SettingField Field { get; init; }
    public SettingKind Kind { get; init; }
    public int Min { get; init; }
    public int Max { get; init; }
    public int Step { get; init; } = 1;
    public int Default { get; init; }
    public string Unit { get; init; } = "";
    public required string Tab { get; init; }
    public required string Group { get; init; }
    public required string Label { get; init; }
    public SettingChoice[] Choices { get; init; } = [];
    // Every number from Min to Max is valid, the choices only name some of them; OtherLabel names the rest.
    public bool AnyInRange { get; init; }
    public Func<int, string>? OtherLabel { get; init; }
    // A choice shown as a check box while only these two of its choices are offered: unchecked is Off.
    public (int Off, int On)? Toggle { get; init; }
    // The window disables the row while the setting has no effect.
    public Func<Settings, bool>? UsedWhen { get; init; }
    // A note under the row, as how to reach a hidden tray icon; a link in it, marked <a>, does what a button would.
    public string Hint { get; init; } = "";
    // The hint as the settings make it, where it changes with them; Hint is the one the control is made with.
    public Func<Settings, string>? HintFor { get; init; }
    public string Button { get; init; } = "";
    public Action? Press { get; init; }
    // The color that -1 stands for, which the swatch shows.
    public Func<Settings, int>? AutoColor { get; init; }

    public bool Stored => Name.Length > 0;
    public bool HintLinks => Hint.Contains("<a>", StringComparison.Ordinal);
    public string HintOf(Settings settings) => HintFor?.Invoke(settings) ?? Hint;
    public bool CheckBox => Kind == SettingKind.Switch || Toggle is not null;

    // The value of a check box; a switch is 0 or 1.
    public int FromCheck(bool on) => Toggle is { } t ? (on ? t.On : t.Off) : on ? 1 : 0;

    public bool Checked(int value) => Toggle is { } t ? value != t.Off : value != 0;

    // A choice this build does not offer becomes the default.
    public int Fix(int value)
    {
        value = Math.Clamp(value, Min, Max);
        if (Kind != SettingKind.Choice || AnyInRange)
            return value;
        foreach (SettingChoice choice in Choices)
            if (choice.Value == value && choice.Available)
                return value;
        return Default;
    }
}

// A setting of each language, under Languages\<tag>: a DWORD through Field, or a REG_SZ through Text.
internal sealed class LanguageRow
{
    // Never reused with another meaning, as a SettingRow's.
    public required string Name { get; init; }
    public SettingKind Kind { get; init; }
    public LanguageField? Field { get; init; }
    public LanguageText? Text { get; init; }
    public int Min { get; init; }
    // For a text, its most characters.
    public int Max { get; init; }
    public int Default { get; init; }
    // Empty for a row another row's control carries, as the flag list the country.
    public string Label { get; init; } = "";
    // The layout's row this row's control edits while one of the language's layouts is selected; null for none.
    public LayoutRow? OfLayout { get; init; }

    public bool IsDefault(LanguageSettings language) =>
        Text is null ? Field!(language) == Default : Text(language).Length == 0;

    // For the log: a color in hex, a text in quotes.
    public string Shown(LanguageSettings language) =>
        Text is null ? Schema.Format(Kind, Field!(language)) : $"\"{Text(language)}\"";

    // A country that is not two letters, and a text past its length, are cut to what the bubble can use.
    public void Fix(LanguageSettings language)
    {
        if (Text is null)
        {
            ref int value = ref Field!(language);
            value = Math.Clamp(value, Min, Max);
            return;
        }
        ref string text = ref Text(language);
        text = Kind != SettingKind.Country ? Cut(text, Max)
            : text.Trim() is { Length: 2 } two && char.IsAsciiLetter(two[0]) && char.IsAsciiLetter(two[1])
                ? two.ToUpperInvariant() : "";
    }

    // Trimmed and at most max characters, not cut between the halves of a surrogate pair.
    public static string Cut(string text, int max)
    {
        text = text.Trim();
        return text.Length <= max ? text : text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];
    }

    // A value of the wrong type reads as missing and keeps the default.
    public void Read(ISettingsBag values, LanguageSettings language)
    {
        if (Text is not null)
        {
            if (values.TryReadText(Name, out string text))
                Text(language) = text;
        }
        else if (values.TryRead(Name, out uint value))
            Field!(language) = (int)Math.Min(value, int.MaxValue);
    }

    // The default is not stored.
    public bool Write(ISettingsBag values, LanguageSettings language) =>
        IsDefault(language) ? values.Delete(Name)
        : Text is not null ? values.WriteText(Name, Text(language))
        : values.Write(Name, (uint)Field!(language));
}

// A setting of one layout of a language, under Languages\<tag>\Layouts\<KLID>: a REG_SZ, the only kind a layout has.
internal sealed class LayoutRow
{
    // Never reused with another meaning, as a SettingRow's.
    public required string Name { get; init; }
    public required LayoutText Text { get; init; }
    // Its most characters.
    public int Max { get; init; }

    public bool IsDefault(LayoutSettings layout) => Text(layout).Length == 0;

    public string Shown(LayoutSettings layout) => $"\"{Text(layout)}\"";

    public void Fix(LayoutSettings layout) => Text(layout) = LanguageRow.Cut(Text(layout), Max);

    // A value of the wrong type reads as missing.
    public void Read(ISettingsBag values, LayoutSettings layout)
    {
        if (values.TryReadText(Name, out string text))
            Text(layout) = text;
    }

    public bool Write(ISettingsBag values, LayoutSettings layout) =>
        IsDefault(layout) ? values.Delete(Name) : values.WriteText(Name, Text(layout));
}

// The one list of settings, in display order; a language's and a layout's are in LanguageRows and LayoutRows.
internal static class Schema
{
    static readonly Settings defaults = new();
    static readonly LanguageSettings languageDefaults = new("");

    // The subkey that holds a subkey per language tag.
    public const string LanguagesKey = "Languages";

    // Under a language's key, the subkey that holds a subkey per layout's KLID.
    public const string LayoutsKey = "Layouts";

    // The tabs in order; every row names one of them.
    public static readonly string[] Tabs =
        [Strings.TabIndicator, Strings.TabAppearance, Strings.TabLanguages, Strings.TabApp];

    public static readonly SettingRow[] Rows =
    [
        Choice("Indicator", s => ref s.Indicator, Strings.TabIndicator, Strings.GroupShow, Strings.LabelIndicator,
        [
            new(IndicatorChoice.Center, Strings.IndicatorCenter),
            // offered once the caret module is built
            new(IndicatorChoice.CaretOrCenter, Strings.IndicatorCaretOrCenter, available: false),
            new(IndicatorChoice.CaretOnly, Strings.IndicatorCaretOnly, available: false),
            new(IndicatorChoice.Never, Strings.IndicatorNever),
        ], toggle: (IndicatorChoice.Never, IndicatorChoice.Center)),
        Choice("Content", s => ref s.Content, Strings.TabIndicator, Strings.GroupShow, Strings.LabelContent,
        [
            new(ContentChoice.FlagAndCode, Strings.ContentFlagAndCode),
            new(ContentChoice.CodeOnly, Strings.ContentCodeOnly),
            new(ContentChoice.FlagOnly, Strings.ContentFlagOnly),
        ]),
        Choice("ShowOn", s => ref s.ShowOn, Strings.TabIndicator, Strings.GroupPosition, Strings.LabelShowOn,
        [
            new(ShowOnChoice.ActiveWindow, Strings.ShowOnActiveWindow),
            new(ShowOnChoice.Pointer, Strings.ShowOnPointer),
            new(ShowOnChoice.Primary, Strings.ShowOnPrimary),
            new(ShowOnChoice.All, Strings.ShowOnAll),
        ]),
        Number("PositionX", s => ref s.PositionX, 0, 100, 5, Strings.UnitPercentOfWidth, Strings.TabIndicator,
            Strings.GroupPosition, Strings.LabelPositionX),
        Number("PositionY", s => ref s.PositionY, 0, 100, 5, Strings.UnitPercentOfHeight, Strings.TabIndicator,
            Strings.GroupPosition, Strings.LabelPositionY),
        Number("DurationMs", s => ref s.DurationMs, 200, 5000, 100, Strings.UnitMilliseconds, Strings.TabIndicator,
            Strings.GroupTiming, Strings.LabelDuration),
        Number("FadeOutMs", s => ref s.FadeOutMs, 0, 2000, 50, Strings.UnitMilliseconds, Strings.TabIndicator,
            Strings.GroupTiming, Strings.LabelFadeOut),
        Switch("ShowOnWindowChange", s => ref s.ShowOnWindowChange, Strings.TabIndicator, Strings.GroupBehavior,
            Strings.LabelShowOnWindowChange),
        Switch("HideInFullScreen", s => ref s.HideInFullScreen, Strings.TabIndicator, Strings.GroupBehavior,
            Strings.LabelHideInFullScreen),

        Choice("Theme", s => ref s.Theme, Strings.TabAppearance, Strings.GroupStyle, Strings.LabelTheme,
        [
            new(ThemeChoice.Dark, Strings.ThemeDark),
            new(ThemeChoice.Light, Strings.ThemeLight),
            new(ThemeChoice.MatchWindows, Strings.ThemeFollowWindows),
            new(ThemeChoice.Custom, Strings.ThemeCustom),
        ]),
        Color("BackgroundColor", s => ref s.BackgroundColor, Strings.LabelBackgroundColor),
        Color("TextColor", s => ref s.TextColor, Strings.LabelTextColor,
            static s => (int)BubbleStyle.TextOn((uint)s.BackgroundColor)),
        Choice("LanguageColor", s => ref s.LanguageColor, Strings.TabAppearance, Strings.GroupStyle,
            Strings.LabelLanguageColor,
        [
            new(LanguageColorChoice.None, Strings.LanguageColorNone),
            new(LanguageColorChoice.Bar, Strings.LanguageColorBar),
            new(LanguageColorChoice.Tint, Strings.LanguageColorTint),
            new(LanguageColorChoice.Border, Strings.LanguageColorBorder),
        ]),
        Number("Opacity", s => ref s.Opacity, 0, 100, 5, Strings.UnitPercent, Strings.TabAppearance, Strings.GroupStyle,
            Strings.LabelOpacity),
        Number("BorderWidth", s => ref s.BorderWidth, 0, 4, 1, Strings.UnitPixels, Strings.TabAppearance,
            Strings.GroupStyle, Strings.LabelBorderWidth),
        Number("FlagSize", s => ref s.FlagSize, 8, 48, 1, Strings.UnitPoints, Strings.TabAppearance, Strings.GroupSize,
            Strings.LabelFlagSize, s => s.Content != ContentChoice.CodeOnly),
        Number("TextSize", s => ref s.TextSize, 8, 48, 1, Strings.UnitPoints, Strings.TabAppearance, Strings.GroupSize,
            Strings.LabelTextSize, s => s.Content != ContentChoice.FlagOnly),
        Number("Padding", s => ref s.Padding, 0, 20, 1, Strings.UnitPixels, Strings.TabAppearance, Strings.GroupSize,
            Strings.LabelPadding),

        Switch("", s => ref s.Autostart, Strings.TabApp, Strings.GroupStartup, Strings.LabelAutostart),
        Choice("TrayStyle", s => ref s.TrayStyle, Strings.TabApp, Strings.GroupTaskbar, Strings.LabelTrayStyle,
        [
            new(TrayChoice.Flag, Strings.TrayFlag),
            new(TrayChoice.AppIcon, Strings.TrayAppIcon),
            new(TrayChoice.CodeOnColor, Strings.TrayCodeOnColor),
            new(TrayChoice.Code, Strings.TrayCode),
            new(TrayChoice.Hidden, Strings.TrayHidden),
        ], hint: Strings.HintTrayIcon, press: static () => Shell.OpenTaskbarSettings(),
            // a hidden icon is not in view anywhere, and a second start is the way to the settings
            hintFor: static s => s.TrayStyle == TrayChoice.Hidden ? Strings.HintTrayHidden : Strings.HintTrayIcon),
        Choice("UpdateCheckDays", s => ref s.UpdateCheckDays, Strings.TabApp, Strings.GroupUpdates,
            Strings.LabelUpdateCheck,
        [
            new(0, Strings.UpdateNever),
            new(1, Strings.UpdateDaily),
            new(7, Strings.UpdateWeekly),
            new(30, Strings.UpdateMonthly),
        ], max: 60, other: Strings.UpdateEveryDays, button: Strings.ButtonCheckNow,
            press: static () => Instance.PostOwn(InstanceCommand.CheckForUpdates)),
        Switch("UpdateAutomatically", s => ref s.UpdateAutomatically, Strings.TabApp, Strings.GroupUpdates,
            Strings.LabelUpdateAutomatically),
        Switch("DiagnosticLog", s => ref s.DiagnosticLog, Strings.TabApp, Strings.GroupTroubleshooting,
            Strings.LabelDiagnosticLog, Strings.ButtonOpenLogFolder, static () => Shell.OpenFolder(Log.Folder())),
    ];

    // Before LanguageRows, which point at them.
    public static readonly LayoutRow[] LayoutRows =
    [
        new() { Name = "Text", Text = l => ref l.Text, Max = 6 },
    ];

    public static readonly LanguageRow[] LanguageRows =
    [
        LanguageNumber("Color", SettingKind.Color, l => ref l.Color, -1, 0xFFFFFF, Strings.LabelLanguageOwnColor),
        LanguageString("Text", SettingKind.Text, l => ref l.Text, 6, Strings.LabelLanguageText, LayoutRows[0]),
        LanguageNumber("Flag", SettingKind.Choice, l => ref l.Flag, FlagChoice.Auto, FlagChoice.Other, Strings.LabelFlag),
        LanguageString("FlagCountry", SettingKind.Country, l => ref l.FlagCountry, 2, ""),
    ];

    // The row of a field, as Of(s => ref s.DiagnosticLog), so that a renamed field keeps its registry name.
    public static SettingRow Of(SettingField field)
    {
        foreach (SettingRow row in Rows)
            if (Unsafe.AreSame(ref row.Field(defaults), ref field(defaults)))
                return row;
        throw new ArgumentException("a field without a row");
    }

    public static void Clamp(Settings settings)
    {
        foreach (SettingRow row in Rows)
        {
            ref int value = ref row.Field(settings);
            value = row.Fix(value);
        }
        foreach (LanguageSettings language in settings.Languages)
            language.Fix();
    }

    // For the log: the settings that differ from the default as "Opacity=25 Theme=1", "defaults" when none does.
    public static string Describe(Settings settings)
    {
        var text = new StringBuilder();
        foreach (SettingRow row in Rows)
        {
            int value = row.Field(settings);
            if (value == row.Default)
                continue;
            if (text.Length > 0)
                text.Append(' ');
            text.Append(row.Stored ? row.Name : row.Label).Append('=').Append(Format(row.Kind, value));
        }
        foreach (LanguageSettings language in settings.Languages)
        {
            foreach (LanguageRow row in LanguageRows)
                if (!row.IsDefault(language))
                    Add(language.Tag, row.Name, row.Shown(language));
            foreach (LayoutSettings layout in language.Layouts)
                foreach (LayoutRow row in LayoutRows)
                    if (!row.IsDefault(layout))
                        Add(LayoutPath(language.Tag, layout.Klid), row.Name, row.Shown(layout));
        }
        return text.Length > 0 ? text.ToString() : "defaults";

        void Add(string key, string name, string value)
        {
            if (text.Length > 0)
                text.Append(' ');
            text.Append(key).Append('\\').Append(name).Append('=').Append(value);
        }
    }

    // A layout's key under Languages, as the log names it: bg-BG\Layouts\00040402.
    static string LayoutPath(string tag, string klid) => $@"{tag}\{LayoutsKey}\{klid}";

    // For the log: what differs between two sets of values as "Indicator 0 -> 3", empty when nothing does.
    public static string Changes(Settings from, Settings to)
    {
        var text = new StringBuilder();
        foreach (SettingRow row in Rows)
        {
            int before = row.Field(from), after = row.Field(to);
            if (before == after)
                continue;
            if (text.Length > 0)
                text.Append(", ");
            text.Append(row.Stored ? row.Name : row.Label).Append(' ').Append(Format(row.Kind, before)).Append(" -> ")
                .Append(Format(row.Kind, after));
        }
        // a language missing on one side has only defaults there
        foreach (LanguageSettings language in to.Languages)
            LanguageChanges(text, from.Language(language.Tag) ?? new(language.Tag), language);
        foreach (LanguageSettings language in from.Languages)
            if (to.Language(language.Tag) is null)
                LanguageChanges(text, language, new(language.Tag));
        return text.ToString();
    }

    static void LanguageChanges(StringBuilder text, LanguageSettings from, LanguageSettings to)
    {
        foreach (LanguageRow row in LanguageRows)
            Change(text, to.Tag, row.Name, row.Shown(from), row.Shown(to));
        // a layout missing on one side has only defaults there
        foreach (LayoutSettings layout in to.Layouts)
            LayoutChanges(text, to.Tag, from.Layout(layout.Klid) ?? new(layout.Klid), layout);
        foreach (LayoutSettings layout in from.Layouts)
            if (to.Layout(layout.Klid) is null)
                LayoutChanges(text, to.Tag, layout, new(layout.Klid));
    }

    static void LayoutChanges(StringBuilder text, string tag, LayoutSettings from, LayoutSettings to)
    {
        foreach (LayoutRow row in LayoutRows)
            Change(text, LayoutPath(tag, to.Klid), row.Name, row.Shown(from), row.Shown(to));
    }

    static void Change(StringBuilder text, string key, string name, string before, string after)
    {
        if (before == after)
            return;
        if (text.Length > 0)
            text.Append(", ");
        text.Append(key).Append('\\').Append(name).Append(' ').Append(before).Append(" -> ").Append(after);
    }

    public static string Format(SettingKind kind, int value) =>
        kind != SettingKind.Color ? value.ToString() : value < 0 ? "auto" : "#" + value.ToString("X6");

    // The defaults for every setting stored in the key; one kept elsewhere, as autostart in the Run key, stays.
    public static Settings Reset(Settings current)
    {
        Settings next = current.Copy();
        foreach (SettingRow row in Rows)
            if (row.Stored)
                row.Field(next) = row.Default;
        next.Languages = [];
        return next;
    }

    static SettingRow Switch(string name, SettingField field, string tab, string group, string label,
        string button = "", Action? press = null) => new()
    {
        Name = name, Field = field, Kind = SettingKind.Switch, Min = 0, Max = 1, Default = field(defaults), Tab = tab,
        Group = group, Label = label, Button = button, Press = press,
    };

    static SettingRow Number(string name, SettingField field, int min, int max, int step, string unit, string tab,
        string group, string label, Func<Settings, bool>? usedWhen = null) => new()
    {
        Name = name, Field = field, Kind = SettingKind.Number, Min = min, Max = max, Step = step, Unit = unit,
        Default = field(defaults), Tab = tab, Group = group, Label = label, UsedWhen = usedWhen,
    };

    // A color of the custom theme; with auto it may be -1, the color auto gives.
    static SettingRow Color(string name, SettingField field, string label, Func<Settings, int>? auto = null) => new()
    {
        Name = name, Field = field, Kind = SettingKind.Color, Min = auto is null ? 0 : -1, Max = 0xFFFFFF,
        Default = field(defaults), Tab = Strings.TabAppearance, Group = Strings.GroupStyle, Label = label,
        AutoColor = auto, UsedWhen = static s => s.Theme == ThemeChoice.Custom,
    };

    // max: every number from the lowest choice up to it is valid, as a value set in the registry by hand.
    static SettingRow Choice(string name, SettingField field, string tab, string group, string label,
        SettingChoice[] choices, int max = -1, Func<int, string>? other = null, string hint = "", string button = "",
        Action? press = null, (int Off, int On)? toggle = null, Func<Settings, string>? hintFor = null)
    {
        int low = int.MaxValue, high = max;
        foreach (SettingChoice choice in choices)
        {
            low = Math.Min(low, choice.Value);
            high = Math.Max(high, choice.Value);
        }
        return new()
        {
            Name = name, Field = field, Kind = SettingKind.Choice, Min = low, Max = high, Default = field(defaults),
            Tab = tab, Group = group, Label = label, Choices = choices, AnyInRange = max >= 0, OtherLabel = other,
            Hint = hint, HintFor = hintFor, Button = button, Press = press, Toggle = toggle,
        };
    }

    static LanguageRow LanguageNumber(string name, SettingKind kind, LanguageField field, int min, int max,
        string label) => new()
    {
        Name = name, Kind = kind, Field = field, Min = min, Max = max, Default = field(languageDefaults), Label = label,
    };

    // most: the most characters.
    static LanguageRow LanguageString(string name, SettingKind kind, LanguageText text, int most, string label,
        LayoutRow? ofLayout = null) =>
        new() { Name = name, Kind = kind, Text = text, Max = most, Label = label, OfLayout = ofLayout };
}
