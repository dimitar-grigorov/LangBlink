namespace LangBlink.Indicator;

// A country without a flag shows the code in every case.
internal enum BubbleContent
{
    FlagAndCode,
    CodeOnly,
    FlagOnly,
}

// One bubble's look, colors as 0xRRGGBB and the rest in percent; no defaults here, Settings.Style makes it.
internal sealed class BubbleStyle
{
    // GNOME's "padding: 6px 14px; border-radius: 14px" in DIPs; the sides keep this ratio to the Padding setting.
    public const int PaddingX = 14, PaddingY = 6, Radius = 14;

    // The layout's short text: smaller, semibold, and a gap after the code, shares of the text size.
    public const int VariantSizePercent = 60, VariantWeight = 600, VariantGapPercent = 15;

    public const string Font = "Segoe UI";

    // A 4:3 flag; FlagRadius in DIPs, the gap to the code a share of the text size.
    public const int FlagHeightPercent = 90, FlagGapPercent = 30, FlagRadius = 2;

    // The language's bar, as the predecessor's card has it, in DIPs from the inner edge; its height is a share of the text size.
    public const int BarLeft = 10, BarWidth = 4, BarGap = 8, BarRadius = 2, BarHeightPercent = 90;

    // The dark look's gray is also the text on the light gray.
    public const uint DarkBackground = 0x1E1E1E, DarkText = 0xFFFFFF, LightBackground = 0xF3F3F3, LightText = 0x1E1E1E;

    // GNOME's border is the text color at this opacity, its rgba(255, 255, 255, 0.4).
    public const int GnomeBorderOpacity = 40;

    // A language's ring is at least this wide, in DIPs, so it reads as a color and not as GNOME's thin line.
    public const int AccentBorderWidth = 2;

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

    // Above and below the content in DIPs, the sides in proportion (SidePadding).
    public required int Padding { get; init; }

    // In DIPs, 0 for none. It adds to the size, as a CSS border does.
    public required int BorderWidth { get; init; }
    public required int BorderOpacity { get; init; }

    // The bubble's center, of the monitor's width and height.
    public required int PositionX { get; init; }
    public required int PositionY { get; init; }

    public required uint DurationMs { get; init; }
    public required uint FadeOutMs { get; init; }

    // In DIPs: the side padding and the bar's place keep GNOME's proportions to the padding, so 6 gives 14, 10 and 8.
    public static int SidePadding(int padding) => (padding * PaddingX + PaddingY / 2) / PaddingY;
    public static int Share(int padding, int dips) => (SidePadding(padding) * dips + PaddingX / 2) / PaddingX;

    // White or the light theme's near-black, whichever stands out more.
    public static uint TextOn(uint background) =>
        Contrast(DarkText, background) >= Contrast(LightText, background) ? DarkText : LightText;

    // WCAG's contrast ratio, from 1 to 21.
    public static double Contrast(uint a, uint b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    static double Luminance(uint rgb) =>
        0.2126 * Linear(rgb >> 16) + 0.7152 * Linear(rgb >> 8) + 0.0722 * Linear(rgb);

    static double Linear(uint channel)
    {
        double c = (channel & 0xFF) / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}
