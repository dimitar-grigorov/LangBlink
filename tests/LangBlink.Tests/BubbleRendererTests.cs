using LangBlink.Indicator;
using LangBlink.Platform;
using LangBlink.Settings;

namespace LangBlink.Tests;

// The renderer draws with GDI into memory, so these need no window. Pixels are premultiplied 0xAARRGGBB.
public class BubbleRendererTests
{
    static BubbleImage Render(BubbleStyle? style = null, uint dpi = 96) =>
        BubbleRenderer.Render("EN", "", style ?? Style(new()), dpi) ?? throw new InvalidOperationException("not drawn");

    // without the language's color, which the tests below take one use at a time
    static BubbleStyle Style(Settings.Settings settings)
    {
        settings.LanguageColor = LanguageColorChoice.None;
        return settings.Style(windowsLight: false);
    }

    // A color at an alpha, premultiplied, rounded as the renderer rounds.
    static uint Premultiplied(uint gray, double alpha)
    {
        uint a = (uint)(255 * alpha + 0.5), c = (uint)(gray * alpha + 0.5);
        return a << 24 | c << 16 | c << 8 | c;
    }

    // The middle of the top padding, which no text reaches.
    static uint Background(BubbleImage image, uint dpi = 96) => image[image.Width / 2, Dpi.Scale(BubbleStyle.PaddingY, dpi) / 2];

    [Fact]
    public void GrowsWithTheDpi()
    {
        using BubbleImage at100 = Render(dpi: 96), at150 = Render(dpi: 144), at200 = Render(dpi: 192);
        Assert.True(at150.Width > at100.Width && at150.Height > at100.Height);
        Assert.True(at200.Width > at150.Width && at200.Height > at150.Height);
        // twice the DPI, about twice the size: font hinting moves the text's width by a pixel or two
        Assert.InRange(at200.Width, 2 * at100.Width - 4, 2 * at100.Width + 4);
        Assert.InRange(at200.Height, 2 * at100.Height - 4, 2 * at100.Height + 4);
    }

    [Fact]
    public void TheCornersAreTransparent()
    {
        using BubbleImage image = Render();
        Assert.Equal(0u, image[0, 0]);
        Assert.Equal(0u, image[image.Width - 1, 0]);
        Assert.Equal(0u, image[0, image.Height - 1]);
        Assert.Equal(0u, image[image.Width - 1, image.Height - 1]);
    }

    [Theory]
    [InlineData(85)]
    [InlineData(25)]
    public void TheBackgroundIsItsColorAtTheOpacity(int opacity)
    {
        using BubbleImage image = Render(Style(new() { Opacity = opacity }));
        Assert.Equal(Premultiplied(0x1E, opacity / 100.0), Background(image));
    }

    [Fact]
    public void SomeTextPixelsAreOpaqueWhite()
    {
        using BubbleImage image = Render();
        int white = 0;
        foreach (uint pixel in image.Span)
            if (pixel == 0xFFFFFFFF)
                white++;
        Assert.True(white >= 20, $"{white} opaque white pixels");
    }

    [Fact]
    public void TheLightColorsDrawDarkTextOnLightGray()
    {
        using BubbleImage image = Render(Style(new() { Theme = ThemeChoice.Light }));
        Assert.Equal(Premultiplied(0xF3, 0.85), Background(image));
        Assert.Contains(0xFF1E1E1Eu, image.Span.ToArray());
    }

    [Fact]
    public void ABorderAddsToTheSizeInTheTextColorAt40Percent()
    {
        using BubbleImage plain = Render(dpi: 144), bordered = Render(Style(new() { BorderWidth = 2 }), 144);
        // 2 DIPs are 3 pixels at 150 %
        Assert.Equal(plain.Width + 6, bordered.Width);
        Assert.Equal(plain.Height + 6, bordered.Height);
        // the middle of the left edge: white at 40 % over the background at 85 %
        uint edge = bordered[0, bordered.Height / 2];
        uint alpha = (uint)(255 * (0.4 + 0.85 * 0.6)), gray = (uint)(255 * 0.4 + 0x1E * 0.85 * 0.6);
        Assert.InRange(edge >> 24, alpha - 1, alpha + 1);
        Assert.InRange(edge & 0xFF, gray - 1, gray + 1);
        // inside the border the background is as without one
        Assert.Equal(Background(plain, 144), bordered[bordered.Width / 2, 3 + Dpi.Scale(BubbleStyle.PaddingY, 144) / 2]);
    }

    [Fact]
    public void AContrastThemeDrawsAnOpaqueBubbleWithASolidBorder()
    {
        using BubbleImage plain = Render(dpi: 144),
            contrast = Render(new Settings.Settings().Style(false, new ContrastColors(0x000000, 0xFFFF00)), 144);
        // 1 DIP is 2 pixels at 150 %
        Assert.Equal(plain.Width + 4, contrast.Width);
        Assert.Equal(0xFFFFFF00u, contrast[0, contrast.Height / 2]);
        Assert.Equal(0xFF000000u, contrast[contrast.Width / 2, 2 + Dpi.Scale(BubbleStyle.PaddingY, 144) / 2]);
    }

