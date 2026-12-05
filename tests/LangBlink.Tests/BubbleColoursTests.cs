using LangBlink.Indicator;
using LangBlink.Platform;

namespace LangBlink.Tests;

public class BubbleColoursTests
{
    const int UseNone = (int)AccentUse.None, UseBar = (int)AccentUse.Bar, UseTint = (int)AccentUse.Tint,
        UseBorder = (int)AccentUse.Border;

    static readonly BubbleColours Dark = new()
    {
        Background = BubbleStyle.DarkBackground, Text = BubbleStyle.DarkText, Border = BubbleStyle.DarkText,
        Opacity = 85, BorderWidth = 0, BorderOpacity = BubbleStyle.GnomeBorderOpacity,
    };

    static readonly BubbleColours Light = Dark with
    {
        Background = BubbleStyle.LightBackground, Text = BubbleStyle.LightText, Border = BubbleStyle.LightText,
        BorderWidth = 3,
    };

    static readonly uint Russian = LanguageColours.Bright[LanguageColours.Red],
        RussianDeep = LanguageColours.Deep[LanguageColours.Red];

    [Fact]
    public void NoUseLeavesTheThemesColours()
    {
        Assert.Equal(Dark, BubbleColours.Resolve(Dark, AccentUse.None, "ru-RU", 0x33AA55, null));
        Assert.Equal(Light, BubbleColours.Resolve(Light, AccentUse.None, "ru-RU", -1, null));
    }

    // use, the user's colour, the light theme
    [Theory]
    [InlineData(UseBar, -1, false)]
    [InlineData(UseBar, 0x33AA55, false)]
    [InlineData(UseBorder, -1, false)]
    [InlineData(UseBorder, 0x33AA55, true)]
    [InlineData(UseTint, -1, true)]
    [InlineData(UseTint, 0x1B5E20, false)]
    public void TheLanguagesColourShowsInItsUse(int accentUse, int colour, bool light)
    {
        var use = (AccentUse)accentUse;
        BubbleColours theme = light ? Light : Dark;
        BubbleColours got = BubbleColours.Resolve(theme, use, "ru-RU", colour, null);
        // automatic: the bright tone on the dark bubble, the deep one on the light bubble and as a fill
        uint expected = colour >= 0 ? (uint)colour : light || use == AccentUse.Tint ? RussianDeep : Russian;
        Assert.Equal(theme.Opacity, got.Opacity);
        switch (use)
        {
            case AccentUse.Bar:
                Assert.Equal(theme with { Bar = expected }, got);
                break;
            case AccentUse.Border:
                Assert.Equal(theme with { Border = expected, BorderWidth = Math.Max(theme.BorderWidth, 2), BorderOpacity = 100 },
                    got);
                break;
            case AccentUse.Tint:
                Assert.Equal(theme with { Background = expected, Text = BubbleStyle.DarkText, Border = BubbleStyle.DarkText },
                    got);
                break;
        }
    }

    // The user's colour stays as picked; only the text on it turns to what reads.
    [Theory]
    [InlineData(0xFFEB3B, BubbleStyle.LightText)]
    [InlineData(0xFFFFFF, BubbleStyle.LightText)]
    [InlineData(0x0D47A1, BubbleStyle.DarkText)]
    [InlineData(0x000000, BubbleStyle.DarkText)]
    public void ATintKeepsThePickedColourAndAReadableText(int colour, uint text)
    {
        BubbleColours got = BubbleColours.Resolve(Dark, AccentUse.Tint, "bg-BG", colour, null);
        Assert.Equal((uint)colour, got.Background);
        Assert.Equal(text, got.Text);
        Assert.True(BubbleColours.Contrast(got.Text, got.Background) >= 4.5);
    }

    [Theory]
    [InlineData(UseNone)]
    [InlineData(UseBar)]
    [InlineData(UseTint)]
    [InlineData(UseBorder)]
    public void AContrastThemeWins(int use)
    {
        var system = new ContrastColours(0x000000, 0xFFFF00);
        BubbleColours got = BubbleColours.Resolve(Light, (AccentUse)use, "ru-RU", 0x33AA55, system);
        Assert.Equal(new BubbleColours
        {
            Background = 0x000000, Text = 0xFFFF00, Border = 0xFFFF00, Opacity = 100, BorderWidth = 1, BorderOpacity = 100,
        }, got);
    }

    [Theory]
    [InlineData(0x000000u, 0xFFFFFFu, 21.0)]
    [InlineData(0x777777u, 0x777777u, 1.0)]
    [InlineData(0xFFFFFFu, 0x767676u, 4.54)]
    public void TheContrastIsWcagsRatio(uint a, uint b, double ratio)
    {
        Assert.Equal(ratio, BubbleColours.Contrast(a, b), 2);
        Assert.Equal(ratio, BubbleColours.Contrast(b, a), 2);
    }
}
