using System.IO.Compression;
using System.Text;

// An 8-bit RGB PNG, unfiltered, for the screenshots and the sheets.
static class Png
{
    // Rows from the top, each a filter byte of 0, then red, green and blue per pixel.
    public static byte[] Encode(byte[] rows, int width, int height)
    {
        using var data = new MemoryStream();
        using (var zlib = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(rows);
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        // 8 bits a channel, color type 2 (RGB)
        Chunk(png, "IHDR", [.. BigEndian(width), .. BigEndian(height), 8, 2, 0, 0, 0]);
        Chunk(png, "IDAT", data.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    // Opaque 0xRRGGBB pixels, rows from the top.
    public static byte[] Encode(uint[] pixels, int width, int height)
    {
        byte[] rows = new byte[height * (1 + width * 3)];
        for (int y = 0, at = 0; y < height; y++)
        {
            rows[at++] = 0;
            for (int x = 0; x < width; x++)
            {
                uint pixel = pixels[y * width + x];
                rows[at++] = (byte)(pixel >> 16);
                rows[at++] = (byte)(pixel >> 8);
                rows[at++] = (byte)pixel;
            }
        }
        return Encode(rows, width, height);
    }

    static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    static void Chunk(Stream png, string type, byte[] data)
    {
        byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
        png.Write(BigEndian(data.Length));
        png.Write(body);
        png.Write(BigEndian((int)Crc(body)));
    }

    static uint Crc(byte[] bytes)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }
}
