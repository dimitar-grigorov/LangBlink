using System.Buffers.Binary;

namespace LangBlink.Indicator;

// Assets/flags.bin, laid out in tools/scripts/flags.js. The build turns it into the byte literal Pack, read in place
// from the exe's mapped read-only data, so only a scaled flag is memory of ours. PNGs decoded by WIC would make the
// exe smaller but cost more memory.
internal static partial class Flags
{
    const int Header = 4, Entry = 6;

    sealed class Scaled(string country, int width, int height, uint[] pixels)
    {
        public string Country => country;
        public int Width => width;
        public int Height => height;
        public uint[] Pixels => pixels;
    }

    // A user has a few layouts and one flag size per monitor scale: a short list, emptied when a preview fills it. Per
    // thread for the tests, which render in parallel; the app renders on its UI thread only.
    [ThreadStatic] static List<Scaled>? cache;

    public static int Count => BinaryPrimitives.ReadUInt16LittleEndian(Pack);
    public static int Width => Pack[2];
    public static int Height => Pack[3];

    // The two letters of the flag at a place in the pack, which is sorted by them.
    public static string Country(int flag)
    {
        int at = Header + flag * Entry;
        return new string([(char)Pack[at], (char)Pack[at + 1]]);
    }

    // -1 for a region (419) or a country without a flag.
    public static int Find(string country)
    {
        if (country.Length != 2)
            return -1;
        int wanted = Upper(country[0]) << 16 | Upper(country[1]);
        int low = 0, high = Count - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2, at = Header + middle * Entry;
            int code = Pack[at] << 16 | Pack[at + 1];
            if (code == wanted)
                return middle;
            if (code < wanted)
                low = middle + 1;
            else
                high = middle - 1;
        }
        return -1;
    }

    // The flag at width by height as premultiplied 0xAARRGGBB, rows from the top; null when the country has none.
    public static uint[]? Get(string country, int width, int height)
    {
        List<Scaled> cache = Flags.cache ??= [];
        foreach (Scaled kept in cache)
            if (kept.Width == width && kept.Height == height && kept.Country == country)
                return kept.Pixels;
        int flag = Find(country);
        if (flag < 0 || width <= 0 || height <= 0)
            return null;
        Span<uint> full = stackalloc uint[Width * Height];
        Decode(flag, full);
        uint[] pixels = Scale(full, Width, Height, width, height);
        if (cache.Count == Tuning.FlagCacheSize)
            cache.Clear();
        cache.Add(new Scaled(country, width, height, pixels));
        return pixels;
    }

    public static void Decode(int flag, Span<uint> pixels) =>
        Decode(Pack[(int)BinaryPrimitives.ReadUInt32LittleEndian(Pack[(Header + flag * Entry + 2)..])..], pixels);

    // A byte n below 128 is followed by n + 1 color numbers, a byte from 128 by one that repeats n - 126 times.
    public static void Decode(ReadOnlySpan<byte> data, Span<uint> pixels)
    {
        ReadOnlySpan<byte> palette = data.Slice(1, (data[0] + 1) * 4);
        int at = 1 + palette.Length, to = 0;
        while (to < pixels.Length)
        {
            int n = data[at++];
            if (n < 128)
            {
                for (n++; n > 0; n--)
                    pixels[to++] = BinaryPrimitives.ReadUInt32LittleEndian(palette[(data[at++] * 4)..]);
            }
            else
            {
                pixels.Slice(to, n - 126).Fill(BinaryPrimitives.ReadUInt32LittleEndian(palette[(data[at++] * 4)..]));
                to += n - 126;
            }
        }
    }

    // Area average, so a thin stripe keeps its share at any size. Premultiplied in, premultiplied out.
    public static uint[] Scale(ReadOnlySpan<uint> source, int width, int height, int newWidth, int newHeight)
    {
        var scaled = new uint[newWidth * newHeight];
        // in units of 1/newWidth and 1/newHeight of an old pixel, a new pixel spans width by height of them
        uint area = (uint)(width * height);
        for (int y = 0; y < newHeight; y++)
            for (int x = 0; x < newWidth; x++)
            {
                uint a = 0, r = 0, g = 0, b = 0;
                for (int sy = y * height / newHeight; sy * newHeight < (y + 1) * height; sy++)
                {
                    int rows = Math.Min((sy + 1) * newHeight, (y + 1) * height) - Math.Max(sy * newHeight, y * height);
                    for (int sx = x * width / newWidth; sx * newWidth < (x + 1) * width; sx++)
                    {
                        int columns = Math.Min((sx + 1) * newWidth, (x + 1) * width) - Math.Max(sx * newWidth, x * width);
                        uint weight = (uint)(rows * columns), pixel = source[sy * width + sx];
                        a += (pixel >> 24) * weight;
                        r += (pixel >> 16 & 0xFF) * weight;
                        g += (pixel >> 8 & 0xFF) * weight;
                        b += (pixel & 0xFF) * weight;
                    }
                }
                uint half = area / 2;
                scaled[y * newWidth + x] = (a + half) / area << 24 | (r + half) / area << 16 | (g + half) / area << 8
                    | (b + half) / area;
            }
        return scaled;
    }

    static int Upper(char c) => c is >= 'a' and <= 'z' ? c - 32 : c;
}
