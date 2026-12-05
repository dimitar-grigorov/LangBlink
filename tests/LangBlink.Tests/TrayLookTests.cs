using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Settings;
using LangBlink.Tray;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace LangBlink.Tests;

// What the tray icon shows for each style, its geometry, and the pixels GDI draws for it.
public class TrayLookTests
{
    static readonly InputLayout Bulgarian = new(0x04020402, "BG", "BG", "bg-BG", "Bulgarian (Bulgaria)", "Bulgarian"),
        English = new(0x04090409, "EN", "US", "en-US", "English (United States)", "US"),
        Spanish = new(0x580A, "ES", "419", "es-419", "Spanish (Latin America)", "Latin American");

    static readonly InputLayout[] Installed = [English, Bulgarian];

    static TrayLook Look(int style, InputLayout layout, bool taskbarLight = false, LanguageSettings? language = null) =>
        new Settings.Settings { TrayStyle = style, Languages = language is null ? [] : [language] }
            .Tray(layout, Installed, taskbarLight, windowsLight: false);

    [Theory]
    [InlineData(TrayChoice.AppIcon, (int)TrayKind.App)]
    [InlineData(TrayChoice.Hidden, (int)TrayKind.App)]
    [InlineData(TrayChoice.Flag, (int)TrayKind.Flag)]
    [InlineData(TrayChoice.CodeOnColor, (int)TrayKind.Tile)]
    [InlineData(TrayChoice.Code, (int)TrayKind.Code)]
    public void EachStyleHasItsKind(int style, int kind) => Assert.Equal((TrayKind)kind, Look(style, Bulgarian).Kind);

    [Fact]
    public void AFlagShowsTheCountryTheBubbleShows()
    {
        Assert.Equal("BG", Look(TrayChoice.Flag, Bulgarian).Country);
        var other = new LanguageSettings("bg-BG") { Flag = FlagChoice.Other, FlagCountry = "DE" };
        Assert.Equal("DE", Look(TrayChoice.Flag, Bulgarian, language: other).Country);
    }

    // a language whose flag is turned off, and a region without a flag
    [Fact]
    public void FlagModeShowsTheCodeForALanguageWithoutAFlag()
    {
        TrayLook none = Look(TrayChoice.Flag, Bulgarian, language: new("bg-BG") { Flag = FlagChoice.None });
        Assert.Equal(TrayKind.Code, none.Kind);
        Assert.Equal("BG", none.Text);
        TrayLook region = Look(TrayChoice.Flag, Spanish);
        Assert.Equal(TrayKind.Code, region.Kind);
        Assert.Equal("ES", region.Text);
    }

    [Theory]
    [InlineData(false, BubbleStyle.DarkText, BubbleStyle.DarkBackground)]
    [InlineData(true, BubbleStyle.LightText, BubbleStyle.LightBackground)]
    public void TheCodeAloneFollowsTheTaskbarsMode(bool taskbarLight, uint text, uint taskbar)
    {
        TrayLook look = Look(TrayChoice.Code, Bulgarian, taskbarLight);
        Assert.Equal(text, look.Foreground);
        Assert.Equal(taskbar, look.Background);
        Assert.Equal(taskbar, Look(TrayChoice.Flag, Bulgarian, taskbarLight).Background);
    }

    [Fact]
    public void TheTileTakesTheLanguagesColorAndTheTextThatReadsOnIt()
    {
        var settings = new Settings.Settings { TrayStyle = TrayChoice.CodeOnColor };
        TrayLook look = settings.Tray(Bulgarian, Installed, taskbarLight: true, windowsLight: false);
        Assert.Equal(settings.LanguageColorOf("bg-BG", windowsLight: false), look.Background);
        Assert.Equal(BubbleStyle.TextOn(look.Background), look.Foreground);
        // the user's own color, yellow, takes the near-black text
        TrayLook yellow = Look(TrayChoice.CodeOnColor, Bulgarian, language: new("bg-BG") { Color = 0xFFEB3B });
        Assert.Equal(0xFFEB3Bu, yellow.Background);
        Assert.Equal(BubbleStyle.LightText, yellow.Foreground);
    }

    [Fact]
    public void TheCodeIsTheLanguagesOwnTextAndTheInstalledOnesFitWithIt()
    {
        TrayLook look = Look(TrayChoice.CodeOnColor, Bulgarian, language: new("bg-BG") { Text = "БГ" });
        Assert.Equal("БГ", look.Text);
        Assert.Equal(["EN", "БГ"], look.Peers);
    }

    [Fact]
    public void LooksAreTheSameOnlyWithEveryPartTheSame()
    {
        TrayLook look = Look(TrayChoice.Code, Bulgarian);
        Assert.True(look.Same(Look(TrayChoice.Code, Bulgarian)));
        Assert.False(look.Same(Look(TrayChoice.Code, English)));
        Assert.False(look.Same(Look(TrayChoice.Code, Bulgarian, taskbarLight: true)));
        Assert.False(look.Same(new TrayLook(TrayKind.Code, "BG", "", look.Background, look.Foreground, ["EN"])));
    }

