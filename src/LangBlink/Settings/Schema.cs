using System.Runtime.CompilerServices;
using System.Text;
using LangBlink.Indicator;
using LangBlink.Platform;

namespace LangBlink.Settings;

// Colour is 0xRRGGBB, -1 for automatic where the row allows it; Text and Country are REG_SZ, for languages only.
internal enum SettingKind { Switch, Number, Choice, Colour, Text, Country }

internal delegate ref int SettingField(Settings settings);
internal delegate ref int LanguageField(LanguageSettings language);
internal delegate ref string LanguageText(LanguageSettings language);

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
    // Number: shown after the field.
    public string Unit { get; init; } = "";
    public required string Tab { get; init; }
    public required string Group { get; init; }
    public required string Label { get; init; }
    // Choice: in the order shown.
    public SettingChoice[] Choices { get; init; } = [];
    // Choice: every number from Min to Max is valid, the choices only name some of them.
    public bool AnyInRange { get; init; }
    // Choice with AnyInRange: the label of a number the choices do not name.
    public Func<int, string>? OtherLabel { get; init; }
    // Choice shown as a check box while only these two of its choices are offered: unchecked is Off.
    public (int Off, int On)? Toggle { get; init; }
    // The window disables the row while the setting has no effect. Null: always used.
    public Func<Settings, bool>? UsedWhen { get; init; }
    // A note under the row for what the label cannot say, as how to reach a hidden tray icon; empty for none. A link
    // in it, marked <a>, does what a button would.
    public string Hint { get; init; } = "";
    // A button at the end of the row, with its mnemonic; empty for none.
    public string Button { get; init; } = "";
    // What the button or the hint's link does.
    public Action? Press { get; init; }
    // Colour with Min -1: the colour that -1 stands for, which the swatch shows.
    public Func<Settings, int>? AutoColour { get; init; }

    public bool Stored => Name.Length > 0;
    public bool HintLinks => Hint.Contains("<a>", StringComparison.Ordinal);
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
    // The detail's label on the Languages tab; empty for a row another row's control carries, as the flag list the
    // country.
    public string Label { get; init; } = "";
    // Switch shown as a check box whose checked state is On.
    public (int Off, int On)? Toggle { get; init; }

    public int FromCheck(bool on) => Toggle is { } t ? (on ? t.On : t.Off) : on ? 1 : 0;

    public bool Checked(LanguageSettings language) => Field!(language) != (Toggle?.Off ?? 0);

    public bool IsDefault(LanguageSettings language) =>
        Text is null ? Field!(language) == Default : Text(language).Length == 0;

    // For the log: a colour in hex, a text in quotes.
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
        text = text.Trim();
        if (Kind == SettingKind.Country)
            text = text.Length == 2 && char.IsAsciiLetter(text[0]) && char.IsAsciiLetter(text[1])
                ? text.ToUpperInvariant() : "";
        else if (text.Length > Max)
            // not between the halves of a surrogate pair
            text = text[..(char.IsHighSurrogate(text[Max - 1]) ? Max - 1 : Max)];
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

// The one list of settings, in display order: consecutive rows of one tab and group are shown together. A setting of
// each language is a field of LanguageSettings plus its row in LanguageRows.
internal static class Schema
{
    static readonly Settings defaults = new();
    static readonly LanguageSettings languageDefaults = new("");

    // The subkey that holds a subkey per language tag.
    public const string LanguagesKey = "Languages";

    // The tabs in order; every row names one of them.
    public static readonly string[] Tabs =
        [Strings.TabIndicator, Strings.TabAppearance, Strings.TabLanguages, Strings.TabGeneral];

