using LangBlink.Indicator;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls.Dialogs;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Settings;

// Windows' color picker, and the swatches that show a color on a button or in the language list. Colors are
// 0xRRGGBB; the dialog's are COLORREFs, red in the low byte.
internal static unsafe class ColorPicker
{
    // The dialog's two rows of custom colors: the language palette, then the latest picks first. Kept while the
    // app runs, with what the user added in the dialog.
    static readonly uint[] custom = Palette();

    public static uint[] Palette()
    {
        var colors = new uint[16];
        for (int i = 0; i < colors.Length; i++)
            colors[i] = i < LanguageColors.Slots ? WindowsTheme.SwapRedBlue(LanguageColors.Bright[i]) : 0xFFFFFF;
        return colors;
    }

    // The pick goes first in the second row; one already there moves up instead of taking two places.
    public static void Remember(uint[] colors, uint rgb)
    {
        uint pick = WindowsTheme.SwapRedBlue(rgb);
        int at = Array.IndexOf(colors, pick, LanguageColors.Slots);
        for (int i = at < 0 ? colors.Length - 1 : at; i > LanguageColors.Slots; i--)
            colors[i] = colors[i - 1];
        colors[LanguageColors.Slots] = pick;
    }

    // Null when the user cancels.
    public static int? Pick(HWND owner, uint rgb)
    {
        fixed (uint* colors = custom)
        {
            var choose = new CHOOSECOLORW
            {
                lStructSize = (uint)sizeof(CHOOSECOLORW),
                hwndOwner = owner,
                rgbResult = new COLORREF(WindowsTheme.SwapRedBlue(rgb)),
                lpCustColors = (COLORREF*)colors,
                Flags = CHOOSECOLOR_FLAGS.CC_RGBINIT | CHOOSECOLOR_FLAGS.CC_FULLOPEN,
            };
            if (!ChooseColor(ref choose))
                return null;
            uint picked = WindowsTheme.SwapRedBlue(choose.rgbResult.Value);
            Remember(custom, picked);
            return (int)picked;
        }
    }

    // A small icon's size, as the language list's images.
    public static int SwatchSide(uint dpi) => GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, dpi);

    // An opaque square with a gray edge, so that white shows on a white page; the caller deletes it.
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

// A button's swatch image, which the button does not own: made again only when the color or the DPI changes.
internal unsafe struct Swatch
{
    HBITMAP bitmap;
    uint color;
    int side;

    public void Show(HWND button, uint rgb, uint dpi)
    {
        int size = ColorPicker.SwatchSide(dpi);
        if (!bitmap.IsNull && rgb == color && size == side)
            return;
        HBITMAP next = ColorPicker.Swatch(rgb, size);
        SendMessage(button, BM_SETIMAGE, (nuint)GDI_IMAGE_TYPE.IMAGE_BITMAP, (nint)next.Value);
        Free();
        (bitmap, color, side) = (next, rgb, size);
    }

    public void Free()
    {
        if (!bitmap.IsNull)
            DeleteObject(bitmap);
        bitmap = default;
    }
}
