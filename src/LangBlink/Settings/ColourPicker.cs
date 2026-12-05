using LangBlink.Indicator;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls.Dialogs;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Settings;

// Windows' colour picker, and the swatches that show a colour on a button or in the language list. Colours are
// 0xRRGGBB; the dialog's are COLORREFs, red in the low byte.
internal static unsafe class ColourPicker
{
    // The dialog's two rows of custom colours: the language palette, then the latest picks first. Kept while the
    // app runs, with what the user added in the dialog.
    static readonly uint[] custom = Palette();

    public static uint[] Palette()
    {
        var colours = new uint[16];
        for (int i = 0; i < colours.Length; i++)
            colours[i] = i < LanguageColours.Slots ? ColorRef(LanguageColours.Bright[i]) : 0xFFFFFF;
        return colours;
    }

    // The pick goes first in the second row; one already there moves up instead of taking two places.
    public static void Remember(uint[] colours, uint rgb)
    {
        uint pick = ColorRef(rgb);
        int at = Array.IndexOf(colours, pick, LanguageColours.Slots);
        for (int i = at < 0 ? colours.Length - 1 : at; i > LanguageColours.Slots; i--)
            colours[i] = colours[i - 1];
        colours[LanguageColours.Slots] = pick;
    }

    // Null when the user cancels.
    public static int? Pick(HWND owner, uint rgb)
    {
        fixed (uint* colours = custom)
        {
            var choose = new CHOOSECOLORW
            {
                lStructSize = (uint)sizeof(CHOOSECOLORW),
                hwndOwner = owner,
                rgbResult = new COLORREF(ColorRef(rgb)),
                lpCustColors = (COLORREF*)colours,
                Flags = CHOOSECOLOR_FLAGS.CC_RGBINIT | CHOOSECOLOR_FLAGS.CC_FULLOPEN,
            };
            if (!ChooseColor(ref choose))
                return null;
            uint picked = ColorRef(choose.rgbResult.Value);
            Remember(custom, picked);
            return (int)picked;
        }
    }

    // Swaps red and blue, so it turns either way.
    public static uint ColorRef(uint colour) => (colour & 0xFF) << 16 | colour & 0xFF00 | colour >> 16 & 0xFF;

    // A small icon's size, as the language list's images.
    public static int SwatchSide(uint dpi) => GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, dpi);

    // An opaque square with a grey edge, so that white shows on a white page; the caller deletes it.
    public static HBITMAP Swatch(uint rgb, int side)
    {
        var info = new BITMAPINFO();
        info.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth = side;
        info.bmiHeader.biHeight = -side;
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        void* bits;
        HBITMAP bitmap = CreateDIBSection(default, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, default, 0);
        if (bitmap.IsNull)
            return default;
        var pixels = new Span<uint>(bits, side * side);
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
                pixels[y * side + x] = 0xFF000000 | (x == 0 || y == 0 || x == side - 1 || y == side - 1 ? 0x808080 : rgb);
        return bitmap;
    }
}

// A button's swatch image, which the button does not own: made again only when the colour or the DPI changes.
internal unsafe struct Swatch
{
    HBITMAP bitmap;
    uint colour;
    int side;

    public void Show(HWND button, uint rgb, uint dpi)
    {
        int size = ColourPicker.SwatchSide(dpi);
        if (!bitmap.IsNull && rgb == colour && size == side)
            return;
        HBITMAP next = ColourPicker.Swatch(rgb, size);
        SendMessage(button, BM_SETIMAGE, (nuint)GDI_IMAGE_TYPE.IMAGE_BITMAP, (nint)next.Value);
        Free();
        (bitmap, colour, side) = (next, rgb, size);
    }

    public void Free()
    {
        if (!bitmap.IsNull)
            DeleteObject(bitmap);
        bitmap = default;
    }
}
