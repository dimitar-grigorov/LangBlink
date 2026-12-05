using LangBlink.Indicator;
using LangBlink.Platform;
using LangBlink.Settings;

namespace LangBlink.Tests;

// Settings.Style resolves the bubble's colors: the theme's, then the language's in its use, a contrast theme over both.
public class BubbleStyleTests
{
    const int None = LanguageColorChoice.None, Bar = LanguageColorChoice.Bar, Tint = LanguageColorChoice.Tint,
        Border = LanguageColorChoice.Border;

    static readonly uint Russian = LanguageColors.Bright[LanguageColors.Red],
        RussianDeep = LanguageColors.Deep[LanguageColors.Red];

    // theme, the Windows app mode is light
    [Theory]
    [InlineData(ThemeChoice.Dark, false, false)]
    [InlineData(ThemeChoice.Dark, true, false)]
    [InlineData(ThemeChoice.Light, false, true)]
    [InlineData(ThemeChoice.Light, true, true)]
    [InlineData(ThemeChoice.MatchWindows, false, false)]
    [InlineData(ThemeChoice.MatchWindows, true, true)]
    [InlineData(ThemeChoice.Custom, true, false)]
    public void TheThemePicksTheColors(int theme, bool windowsLight, bool light)
    {
        var s = new Settings.Settings { Theme = theme, LanguageColor = None };
        Assert.Equal(light, s.LightColors(windowsLight));
        BubbleStyle style = s.Style(windowsLight);
        Assert.Equal(light ? BubbleStyle.LightBackground : BubbleStyle.DarkBackground, style.Background);
        Assert.Equal(light ? BubbleStyle.LightText : BubbleStyle.DarkText, style.Text);
        Assert.Equal(style.Text, style.Border);
        Assert.Equal(BubbleStyle.GnomeBorderOpacity, style.BorderOpacity);
        Assert.Null(style.Bar);
    }

    [Fact]
    public void TheLanguagesColorIsOffByDefaultAndASideBarWhenOn()
    {
        BubbleStyle style = new Settings.Settings().Style(windowsLight: false, null, "ru-RU");
        Assert.Null(style.Bar);
        Assert.Equal(BubbleStyle.DarkBackground, style.Background);
        style = new Settings.Settings { LanguageColor = LanguageColorChoice.Bar }.Style(windowsLight: false, null, "ru-RU");
        Assert.Equal(Russian, style.Bar);
    }

    // background, text setting; the text drawn
    [Theory]
    [InlineData(0x1E1E1E, -1, 0xFFFFFF)]
    [InlineData(0xFFEB3B, -1, 0x1E1E1E)]
    [InlineData(0x0D47A1, -1, 0xFFFFFF)]
    // a text color the user picked, even an unreadable one
    [InlineData(0x0D47A1, 0x0D47A1, 0x0D47A1)]
    public void TheCustomThemeTakesItsColorsAndAReadableTextByDefault(int background, int text, int drawn)
    {
        BubbleStyle style = new Settings.Settings
        {
            Theme = ThemeChoice.Custom, BackgroundColor = background, TextColor = text,
        }.Style(windowsLight: true);
        Assert.Equal((uint)background, style.Background);
        Assert.Equal((uint)drawn, style.Text);
    }

    // use, the user's color, the light theme
    [Theory]
    [InlineData(None, 0x33AA55, false)]
    [InlineData(None, -1, true)]
    [InlineData(Bar, -1, false)]
    [InlineData(Bar, 0x33AA55, false)]
    [InlineData(Border, -1, false)]
    [InlineData(Border, 0x33AA55, true)]
    [InlineData(Tint, -1, true)]
    [InlineData(Tint, 0x1B5E20, false)]
    public void TheLanguagesColorShowsInItsUse(int use, int color, bool light)
    {
        int theme = light ? ThemeChoice.Light : ThemeChoice.Dark, width = light ? 3 : 0;
        BubbleStyle plain = new Settings.Settings { Theme = theme, BorderWidth = width }.Style(false);
        BubbleStyle got = new Settings.Settings
        {
            Theme = theme, BorderWidth = width, LanguageColor = use, Languages = [new("ru-RU") { Color = color }],
        }.Style(false, null, "ru-RU");
        // automatic: the bright tone on the dark bubble, the deep one on the light bubble and as a fill
        uint? expected = color >= 0 ? (uint)color : light || use == Tint ? RussianDeep : Russian;
        Assert.Equal(plain.Opacity, got.Opacity);
        Assert.Equal(use switch
        {
            Bar => (plain.Background, plain.Text, plain.Border, expected, width, plain.BorderOpacity),
            Border => (plain.Background, plain.Text, expected!.Value, null, Math.Max(width, 2), 100),
            Tint => (expected!.Value, BubbleStyle.DarkText, BubbleStyle.DarkText, null, width, plain.BorderOpacity),
            _ => (plain.Background, plain.Text, plain.Border, (uint?)null, width, plain.BorderOpacity),
        }, (got.Background, got.Text, got.Border, got.Bar, got.BorderWidth, got.BorderOpacity));
    }

