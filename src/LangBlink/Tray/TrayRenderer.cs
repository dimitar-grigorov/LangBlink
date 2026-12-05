using System.Drawing;
using LangBlink.Indicator;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Tray;

// The tray icon for a look, drawn as the bubble is: GDI's white text for its coverage, then BubbleRenderer.Compose.
internal static unsafe class TrayRenderer
{
    // Premultiplied, as the bubble's, side by side; null for the app's icon or when GDI is out of resources.
    public static BubbleImage? Render(TrayLook look, int side)
    {
        if (look.Kind == TrayKind.App)
            return null;
        HDC dc = CreateCompatibleDC(default);
        if (dc.IsNull)
            return null;
        BubbleImage? image = BubbleImage.Create(dc, side, side);
        if (image is null)
        {
            DeleteDC(dc);
            return null;
        }
        RECT box = default;
        uint[]? flag = null;
        int outline = 0;
        if (look.Kind == TrayKind.Flag)
        {
            box = TrayPlan.FlagBox(side);
            flag = Flags.Get(look.Country, box.right - box.left, box.bottom - box.top);
            if (flag is not null && BubbleRenderer.NeedsOutline(flag, box.right - box.left, box.bottom - box.top,
                look.Background))
                outline = 1;
        }
        else
            Ink(image, look, side);
        // a tile is an opaque bubble without padding; a flag or a code alone has no background
        var style = new BubbleStyle
        {
            Background = look.Background, Text = look.Foreground, Border = look.Foreground,
            Opacity = look.Kind == TrayKind.Tile ? 100 : 0, Content = BubbleContent.CodeOnly, FlagSize = 0, TextSize = 0, Padding = 0,
            BorderWidth = 0, BorderOpacity = 0, PositionX = 0, PositionY = 0, DurationMs = 0, FadeOutMs = 0,
        };
        BubbleRenderer.Compose(image, style, TrayPlan.TileRadius(side), 0, default, 0, flag, box,
            TrayPlan.FlagRadius(side), outline);
        return image;
    }

    // For the caller to destroy; null when GDI could not make it.
    public static HICON Icon(TrayLook look, int side)
    {
        using BubbleImage? image = Render(look, side);
        if (image is null)
            return default;
        for (int i = 0; i < side * side; i++)
            image.Pixels[i] = TrayPlan.Straight(image.Pixels[i]);
        // the alpha decides; the mask only has to exist
        int stride = (side + 15) / 16 * 2;
        byte[] zeros = new byte[stride * side];
        HBITMAP mask;
        fixed (byte* bits = zeros)
            mask = CreateBitmap(side, side, 1, 1, bits);
        if (mask.IsNull)
            return default;
        image.Deselect();
        var info = new ICONINFO { fIcon = true, hbmMask = mask, hbmColor = image.Bitmap };
        HICON icon = CreateIconIndirect(&info);
        DeleteObject(mask);
        return icon;
    }

    // The code in white on the zeroed image at the largest size at which it and its peers fit, its ink centered.
    static void Ink(BubbleImage image, TrayLook look, int side)
    {
        HDC dc = image.Dc;
        // the extent measured below includes it
        SetTextCharacterExtra(dc, TrayPlan.LetterSpacing(side));
        int em = TrayPlan.Fit(TrayPlan.MaxEm(look.Kind, side), TrayPlan.TextWidth(look.Kind, side),
            size => Widest(dc, size, look));
        HFONT font = BubbleRenderer.Font(em);
        HGDIOBJ old = SelectObject(dc, font);
        SetTextColor(dc, new COLORREF(0xFFFFFF));
        SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
        Draw(dc, look.Text, default, side);
        Point shift = TrayPlan.Center(TrayPlan.InkBounds(image.Span, side), side);
        if (shift != Point.Empty)
        {
            new Span<uint>(image.Pixels, side * side).Clear();
            Draw(dc, look.Text, shift, side);
        }
        SelectObject(dc, old);
        DeleteObject(font);
    }

    static void Draw(HDC dc, string text, Point shift, int side)
    {
        var box = new RECT { left = shift.X, top = shift.Y, right = side + shift.X, bottom = side + shift.Y };
        fixed (char* p = text)
            DrawText(dc, p, text.Length, &box, DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_VCENTER
                | DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_NOPREFIX | DRAW_TEXT_FORMAT.DT_NOCLIP);
        GdiFlush();
    }

    static int Widest(HDC dc, int em, TrayLook look)
    {
        HFONT font = BubbleRenderer.Font(em);
        HGDIOBJ old = SelectObject(dc, font);
        int widest = Width(dc, look.Text);
        foreach (string peer in look.Peers)
            widest = Math.Max(widest, Width(dc, peer));
        SelectObject(dc, old);
        DeleteObject(font);
        return widest;
    }

    static int Width(HDC dc, string text)
    {
        var extent = new SIZE();
        fixed (char* p = text)
            GetTextExtentPoint32W(dc, p, text.Length, &extent);
        return extent.cx;
    }
}
