using System.Runtime.CompilerServices;
using System.Text;
using LangBlink.Platform;

namespace LangBlink.Settings;

internal enum SettingKind { Switch, Number, Choice }

internal delegate ref int SettingField(Settings settings);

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

// The one list of settings, in display order: consecutive rows of one tab and group are shown together.
internal static class Schema
{
    static readonly Settings defaults = new();

    // The tabs in order; every row names one of them.
    public static readonly string[] Tabs = [Strings.TabIndicator, Strings.TabAppearance, Strings.TabGeneral];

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
            new(ThemeChoice.MatchWindows, Strings.ThemeMatchWindows),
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
            text.Append(row.Stored ? row.Name : row.Label).Append('=').Append(value);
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
            text.Append(row.Stored ? row.Name : row.Label).Append(' ').Append(before).Append(" -> ").Append(after);
        }
        return text.ToString();
    }

    // The defaults for every setting stored in the key; one kept elsewhere, as autostart in the Run key, stays.
    public static Settings Reset(Settings current)
    {
        Settings next = current.Copy();
        foreach (SettingRow row in Rows)
            if (row.Stored)
                row.Field(next) = row.Default;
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
}
