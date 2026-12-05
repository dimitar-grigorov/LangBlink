// Renders the bubble for a visual check, without running the app, on a light and a dark backdrop. The default sheet
// has each layout in each look, per scale; Latin American Spanish is there because its locale has a region, not a
// country, so no flag. "languages" has each language's colour in each use, per theme.
// Usage, from the repository root: dotnet run --project tools/Sheet [-- [languages] [<file>]]; a .png file is written
// as PNG, any other as BMP; bin\sheet-bubble.bmp or bin\sheet-languages.png by default.
using System.IO.Compression;
using System.Text;
using LangBlink.Indicator;
using LangBlink.Platform;
using LangBlink.Settings;

const int Gap = 16, Margin = 24;
bool languages = args.Length > 0 && args[0] == "languages";
string[] rest = languages ? args[1..] : args;
string output = rest.Length > 0 ? rest[0]
    : Path.Combine("bin", languages ? "sheet-languages.png" : "sheet-bubble.bmp");
// the labels' ink is the text colour of the theme that shows on that backdrop
(string Name, uint Colour, int Ink)[] backdrops =
    [("On white", 0xFFFFFF, ThemeChoice.Light), ("On #202020", 0x202020, ThemeChoice.Dark)];

var made = new List<BubbleImage>();
BubbleImage Render(string code, string country, BubbleStyle style, uint dpi)
{
    BubbleImage image = BubbleRenderer.Render(code, country, style, dpi)
        ?? throw new InvalidOperationException($"{code} not drawn");
    made.Add(image);
    return image;
}

// Labels are bubbles too: no background, small text in the backdrop's ink.
BubbleImage Label(string text, int ink) => Render(text, "",
    new Settings { Theme = ink, Opacity = 0, TextSize = 10, Content = ContentChoice.CodeOnly }.Style(windowsLight: false),
    96);

// Each panel: a title, its rows' labels down, its columns' labels across (none for the default sheet), the bubbles.
var panels = new List<(uint Backdrop, BubbleImage Title, BubbleImage[] Rows, BubbleImage[] Columns, BubbleImage[,] Cells)>();
void Panel(int backdrop, string title, string[] rows, string[] columns, BubbleImage[,] cells)
{
    int ink = backdrops[backdrop].Ink;
    panels.Add((backdrops[backdrop].Colour, Label(title, ink), [.. rows.Select(r => Label(r, ink))],
        [.. columns.Select(c => Label(c, ink))], cells));
}

if (languages)
{
    (string Code, string Country, string Tag)[] layouts =
    [
        ("EN", "US", "en-US"), ("BG", "BG", "bg-BG"), ("RU", "RU", "ru-RU"), ("UK", "UA", "uk-UA"), ("DE", "DE", "de-DE"),
        ("FR", "FR", "fr-FR"), ("JA", "JP", "ja-JP"),
    ];
    // the custom theme a dark blue, its text left automatic
    (string Name, int Theme)[] themes = [("Dark", ThemeChoice.Dark), ("Light", ThemeChoice.Light), ("Custom", ThemeChoice.Custom)];
    (string Name, int Use)[] uses =
    [
        ("none", LanguageColourChoice.None), ("bar", LanguageColourChoice.Bar), ("tint", LanguageColourChoice.Tint),
        ("border", LanguageColourChoice.Border),
    ];
    string[] columns = [.. themes.SelectMany(t => uses.Select(u => $"{t.Name}, {u.Name}"))];
    for (int b = 0; b < backdrops.Length; b++)
    {
        var cells = new BubbleImage[layouts.Length, columns.Length];
        for (int l = 0; l < layouts.Length; l++)
            for (int c = 0; c < columns.Length; c++)
            {
                var settings = new Settings
                {
                    Theme = themes[c / uses.Length].Theme, LanguageColour = uses[c % uses.Length].Use,
                    BackgroundColour = 0x12355B,
                };
                cells[l, c] = Render(layouts[l].Code, layouts[l].Country, settings.Style(false, null, layouts[l].Tag), 96);
            }
        Panel(b, $"{backdrops[b].Name}, 100 %", [.. layouts.Select(l => l.Tag)], columns, cells);
    }
}
else
{
    (string Code, string Country)[] layouts =
        [("BG", "BG"), ("EN", "US"), ("EN", "GB"), ("DE", "DE"), ("RU", "RU"), ("JA", "JP"), ("PL", "PL"), ("ES", "419")];
    (uint Dpi, string Name)[] scales = [(96, "100 %"), (144, "150 %"), (192, "200 %")];
    BubbleStyle Style(Settings settings, ContrastColours? contrast = null) => settings.Style(windowsLight: false, contrast);
    (string Name, BubbleStyle Style)[] looks =
    [
        ("Flag and code", Style(new())),
        ("Code only", Style(new() { Content = ContentChoice.CodeOnly })),
        ("Flag only", Style(new() { Content = ContentChoice.FlagOnly })),
        ("Light, 85 %", Style(new() { Theme = ThemeChoice.Light })),
        ("Dark, 25 %", Style(new() { Opacity = 25 })),
        ("Light, 25 %", Style(new() { Theme = ThemeChoice.Light, Opacity = 25 })),
        // white on black, as a dark contrast theme gives them
        ("High contrast", Style(new(), new ContrastColours(0x000000, 0xFFFFFF))),
    ];
    for (int b = 0; b < backdrops.Length; b++)
        foreach ((uint dpi, string name) in scales)
        {
            var cells = new BubbleImage[looks.Length, layouts.Length];
            for (int l = 0; l < looks.Length; l++)
                for (int c = 0; c < layouts.Length; c++)
                    cells[l, c] = Render(layouts[c].Code, layouts[c].Country, looks[l].Style, dpi);
            Panel(b, $"{backdrops[b].Name}, {name}", [.. looks.Select(l => l.Name)], [], cells);
            if (b == 0)
                Console.WriteLine($"  {name}: " + string.Join(", ",
                    looks.Take(3).Select((look, l) => $"{look.Name} {cells[l, 0].Width}x{cells[l, 0].Height}")));
        }
}

