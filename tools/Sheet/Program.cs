// Renders the bubble for the owner to judge, without running the app: EN, BG and DEU at 100, 150 and 200 %, in the
// dark and the light colours at 85 % (the default) and at 25 % opacity, on a light and on a dark backdrop.
// Usage, from the repository root: dotnet run --project tools/Sheet [-- <file.bmp>]; bin\sheet-bubble.bmp by default.
using LangBlink.Indicator;
using LangBlink.Platform;

const int Gap = 16, Margin = 24;
string[] codes = ["EN", "BG", "DEU"];
(uint Dpi, string Name)[] scales = [(96, "100 %"), (144, "150 %"), (192, "200 %")];
(string Name, BubbleStyle Style)[] looks =
[
    ("Dark, 85 %", BubbleStyle.Dark),
    ("Light, 85 %", BubbleStyle.Light),
    ("Dark, 25 %", new BubbleStyle { Opacity = 25 }),
    ("Light, 25 %", new BubbleStyle { Background = BubbleStyle.Light.Background, Text = BubbleStyle.Light.Text, Opacity = 25 }),
];
(string Name, uint Colour, uint Ink)[] backdrops = [("On white", 0xFFFFFF, 0x1E1E1E), ("On #202020", 0x202020, 0xF3F3F3)];
string output = args.Length > 0 ? args[0] : Path.Combine("bin", "sheet-bubble.bmp");

var made = new List<BubbleImage>();
BubbleImage Render(string text, BubbleStyle style, uint dpi)
{
    BubbleImage image = BubbleRenderer.Render(text, style, dpi) ?? throw new InvalidOperationException($"{text} not drawn");
    made.Add(image);
    return image;
}

// [look, scale, code]
var bubbles = new BubbleImage[looks.Length, scales.Length, codes.Length];
for (int l = 0; l < looks.Length; l++)
    for (int s = 0; s < scales.Length; s++)
        for (int c = 0; c < codes.Length; c++)
            bubbles[l, s, c] = Render(codes[c], looks[l].Style, scales[s].Dpi);

// Labels are bubbles too: no background, small text in the backdrop's ink.
BubbleImage Label(string text, uint ink) => Render(text, new BubbleStyle { Opacity = 0, Text = ink, TextSize = 10 }, 96);

var columnWidth = new int[scales.Length];
var rowHeight = new int[looks.Length];
for (int l = 0; l < looks.Length; l++)
    for (int s = 0; s < scales.Length; s++)
    {
        int cell = Gap * (codes.Length - 1);
        for (int c = 0; c < codes.Length; c++)
        {
            cell += bubbles[l, s, c].Width;
            rowHeight[l] = Math.Max(rowHeight[l], bubbles[l, s, c].Height);
        }
        columnWidth[s] = Math.Max(columnWidth[s], cell);
    }

// One panel per backdrop, stacked: a title, the scales across, the looks down.
var panels = backdrops.Select(b => (
    Title: Label(b.Name, b.Ink),
    Scales: scales.Select(s => Label(s.Name, b.Ink)).ToArray(),
    Looks: looks.Select(l => Label(l.Name, b.Ink)).ToArray())).ToArray();
int labelWidth = panels.Max(p => p.Looks.Max(i => i.Width));
int headerHeight = panels.Max(p => p.Scales.Max(i => i.Height));
int titleHeight = panels.Max(p => p.Title.Height);
int width = 2 * Margin + labelWidth + columnWidth.Sum() + Gap * scales.Length;
int panelHeight = 2 * Margin + titleHeight + headerHeight + rowHeight.Sum() + Gap * looks.Length;
int height = panelHeight * backdrops.Length;
var sheet = new uint[width * height];

for (int b = 0; b < backdrops.Length; b++)
{
    int top = b * panelHeight;
    Array.Fill(sheet, 0xFF000000 | backdrops[b].Colour, top * width, panelHeight * width);
    Draw(panels[b].Title, Margin, top + Margin);
    int y = top + Margin + titleHeight, x = Margin + labelWidth + Gap;
    for (int s = 0; s < scales.Length; s++)
    {
        Draw(panels[b].Scales[s], x + (columnWidth[s] - panels[b].Scales[s].Width) / 2, y);
        x += columnWidth[s] + Gap;
    }
    y += headerHeight;
    for (int l = 0; l < looks.Length; l++)
    {
        Draw(panels[b].Looks[l], Margin, y + (rowHeight[l] - panels[b].Looks[l].Height) / 2);
        x = Margin + labelWidth + Gap;
        for (int s = 0; s < scales.Length; s++)
        {
            int cx = x;
            for (int c = 0; c < codes.Length; c++)
            {
                BubbleImage bubble = bubbles[l, s, c];
                Draw(bubble, cx, y + (rowHeight[l] - bubble.Height) / 2);
                cx += bubble.Width + Gap;
            }
            x += columnWidth[s] + Gap;
        }
        y += rowHeight[l] + Gap;
    }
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
        codes.Select((code, c) => $"{code} {bubbles[0, s, c].Width}x{bubbles[0, s, c].Height}")));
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
