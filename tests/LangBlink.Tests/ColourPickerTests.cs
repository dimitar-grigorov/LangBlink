using LangBlink.Indicator;
using LangBlink.Settings;

namespace LangBlink.Tests;

public class ColourPickerTests
{
    [Fact]
    public void TheCustomColoursAreThePaletteThenRoomForPicks()
    {
        uint[] colours = ColourPicker.Palette();
        Assert.Equal(16, colours.Length);
        Assert.Equal(LanguageColours.Bright.Select(ColourPicker.ColorRef), colours[..8]);
        Assert.All(colours[8..], c => Assert.Equal(0xFFFFFFu, c));
    }

    // the picks in order, 0xRRGGBB; the second row after them, as COLORREFs
    [Theory]
    [InlineData(new uint[] { 0x112233 }, new uint[] { 0x332211, 0xFFFFFF })]
    [InlineData(new uint[] { 0x112233, 0x445566 }, new uint[] { 0x665544, 0x332211, 0xFFFFFF })]
    // a colour picked again moves to the front instead of taking a second place
    [InlineData(new uint[] { 0x112233, 0x445566, 0x112233 }, new uint[] { 0x332211, 0x665544, 0xFFFFFF })]
    // the oldest of eight falls off
    [InlineData(new uint[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 },
        new uint[] { 0x090000, 0x080000, 0x070000, 0x060000, 0x050000, 0x040000, 0x030000, 0x020000 })]
    public void APickGoesFirstInTheSecondRow(uint[] picks, uint[] row)
    {
        uint[] colours = ColourPicker.Palette();
        uint[] palette = colours[..8];
        foreach (uint pick in picks)
            ColourPicker.Remember(colours, pick);
        Assert.Equal(row, colours[8..(8 + row.Length)]);
        Assert.Equal(palette, colours[..8]);
    }

    [Theory]
    [InlineData(0x123456u, 0x563412u)]
    [InlineData(0xFF0000u, 0x0000FFu)]
    public void AColorRefHasRedInTheLowByte(uint rgb, uint colorRef)
    {
        Assert.Equal(colorRef, ColourPicker.ColorRef(rgb));
        Assert.Equal(rgb, ColourPicker.ColorRef(colorRef));
    }
}
