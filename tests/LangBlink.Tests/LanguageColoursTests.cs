using LangBlink.Indicator;
using static LangBlink.Indicator.LanguageColours;

namespace LangBlink.Tests;

public class LanguageColoursTests
{
    // The table, then languages it does not list: their hash slots are pinned, so a change shows up as a moved colour.
    [Theory]
    [InlineData("en-US", Blue)]
    [InlineData("en-GB", Blue)]
    [InlineData("EN-in", Blue)]
    [InlineData("bg-BG", Green)]
    [InlineData("ru-RU", Red)]
    [InlineData("uk-UA", Gold)]
    [InlineData("de-DE", Orange)]
    [InlineData("de-CH", Orange)]
    [InlineData("fr-FR", Purple)]
    [InlineData("ja-JP", Magenta)]
    [InlineData("he-IL", Teal)]
    [InlineData("mt-MT", Magenta)]
    [InlineData("lb-LU", Green)]
    [InlineData("km-KH", Gold)]
    [InlineData("ne-NP", Purple)]
    [InlineData("haw-US", Orange)]
    [InlineData("lcid-2C00", Purple)]
    public void EachLanguageKeepsItsSlot(string tag, int slot) => Assert.Equal(slot, Slot(tag));

    [Theory]
    [InlineData("sr-Latn-RS", "sr-Cyrl-RS")]
    [InlineData("sr-Latn-RS", "sr")]
    [InlineData("pt-BR", "pt-PT")]
    [InlineData("zh-CN", "zh-TW")]
    public void TheRegionAndScriptDoNotMoveTheColour(string one, string other) => Assert.Equal(Slot(one), Slot(other));

    // Languages that are often installed together.
    [Theory]
    [InlineData("en", "bg")]
    [InlineData("ru", "uk")]
    [InlineData("ru", "kk")]
    [InlineData("ru", "be")]
    [InlineData("ru", "pl")]
    [InlineData("ru", "tt")]
    [InlineData("uk", "pl")]
    [InlineData("de", "fr")]
    [InlineData("de", "it")]
    [InlineData("fr", "it")]
    [InlineData("de", "nl")]
    [InlineData("es", "ca")]
    [InlineData("es", "pt")]
    [InlineData("cs", "sk")]
    [InlineData("pl", "cs")]
    [InlineData("sr", "hr")]
    [InlineData("bg", "mk")]
    [InlineData("hu", "ro")]
    [InlineData("tr", "el")]
    [InlineData("ar", "he")]
    [InlineData("he", "fa")]
    [InlineData("hi", "ur")]
    [InlineData("zh", "ja")]
    [InlineData("ja", "ko")]
    [InlineData("zh", "ko")]
    [InlineData("zh", "vi")]
    [InlineData("fi", "sv")]
    [InlineData("sv", "nb")]
    [InlineData("da", "nb")]
    [InlineData("lt", "lv")]
    [InlineData("lv", "et")]
    [InlineData("az", "hy")]
    [InlineData("hy", "ka")]
    [InlineData("id", "ms")]
    public void NeighboursDiffer(string one, string other) => Assert.NotEqual(Slot(one), Slot(other));

    [Fact]
    public void OnlyEnglishIsBlue()
    {
        for (char a = 'a'; a <= 'z'; a++)
            for (char b = 'a'; b <= 'z'; b++)
            {
                string language = $"{a}{b}";
                if (language != "en")
                {
                    Assert.NotEqual(Blue, Slot(language));
                    Assert.NotEqual(Blue, Slot(language + "x"));
                }
            }
    }

    // A bright tone on the dark bubble, a deep one on the light bubble and under white text, all at 4.5:1.
    [Fact]
    public void EveryToneReadsWhereItIsUsed()
    {
        Assert.Equal(Slots, Bright.Length);
        Assert.Equal(Slots, Deep.Length);
        for (int slot = 0; slot < Slots; slot++)
        {
            Assert.True(BubbleColours.Contrast(Bright[slot], BubbleStyle.DarkBackground) >= 4.5, $"bright {slot}");
            Assert.True(BubbleColours.Contrast(Deep[slot], BubbleStyle.LightBackground) >= 4.5, $"deep {slot}");
            Assert.Equal(BubbleStyle.DarkText, BubbleColours.TextOn(Deep[slot]));
            Assert.True(BubbleColours.Contrast(BubbleStyle.DarkText, Deep[slot]) >= 4.5, $"white on deep {slot}");
        }
        Assert.Equal(Slots, Bright.Distinct().Count());
        Assert.Equal(Slots, Deep.Distinct().Count());
    }

    [Fact]
    public void TheAccentTakesTheToneThatStandsOutOnTheBackground()
    {
        Assert.Equal(Bright[Green], Accent("bg-BG", BubbleStyle.DarkBackground));
        Assert.Equal(Deep[Green], Accent("bg-BG", BubbleStyle.LightBackground));
        Assert.Equal(Deep[Green], Accent("bg-BG", 0xFFFF00));
        Assert.Equal(Bright[Green], Accent("bg-BG", 0x000080));
        Assert.Equal(Deep[Green], Fill("bg-BG"));
    }
}
