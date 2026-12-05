// A looping GIF; each frame holds only its changed rectangle with its own palette, so a flag keeps its colors.
sealed class Gif(int width, int height)
{
    readonly MemoryStream file = new();
    uint[]? previous;
    // The last frame waits for its delay, which a later identical frame lengthens.
    byte[]? pending;
    int pendingDelay;

    public int Frames { get; private set; }
    public int DurationMs { get; private set; }

    public void Add(uint[] frame, int delayMs)
    {
        DurationMs += delayMs;
        int x0 = width, y0 = height, x1 = -1, y1 = -1;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (previous is null || frame[y * width + x] != previous[y * width + x])
                    (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
        if (x1 < 0)
        {
            pendingDelay += delayMs;
            return;
        }
        Flush();
        int w = x1 - x0 + 1, h = y1 - y0 + 1;
        var colors = new Dictionary<uint, int>();
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                if (Changed(frame, x, y))
                    colors[frame[y * width + x]] = colors.GetValueOrDefault(frame[y * width + x]) + 1;
        // exact when it fits, else median cut; the entry after it is transparent, keeping the frame before
        uint[] palette = colors.Count <= 255 ? [.. colors.Keys] : MedianCut(colors, 255);
        var index = new Dictionary<uint, byte>();
        foreach (uint color in colors.Keys)
            index[color] = Nearest(palette, color);
        int bits = 1;
        while (1 << bits < palette.Length + 1)
            bits++;
        byte transparent = (byte)palette.Length;
        var indices = new byte[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                indices[y * w + x] = Changed(frame, x0 + x, y0 + y) ? index[frame[(y0 + y) * width + x0 + x]] : transparent;

        var image = new MemoryStream();
        image.Write([0x2C, .. Short(x0), .. Short(y0), .. Short(w), .. Short(h), (byte)(0x80 | (bits - 1))]);
        for (int i = 0; i < 1 << bits; i++)
        {
            uint c = i < palette.Length ? palette[i] : 0;
            image.Write([(byte)(c >> 16), (byte)(c >> 8), (byte)c]);
        }
        Lzw(image, indices, Math.Max(2, bits));
        pending = [.. new byte[] { (byte)transparent }, .. image.ToArray()];
        pendingDelay = delayMs;
        previous = (uint[])frame.Clone();
        Frames++;
    }

    bool Changed(uint[] frame, int x, int y) => previous is null || frame[y * width + x] != previous[y * width + x];

    // The graphic control extension carries the delay, then the image.
    void Flush()
    {
        if (pending is null)
        {
            // GIF89a, no global palette, the NETSCAPE2.0 block that loops for ever
            file.Write("GIF89a"u8);
            file.Write([.. Short(width), .. Short(height), 0, 0, 0]);
            file.Write([0x21, 0xFF, 11, .. "NETSCAPE2.0"u8, 3, 1, 0, 0, 0]);
            return;
        }
        // disposal 1 keeps the frame for the next one to draw over; the delay in hundredths of a second
        file.Write([0x21, 0xF9, 4, 0x05, .. Short((pendingDelay + 5) / 10), pending[0], 0]);
        file.Write(pending.AsSpan(1));
        pending = null;
    }

    public long Save(string path)
    {
        Flush();
        file.WriteByte(0x3B);
        File.WriteAllBytes(path, file.ToArray());
        return file.Length;
    }

    static byte[] Short(int value) => [(byte)value, (byte)(value >> 8)];

    static byte Nearest(uint[] palette, uint color)
    {
        int best = 0, bestDistance = int.MaxValue;
        for (int i = 0; i < palette.Length; i++)
        {
            int dr = (int)(palette[i] >> 16 & 0xFF) - (int)(color >> 16 & 0xFF);
            int dg = (int)(palette[i] >> 8 & 0xFF) - (int)(color >> 8 & 0xFF);
            int db = (int)(palette[i] & 0xFF) - (int)(color & 0xFF);
            int distance = 3 * dr * dr + 4 * dg * dg + 2 * db * db;
            if (distance < bestDistance)
                (best, bestDistance) = (i, distance);
        }
        return (byte)best;
    }

    // Splits the box with the widest channel range times its pixels at its weighted median, until there are count.
    static uint[] MedianCut(Dictionary<uint, int> colors, int count)
    {
        var boxes = new List<List<(uint Color, int Count)>> { colors.Select(c => (c.Key, c.Value)).ToList() };
        while (boxes.Count < count)
        {
            int pick = -1, shift = 0;
            long score = 0;
            for (int b = 0; b < boxes.Count; b++)
            {
                if (boxes[b].Count < 2)
                    continue;
                foreach (int s in new[] { 16, 8, 0 })
                {
                    int range = boxes[b].Max(c => (int)(c.Color >> s & 0xFF)) - boxes[b].Min(c => (int)(c.Color >> s & 0xFF));
                    long pixels = boxes[b].Sum(c => (long)c.Count);
                    if (range * pixels > score)
                        (score, pick, shift) = (range * pixels, b, s);
                }
            }
            if (pick < 0)
                break;
            var box = boxes[pick].OrderBy(c => c.Color >> shift & 0xFF).ToList();
            long half = box.Sum(c => (long)c.Count) / 2, seen = 0;
            int cut = 1;
            for (; cut < box.Count - 1 && (seen += box[cut - 1].Count) < half; cut++)
            {
            }
            boxes[pick] = box[..cut];
            boxes.Add(box[cut..]);
        }
        return [.. boxes.Select(box =>
        {
            double r = 0, g = 0, b = 0, n = box.Sum(c => (double)c.Count);
            foreach ((uint color, int k) in box)
                (r, g, b) = (r + (color >> 16 & 0xFF) * k, g + (color >> 8 & 0xFF) * k, b + (color & 0xFF) * k);
            return (uint)(r / n + 0.5) << 16 | (uint)(g / n + 0.5) << 8 | (uint)(b / n + 0.5);
        })];
    }

    // GIF's variable-length LZW, the codes packed from the low bit, in sub-blocks of up to 255 bytes.
    static void Lzw(Stream output, byte[] indices, int minimum)
    {
        output.WriteByte((byte)minimum);
        int clear = 1 << minimum, end = clear + 1, next = end + 1, size = minimum + 1;
        var table = new Dictionary<int, int>();
        var block = new List<byte>();
        int buffer = 0, filled = 0;
        void Emit(int code)
        {
            buffer |= code << filled;
            filled += size;
            for (; filled >= 8; filled -= 8, buffer >>= 8)
            {
                block.Add((byte)buffer);
                if (block.Count == 255)
                {
                    output.WriteByte(255);
                    output.Write([.. block]);
                    block.Clear();
                }
            }
        }
        Emit(clear);
        int prefix = indices[0];
        for (int i = 1; i < indices.Length; i++)
        {
            int key = prefix << 8 | indices[i];
            if (table.TryGetValue(key, out int code))
            {
                prefix = code;
                continue;
            }
            Emit(prefix);
            if (next == 4096)
            {
                Emit(clear);
                table.Clear();
                (next, size) = (end + 1, minimum + 1);
            }
            else
            {
                table[key] = next++;
                // the decoder widens one code later than the encoder adds
                if (next > 1 << size && size < 12)
                    size++;
            }
            prefix = indices[i];
        }
        Emit(prefix);
        Emit(end);
        if (filled > 0)
            block.Add((byte)buffer);
        if (block.Count > 0)
        {
            output.WriteByte((byte)block.Count);
            output.Write([.. block]);
        }
        output.WriteByte(0);
    }
}
