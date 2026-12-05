using Windows.Win32.Graphics.Gdi;
using static Windows.Win32.PInvoke;

namespace LangBlink.Indicator;

// The form UpdateLayeredWindow takes pixels in; after BubbleRenderer they are premultiplied BGRA.
internal sealed unsafe class BubbleImage : IDisposable
{
    readonly HBITMAP bitmap;
    readonly HGDIOBJ previous;

    BubbleImage(HDC dc, HBITMAP bitmap, uint* pixels, int width, int height)
    {
        Dc = dc;
        this.bitmap = bitmap;
        previous = SelectObject(dc, bitmap);
        Pixels = pixels;
        Width = width;
        Height = height;
    }

    public HDC Dc { get; }
    // For CreateIconIndirect, which copies it.
    public HBITMAP Bitmap => bitmap;
    public int Width { get; }
    public int Height { get; }

    // Row after row from the top, zeroed when made.
    public uint* Pixels { get; }

    public uint this[int x, int y] => Pixels[y * Width + x];

    public ReadOnlySpan<uint> Span => new(Pixels, Width * Height);

    // Takes dc over; null when GDI cannot make the bitmap, and dc stays the caller's.
    public static BubbleImage? Create(HDC dc, int width, int height)
    {
        var info = new BITMAPINFO();
        info.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth = width;
        // negative: rows from the top
        info.bmiHeader.biHeight = -height;
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        void* bits;
        HBITMAP bitmap = CreateDIBSection(dc, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, default, 0);
        return bitmap.IsNull ? null : new BubbleImage(dc, bitmap, (uint*)bits, width, height);
    }

    // Out of the DC, as CreateIconIndirect wants a bitmap no DC holds; Dispose does it again harmlessly.
    public void Deselect() => SelectObject(Dc, previous);

    public void Dispose()
    {
        SelectObject(Dc, previous);
        DeleteObject(bitmap);
        DeleteDC(Dc);
    }
}
