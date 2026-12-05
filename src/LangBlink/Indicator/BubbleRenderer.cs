using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using static Windows.Win32.PInvoke;

namespace LangBlink.Indicator;

// Without a window, so the tests and tools/Sheet get exactly what the bubble shows. GDI draws the text white on black
// for each pixel's coverage; one pass then lays text and flag over the border over the rounded background.
internal static unsafe class BubbleRenderer
{
    // Null when GDI is out of resources.
    public static BubbleImage? Render(string code, string country, BubbleStyle style, uint dpi)
    {
        HDC dc = CreateCompatibleDC(default);
        if (dc.IsNull)
            return null;
        RECT flag = default, bar = default;
        uint[]? flagPixels = null;
        if (style.Content != BubbleContent.CodeOnly)
        {
            flag.bottom = (Dpi.FromPoints(style.FlagSize, dpi) * BubbleStyle.FlagHeightPercent + 50) / 100;
            flag.right = (flag.bottom * 4 + 1) / 3;
            flagPixels = Flags.Get(country, flag.right, flag.bottom);
        }
        bool outline = flagPixels is not null && NeedsOutline(flagPixels, flag.right, flag.bottom, style.Background);
        string text = flagPixels is null || style.Content != BubbleContent.FlagOnly ? code : "";
        int padX = Dpi.Scale(BubbleStyle.PaddingX, dpi), padY = Dpi.Scale(BubbleStyle.PaddingY, dpi);
        int border = Dpi.Scale(style.BorderWidth, dpi);
        int emHeight = Dpi.FromPoints(style.TextSize, dpi);
        HFONT font = Font(emHeight);
        HGDIOBJ oldFont = SelectObject(dc, font);
        BubbleImage? image;
        fixed (char* p = text)
        {
            var extent = new SIZE();
            if (text.Length > 0)
                GetTextExtentPoint32W(dc, p, text.Length, &extent);
            int inX = padX + border, inY = padY + border, left = inX;
            if (style.Bar is not null)
            {
                bar.left = border + Dpi.Scale(BubbleStyle.BarLeft, dpi);
                bar.right = bar.left + Dpi.Scale(BubbleStyle.BarWidth, dpi);
                left = bar.right + Dpi.Scale(BubbleStyle.BarGap, dpi);
            }
            int textLeft = left;
            if (flagPixels is null)
                flag = default;
            else
                textLeft += flag.right + (text.Length > 0 ? (emHeight * BubbleStyle.FlagGapPercent + 50) / 100 : 0);
            int inHeight = Math.Max(extent.cy, flag.bottom);
            image = BubbleImage.Create(dc, textLeft + extent.cx + inX, inHeight + 2 * inY);
            if (image is not null)
            {
                flag.left = left;
                flag.right += left;
                flag.top = inY + (inHeight - flag.bottom) / 2;
                flag.bottom += flag.top;
                int barHeight = (emHeight * BubbleStyle.BarHeightPercent + 50) / 100;
                bar.top = inY + (inHeight - barHeight) / 2;
                bar.bottom = bar.top + barHeight;
                SetTextColor(dc, new COLORREF(0xFFFFFF));
                SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
                int textTop = inY + (inHeight - extent.cy) / 2;
                var box = new RECT { left = textLeft, top = textTop, right = image.Width - inX, bottom = textTop + extent.cy };
                DrawText(dc, p, text.Length, &box,
                    DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_NOPREFIX | DRAW_TEXT_FORMAT.DT_NOCLIP);
                GdiFlush();
            }
        }
        SelectObject(dc, oldFont);
        DeleteObject(font);
        if (image is null)
        {
            DeleteDC(dc);
            return null;
        }
        Compose(image, style, Dpi.Scale(BubbleStyle.Radius, dpi), border, bar, Dpi.Scale(BubbleStyle.BarRadius, dpi),
            flagPixels, flag, Dpi.Scale(BubbleStyle.FlagRadius, dpi), outline ? Math.Max(1, Dpi.Scale(1, dpi)) : 0);
        return image;
    }

    // The bubble's font, also the tray's. A negative height is the em, as Pango sizes GNOME's text in points; 700 is
    // FW_BOLD.
    public static HFONT Font(int emHeight) => CreateFont(-emHeight, 0, 0, 0, 700, 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET,
        FONT_OUTPUT_PRECISION.OUT_TT_PRECIS, FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS, FONT_QUALITY.ANTIALIASED_QUALITY, 0,
        BubbleStyle.Font);

