using LangBlink.Platform;

namespace LangBlink.Indicator;

// How the language's colour shows on the bubble.
internal enum AccentUse
{
    None,
    // The predecessor's bar before the flag.
    Bar,
    // The background takes the colour, the text turns white or near-black to stay readable on it.
    Tint,
    Border,
}

// The colours of one bubble, 0xRRGGBB, with the opacities and the border width that go with them.
internal readonly struct BubbleColours
{
    // A language's ring is at least this wide, in DIPs, so it reads as a colour and not as GNOME's thin line.
    public const int AccentBorderWidth = 2;

    public uint Background { get; init; }
    public uint Text { get; init; }
    public uint Border { get; init; }
    public int Opacity { get; init; }
    public int BorderWidth { get; init; }
    public int BorderOpacity { get; init; }
    // Null for no bar.
    public uint? Bar { get; init; }

    // Over the theme's colours, the language's in the given use; a contrast theme wins over both, while the language's
    // text and flag still apply. colour: the user's, kept as picked, or -1 for the language's automatic one.
    public static BubbleColours Resolve(BubbleColours theme, AccentUse use, string tag, int colour,
        ContrastColours? contrast)
    {
        if (contrast is ContrastColours system)
            return new()
            {
                Background = system.Window, Text = system.Text, Border = system.Text, Opacity = 100, BorderWidth = 1,
                BorderOpacity = 100,
            };
        switch (use)
        {
            case AccentUse.Bar:
                return theme with { Bar = colour >= 0 ? (uint)colour : LanguageColours.Accent(tag, theme.Background) };
            case AccentUse.Border:
                return theme with
                {
                    Border = colour >= 0 ? (uint)colour : LanguageColours.Accent(tag, theme.Background),
                    BorderWidth = Math.Max(theme.BorderWidth, AccentBorderWidth),
                    BorderOpacity = 100,
                };
            case AccentUse.Tint:
                uint fill = colour >= 0 ? (uint)colour : LanguageColours.Fill(tag);
                return theme with { Background = fill, Text = TextOn(fill), Border = TextOn(fill) };
            default:
                return theme;
        }
    }

    // White or the light theme's near-black, whichever stands out more.
    public static uint TextOn(uint background) =>
        Contrast(BubbleStyle.DarkText, background) >= Contrast(BubbleStyle.LightText, background)
            ? BubbleStyle.DarkText : BubbleStyle.LightText;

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
