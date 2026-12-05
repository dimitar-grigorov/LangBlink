using LangBlink.Indicator;
using LangBlink.Platform;
using LangBlink.Settings;

namespace LangBlink.Tests;

public class ColorPickerTests
{
    [Fact]
    public void TheCustomColorsAreThePaletteThenRoomForPicks()
    {
        uint[] colors = ColorPicker.Palette();
        Assert.Equal(16, colors.Length);
        Assert.Equal(LanguageColors.Bright.Select(WindowsTheme.SwapRedBlue), colors[..8]);
        Assert.All(colors[8..], c => Assert.Equal(0xFFFFFFu, c));
    }

    // the picks in order, 0xRRGGBB; the second row after them, as COLORREFs
    [Theory]
    [InlineData(new uint[] { 0x112233 }, new uint[] { 0x332211, 0xFFFFFF })]
    [InlineData(new uint[] { 0x112233, 0x445566 }, new uint[] { 0x665544, 0x332211, 0xFFFFFF })]
    // a color picked again moves to the front instead of taking a second place
    [InlineData(new uint[] { 0x112233, 0x445566, 0x112233 }, new uint[] { 0x332211, 0x665544, 0xFFFFFF })]
    // the oldest of eight falls off
    [InlineData(new uint[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 },
        new uint[] { 0x090000, 0x080000, 0x070000, 0x060000, 0x050000, 0x040000, 0x030000, 0x020000 })]
    public void APickGoesFirstInTheSecondRow(uint[] picks, uint[] row)
    {
        uint[] colors = ColorPicker.Palette();
        uint[] palette = colors[..8];
        foreach (uint pick in picks)
            ColorPicker.Remember(colors, pick);
        Assert.Equal(row, colors[8..(8 + row.Length)]);
        Assert.Equal(palette, colors[..8]);
    }
}
