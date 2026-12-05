using LangBlink.Platform;

namespace LangBlink.Tests;

public class BmpTests
{
    // Two by two: red and green on the top row, blue and a half-transparent gray below.
    static readonly uint[] Pixels = [0xFFFF0000, 0xFF00FF00, 0xFF0000FF, 0x80404040];

    static byte[] Written(bool alpha)
    {
        string file = Path.Combine(Path.GetTempPath(), $"langblink-bmp-test-{Environment.ProcessId}-{alpha}.bmp");
        try
        {
            Assert.True(Bmp.Write(file, Pixels, 2, 2, alpha));
            return File.ReadAllBytes(file);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void WithAlphaTheHeaderMarksTheFourthByte()
    {
        byte[] bmp = Written(alpha: true);
        Assert.Equal("BM"u8.ToArray(), bmp[..2]);
        Assert.Equal(bmp.Length, BitConverter.ToInt32(bmp, 2));
        Assert.Equal(14 + 124, BitConverter.ToInt32(bmp, 10));
        // BITMAPV5HEADER, BI_BITFIELDS, the alpha mask
        Assert.Equal(124, BitConverter.ToInt32(bmp, 14));
        Assert.Equal(3, BitConverter.ToInt32(bmp, 14 + 16));
        Assert.Equal(0xFF000000u, BitConverter.ToUInt32(bmp, 14 + 52));
        Assert.Equal(14 + 124 + 16, bmp.Length);
    }

    [Fact]
    public void WithoutAlphaTheClassicHeader()
    {
        byte[] bmp = Written(alpha: false);
        Assert.Equal(14 + 40, BitConverter.ToInt32(bmp, 10));
        // BITMAPINFOHEADER, 32 bits, BI_RGB
        Assert.Equal(40, BitConverter.ToInt32(bmp, 14));
        Assert.Equal(32, BitConverter.ToInt16(bmp, 14 + 14));
        Assert.Equal(0, BitConverter.ToInt32(bmp, 14 + 16));
        Assert.Equal(14 + 40 + 16, bmp.Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RowsGoFromTheBottom(bool alpha)
    {
        byte[] bmp = Written(alpha);
        int data = BitConverter.ToInt32(bmp, 10);
        // a positive height
        Assert.Equal(2, BitConverter.ToInt32(bmp, 14 + 8));
        uint[] bottomFirst = [0xFF0000FF, 0x80404040, 0xFFFF0000, 0xFF00FF00];
        Assert.Equal(bottomFirst, Enumerable.Range(0, 4).Select(i => BitConverter.ToUInt32(bmp, data + 4 * i)).ToArray());
    }
}
