using System.Drawing;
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

    [Theory]
    [InlineData(144u)]
    [InlineData(192u)]
    public void HigherDpiMakesTheBubbleLarger(uint dpi)
    {
        using BubbleImage standard = Render(), scaled = Render(dpi: dpi);
        Assert.True(scaled.Width > standard.Width);
        Assert.True(scaled.Height > standard.Height);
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
    [InlineData(ThemeChoice.Dark, 25, BubbleStyle.DarkBackground, BubbleStyle.DarkText)]
    [InlineData(ThemeChoice.Light, 85, BubbleStyle.LightBackground, BubbleStyle.LightText)]
    public void OpacityFadesTheBackgroundAndLeavesTheCodeReadable(int theme, int opacity, uint background, uint text)
    {
        using BubbleImage image = Render(Style(new() { Theme = theme, Opacity = opacity }));

        Assert.Equal(Premultiplied(background & 0xFF, opacity / 100.0), Background(image));
        Assert.Contains(0xFF000000u | text, image.Span.ToArray());
    }

    [Fact]
    public void ABorderAddsSpaceAndUsesTheTextColor()
    {
        BubbleStyle style = Style(new() { BorderWidth = 2 });
        using BubbleImage plain = Render(dpi: 144), bordered = Render(style, 144);
        int width = Dpi.Scale(style.BorderWidth, 144);

        Assert.Equal(plain.Width + 2 * width, bordered.Width);
        Assert.Equal(plain.Height + 2 * width, bordered.Height);
        uint edge = bordered[0, bordered.Height / 2];
        uint background = Background(plain, 144);
        Assert.True((edge & 0xFF) > (background & 0xFF));
        Assert.InRange(edge >> 24, (background >> 24) + 1, 254u);
        Assert.Equal(background, bordered[bordered.Width / 2, width + Dpi.Scale(style.Padding, 144) / 2]);
    }

    [Fact]
    public void AContrastThemeDrawsAnOpaqueBubbleWithASolidBorder()
    {
        BubbleStyle style = new Settings.Settings().Style(false, new ContrastColors(0, 0xFFFF00));
        using BubbleImage image = Render(style);
        int inset = style.BorderWidth + style.Padding / 2;

        Assert.Equal(0xFFFFFF00u, image[0, image.Height / 2]);
        Assert.Equal(0xFF000000u, image[image.Width / 2, inset]);
    }

    static BubbleStyle Colored(int use, int color) => new Settings.Settings
    {
        LanguageColor = use, Languages = [new("bg-BG") { Color = color }],
    }.Style(windowsLight: false, null, "bg-BG");

    [Fact]
    public void TheBarLeavesRoomForTheFlagAndUsesTheLanguageColor()
    {
        const uint accent = 0xFF33AA55;
        using BubbleImage plain = BubbleRenderer.Render("BG", "BG", Style(new()), 144)!,
            barred = BubbleRenderer.Render("BG", "BG", Colored(LanguageColorChoice.Bar, (int)(accent & 0xFFFFFF)), 144)!;
        Assert.True(barred.Width > plain.Width);

        uint[] row = [.. barred.Span.Slice(barred.Width * (barred.Height / 2), barred.Width)];
        int bar = Array.IndexOf(row, accent), flag = Array.IndexOf(row, 0xFF00966Eu);
        Assert.InRange(bar, 0, barred.Width - 1);
        Assert.True(flag > bar);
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
    public void ALanguageBorderDrawsAnOpaqueAccentAroundTheBackground()
    {
        BubbleStyle style = Colored(LanguageColorChoice.Border, 0x33AA55);
        using BubbleImage plain = Render(), image = Render(style);

        Assert.Equal(0xFF33AA55u, image[0, image.Height / 2]);
        Assert.Equal(Background(plain), image[image.Width / 2, style.BorderWidth + style.Padding / 2]);
    }

    [Theory]
    [InlineData(96u)]
    [InlineData(144u)]
    [InlineData(192u)]
    public void ShortLayoutTextIsSmallerAndSharesTheCodesBaseline(uint dpi)
    {
        BubbleStyle style = Style(new());
        int em = Dpi.FromPoints(style.TextSize, dpi);
        var flag = new Size(19, 14);
        var code = new TextBox(30, 32, 26);
        var variant = new TextBox(18, 19, 15);
        BubblePlan plan = BubbleRenderer.Plan(style, dpi, flag, code, variant);
        BubblePlan alone = BubbleRenderer.Plan(style, dpi, flag, code, default);

        Assert.InRange(BubbleRenderer.VariantEm(em), 1, em - 1);
        Assert.Equal(plan.Code.Y + code.Ascent, plan.Variant.Y + variant.Ascent);
        Assert.True(plan.Flag.right < plan.Code.X);
        Assert.True(plan.Code.X + code.Width < plan.Variant.X);
        Assert.True(plan.Variant.X + variant.Width <= plan.Width);
        Assert.InRange(plan.Variant.Y, plan.Code.Y, plan.Code.Y + code.Height - variant.Height);
        Assert.Equal(alone.Code, plan.Code);
        Assert.Equal(alone.Height, plan.Height);
    }

    [Fact]
    public void WithoutTheCodeTheShortTextFollowsTheFlag()
    {
        BubbleStyle style = Style(new() { Content = ContentChoice.FlagOnly });
        var variant = new TextBox(18, 19, 15);
        BubblePlan plan = BubbleRenderer.Plan(style, 96, new Size(19, 14), default, variant);

        Assert.True(plan.Flag.right < plan.Variant.X);
        Assert.True(plan.Variant.Y + variant.Height <= plan.Height);
    }

    [Theory]
    [InlineData(96u)]
    [InlineData(144u)]
    [InlineData(192u)]
    public void PaddingSurroundsTheCodeAndCanBeRemoved(uint dpi)
    {
        var code = new TextBox(40, 30, 24);
        BubblePlan padded = BubbleRenderer.Plan(Style(new() { Padding = 12 }), dpi, default, code, default);
        BubblePlan none = BubbleRenderer.Plan(Style(new() { Padding = 0 }), dpi, default, code, default);

        Assert.Equal(Point.Empty, none.Code);
        Assert.Equal((code.Width, code.Height), (none.Width, none.Height));
        Assert.True(padded.Code.X > 0);
        Assert.Equal(Dpi.Scale(12, dpi), padded.Code.Y);
        Assert.Equal((code.Width + 2 * padded.Code.X, code.Height + 2 * padded.Code.Y), (padded.Width, padded.Height));
    }

    [Theory]
    [InlineData(ContentChoice.FlagAndCode)]
    [InlineData(ContentChoice.CodeOnly)]
    [InlineData(ContentChoice.FlagOnly)]
    public void ShortLayoutTextWidensTheDrawnBubble(int content)
    {
        BubbleStyle style = Style(new() { Content = content });
        using BubbleImage plain = BubbleRenderer.Render("BG", "BG", style, 144)!,
            variant = BubbleRenderer.Render("BG", "BG", style, 144, "pho")!;

        Assert.True(variant.Width > plain.Width);
        Assert.True(variant.Height >= plain.Height);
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
    public void ABlendingFlagGetsADarkerEdgeAndKeepsItsInterior()
    {
        var light = new Settings.Settings { Theme = ThemeChoice.Light, Content = ContentChoice.FlagOnly };
        using BubbleImage image = BubbleRenderer.Render("JA", "JP", Style(light), 96)!;
        int left = Dpi.Scale(BubbleStyle.PaddingX, 96), middle = image.Height / 2;
        // the flag's left edge: white with the dark text color at 25 % over it; inside it, plain white
        uint edge = image[left, middle], inside = image[left + 3, middle];
        Assert.Equal(0xFFFFFFFFu, inside);
        Assert.InRange(edge & 0xFF, 0x1Fu, 0xFEu);
        Assert.Equal(0xFFu, edge >> 24);
        // on the dark colors Japan stands out by itself
        var dark = new Settings.Settings { Content = ContentChoice.FlagOnly };
        using BubbleImage plain = BubbleRenderer.Render("JA", "JP", Style(dark), 96)!;
        Assert.Equal(0xFFFFFFFFu, plain[left, middle]);
    }
}
