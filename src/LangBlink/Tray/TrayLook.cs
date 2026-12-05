using System.Drawing;
using Windows.Win32.Foundation;

namespace LangBlink.Tray;

internal enum TrayKind
{
    // The exe's icon.
    App,
    // The flag, as wide as the icon.
    Flag,
    // The code on a rounded square of the language's color.
    Tile,
    // The code alone, in the taskbar's text color.
    Code,
}

// What the tray icon shows, its colors resolved as 0xRRGGBB. Settings.Tray makes it, TrayRenderer draws it.
internal sealed class TrayLook(TrayKind kind, string text, string country, uint background, uint foreground,
    string[] peers)
{
    public static readonly TrayLook App = new(TrayKind.App, "", "", 0, 0, []);

    public TrayKind Kind => kind;
    public string Text => text;
    public string Country => country;
    // The tile's color, or for the others the taskbar's, against which a flag may need an outline.
    public uint Background => background;
    // The text's color, also a flag's outline.
    public uint Foreground => foreground;
    // Codes that must fit at the same text size, so that a switch does not resize the text.
    public string[] Peers => peers;

    public bool Same(TrayLook other) =>
        kind == other.Kind && text == other.Text && country == other.Country && background == other.Background
        && foreground == other.Foreground && peers.AsSpan().SequenceEqual(other.Peers);
}

// The icon's geometry for its side in pixels, the small icon size at the taskbar's DPI.
internal static class TrayPlan
{
    // As the predecessor's tile: 6 of 32.
    public static int TileRadius(int side) => (side * 6 + 16) / 32;

    // 4:3 across the whole width, centered; the bubble's 2 DIPs of corner at 16 px are too round.
    public static RECT FlagBox(int side)
    {
        int height = (side * 3 + 2) / 4, top = (side - height) / 2;
        return new RECT { left = 0, top = top, right = side, bottom = top + height };
    }

    public static int FlagRadius(int side) => Math.Max(1, side / 12);

    // The tile keeps a pixel free on each side at 16 px. Both may pass by the spacing after the last letter, which is
    // not ink.
    public static int TextWidth(TrayKind kind, int side) =>
        (kind == TrayKind.Tile ? side - 2 * Math.Max(1, side / 16) : side) + LetterSpacing(side);

    // As the predecessor's: at 16 px bold letters touch without it.
    public static int LetterSpacing(int side) => side / 16;

    public static int MaxEm(TrayKind kind, int side) => kind == TrayKind.Tile ? side * 3 / 4 : side;

    // The largest em height, at most maxEm, at which the widest text fits width; widest measures at an em height.
    public static int Fit(int maxEm, int width, Func<int, int> widest)
    {
        for (int em = maxEm; em > 1; em--)
            if (widest(em) <= width)
                return em;
        return 1;
    }

    // The box of the pixels at least half covered by text, so faint antialiasing does not pull it; the whole icon when
    // there is none. pixels are GDI's white text on black, side by side.
    public static RECT InkBounds(ReadOnlySpan<uint> pixels, int side)
    {
        var ink = new RECT { left = side, top = side, right = 0, bottom = 0 };
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
                if ((pixels[y * side + x] & 0xFF) >= 128)
                {
                    ink.left = Math.Min(ink.left, x);
                    ink.top = Math.Min(ink.top, y);
                    ink.right = Math.Max(ink.right, x + 1);
                    ink.bottom = Math.Max(ink.bottom, y + 1);
                }
        return ink.right > ink.left ? ink : new RECT { right = side, bottom = side };
    }

    // How far to move the text so that its ink sits in the middle: side bearings pull it off. An odd gap leaves half a
    // pixel, which goes below, where it looks centered to the eye.
    public static Point Center(RECT ink, int side) =>
        new((int)MathF.Floor((side - ink.right - ink.left) / 2f + 0.5f), (int)MathF.Floor((side - ink.bottom - ink.top) / 2f));

    // Premultiplied 0xAARRGGBB to the straight alpha an icon takes.
    public static uint Straight(uint pixel)
    {
        uint a = pixel >> 24;
        if (a is 0 or 255)
            return a == 0 ? 0 : pixel;
        uint r = Math.Min(((pixel >> 16) & 0xFF) * 255 + a / 2, 255 * a) / a;
        uint g = Math.Min(((pixel >> 8) & 0xFF) * 255 + a / 2, 255 * a) / a;
        uint b = Math.Min((pixel & 0xFF) * 255 + a / 2, 255 * a) / a;
        return a << 24 | r << 16 | g << 8 | b;
    }
}