    // the em heights the widest text fits at, as widths: 10 per em
    [Theory]
    [InlineData(16, 200, 16)]
    [InlineData(16, 95, 9)]
    [InlineData(16, 5, 1)]
    public void TheTextTakesTheLargestSizeThatFits(int maxEm, int width, int em) =>
        Assert.Equal(em, TrayPlan.Fit(maxEm, width, size => size * 10));

    [Theory]
    [InlineData(16, 2, 14)]
    [InlineData(24, 3, 21)]
    [InlineData(32, 4, 28)]
    public void TheFlagIsAsWideAsTheIconAndCentered(int side, int top, int bottom)
    {
        RECT box = TrayPlan.FlagBox(side);
        Assert.Equal((0, top, side, bottom), (box.left, box.top, box.right, box.bottom));
    }

    [Fact]
    public void TheInkIsCenteredWithTheOddPixelBelow()
    {
        var pixels = new uint[16 * 16];
        // ink from x 2 to 9 and y 3 to 10, the faint pixel at 11 left out
        for (int y = 3; y <= 10; y++)
            for (int x = 2; x <= 9; x++)
                pixels[y * 16 + x] = 0xFFFFFF;
        pixels[3 * 16 + 11] = 0x404040;
        RECT ink = TrayPlan.InkBounds(pixels, 16);
        Assert.Equal((2, 3, 10, 11), (ink.left, ink.top, ink.right, ink.bottom));
        Assert.Equal(new System.Drawing.Point(2, 1), TrayPlan.Center(ink, 16));
        // no ink at all centers nothing
        Assert.Equal(System.Drawing.Point.Empty, TrayPlan.Center(TrayPlan.InkBounds(new uint[256], 16), 16));
    }

    [Theory]
    [InlineData(0x00000000u, 0x00000000u)]
    [InlineData(0xFF123456u, 0xFF123456u)]
    [InlineData(0x80408000u, 0x8080FF00u)]
    [InlineData(0x40FFFFFFu, 0x40FFFFFFu)]
    public void AnIconTakesStraightAlpha(uint premultiplied, uint straight) =>
        Assert.Equal(straight, TrayPlan.Straight(premultiplied));

    static BubbleImage Render(TrayLook look, int side = 16) =>
        TrayRenderer.Render(look, side) ?? throw new InvalidOperationException("not drawn");

    [Fact]
    public void ATileIsTheColorWithRoundedCornersAndTheTextOnIt()
    {
        using BubbleImage image = Render(new TrayLook(TrayKind.Tile, "BG", "", 0x0B7A3E, 0xFFFFFF, []), 32);
        Assert.Equal(0u, image[0, 0]);
        Assert.Equal(0xFF0B7A3Eu, image[1, 16]);
        Assert.Contains(0xFFFFFFFFu, image.Span.ToArray());
    }

    [Fact]
    public void TheCodeAloneHasOnlyItsTextOnNothing()
    {
        using BubbleImage image = Render(new TrayLook(TrayKind.Code, "EN", "", 0xF3F3F3, 0x1E1E1E, []));
        Assert.Equal(0u, image[0, 0]);
        Assert.Equal(0u, image[15, 15]);
        Assert.Contains(0xFF1E1E1Eu, image.Span.ToArray());
        Assert.All(image.Span.ToArray(), pixel => Assert.True(pixel == 0 || (pixel & 0xFFFFFF) <= 0x1E1E1E));
    }

    [Fact]
    public void ThePeersMakeTheTextSmaller()
    {
        static int InkWidth(TrayLook look)
        {
            using BubbleImage image = Render(look, 32);
            int left = 32, right = 0;
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                    if (image[x, y] >> 24 >= 128)
                        (left, right) = (Math.Min(left, x), Math.Max(right, x + 1));
            return right - left;
        }
        Assert.True(InkWidth(new TrayLook(TrayKind.Code, "BG", "", 0, 0xFFFFFF, ["WWWW"]))
            < InkWidth(new TrayLook(TrayKind.Code, "BG", "", 0, 0xFFFFFF, [])));
    }

    [Fact]
    public void AFlagFillsTheWidthBetweenEmptyRows()
    {
        using BubbleImage image = Render(new TrayLook(TrayKind.Flag, "", "BG", 0x1E1E1E, 0xFFFFFF, []));
        // Bulgaria's white, green and red from the top; nothing above and below the 16 by 12 flag
        Assert.Equal(0u, image[8, 0]);
        Assert.Equal(0u, image[8, 15]);
        Assert.True((image[8, 3] & 0xFF) > 0xE0);
        Assert.True((image[8, 8] >> 8 & 0xFF) > (image[8, 8] >> 16 & 0xFF));
        Assert.True((image[8, 12] >> 16 & 0xFF) > 0xA0 && (image[8, 12] & 0xFF) < 0x60);
    }

    [Fact]
    public void TheAppsIconIsNotDrawnAndTheOthersMakeAnIcon()
    {
        Assert.Null(TrayRenderer.Render(TrayLook.App, 16));
        HICON icon = TrayRenderer.Icon(new TrayLook(TrayKind.Tile, "BG", "", 0x0B7A3E, 0xFFFFFF, []), 20);
        Assert.False(icon.IsNull);
        Assert.True(PInvoke.DestroyIcon(icon));
    }
}
