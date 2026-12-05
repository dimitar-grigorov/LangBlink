using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Platform;
using LangBlink.Tray;

namespace LangBlink.Settings;

// Values of the choice settings. They are stored as numbers, so a value keeps its number for good.
internal static class IndicatorChoice
{
    public const int Center = 0, CaretOrCenter = 1, CaretOnly = 2, Never = 3;
}

internal static class ContentChoice
{
    public const int FlagAndCode = 0, CodeOnly = 1, FlagOnly = 2;
}

internal static class ThemeChoice
{
    public const int Dark = 0, Light = 1, MatchWindows = 2, Custom = 3;
}

internal static class LanguageColorChoice
{
    public const int None = 0, Bar = 1, Tint = 2, Border = 3;
}

internal static class ShowOnChoice
{
    public const int ActiveWindow = 0, Pointer = 1, Primary = 2, All = 3;
}

internal static class TrayChoice
{
    // Code is the code alone in the taskbar's text color, CodeOnColor the code on the language's color.
    public const int AppIcon = 0, Code = 1, Flag = 2, Hidden = 3, CodeOnColor = 4;
}

// One row per field in Schema; the bubble and the tray get only what Style, Tray, Code and the like make of it.
internal sealed class Settings
{
    public int Indicator = IndicatorChoice.Center;
    public int Content = ContentChoice.FlagAndCode;
    public int ShowOn = ShowOnChoice.ActiveWindow;
    // Where the bubble's center sits, in percent of the monitor's width and height.
    public int PositionX = 50;
    public int PositionY = 70;
    public int DurationMs = 800;
    public int FadeOutMs = 150;
    public int ShowOnWindowChange = 1;
    public int HideInFullScreen = 1;

    public int Theme = ThemeChoice.Dark;
    // 0xRRGGBB, for ThemeChoice.Custom; the text -1 for white or near-black, whichever reads better.
    public int BackgroundColor = (int)BubbleStyle.DarkBackground;
    public int TextColor = -1;
    // How each language's color shows on the bubble.
    public int LanguageColor = LanguageColorChoice.None;
    // Of the background, in percent.
    public int Opacity = 85;
    // In DIPs, 0 for none.
    public int BorderWidth;
    // In points.
    public int FlagSize = 16;
    public int TextSize = 18;
    // Above and below the content, in DIPs; the sides get BubbleStyle's share of it.
    public int Padding = BubbleStyle.PaddingY;

    // Mirrors the Run key through Autostart rather than being stored with the rest.
    public int Autostart;
    public int TrayStyle = TrayChoice.Flag;
    // 0 for never.
    public int UpdateCheckDays = 7;
    public int UpdateAutomatically;
    public int DiagnosticLog;

    // The languages with a setting of their own. A property, so the fields stay the schema's ints.
    public LanguageSettings[] Languages { get; set; } = [];

    // A changed copy goes through App.ApplySettings; the languages are copied too, or Cancel could not put them back.
    public Settings Copy()
    {
        var copy = (Settings)MemberwiseClone();
        copy.Languages = new LanguageSettings[Languages.Length];
        for (int i = 0; i < Languages.Length; i++)
            copy.Languages[i] = Languages[i].Copy();
        return copy;
    }

    // Null when the language has only defaults.
    public LanguageSettings? Language(string tag) => LanguageSettings.Find(Languages, tag);

    // For the log; null when the bubble shows. A preview always shows, or the settings window could not show the look.
    public string? HiddenBecause(ChangeReason reason, bool fullScreen) =>
        reason == ChangeReason.Preview ? null
        : Indicator == IndicatorChoice.Never ? "the indicator is off (Indicator)"
        : reason == ChangeReason.WindowChanged && ShowOnWindowChange == 0
            ? "another window came to the front (ShowOnWindowChange is off)"
        : fullScreen && HideInFullScreen != 0 ? "a full-screen app or a presentation (HideInFullScreen)"
        : null;

    public BubbleMonitor Monitor => ShowOn switch
    {
        ShowOnChoice.Pointer => BubbleMonitor.Pointer,
        ShowOnChoice.Primary => BubbleMonitor.Primary,
        ShowOnChoice.All => BubbleMonitor.All,
        _ => BubbleMonitor.ActiveWindow,
    };

    // windowsLight is the Windows app mode ("Light" under Colors).
    public bool LightColors(bool windowsLight) =>
        Theme == ThemeChoice.Light || Theme == ThemeChoice.MatchWindows && windowsLight;

    // Made at each show. Under a contrast theme the bubble takes its colors, opaque, without the language's color.
    public BubbleStyle Style(bool windowsLight, ContrastColors? contrast = null, string tag = "")
    {
        bool light = LightColors(windowsLight);
        uint background = ThemeBackground(windowsLight), accent = LanguageColorOf(tag, background);
        uint text = Theme != ThemeChoice.Custom ? (light ? BubbleStyle.LightText : BubbleStyle.DarkText)
            : TextColor >= 0 ? (uint)TextColor : BubbleStyle.TextOn(background);
        uint border = text;
        uint? bar = null;
        int opacity = Opacity, borderWidth = BorderWidth, borderOpacity = BubbleStyle.GnomeBorderOpacity;
        if (contrast is ContrastColors system)
            (background, text, border, opacity, borderWidth, borderOpacity) =
                (system.Window, system.Text, system.Text, 100, 1, 100);
        else if (Use == AccentUse.Bar)
            bar = accent;
        else if (Use == AccentUse.Border)
            (border, borderWidth, borderOpacity) = (accent, Math.Max(BorderWidth, BubbleStyle.AccentBorderWidth), 100);
        else if (Use == AccentUse.Tint)
            (background, text, border) = (accent, BubbleStyle.TextOn(accent), BubbleStyle.TextOn(accent));
        return new()
        {
            Background = background,
            Text = text,
            Border = border,
            Bar = bar,
            Opacity = opacity,
            Content = Content switch
            {
                ContentChoice.CodeOnly => BubbleContent.CodeOnly,
                ContentChoice.FlagOnly => BubbleContent.FlagOnly,
                _ => BubbleContent.FlagAndCode,
            },
            FlagSize = FlagSize,
            TextSize = TextSize,
            Padding = Padding,
            BorderWidth = borderWidth,
            BorderOpacity = borderOpacity,
            PositionX = PositionX,
            PositionY = PositionY,
            DurationMs = (uint)DurationMs,
            FadeOutMs = (uint)FadeOutMs,
        };
    }

