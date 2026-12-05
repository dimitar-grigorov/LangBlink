using System.IO.Compression;
using LangBlink.Indicator;

// Opaque 0xRRGGBB pixels, rows from the top, with the few shapes the README's scenes are drawn from.
sealed class Canvas(int width, int height)
{
    public int Width => width;
    public int Height => height;
    public uint[] Pixels { get; } = new uint[width * height];

    public Canvas Copy()
    {
        var copy = new Canvas(width, height);
        Pixels.CopyTo(copy.Pixels, 0);
        return copy;
    }

    // From top to bottom with a lighter glow toward the top right, a calm wallpaper.
    public void Wallpaper(uint top, uint bottom, uint glow)
    {
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float t = y / (float)(height - 1);
                float dx = (x - width * 0.8f) / width, dy = (y + height * 0.1f) / height;
                float g = MathF.Max(0, 1 - MathF.Sqrt(dx * dx + dy * dy) * 1.4f);
                Pixels[y * width + x] = Mix(Mix(top, bottom, t), glow, g * g * 0.6f);
            }
    }

    // A rounded rectangle, its edge antialiased by the distance to it.
    public void RoundRect(float left, float top, float w, float h, float radius, uint color, float alpha = 1) =>
        Shape(left, top, w, h, radius, color, alpha, 0);

    // A soft shadow around a rounded rectangle, fading out over blur pixels.
    public void Shadow(float left, float top, float w, float h, float radius, float blur, float alpha) =>
        Shape(left, top, w, h, radius, 0x000000, alpha, blur);

    void Shape(float left, float top, float w, float h, float radius, uint color, float alpha, float blur)
    {
        float cx = left + w / 2, cy = top + h / 2, hx = w / 2 - radius, hy = h / 2 - radius;
        int x0 = Math.Max(0, (int)(left - blur - 1)), x1 = Math.Min(width, (int)(left + w + blur + 2));
        int y0 = Math.Max(0, (int)(top - blur - 1)), y1 = Math.Min(height, (int)(top + h + blur + 2));
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                float qx = MathF.Abs(x + 0.5f - cx) - hx, qy = MathF.Abs(y + 0.5f - cy) - hy;
                float outside = MathF.Sqrt(MathF.Max(qx, 0) * MathF.Max(qx, 0) + MathF.Max(qy, 0) * MathF.Max(qy, 0));
                float distance = outside + MathF.Min(MathF.Max(qx, qy), 0) - radius;
                float cover = blur > 0 ? MathF.Pow(Math.Clamp(1 - distance / blur, 0, 1), 2)
                    : Math.Clamp(0.5f - distance, 0, 1);
                if (cover > 0)
                    Pixels[y * width + x] = Mix(Pixels[y * width + x], color, cover * alpha);
            }
    }

    // A premultiplied image such as BubbleRenderer's, its alpha scaled by fade.
    public void Draw(BubbleImage image, int left, int top, float fade = 1)
    {
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
            {
                int px = left + x, py = top + y;
                if (px < 0 || py < 0 || px >= width || py >= height)
                    continue;
                uint source = image[x, y];
                float a = (source >> 24) / 255f * fade;
                uint below = Pixels[py * width + px];
                Pixels[py * width + px] = Channel(source >> 16, below >> 16, a, fade) << 16
                    | Channel(source >> 8, below >> 8, a, fade) << 8 | Channel(source, below, a, fade);
            }

        static uint Channel(uint source, uint below, float a, float fade) =>
            (uint)Math.Clamp((source & 0xFF) * fade + (below & 0xFF) * (1 - a) + 0.5f, 0, 255);
    }

    // Another canvas, its corners rounded by radius.
    public void Draw(Canvas other, int left, int top, float radius = 0)
    {
        float hx = other.Width / 2f - radius, hy = other.Height / 2f - radius;
        for (int y = 0; y < other.Height; y++)
            for (int x = 0; x < other.Width; x++)
            {
                if (left + x < 0 || top + y < 0 || left + x >= width || top + y >= height)
                    continue;
                float qx = MathF.Max(MathF.Abs(x + 0.5f - other.Width / 2f) - hx, 0);
                float qy = MathF.Max(MathF.Abs(y + 0.5f - other.Height / 2f) - hy, 0);
                float cover = radius > 0 ? Math.Clamp(radius + 0.5f - MathF.Sqrt(qx * qx + qy * qy), 0, 1) : 1;
                int i = (top + y) * width + left + x;
                Pixels[i] = Mix(Pixels[i], other.Pixels[y * other.Width + x], cover);
            }
    }

    public static uint Mix(uint a, uint b, float t)
    {
        uint Channel(int shift) => (uint)((a >> shift & 0xFF) + ((b >> shift & 0xFF) - (float)(a >> shift & 0xFF)) * t + 0.5f);
        return Channel(16) << 16 | Channel(8) << 8 | Channel(0);
    }

    public void SavePng(string file) => File.WriteAllBytes(file, Png.Encode(Pixels, width, height));

    // Reads back Png.Encode's own form only: 8-bit RGB, every row unfiltered.
    public static Canvas LoadPng(string file)
    {
        byte[] png = File.ReadAllBytes(file);
        int w = BigEndian(png, 16), h = BigEndian(png, 20);
        using var data = new MemoryStream();
        for (int at = 8; at < png.Length;)
        {
            int length = BigEndian(png, at);
            if (png[at + 4] == 'I' && png[at + 5] == 'D' && png[at + 6] == 'A' && png[at + 7] == 'T')
                data.Write(png, at + 8, length);
            at += 12 + length;
        }
        data.Position = 0;
        using var zlib = new ZLibStream(data, CompressionMode.Decompress);
        byte[] rows = new byte[h * (1 + w * 3)];
        zlib.ReadExactly(rows);
        var canvas = new Canvas(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * (1 + w * 3) + 1 + x * 3;
                canvas.Pixels[y * w + x] = (uint)(rows[i] << 16 | rows[i + 1] << 8 | rows[i + 2]);
            }
        return canvas;

        static int BigEndian(byte[] b, int at) => b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3];
    }
}
