using LangBlink.Platform;

namespace LangBlink.Tests;

public class DpiTests
{
    [Theory]
    [InlineData(14, 96, 14)]
    [InlineData(14, 120, 18)]
    [InlineData(6, 120, 8)]
    [InlineData(14, 144, 21)]
    [InlineData(14, 192, 28)]
    [InlineData(0, 144, 0)]
    public void ScalesFrom96DpiRoundingHalvesUp(int value, uint dpi, int pixels) =>
        Assert.Equal(pixels, Dpi.Scale(value, dpi));

    // a text measured at the window's DPI, at 96 DPI and scaled back, keeps its width or gains a pixel
    [Theory]
    [InlineData(100, 96, 100)]
    [InlineData(150, 144, 100)]
    [InlineData(151, 144, 101)]
    [InlineData(201, 192, 101)]
    [InlineData(126, 120, 101)]
    [InlineData(0, 192, 0)]
    public void TurnsPixelsBackRoundingUp(int pixels, uint dpi, int value)
    {
        Assert.Equal(value, Dpi.FromPixels(pixels, dpi));
        Assert.InRange(Dpi.Scale(value, dpi) - pixels, 0, (int)(dpi / 96) + 1);
    }

    [Theory]
    [InlineData(18, 96, 24)]
    [InlineData(18, 144, 36)]
    [InlineData(18, 192, 48)]
    [InlineData(9, 100, 13)]
    [InlineData(8, 96, 11)]
    public void TurnsPointsIntoPixelsRoundingHalvesUp(int points, uint dpi, int pixels) =>
        Assert.Equal(pixels, Dpi.FromPoints(points, dpi));
}