    AccentUse Use => LanguageColor switch
    {
        LanguageColorChoice.Bar => AccentUse.Bar,
        LanguageColorChoice.Tint => AccentUse.Tint,
        LanguageColorChoice.Border => AccentUse.Border,
        _ => AccentUse.None,
    };

    public uint ThemeBackground(bool windowsLight) => Theme == ThemeChoice.Custom ? (uint)BackgroundColor
        : LightColors(windowsLight) ? BubbleStyle.LightBackground : BubbleStyle.DarkBackground;

    // The language's color as its bubble uses it, for its swatch; the automatic one also while LanguageColor is None.
    public uint LanguageColorOf(string tag, bool windowsLight) => LanguageColorOf(tag, ThemeBackground(windowsLight));

    uint LanguageColorOf(string tag, uint background) =>
        LanguageColors.For(Use, tag, Language(tag)?.Color ?? -1, background);

    // What the bubble shows in place of the code: the language's own text, else the code.
    public string Code(InputLayout layout) =>
        Language(layout.Tag) is { Text.Length: > 0 } language ? language.Text : layout.Code;

    // The layout's own short text, else the automatic one; empty while its language has one layout in installed.
    public string Variant(InputLayout layout, IReadOnlyList<InputLayout> installed) =>
        Variants(layout, installed, out string automatic) && Language(layout.Tag)?.Layout(layout.Klid) is
            { Text.Length: > 0 } own ? own.Text : automatic;

    // False, with automatic empty, while the language has fewer than two layouts in installed or layout is not one.
    public static bool Variants(InputLayout layout, IReadOnlyList<InputLayout> installed, out string automatic)
    {
        automatic = "";
        var names = new List<string>();
        int at = -1;
        foreach (InputLayout other in installed)
            if (string.Equals(other.Tag, layout.Tag, StringComparison.OrdinalIgnoreCase))
            {
                if (other.Hkl == layout.Hkl)
                    at = names.Count;
                names.Add(other.LayoutName);
            }
        if (names.Count < 2 || at < 0)
            return false;
        automatic = LayoutNames.Abbreviations(layout.LanguageName, names)[at];
        return true;
    }

    // The flag's country: the layout's, another the language names, or none, which shows the code instead.
    public string Country(InputLayout layout) => Language(layout.Tag) switch
    {
        { Flag: FlagChoice.None } => "",
        { Flag: FlagChoice.Other, FlagCountry.Length: 2 } language => language.FlagCountry,
        _ => layout.Country,
    };

    // All installed codes fit one text size, so that a switch does not resize the text.
    public TrayLook Tray(InputLayout layout, IReadOnlyList<InputLayout> installed, bool taskbarLight, bool windowsLight)
    {
        uint taskbar = taskbarLight ? BubbleStyle.LightBackground : BubbleStyle.DarkBackground;
        uint ink = taskbarLight ? BubbleStyle.LightText : BubbleStyle.DarkText;
        string country = Country(layout);
        if (TrayStyle == TrayChoice.Flag && Flags.Find(country) >= 0)
            return new TrayLook(TrayKind.Flag, "", country, taskbar, ink, []);
        if (TrayStyle is not (TrayChoice.Code or TrayChoice.CodeOnColor or TrayChoice.Flag))
            return TrayLook.App;
        var codes = new string[installed.Count];
        for (int i = 0; i < codes.Length; i++)
            codes[i] = Code(installed[i]);
        if (TrayStyle != TrayChoice.CodeOnColor)
            return new TrayLook(TrayKind.Code, Code(layout), "", taskbar, ink, codes);
        uint color = LanguageColorOf(layout.Tag, windowsLight);
        return new TrayLook(TrayKind.Tile, Code(layout), "", color, BubbleStyle.TextOn(color), codes);
    }
}

// What a change of the settings asks of the app beyond saving them; App.ApplySettings acts on it.
internal readonly struct SettingsEffects
{
    // Write or delete the Run value; when that fails the switch goes back.
    public bool SetAutostart { get; init; }
    // Without autostart (under a profile) there is no Run value to change, so the switch goes back at once.
    public bool PutBackAutostart { get; init; }
    public bool SwitchLog { get; init; }
    // Show or hide the tray icon; its look follows every change anyway.
    public bool RestyleTray { get; init; }

    // autostart: whether this run may change the Run value.
    public static SettingsEffects Of(Settings before, Settings next, bool autostart)
    {
        bool autostartChanged = next.Autostart != before.Autostart;
        return new()
        {
            SetAutostart = autostartChanged && autostart,
            PutBackAutostart = autostartChanged && !autostart,
            SwitchLog = next.DiagnosticLog != before.DiagnosticLog,
            RestyleTray = next.TrayStyle != before.TrayStyle,
        };
    }
}
