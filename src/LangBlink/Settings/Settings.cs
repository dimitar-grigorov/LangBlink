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
    public const int Dark = 0, Light = 1, MatchWindows = 2;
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

    // A changed copy goes through App.ApplySettings. Shallow, which is a full copy while every field is an int.
    public Settings Copy() => (Settings)MemberwiseClone();

    // For the log; null when the bubble shows. A preview shows whatever the settings say, or the settings window could
    // not show the look. fullScreen: a full-screen app holds every monitor the bubble would go to.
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
    public bool LightColours(bool windowsLight) =>
        Theme == ThemeChoice.Light || Theme == ThemeChoice.MatchWindows && windowsLight;

    // Made at each show. contrast: the system's colours while a contrast theme is on, which the bubble then takes,
    // fully opaque and with a 1 DIP border.
    public BubbleStyle Style(bool windowsLight, ContrastColours? contrast = null)
    {
        bool light = LightColours(windowsLight);
        return new()
        {
            Background = contrast?.Window ?? (light ? BubbleStyle.LightBackground : BubbleStyle.DarkBackground),
            Text = contrast?.Text ?? (light ? BubbleStyle.LightText : BubbleStyle.DarkText),
            Opacity = contrast is null ? Opacity : 100,
            Content = Content switch
            {
                ContentChoice.CodeOnly => BubbleContent.CodeOnly,
                ContentChoice.FlagOnly => BubbleContent.FlagOnly,
                _ => BubbleContent.FlagAndCode,
            },
            FlagSize = FlagSize,
            TextSize = TextSize,
            BorderWidth = contrast is null ? BorderWidth : 1,
            BorderOpacity = contrast is null ? BubbleStyle.GnomeBorderOpacity : 100,
            PositionX = PositionX,
            PositionY = PositionY,
            DurationMs = (uint)DurationMs,
            FadeOutMs = (uint)FadeOutMs,
        };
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
