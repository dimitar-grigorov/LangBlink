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

    [Theory]
    [InlineData(18, 96, 24)]
    [InlineData(18, 144, 36)]
    [InlineData(18, 192, 48)]
    [InlineData(9, 100, 13)]
    [InlineData(8, 96, 11)]
    public void TurnsPointsIntoPixelsRoundingHalvesUp(int points, uint dpi, int pixels) =>
        Assert.Equal(pixels, Dpi.FromPoints(points, dpi));
}
