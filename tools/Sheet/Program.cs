// Renders the bubble for a visual check, without running the app: each layout in each look, per scale, on a light
// and a dark backdrop. Latin American Spanish is there because its locale has a region, not a country, so no flag.
// Usage, from the repository root: dotnet run --project tools/Sheet [-- <file.bmp>]; bin\sheet-bubble.bmp by default.
using LangBlink.Indicator;
using LangBlink.Platform;
using LangBlink.Settings;

const int Gap = 16, Margin = 24;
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
// the labels' ink is the text colour of the theme that shows on that backdrop
(string Name, uint Colour, int Ink)[] backdrops =
    [("On white", 0xFFFFFF, ThemeChoice.Light), ("On #202020", 0x202020, ThemeChoice.Dark)];
string output = args.Length > 0 ? args[0] : Path.Combine("bin", "sheet-bubble.bmp");

var made = new List<BubbleImage>();
BubbleImage Render(string code, string country, BubbleStyle style, uint dpi)
{
    BubbleImage image = BubbleRenderer.Render(code, country, style, dpi)
        ?? throw new InvalidOperationException($"{code} not drawn");
    made.Add(image);
    return image;
}

// [scale, look, layout]
var bubbles = new BubbleImage[scales.Length, looks.Length, layouts.Length];
for (int s = 0; s < scales.Length; s++)
    for (int l = 0; l < looks.Length; l++)
        for (int c = 0; c < layouts.Length; c++)
            bubbles[s, l, c] = Render(layouts[c].Code, layouts[c].Country, looks[l].Style, scales[s].Dpi);

// Labels are bubbles too: no background, small text in the backdrop's ink.
BubbleImage Label(string text, int ink) =>
    Render(text, "", Style(new() { Theme = ink, Opacity = 0, TextSize = 10, Content = ContentChoice.CodeOnly }), 96);

// The widest bubble of each column and the tallest of each row, per scale.
var columnWidth = new int[scales.Length, layouts.Length];
var rowHeight = new int[scales.Length, looks.Length];
var panelWidth = new int[scales.Length];
var panelHeight = new int[scales.Length];
for (int s = 0; s < scales.Length; s++)
    for (int l = 0; l < looks.Length; l++)
        for (int c = 0; c < layouts.Length; c++)
        {
            columnWidth[s, c] = Math.Max(columnWidth[s, c], bubbles[s, l, c].Width);
            rowHeight[s, l] = Math.Max(rowHeight[s, l], bubbles[s, l, c].Height);
        }

// One panel per backdrop and scale, stacked: a title, then the looks down and the layouts across.
var panels = backdrops.SelectMany(b => scales.Select((scale, s) => (
    Backdrop: b,
    Scale: s,
    Title: Label($"{b.Name}, {scale.Name}", b.Ink),
    Looks: looks.Select(l => Label(l.Name, b.Ink)).ToArray()))).ToArray();
int labelWidth = panels.Max(p => p.Looks.Max(i => i.Width));
int titleHeight = panels.Max(p => p.Title.Height);
for (int s = 0; s < scales.Length; s++)
{
    panelWidth[s] = 2 * Margin + labelWidth;
    panelHeight[s] = 2 * Margin + titleHeight;
    for (int c = 0; c < layouts.Length; c++)
        panelWidth[s] += Gap + columnWidth[s, c];
    for (int l = 0; l < looks.Length; l++)
        panelHeight[s] += Gap + rowHeight[s, l];
}
int width = panelWidth.Max();
int height = panels.Sum(p => panelHeight[p.Scale]);
var sheet = new uint[width * height];

int top = 0;
foreach (var panel in panels)
{
    int s = panel.Scale;
    Array.Fill(sheet, 0xFF000000 | panel.Backdrop.Colour, top * width, panelHeight[s] * width);
    Draw(panel.Title, Margin, top + Margin);
    int y = top + Margin + titleHeight + Gap;
    for (int l = 0; l < looks.Length; l++)
    {
        Draw(panel.Looks[l], Margin, y + (rowHeight[s, l] - panel.Looks[l].Height) / 2);
        int x = Margin + labelWidth + Gap;
        for (int c = 0; c < layouts.Length; c++)
        {
            BubbleImage bubble = bubbles[s, l, c];
            Draw(bubble, x, y + (rowHeight[s, l] - bubble.Height) / 2);
            x += columnWidth[s, c] + Gap;
        }
        y += rowHeight[s, l] + Gap;
    }
    top += panelHeight[s];
}

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
if (!Bmp.Write(output, sheet, width, height, alpha: false))
{
    Console.Error.WriteLine($"{output} not written");
    return 1;
}
Console.WriteLine($"{output} {width}x{height}");
for (int s = 0; s < scales.Length; s++)
    Console.WriteLine($"  {scales[s].Name}: " + string.Join(", ",
        looks.Take(3).Select((look, l) => $"{look.Name} {bubbles[s, l, 0].Width}x{bubbles[s, l, 0].Height}")));
foreach (BubbleImage image in made)
    image.Dispose();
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
