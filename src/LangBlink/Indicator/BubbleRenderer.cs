using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using static Windows.Win32.PInvoke;

namespace LangBlink.Indicator;

// Draws the bubble without a window, so that the tests and tools/Sheet get exactly what the bubble shows. GDI draws the
// text white on black, which gives each pixel's text coverage; one pass then lays the text and the flag over the
// border over the rounded background.
internal static unsafe class BubbleRenderer
{
    // The country's flag, then the code, as the style's content picks; the code alone for a country without a flag.
    // Null when GDI is out of resources.
    public static BubbleImage? Render(string code, string country, BubbleStyle style, uint dpi)
    {
        HDC dc = CreateCompatibleDC(default);
        if (dc.IsNull)
            return null;
        var flag = new RECT();
        uint[]? flagPixels = null;
        if (style.Content != BubbleContent.CodeOnly)
        {
            flag.bottom = (Dpi.FromPoints(style.FlagSize, dpi) * BubbleStyle.FlagHeightPercent + 50) / 100;
            flag.right = (flag.bottom * 4 + 1) / 3;
            flagPixels = Flags.Get(country, flag.right, flag.bottom);
        }
        string text = flagPixels is null || style.Content != BubbleContent.FlagOnly ? code : "";
        int padX = Dpi.Scale(BubbleStyle.PaddingX, dpi), padY = Dpi.Scale(BubbleStyle.PaddingY, dpi);
        int border = Dpi.Scale(style.BorderWidth, dpi);
        int emHeight = Dpi.FromPoints(style.TextSize, dpi);
        // a negative height is the em, as Pango sizes GNOME's text in points; 700 is FW_BOLD
        HFONT font = CreateFont(-emHeight, 0, 0, 0, 700, 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET,
            FONT_OUTPUT_PRECISION.OUT_TT_PRECIS, FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS, FONT_QUALITY.ANTIALIASED_QUALITY, 0,
            BubbleStyle.Font);
        HGDIOBJ oldFont = SelectObject(dc, font);
        BubbleImage? image;
        fixed (char* p = text)
        {
            var extent = new SIZE();
            if (text.Length > 0)
                GetTextExtentPoint32W(dc, p, text.Length, &extent);
            int inX = padX + border, inY = padY + border, textLeft = inX;
            if (flagPixels is null)
                flag = default;
            else
                textLeft += flag.right + (text.Length > 0 ? (emHeight * BubbleStyle.FlagGapPercent + 50) / 100 : 0);
            int inHeight = Math.Max(extent.cy, flag.bottom);
            image = BubbleImage.Create(dc, textLeft + extent.cx + inX, inHeight + 2 * inY);
            if (image is not null)
            {
                flag.left = inX;
                flag.right += inX;
                flag.top = inY + (inHeight - flag.bottom) / 2;
                flag.bottom += flag.top;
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
        Compose(image, style, Dpi.Scale(BubbleStyle.Radius, dpi), border, flagPixels, flag,
            Dpi.Scale(BubbleStyle.FlagRadius, dpi));
        return image;
    }

    // Writes each pixel back as premultiplied BGRA: the background at the opacity, the border ring over it, the flag
    // with its rounded corners and the text over both. Channels are 0 to 255, alpha 0 to 1. flag is premultiplied and
    // fills flagBox; null for none.
    static void Compose(BubbleImage image, BubbleStyle style, int radius, int border, uint[]? flag, RECT flagBox,
        int flagRadius)
    {
        int w = image.Width, h = image.Height;
        // as CSS does with a radius larger than half the box
        float outerRadius = MathF.Min(radius, MathF.Min(w, h) / 2f), innerRadius = MathF.Max(outerRadius - border, 0);
        float opacity = style.Opacity / 100f, ringOpacity = BubbleStyle.BorderOpacity / 100f;
        float backR = Channel(style.Background, 16), backG = Channel(style.Background, 8), backB = Channel(style.Background, 0);
        float textR = Channel(style.Text, 16), textG = Channel(style.Text, 8), textB = Channel(style.Text, 0);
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
                r = textR * ring + r * (1 - ring);
                g = textG * ring + g * (1 - ring);
                b = textB * ring + b * (1 - ring);
                a = ring + a * (1 - ring);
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
                }
                r = textR * text + r * (1 - text);
                g = textG * text + g * (1 - text);
                b = textB * text + b * (1 - text);
                a = text + a * (1 - text);
                px[y * w + x] = (uint)(a * 255 + 0.5f) << 24 | (uint)(r + 0.5f) << 16 | (uint)(g + 0.5f) << 8 | (uint)(b + 0.5f);
            }
    }

    static float Channel(uint rgb, int shift) => (rgb >> shift) & 0xFF;

    // How much of the pixel centred at (x, y) the rounded rectangle covers, from the signed distance of that centre to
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
