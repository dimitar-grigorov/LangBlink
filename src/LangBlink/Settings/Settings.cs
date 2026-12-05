using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Platform;

namespace LangBlink.Settings;

// Values of the choice settings. They are stored as numbers, so a value keeps its number for good.
internal static class IndicatorChoice
{
    public const int Centre = 0, CaretOrCentre = 1, CaretOnly = 2, Never = 3;
}

internal static class ContentChoice
{
    public const int FlagAndCode = 0, CodeOnly = 1, FlagOnly = 2;
}

internal static class ThemeChoice
{
    public const int Dark = 0, Light = 1, MatchWindows = 2, Custom = 3;
}

internal static class LanguageColourChoice
{
    public const int None = 0, Bar = 1, Tint = 2, Border = 3;
}

internal static class ShowOnChoice
{
    public const int ActiveWindow = 0, Pointer = 1, Primary = 2, All = 3;
}

internal static class TrayChoice
{
    public const int AppIcon = 0, Code = 1, Flag = 2, Hidden = 3;
}

// Every field has one row in Schema, which loads, saves, clamps, shows and logs it. Only App reads the fields.
internal sealed class Settings
{
    public int Indicator = IndicatorChoice.Centre;
    public int Content = ContentChoice.FlagAndCode;
    public int ShowOn = ShowOnChoice.ActiveWindow;
    // Where the bubble's centre sits, in percent of the monitor's width and height.
    public int PositionX = 50;
    public int PositionY = 70;
    public int DurationMs = 800;
    public int FadeOutMs = 150;
    public int ShowOnWindowChange = 1;
    public int HideInFullScreen = 1;

    public int Theme = ThemeChoice.Dark;
    // 0xRRGGBB, for ThemeChoice.Custom; the text -1 for white or near-black, whichever reads better.
    public int BackgroundColour = (int)BubbleStyle.DarkBackground;
    public int TextColour = -1;
    // How each language's colour shows on the bubble.
    public int LanguageColour = LanguageColourChoice.None;
    // Of the background, in percent.
    public int Opacity = 85;
    // In DIPs, 0 for none.
    public int BorderWidth;
    // In points.
    public int FlagSize = 16;
    public int TextSize = 18;

    // Mirrors the Run key through Autostart rather than being stored with the rest.
    public int Autostart;
    public int TrayStyle = TrayChoice.AppIcon;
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

    // For the log; null when the bubble shows. A preview shows whatever the settings say, or the settings window could
    // not show the look. fullScreen: a full-screen app holds every monitor the bubble would go to.
    public string? HiddenBecause(ChangeReason reason, bool fullScreen, string tag) =>
        reason == ChangeReason.Preview ? null
        : Indicator == IndicatorChoice.Never ? "the indicator is off (Indicator)"
        : Language(tag) is { Hide: not 0 } ? $@"this language is hidden (Languages\{tag} Hide)"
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
    public bool LightColours(bool windowsLight) =>
        Theme == ThemeChoice.Light || Theme == ThemeChoice.MatchWindows && windowsLight;

    // Made at each show, for the language of tag. contrast: the system's colours while a contrast theme is on, which
    // the bubble then takes, fully opaque and with a 1 DIP border, without the language's colour.
    public BubbleStyle Style(bool windowsLight, ContrastColours? contrast = null, string tag = "")
    {
        bool light = LightColours(windowsLight), custom = Theme == ThemeChoice.Custom;
        uint background = ThemeBackground(windowsLight);
        uint text = !custom ? (light ? BubbleStyle.LightText : BubbleStyle.DarkText)
            : TextColour >= 0 ? (uint)TextColour : BubbleColours.TextOn(background);
        var theme = new BubbleColours
        {
            Background = background, Text = text, Border = text, Opacity = Opacity, BorderWidth = BorderWidth,
            BorderOpacity = BubbleStyle.GnomeBorderOpacity,
        };
        AccentUse use = LanguageColour switch
        {
            LanguageColourChoice.Bar => AccentUse.Bar,
            LanguageColourChoice.Tint => AccentUse.Tint,
            LanguageColourChoice.Border => AccentUse.Border,
            _ => AccentUse.None,
        };
        BubbleColours colours = BubbleColours.Resolve(theme, use, tag, Language(tag)?.Colour ?? -1, contrast);
        return new()
        {
            Background = colours.Background,
            Text = colours.Text,
            Border = colours.Border,
            Bar = colours.Bar,
            Opacity = colours.Opacity,
            Content = Content switch
            {
                ContentChoice.CodeOnly => BubbleContent.CodeOnly,
                ContentChoice.FlagOnly => BubbleContent.FlagOnly,
                _ => BubbleContent.FlagAndCode,
            },
            FlagSize = FlagSize,
            TextSize = TextSize,
            BorderWidth = colours.BorderWidth,
            BorderOpacity = colours.BorderOpacity,
            PositionX = PositionX,
            PositionY = PositionY,
            DurationMs = (uint)DurationMs,
            FadeOutMs = (uint)FadeOutMs,
        };
    }

    public uint ThemeBackground(bool windowsLight) => Theme == ThemeChoice.Custom ? (uint)BackgroundColour
        : LightColours(windowsLight) ? BubbleStyle.LightBackground : BubbleStyle.DarkBackground;

    // The language's colour as its bubble uses it, for its swatch; the automatic one also while LanguageColour is None.
    public uint LanguageColourOf(string tag, bool windowsLight) =>
        Language(tag) is { Colour: >= 0 } own ? (uint)own.Colour
        : LanguageColour == LanguageColourChoice.Tint ? LanguageColours.Fill(tag)
        : LanguageColours.Accent(tag, ThemeBackground(windowsLight));

    // What the bubble shows in place of the code: the language's own text, else the code.
    public string Code(InputLayout layout) =>
        Language(layout.Tag) is { Text.Length: > 0 } language ? language.Text : layout.Code;

    // The flag's country: the layout's, another the language names, or none, which shows the code instead.
    public string Country(InputLayout layout) => Language(layout.Tag) switch
    {
        { Flag: FlagChoice.None } => "",
        { Flag: FlagChoice.Other, FlagCountry.Length: 2 } language => language.FlagCountry,
        _ => layout.Country,
    };
}

// What a change of the settings asks of the app beyond saving them; App.ApplySettings acts on it.
internal readonly struct SettingsEffects
{
    // Write or delete the Run value; when that fails the switch goes back.
    public bool SetAutostart { get; init; }
    // Without autostart (under a profile) there is no Run value to change, so the switch goes back at once.
    public bool PutBackAutostart { get; init; }
    public bool SwitchLog { get; init; }
    // Show or hide the tray icon.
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
