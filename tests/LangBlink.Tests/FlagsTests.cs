using LangBlink.Indicator;
using LangBlink.Platform;
using LangBlink.Settings;

namespace LangBlink.Tests;

// The flag pack, its decoder and scaler, and the flag's part of the bubble. Pixels are premultiplied 0xAARRGGBB.
public class FlagsTests
{
    // without the language's bar, so the flag stands at the padding
    static BubbleImage Render(string code, string country, int content = ContentChoice.FlagAndCode, uint dpi = 96) =>
        BubbleRenderer.Render(code, country, new Settings.Settings { Content = content, LanguageColor = LanguageColorChoice.None }
            .Style(windowsLight: false), dpi)
        ?? throw new InvalidOperationException("not drawn");

    // The default flag at 100 %: 16 pt are 21 pixels, 0.9 of them 19, by 25 for 4:3.
    const int FlagWidth = 25, FlagHeight = 19;

    static uint FlagPixel(BubbleImage image, int x, int y) =>
        image[BubbleStyle.PaddingX + x, (image.Height - FlagHeight) / 2 + y];

    [Theory]
    [InlineData("BG")]
    [InlineData("US")]
    [InlineData("GB")]
    [InlineData("DE")]
    [InlineData("RU")]
    [InlineData("JP")]
    [InlineData("bg")]
    public void ACountryWithAFlagIsFound(string country) => Assert.True(Flags.Find(country) >= 0);

    [Theory]
    // regions of es-419 and en-001, no country, no such country, flag-icons' placeholder, longer and shorter codes
    [InlineData("419")]
    [InlineData("001")]
    [InlineData("")]
    [InlineData("QQ")]
    [InlineData("XX")]
    [InlineData("BGR")]
    [InlineData("B")]
    [InlineData("БГ")]
    public void ACountryWithoutAFlagIsNotFound(string country)
    {
        Assert.Equal(-1, Flags.Find(country));
        Assert.Null(Flags.Get(country, FlagWidth, FlagHeight));
    }

    [Fact]
    public void TheIndexIsSortedAndEveryFlagDecodes()
    {
        Assert.True(Flags.Count > 0);
        var pixels = new uint[Flags.Width * Flags.Height];
        for (int flag = 0; flag < Flags.Count; flag++)
        {
            Assert.Equal(flag, Flags.Find(Flags.Country(flag)));
            Array.Fill(pixels, 0x12345678u);
            Flags.Decode(flag, pixels);
            Assert.DoesNotContain(0x12345678u, pixels);
        }
    }

    [Fact]
    public void OnlyAFlagThatIsNotARectangleHasClearPixels()
    {
        var pixels = new uint[Flags.Width * Flags.Height];
        Flags.Decode(Flags.Find("NP"), pixels);
        Assert.Equal(0u, pixels[Flags.Width - 1]);
        Flags.Decode(Flags.Find("BG"), pixels);
        Assert.All(pixels, pixel => Assert.Equal(0xFFu, pixel >> 24));
    }

    [Fact]
    public void RunsAndSingleColorsDecode()
    {
        // two colors; three of the second, then the first, the second, the first one by one
        byte[] data = [1, 1, 2, 3, 255, 4, 5, 6, 255, 129, 1, 2, 0, 1, 0];
        var pixels = new uint[6];
        Flags.Decode(data, pixels);
        Assert.Equal([0xFF060504, 0xFF060504, 0xFF060504, 0xFF030201, 0xFF060504, 0xFF030201], pixels);
    }

    [Fact]
    public void ScalingAveragesByArea()
    {
        uint[] source = [0xFF000000, 0xFF0000FF, 0xFF00FF00, 0xFFFF0000];
        Assert.Equal(source, Flags.Scale(source, 2, 2, 2, 2));
        Assert.Equal([0xFF404040u], Flags.Scale(source, 2, 2, 1, 1));
        // three columns into two: each takes one whole and half of the middle one
        Assert.Equal([0xFF00002Bu, 0xFF0000D5u], Flags.Scale([0xFF000000, 0xFF000080, 0xFF0000FF], 3, 1, 2, 1));
        // larger: the nearest pixel
        Assert.Equal([0xFF000000u, 0xFF000000u, 0xFF0000FFu, 0xFF0000FFu], Flags.Scale([0xFF000000, 0xFF0000FF], 2, 1, 4, 1));
    }

    [Fact]
    public void AddingAFlagLeavesRoomForTheCodeAndRoundsTheFlagCorners()
    {
        using BubbleImage flagged = Render("BG", "BG"), plain = Render("BG", "BG", ContentChoice.CodeOnly);
        Assert.True(flagged.Width > plain.Width);
        Assert.Equal(plain.Height, flagged.Height);
        Assert.NotEqual(FlagPixel(flagged, 3, 0), FlagPixel(flagged, 0, 0));
        Assert.Equal(0xFF00966Eu, FlagPixel(flagged, FlagWidth / 2, FlagHeight / 2));
    }

    [Fact]
    public void CodeOnlyIgnoresTheFlagCountry()
    {
        using BubbleImage plain = Render("BG", "BG", ContentChoice.CodeOnly), noCountry = Render("BG", "");
        Assert.Equal(noCountry.Span.ToArray(), plain.Span.ToArray());
    }

    [Fact]
    public void FlagOnlyIgnoresTheCode()
    {
        using BubbleImage flagged = Render("BG", "BG", ContentChoice.FlagOnly),
            noCode = Render("", "BG", ContentChoice.FlagOnly);
        Assert.Equal((noCode.Width, noCode.Height), (flagged.Width, flagged.Height));
        Assert.Equal(noCode.Span.ToArray(), flagged.Span.ToArray());
        Assert.Equal(0xFF00966Eu, flagged[flagged.Width / 2, flagged.Height / 2]);
    }

    [Theory]
    [InlineData(ContentChoice.FlagAndCode)]
    [InlineData(ContentChoice.FlagOnly)]
    public void ACountryWithoutAFlagShowsTheCode(int content)
    {
        using BubbleImage fallback = Render("ES", "419", content), plain = Render("ES", "419", ContentChoice.CodeOnly);
        Assert.Equal(plain.Span.ToArray(), fallback.Span.ToArray());
        Assert.Contains(0xFFFFFFFFu, fallback.Span.ToArray());
    }

    [Fact]
    public void TheFlagGrowsWithItsSizeAndTheDpi()
    {
        using BubbleImage small = Render("BG", "BG", ContentChoice.FlagOnly);
        using BubbleImage large = BubbleRenderer.Render("BG", "BG", new Settings.Settings
        {
            Content = ContentChoice.FlagOnly, FlagSize = 32, LanguageColor = LanguageColorChoice.None,
        }.Style(windowsLight: false), 96)!;
        using BubbleImage scaled = Render("BG", "BG", ContentChoice.FlagOnly, dpi: 192);
        Assert.True(large.Width > small.Width && large.Height > small.Height);
        Assert.True(scaled.Width > small.Width && scaled.Height > small.Height);
    }
}
