using LangBlink.Indicator;
using LangBlink.Layouts;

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

internal static class TrayChoice
{
    public const int AppIcon = 0, Code = 1, Flag = 2, Hidden = 3;
}

// What the user can change. Every field is an int with its default and has one row in Schema, which loads, saves,
// clamps, shows and logs it. Only App reads the fields, when it acts, and hands the parts what they take.
internal sealed class Settings
{
    public int Indicator = IndicatorChoice.Centre;
    public int Content = ContentChoice.FlagAndCode;
    // Where the bubble's centre sits, in percent of the monitor's width and height.
    public int PositionX = 50;
    public int PositionY = 70;
    public int Theme = ThemeChoice.Dark;
    // Of the background, in percent.
    public int Opacity = 85;
    // In points.
    public int FlagSize = 16;
    public int TextSize = 18;
    // In DIPs, 0 for none.
    public int BorderWidth;
    // Mirrors the Run key through Autostart rather than being stored with the rest.
    public int Autostart;
    // 0 for never.
    public int UpdateCheckDays = 7;

    public int DurationMs = 800;
    public int FadeOutMs = 150;
    public int ShowOnWindowChange = 1;
    public int HideInFullScreen = 1;
    public int TrayStyle = TrayChoice.AppIcon;
    public int UpdateAutomatically;
    public int DiagnosticLog;

    // A changed copy goes through App.ApplySettings.
    public Settings Copy() => (Settings)MemberwiseClone();

    // Whether a layout change shows the bubble. fullScreen: Windows reports an exclusive full-screen app or a
    // presentation. A preview shows whatever the settings say, or the settings window could not show the look.
    public bool ShowsBubble(ChangeReason reason, bool fullScreen) => HiddenBecause(reason, fullScreen) is null;

    // Why a layout change shows no bubble, for the log; null when it shows one.
    public string? HiddenBecause(ChangeReason reason, bool fullScreen) =>
        reason == ChangeReason.Preview ? null
        : Indicator == IndicatorChoice.Never ? "the indicator is off (Indicator)"
        : reason == ChangeReason.WindowChanged && ShowOnWindowChange == 0
            ? "another window came to the front (ShowOnWindowChange is off)"
        : fullScreen && HideInFullScreen != 0 ? "a full-screen app or a presentation (HideInFullScreen)"
        : null;

    // Whether the bubble takes the light colours; windowsLight is the Windows app mode ("Light" under Colours).
    public bool LightColours(bool windowsLight) =>
        Theme == ThemeChoice.Light || Theme == ThemeChoice.MatchWindows && windowsLight;

    // The bubble's look from the settings, made when a bubble is shown.
    public BubbleStyle Style(bool windowsLight)
    {
        BubbleStyle colours = LightColours(windowsLight) ? BubbleStyle.Light : BubbleStyle.Dark;
        return new()
        {
            Background = colours.Background,
            Text = colours.Text,
            Opacity = Opacity,
            Content = Content switch
            {
                ContentChoice.CodeOnly => BubbleContent.CodeOnly,
                ContentChoice.FlagOnly => BubbleContent.FlagOnly,
                _ => BubbleContent.FlagAndCode,
            },
            FlagSize = FlagSize,
            TextSize = TextSize,
            BorderWidth = BorderWidth,
            PositionX = PositionX,
            PositionY = PositionY,
            DurationMs = (uint)DurationMs,
            FadeOutMs = (uint)FadeOutMs,
        };
    }
}