    static BubbleStyle Colored(int use, int color) => new Settings.Settings
    {
        LanguageColor = use, Languages = [new("bg-BG") { Color = color }],
    }.Style(windowsLight: false, null, "bg-BG");

    [Fact]
    public void TheBarStandsBeforeTheFlagInTheLanguagesColor()
    {
        using BubbleImage plain = BubbleRenderer.Render("BG", "BG", Style(new()), 144)!,
            barred = BubbleRenderer.Render("BG", "BG", Colored(LanguageColorChoice.Bar, 0x33AA55), 144)!;
        // bar 10, 4 and gap 8 DIPs in place of the padding's 14: 8 DIPs more, 12 pixels at 150 %
        Assert.Equal(plain.Width + 12, barred.Width);
        Assert.Equal(plain.Height, barred.Height);
        int middle = barred.Height / 2, barX = Dpi.Scale(BubbleStyle.BarLeft, 144) + 3;
        Assert.Equal(0xFF33AA55u, barred[barX, middle]);
        // 0.9 em high, centered: the padding above it shows the background
        Assert.Equal(Background(plain, 144), barred[barX, Dpi.Scale(BubbleStyle.PaddingY, 144) / 2]);
        Assert.Equal(Background(plain, 144), barred[barX - 4, middle]);
        // the flag moved by the same 12 pixels
        int flagX = Dpi.Scale(BubbleStyle.PaddingX, 144) + 5;
        Assert.Equal(plain[flagX, middle], barred[flagX + 12, middle]);
    }

    [Fact]
    public void ATintFillsTheBackgroundAndTurnsTheTextDark()
    {
        using BubbleImage image = BubbleRenderer.Render("BG", "", Colored(LanguageColorChoice.Tint, 0xFFEB3B), 96)!;
        // the yellow at 85 %, premultiplied
        Assert.Equal(0xD9D9C832u, Background(image));
        Assert.Contains(0xFF1E1E1Eu, image.Span.ToArray());
        Assert.DoesNotContain(0xFFFFFFFFu, image.Span.ToArray());
    }

    [Fact]
    public void ALanguagesBorderIsItsColorOpaqueAndAtLeastTwoWide()
    {
        using BubbleImage plain = Render(dpi: 144), ringed = Render(Colored(LanguageColorChoice.Border, 0x33AA55), 144);
        // 2 DIPs are 3 pixels at 150 %
        Assert.Equal(plain.Width + 6, ringed.Width);
        Assert.Equal(0xFF33AA55u, ringed[0, ringed.Height / 2]);
        Assert.Equal(Background(plain, 144), ringed[ringed.Width / 2, 3 + Dpi.Scale(BubbleStyle.PaddingY, 144) / 2]);
    }

    // the country; on the light colors; whether its flag gets an outline
    [Theory]
    // Japan's white field and Poland's white half merge with the light gray
    [InlineData("JP", true, true)]
    [InlineData("PL", true, true)]
    [InlineData("BG", true, true)]
    // a white stripe that touches the edge only in short runs
    [InlineData("FR", true, false)]
    [InlineData("US", true, false)]
    [InlineData("DE", true, false)]
    // on the dark gray: a black stripe or a navy canton merges, white does not
    [InlineData("DE", false, true)]
    [InlineData("JP", false, false)]
    [InlineData("BG", false, false)]
    [InlineData("US", false, true)]
    public void AFlagWhoseEdgeIsLikeTheBackgroundGetsAnOutline(string country, bool light, bool outline)
    {
        uint[] flag = Flags.Get(country, 24, 18)!;
        Assert.Equal(outline, BubbleRenderer.NeedsOutline(flag, 24, 18,
            light ? BubbleStyle.LightBackground : BubbleStyle.DarkBackground));
    }

    [Fact]
    public void TheOutlineIsTheTextColorAtAQuarterOnTheFlagsEdge()
    {
        var light = new Settings.Settings { Theme = ThemeChoice.Light, Content = ContentChoice.FlagOnly };
        using BubbleImage image = BubbleRenderer.Render("JA", "JP", Style(light), 96)!;
        int left = Dpi.Scale(BubbleStyle.PaddingX, 96), middle = image.Height / 2;
        // the flag's left edge: white with the dark text color at 25 % over it; inside it, plain white
        uint edge = image[left, middle], inside = image[left + 3, middle];
        Assert.Equal(0xFFFFFFFFu, inside);
        uint gray = (uint)(0x1E * 0.25 + 255 * 0.75 + 0.5);
        Assert.InRange(edge & 0xFF, gray - 1, gray + 1);
        Assert.Equal(0xFFu, edge >> 24);
        // on the dark colors Japan stands out by itself
        var dark = new Settings.Settings { Content = ContentChoice.FlagOnly };
        using BubbleImage plain = BubbleRenderer.Render("JA", "JP", Style(dark), 96)!;
        Assert.Equal(0xFFFFFFFFu, plain[left, middle]);
    }
}