// The widest bubble or label of each column and the tallest of each row, per panel.
int labelWidth = panels.Max(p => p.Rows.Max(i => i.Width));
int titleHeight = panels.Max(p => p.Title.Height);
var layout = panels.Select(p =>
{
    int rows = p.Cells.GetLength(0), columns = p.Cells.GetLength(1);
    var columnWidth = new int[columns];
    var rowHeight = new int[rows];
    for (int r = 0; r < rows; r++)
        for (int c = 0; c < columns; c++)
        {
            columnWidth[c] = Math.Max(columnWidth[c], Math.Max(p.Cells[r, c].Width, p.Columns.Length > 0 ? p.Columns[c].Width : 0));
            rowHeight[r] = Math.Max(rowHeight[r], p.Cells[r, c].Height);
        }
    int headerHeight = p.Columns.Length > 0 ? p.Columns.Max(i => i.Height) + Gap : 0;
    return (ColumnWidth: columnWidth, RowHeight: rowHeight, HeaderHeight: headerHeight,
        Width: 2 * Margin + labelWidth + columnWidth.Sum(w => Gap + w),
        Height: 2 * Margin + titleHeight + Gap + headerHeight + rowHeight.Sum(h => h + Gap) - Gap);
}).ToArray();
int width = layout.Max(l => l.Width);
int height = layout.Sum(l => l.Height);
var sheet = new uint[width * height];

int top = 0;
for (int i = 0; i < panels.Count; i++)
{
    var panel = panels[i];
    var size = layout[i];
    Array.Fill(sheet, 0xFF000000 | panel.Backdrop, top * width, size.Height * width);
    Draw(panel.Title, Margin, top + Margin);
    int y = top + Margin + titleHeight + Gap;
    int x = Margin + labelWidth + Gap;
    for (int c = 0; c < panel.Columns.Length; c++)
    {
        Draw(panel.Columns[c], x, y);
        x += size.ColumnWidth[c] + Gap;
    }
    y += size.HeaderHeight;
    for (int r = 0; r < panel.Rows.Length; r++)
    {
        Draw(panel.Rows[r], Margin, y + (size.RowHeight[r] - panel.Rows[r].Height) / 2);
        x = Margin + labelWidth + Gap;
        for (int c = 0; c < size.ColumnWidth.Length; c++)
        {
            BubbleImage bubble = panel.Cells[r, c];
            Draw(bubble, x, y + (size.RowHeight[r] - bubble.Height) / 2);
            x += size.ColumnWidth[c] + Gap;
        }
        y += size.RowHeight[r] + Gap;
    }
    top += size.Height;
}

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
bool written = output.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
    ? WritePng(output, sheet, width, height)
    : Bmp.Write(output, sheet, width, height, alpha: false);
foreach (BubbleImage image in made)
    image.Dispose();
if (!written)
{
    Console.Error.WriteLine($"{output} not written");
    return 1;
}
Console.WriteLine($"{output} {width}x{height}");
return 0;

// Premultiplied over opaque: the image's colour plus what its alpha leaves of the sheet.
void Draw(BubbleImage image, int left, int top)
{
    for (int y = 0; y < image.Height; y++)
        for (int x = 0; x < image.Width; x++)
        {
            uint source = image[x, y], keep = 255 - (source >> 24);
            int i = (top + y) * width + left + x;
            uint r = (source >> 16 & 0xFF) + ((sheet[i] >> 16 & 0xFF) * keep + 127) / 255;
            uint g = (source >> 8 & 0xFF) + ((sheet[i] >> 8 & 0xFF) * keep + 127) / 255;
            uint b = (source & 0xFF) + ((sheet[i] & 0xFF) * keep + 127) / 255;
            sheet[i] = 0xFF000000 | Math.Min(r, 255) << 16 | Math.Min(g, 255) << 8 | Math.Min(b, 255);
        }
}

// As tools/WinTest writes its screenshots: RGB rows, each after a filter byte of 0.
static bool WritePng(string path, uint[] pixels, int width, int height)
{
    byte[] rows = new byte[height * (1 + width * 3)];
    for (int y = 0, at = 0; y < height; y++)
    {
        rows[at++] = 0;
        for (int x = 0; x < width; x++)
        {
            uint pixel = pixels[y * width + x];
            rows[at++] = (byte)(pixel >> 16);
            rows[at++] = (byte)(pixel >> 8);
            rows[at++] = (byte)pixel;
        }
    }
    using var data = new MemoryStream();
    using (var zlib = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
        zlib.Write(rows);
    using var png = new MemoryStream();
    png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
    // 8 bits a channel, colour type 2 (RGB)
    Chunk(png, "IHDR", [.. BigEndian(width), .. BigEndian(height), 8, 2, 0, 0, 0]);
    Chunk(png, "IDAT", data.ToArray());
    Chunk(png, "IEND", []);
    try
    {
        File.WriteAllBytes(path, png.ToArray());
        return true;
    }
    catch (IOException)
    {
        return false;
    }
}

static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

static void Chunk(Stream png, string type, byte[] data)
{
    byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
    png.Write(BigEndian(data.Length));
    png.Write(body);
    png.Write(BigEndian((int)Crc(body)));
}

static uint Crc(byte[] bytes)
{
    uint crc = 0xFFFFFFFF;
    foreach (byte b in bytes)
    {
        crc ^= b;
        for (int bit = 0; bit < 8; bit++)
            crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
    }
    return ~crc;
}