    // A flag whose edge is at least a quarter as light or as dark as the background, as Japan's white field on the
    // light colors or Germany's black stripe on the dark ones, gets a thin outline in the text color. flag is
    // premultiplied 0xAARRGGBB, background 0xRRGGBB; a transparent pixel shows the background, not the flag.
    public static bool NeedsOutline(ReadOnlySpan<uint> flag, int width, int height, uint background)
    {
        if (width < 2 || height < 2)
            return false;
        int back = Luma(background), close = 0, edge = 0;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (y != 0 && y != height - 1 && x != 0 && x != width - 1)
                    continue;
                uint pixel = flag[y * width + x];
                edge++;
                if (pixel >> 24 >= 128 && Math.Abs(Luma(pixel) - back) < OutlineCloseLuma)
                    close++;
            }
        return close * 4 >= edge;
    }

    // Lumas nearer than this, of 255, are hard to tell apart at a flag's edge.
    const int OutlineCloseLuma = 32;
    // The outline is the text color at this opacity, in percent.
    const int OutlineOpacity = 25;

    static int Luma(uint rgb) => (int)(((rgb >> 16) & 0xFF) * 299 + ((rgb >> 8) & 0xFF) * 587 + (rgb & 0xFF) * 114) / 1000;

    // Premultiplied BGRA, the background, the border ring, the bar, the rounded flag with its outline and the text in
    // that order. Channels are 0 to 255, alpha 0 to 1; flag is premultiplied and fills flagBox; outline is in pixels, 0
    // for none. The tray icon is composed here too.
    internal static void Compose(BubbleImage image, BubbleStyle style, int radius, int border, RECT barBox, int barRadius,
        uint[]? flag, RECT flagBox, int flagRadius, int outline)
    {
        int w = image.Width, h = image.Height;
        // as CSS does with a radius larger than half the box
        float outerRadius = MathF.Min(radius, MathF.Min(w, h) / 2f), innerRadius = MathF.Max(outerRadius - border, 0);
        float opacity = style.Opacity / 100f, ringOpacity = style.BorderOpacity / 100f;
        float backR = Channel(style.Background, 16), backG = Channel(style.Background, 8), backB = Channel(style.Background, 0);
        float textR = Channel(style.Text, 16), textG = Channel(style.Text, 8), textB = Channel(style.Text, 0);
        float ringR = Channel(style.Border, 16), ringG = Channel(style.Border, 8), ringB = Channel(style.Border, 0);
        uint barColor = style.Bar ?? 0;
        float barR = Channel(barColor, 16), barG = Channel(barColor, 8), barB = Channel(barColor, 0);
        uint* px = image.Pixels;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float outer = Coverage(x + 0.5f, y + 0.5f, 0, 0, w, h, outerRadius);
                float inner = border == 0 ? outer : Coverage(x + 0.5f, y + 0.5f, border, border, w - border, h - border, innerRadius);
                uint ink = px[y * w + x];
                float text = Math.Max(ink & 0xFF, Math.Max((ink >> 8) & 0xFF, (ink >> 16) & 0xFF)) / 255f;

                float a = opacity * outer;
                float r = backR * a, g = backG * a, b = backB * a;
                float ring = ringOpacity * (outer - inner);
                r = ringR * ring + r * (1 - ring);
                g = ringG * ring + g * (1 - ring);
                b = ringB * ring + b * (1 - ring);
                a = ring + a * (1 - ring);
                if (style.Bar is not null && x >= barBox.left && x < barBox.right && y >= barBox.top && y < barBox.bottom)
                {
                    float part = Coverage(x + 0.5f, y + 0.5f, barBox.left, barBox.top, barBox.right, barBox.bottom,
                        barRadius);
                    r = barR * part + r * (1 - part);
                    g = barG * part + g * (1 - part);
                    b = barB * part + b * (1 - part);
                    a = part + a * (1 - part);
                }
                if (flag is not null && x >= flagBox.left && x < flagBox.right && y >= flagBox.top && y < flagBox.bottom)
                {
                    uint pixel = flag[(y - flagBox.top) * (flagBox.right - flagBox.left) + x - flagBox.left];
                    float part = Coverage(x + 0.5f, y + 0.5f, flagBox.left, flagBox.top, flagBox.right, flagBox.bottom,
                        flagRadius);
                    float over = 1 - (pixel >> 24) / 255f * part;
                    r = Channel(pixel, 16) * part + r * over;
                    g = Channel(pixel, 8) * part + g * over;
                    b = Channel(pixel, 0) * part + b * over;
                    a = 1 - over + a * over;
                    if (outline > 0)
                    {
                        float ringPart = OutlineOpacity / 100f * (part - Coverage(x + 0.5f, y + 0.5f, flagBox.left + outline,
                            flagBox.top + outline, flagBox.right - outline, flagBox.bottom - outline,
                            MathF.Max(flagRadius - outline, 0)));
                        r = textR * ringPart + r * (1 - ringPart);
                        g = textG * ringPart + g * (1 - ringPart);
                        b = textB * ringPart + b * (1 - ringPart);
                        a = ringPart + a * (1 - ringPart);
                    }
                }
                r = textR * text + r * (1 - text);
                g = textG * text + g * (1 - text);
                b = textB * text + b * (1 - text);
                a = text + a * (1 - text);
                px[y * w + x] = (uint)(a * 255 + 0.5f) << 24 | (uint)(r + 0.5f) << 16 | (uint)(g + 0.5f) << 8 | (uint)(b + 0.5f);
            }
    }

    static float Channel(uint rgb, int shift) => (rgb >> shift) & 0xFF;

    // How much of the pixel centered at (x, y) the rounded rectangle covers, from the signed distance of that center to
    // its edge: exact for the straight edges, close for the corners.
    static float Coverage(float x, float y, float left, float top, float right, float bottom, float radius)
    {
        // past the rectangle shrunk by the radius, which the rounded one surrounds at that distance
        float qx = MathF.Abs(x - (left + right) / 2) - ((right - left) / 2 - radius);
        float qy = MathF.Abs(y - (top + bottom) / 2) - ((bottom - top) / 2 - radius);
        float ox = MathF.Max(qx, 0), oy = MathF.Max(qy, 0);
        float distance = MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(qx, qy), 0) - radius;
        return MathF.Min(MathF.Max(0.5f - distance, 0), 1);
    }
}