    // The user's color stays as picked; only the text on it turns to what reads.
    [Theory]
    [InlineData(0xFFEB3B, BubbleStyle.LightText)]
    [InlineData(0xFFFFFF, BubbleStyle.LightText)]
    [InlineData(0x0D47A1, BubbleStyle.DarkText)]
    [InlineData(0x000000, BubbleStyle.DarkText)]
    public void ATintKeepsThePickedColorAndAReadableText(int color, uint text)
    {
        BubbleStyle got = new Settings.Settings
        {
            LanguageColor = Tint, Languages = [new("bg-BG") { Color = color }],
        }.Style(false, null, "bg-BG");
        Assert.Equal((uint)color, got.Background);
        Assert.Equal(text, got.Text);
        Assert.True(BubbleStyle.Contrast(got.Text, got.Background) >= 4.5);
    }

    // The swatch on the Languages tab is the color the bubble takes, the automatic one also while the use is None.
    [Theory]
    [InlineData(None)]
    [InlineData(Bar)]
    [InlineData(Tint)]
    [InlineData(Border)]
    public void ALanguagesSwatchIsTheColorItsBubbleUses(int use)
    {
        var s = new Settings.Settings
        {
            Theme = ThemeChoice.Custom, BackgroundColor = 0xF0F0F0, LanguageColor = use,
            Languages = [new("bg-BG") { Color = 0x33AA55 }],
        };
        Assert.Equal(0x33AA55u, s.LanguageColorOf("bg-BG", false));
        BubbleStyle style = s.Style(false, null, "ru-RU");
        uint drawn = use switch
        {
            Bar => style.Bar!.Value,
            Tint => style.Background,
            Border => style.Border,
            _ => LanguageColors.Accent("ru-RU", 0xF0F0F0),
        };
        Assert.Equal(drawn, s.LanguageColorOf("ru-RU", false));
    }

    // theme, opacity, border width, the language's use: a contrast theme overrides them all
    [Theory]
    [InlineData(ThemeChoice.Dark, 85, 0, None)]
    [InlineData(ThemeChoice.Light, 25, 4, Bar)]
    [InlineData(ThemeChoice.MatchWindows, 0, 2, Tint)]
    [InlineData(ThemeChoice.Custom, 85, 0, Border)]
    public void AContrastThemeGivesTheSystemColorsOpaqueWithABorder(int theme, int opacity, int borderWidth, int use)
    {
        var s = new Settings.Settings
        {
            Theme = theme, Opacity = opacity, BorderWidth = borderWidth, TextSize = 30, LanguageColor = use,
            Languages = [new("ru-RU") { Color = 0x33AA55 }],
        };
        BubbleStyle style = s.Style(windowsLight: true, new ContrastColors(0x000000, 0xFFFF00), "ru-RU");
        Assert.Equal((0x000000u, 0xFFFF00u, 0xFFFF00u, (uint?)null, 100, 1, 100),
            (style.Background, style.Text, style.Border, style.Bar, style.Opacity, style.BorderWidth, style.BorderOpacity));
        // the rest still follows the settings
        Assert.Equal(30, style.TextSize);
    }

    [Fact]
    public void TheStyleCarriesTheSettings()
    {
        BubbleStyle style = new Settings.Settings
        {
            Opacity = 25, TextSize = 30, BorderWidth = 2, PositionX = 10, PositionY = 90, DurationMs = 1500,
            FadeOutMs = 0, FlagSize = 24,
        }.Style(windowsLight: false);
        Assert.Equal(25, style.Opacity);
        Assert.Equal(30, style.TextSize);
        Assert.Equal(2, style.BorderWidth);
        Assert.Equal(10, style.PositionX);
        Assert.Equal(90, style.PositionY);
        Assert.Equal(1500u, style.DurationMs);
        Assert.Equal(0u, style.FadeOutMs);
        Assert.Equal(24, style.FlagSize);
    }

    [Fact]
    public void TheStyleShowsWhatTheContentSettingPicks()
    {
        static BubbleContent Shown(int content) => new Settings.Settings { Content = content }.Style(windowsLight: false).Content;
        Assert.Equal(BubbleContent.FlagAndCode, Shown(ContentChoice.FlagAndCode));
        Assert.Equal(BubbleContent.CodeOnly, Shown(ContentChoice.CodeOnly));
        Assert.Equal(BubbleContent.FlagOnly, Shown(ContentChoice.FlagOnly));
    }

    [Theory]
    [InlineData(0x000000u, 0xFFFFFFu, 21.0)]
    [InlineData(0x777777u, 0x777777u, 1.0)]
    [InlineData(0xFFFFFFu, 0x767676u, 4.54)]
    public void TheContrastIsWcagsRatio(uint a, uint b, double ratio)
    {
        Assert.Equal(ratio, BubbleStyle.Contrast(a, b), 2);
        Assert.Equal(ratio, BubbleStyle.Contrast(b, a), 2);
    }
}
