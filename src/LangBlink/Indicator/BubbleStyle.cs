namespace LangBlink.Indicator;

// A country without a flag shows the code in every case.
internal enum BubbleContent
{
    FlagAndCode,
    CodeOnly,
    FlagOnly,
}

// What one bubble looks like; colours are 0xRRGGBB, opacities and positions percentages. Settings.Style makes it, so
// the values have no defaults here; the fixed parts of the GNOME look stay constants.
internal sealed class BubbleStyle
{
    // In DIPs, as GNOME's "padding: 6px 14px; border-radius: 14px".
    public const int PaddingX = 14, PaddingY = 6, Radius = 14;

    public const string Font = "Segoe UI";

    // The flag is 4:3, its height this share of the flag size, with corners rounded by FlagRadius DIPs; the gap to the
    // code is a share of the text size.
    public const int FlagHeightPercent = 90, FlagGapPercent = 30, FlagRadius = 2;

    // The language's bar, as the predecessor's card has it, in DIPs from the inner edge; its height is a share of the text size.
    public const int BarLeft = 10, BarWidth = 4, BarGap = 8, BarRadius = 2, BarHeightPercent = 90;

    // The dark look's grey is also the text on the light grey.
    public const uint DarkBackground = 0x1E1E1E, DarkText = 0xFFFFFF, LightBackground = 0xF3F3F3, LightText = 0x1E1E1E;

    // GNOME's border is the text colour at this opacity, its rgba(255, 255, 255, 0.4).
    public const int GnomeBorderOpacity = 40;

    public required uint Background { get; init; }
    public required uint Text { get; init; }
    public required uint Border { get; init; }

    // Drawn before the flag; null for none.
    public uint? Bar { get; init; }

    // Of the background; the text is always opaque.
    public required int Opacity { get; init; }

    public required BubbleContent Content { get; init; }

    // In points, as Pango sizes GNOME's text and its emoji flag.
    public required int FlagSize { get; init; }
    public required int TextSize { get; init; }

    // In DIPs, 0 for none. It adds to the size, as a CSS border does.
    public required int BorderWidth { get; init; }
    public required int BorderOpacity { get; init; }

    // The bubble's centre, of the monitor's width and height.
    public required int PositionX { get; init; }
    public required int PositionY { get; init; }

    public required uint DurationMs { get; init; }
    public required uint FadeOutMs { get; init; }
}
