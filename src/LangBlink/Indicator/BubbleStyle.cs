namespace LangBlink.Indicator;

// What the bubble shows. A country without a flag shows the code in every case.
internal enum BubbleContent
{
    FlagAndCode,
    CodeOnly,
    FlagOnly,
}

// How the bubble looks, where it sits and how long it stays: the GNOME bubble's values. Step 5 makes one from the
// settings; the fixed parts stay constants.
internal sealed class BubbleStyle
{
    // In DIPs, as GNOME's "padding: 6px 14px; border-radius: 14px".
    public const int PaddingX = 14, PaddingY = 6, Radius = 14;

    public const string Font = "Segoe UI";

    // The flag is 4:3, its height this share of the flag size, with corners rounded by FlagRadius DIPs; the gap to the
    // code is a share of the text size.
    public const int FlagHeightPercent = 90, FlagGapPercent = 30, FlagRadius = 2;

    // The border is the text colour at this opacity, as GNOME's rgba(255, 255, 255, 0.4).
    public const int BorderOpacity = 40;

    // 0xRRGGBB.
    public uint Background { get; init; } = 0x1E1E1E;
    public uint Text { get; init; } = 0xFFFFFF;

    // Of the background, in percent; the text is always opaque.
    public int Opacity { get; init; } = 85;

    public BubbleContent Content { get; init; }

    // In points, as Pango sizes GNOME's text and its emoji flag.
    public int FlagSize { get; init; } = 16;
    public int TextSize { get; init; } = 18;

    // In DIPs, 0 for none. It adds to the size, as a CSS border does.
    public int BorderWidth { get; init; }

    // Where the bubble's centre sits, in percent of the monitor's width and height.
    public int PositionX { get; init; } = 50;
    public int PositionY { get; init; } = 70;

    public uint DurationMs { get; init; } = 800;
    public uint FadeOutMs { get; init; } = 150;

    // GNOME's look, the default.
    public static readonly BubbleStyle Dark = new();

    // The dark look's grey as the text, on a light grey.
    public static readonly BubbleStyle Light = new() { Background = 0xF3F3F3, Text = 0x1E1E1E };
}