    public static readonly SettingRow[] Rows =
    [
        Choice("Indicator", s => ref s.Indicator, Strings.TabIndicator, Strings.GroupShow, Strings.LabelIndicator,
        [
            new(IndicatorChoice.Centre, Strings.IndicatorCenter),
            // offered once the caret module is built
            new(IndicatorChoice.CaretOrCentre, Strings.IndicatorCaretOrCenter, available: false),
            new(IndicatorChoice.CaretOnly, Strings.IndicatorCaretOnly, available: false),
            new(IndicatorChoice.Never, Strings.IndicatorNever),
        ], toggle: (IndicatorChoice.Never, IndicatorChoice.Centre)),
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
        Colour("BackgroundColour", s => ref s.BackgroundColour, Strings.LabelBackgroundColour),
        Colour("TextColour", s => ref s.TextColour, Strings.LabelTextColour,
            static s => (int)BubbleColours.TextOn((uint)s.BackgroundColour)),
        Choice("LanguageColour", s => ref s.LanguageColour, Strings.TabAppearance, Strings.GroupStyle,
            Strings.LabelLanguageColour,
        [
            new(LanguageColourChoice.None, Strings.LanguageColourNone),
            new(LanguageColourChoice.Bar, Strings.LanguageColourBar),
            new(LanguageColourChoice.Tint, Strings.LanguageColourTint),
            new(LanguageColourChoice.Border, Strings.LanguageColourBorder),
        ]),
        Number("Opacity", s => ref s.Opacity, 0, 100, 5, Strings.UnitPercent, Strings.TabAppearance, Strings.GroupStyle,
            Strings.LabelOpacity),
        Number("BorderWidth", s => ref s.BorderWidth, 0, 4, 1, Strings.UnitPixels, Strings.TabAppearance,
            Strings.GroupStyle, Strings.LabelBorderWidth),
        Number("FlagSize", s => ref s.FlagSize, 8, 48, 1, Strings.UnitPoints, Strings.TabAppearance, Strings.GroupSize,
            Strings.LabelFlagSize, s => s.Content != ContentChoice.CodeOnly),
        Number("TextSize", s => ref s.TextSize, 8, 48, 1, Strings.UnitPoints, Strings.TabAppearance, Strings.GroupSize,
            Strings.LabelTextSize, s => s.Content != ContentChoice.FlagOnly),

        Switch("", s => ref s.Autostart, Strings.TabGeneral, Strings.GroupStartup, Strings.LabelAutostart),
        Choice("TrayStyle", s => ref s.TrayStyle, Strings.TabGeneral, Strings.GroupTaskbar, Strings.LabelTrayStyle,
        [
            new(TrayChoice.AppIcon, Strings.TrayAppIcon),
            new(TrayChoice.Hidden, Strings.TrayHidden),
            // offered once the tray styles are built
            new(TrayChoice.Code, Strings.TrayCode, available: false),
            new(TrayChoice.Flag, Strings.TrayFlag, available: false),
        ], hint: Strings.HintTrayIcon, press: static () => Shell.OpenTaskbarSettings()),
        Choice("UpdateCheckDays", s => ref s.UpdateCheckDays, Strings.TabGeneral, Strings.GroupUpdates,
            Strings.LabelUpdateCheck,
        [
            new(0, Strings.UpdateNever),
            new(1, Strings.UpdateDaily),
            new(7, Strings.UpdateWeekly),
            new(30, Strings.UpdateMonthly),
        ], max: 60, other: Strings.UpdateEveryDays, button: Strings.ButtonCheckNow,
            press: static () => Instance.PostOwn(InstanceCommand.CheckForUpdates)),
        Switch("UpdateAutomatically", s => ref s.UpdateAutomatically, Strings.TabGeneral, Strings.GroupUpdates,
            Strings.LabelUpdateAutomatically),
        Switch("DiagnosticLog", s => ref s.DiagnosticLog, Strings.TabGeneral, Strings.GroupTroubleshooting,
            Strings.LabelDiagnosticLog, Strings.ButtonOpenLogFolder, static () => Shell.OpenFolder(Log.Folder())),
    ];

    public static readonly LanguageRow[] LanguageRows =
    [
        LanguageNumber("Colour", SettingKind.Colour, l => ref l.Colour, -1, 0xFFFFFF, Strings.LabelLanguageColourOwn),
        LanguageString("Text", SettingKind.Text, l => ref l.Text, 6, Strings.LabelLanguageText),
        LanguageNumber("Flag", SettingKind.Choice, l => ref l.Flag, FlagChoice.Auto, FlagChoice.Other, Strings.LabelFlag),
        LanguageString("FlagCountry", SettingKind.Country, l => ref l.FlagCountry, 2, ""),
        LanguageNumber("Hide", SettingKind.Switch, l => ref l.Hide, 0, 1, Strings.LabelShowBubble, toggle: (1, 0)),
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
            foreach (LanguageRow row in LanguageRows)
                row.Fix(language);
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
            foreach (LanguageRow row in LanguageRows)
            {
                if (row.IsDefault(language))
                    continue;
                if (text.Length > 0)
                    text.Append(' ');
                text.Append(language.Tag).Append('\\').Append(row.Name).Append('=').Append(row.Shown(language));
            }
        return text.Length > 0 ? text.ToString() : "defaults";
    }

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
        {
            string before = row.Shown(from), after = row.Shown(to);
            if (before == after)
                continue;
            if (text.Length > 0)
                text.Append(", ");
            text.Append(to.Tag).Append('\\').Append(row.Name).Append(' ').Append(before).Append(" -> ").Append(after);
        }
    }

    public static string Format(SettingKind kind, int value) =>
        kind != SettingKind.Colour ? value.ToString() : value < 0 ? "auto" : "#" + value.ToString("X6");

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

    // A colour of the custom theme; with auto it may be -1, the colour auto gives.
    static SettingRow Colour(string name, SettingField field, string label, Func<Settings, int>? auto = null) => new()
    {
        Name = name, Field = field, Kind = SettingKind.Colour, Min = auto is null ? 0 : -1, Max = 0xFFFFFF,
        Default = field(defaults), Tab = Strings.TabAppearance, Group = Strings.GroupStyle, Label = label,
        AutoColour = auto, UsedWhen = static s => s.Theme == ThemeChoice.Custom,
    };

    // max: every number from the lowest choice up to it is valid, as a value set in the registry by hand.
    static SettingRow Choice(string name, SettingField field, string tab, string group, string label,
        SettingChoice[] choices, int max = -1, Func<int, string>? other = null, string hint = "", string button = "",
        Action? press = null, (int Off, int On)? toggle = null)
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
            Hint = hint, Button = button, Press = press, Toggle = toggle,
        };
    }

    static LanguageRow LanguageNumber(string name, SettingKind kind, LanguageField field, int min, int max, string label,
        (int Off, int On)? toggle = null) => new()
    {
        Name = name, Kind = kind, Field = field, Min = min, Max = max, Default = field(languageDefaults), Label = label,
        Toggle = toggle,
    };

    // most: the most characters.
    static LanguageRow LanguageString(string name, SettingKind kind, LanguageText text, int most, string label) =>
        new() { Name = name, Kind = kind, Text = text, Max = most, Label = label };
}
