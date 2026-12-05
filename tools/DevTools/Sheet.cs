// Renders the bubble or the tray icon for visual review, on a light and a dark backdrop. Latin American Spanish is in
// it for a locale with a region, not a country, so no flag.
// Usage, from the repository root: dotnet run --project tools/DevTools -- sheet [languages | layouts | tray] [<file>]
//   (none)     each layout in each look, per scale
//   languages  each language's color in each use, per theme
//   layouts    two layouts of one language with their short texts beside one layout and English, per look and scale
//   tray       each tray style for BG and EN at 16, 20, 24 and 32 px, as they are and enlarged, on a light and a dark
//              taskbar
//   <file>     .png is written as PNG, any other as BMP; bin\sheet-bubble.bmp, bin\sheet-languages.png,
//              bin\sheet-layouts.png or bin\sheet-tray.png by default
using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Platform;
using LangBlink.Settings;
using LangBlink.Tray;
using static Windows.Win32.PInvoke;

static class Sheet
{
    public static int Run(string[] args)
    {
        const int Gap = 16, Margin = 24;
        bool languages = args.Length > 0 && args[0] == "languages", tray = args.Length > 0 && args[0] == "tray";
        bool variants = args.Length > 0 && args[0] == "layouts";
        string[] rest = languages || tray || variants ? args[1..] : args;
        string output = rest.Length > 0 ? rest[0]
            : Path.Combine("bin", languages ? "sheet-languages.png" : tray ? "sheet-tray.png"
                : variants ? "sheet-layouts.png" : "sheet-bubble.bmp");
        // the labels' ink is the text color of the theme that shows on that backdrop
        (string Name, uint Color, int Ink)[] backdrops =
            [("On white", 0xFFFFFF, ThemeChoice.Light), ("On #202020", 0x202020, ThemeChoice.Dark)];

        var made = new List<BubbleImage>();
        BubbleImage Render(string code, string country, BubbleStyle style, uint dpi, string variant = "")
        {
            BubbleImage image = BubbleRenderer.Render(code, country, style, dpi, variant)
                ?? throw new InvalidOperationException($"{code} not drawn");
            made.Add(image);
            return image;
        }

        // Labels are bubbles too: no background, small text in the backdrop's ink.
        BubbleImage Label(string text, int ink) => Render(text, "", new Settings
        {
            Theme = ink, Opacity = 0, TextSize = 10, Content = ContentChoice.CodeOnly, LanguageColor = LanguageColorChoice.None,
        }.Style(windowsLight: false), 96);

        // Each pixel as a square of scale by scale.
        BubbleImage Enlarge(BubbleImage image, int scale)
        {
            BubbleImage large = BubbleImage.Create(CreateCompatibleDC(default), image.Width * scale, image.Height * scale)
                ?? throw new InvalidOperationException("not enlarged");
            unsafe
            {
                for (int y = 0; y < large.Height; y++)
                    for (int x = 0; x < large.Width; x++)
                        large.Pixels[y * large.Width + x] = image[x / scale, y / scale];
            }
            made.Add(large);
            return large;
        }

        // Each panel: a title, its rows' labels down, its columns' labels across (none for the default sheet), the bubbles.
        var panels = new List<(uint Backdrop, BubbleImage Title, BubbleImage[] Rows, BubbleImage[] Columns, BubbleImage[,] Cells)>();
        void Panel(int backdrop, string title, string[] rows, string[] columns, BubbleImage[,] cells)
        {
            int ink = backdrops[backdrop].Ink;
            panels.Add((backdrops[backdrop].Color, Label(title, ink), [.. rows.Select(r => Label(r, ink))],
                [.. columns.Select(c => Label(c, ink))], cells));
        }

        if (tray)
        {
            InputLayout[] layouts =
            [
                new(0x04020402, "BG", "BG", "bg-BG", "Bulgarian (Bulgaria)", "Bulgarian"),
                new(0x04090409, "EN", "US", "en-US", "English (United States)", "US"),
            ];
            (string Name, int Style)[] styles =
                [("Flag", TrayChoice.Flag), ("Code on language color", TrayChoice.CodeOnColor), ("Code only", TrayChoice.Code)];
            // enlarged to about 128 px
            int[] sides = [16, 20, 24, 32];
            string[] columns = [.. sides.Select(s => $"{s} px"), .. sides.Select(s => $"x{128 / s}")];
            for (int b = 0; b < backdrops.Length; b++)
            {
                bool light = backdrops[b].Ink == ThemeChoice.Light;
                var cells = new BubbleImage[styles.Length * layouts.Length, columns.Length];
                for (int r = 0; r < cells.GetLength(0); r++)
                {
                    TrayLook look = new Settings { TrayStyle = styles[r / layouts.Length].Style }
                        .Tray(layouts[r % layouts.Length], layouts, light, windowsLight: false);
                    for (int c = 0; c < sides.Length; c++)
                    {
                        BubbleImage icon = TrayRenderer.Render(look, sides[c]) ?? throw new InvalidOperationException("not drawn");
                        made.Add(icon);
                        cells[r, c] = icon;
                        cells[r, sides.Length + c] = Enlarge(icon, 128 / sides[c]);
                    }
                }
                Panel(b, $"{(light ? "Light" : "Dark")} taskbar",
                    [.. styles.SelectMany(s => layouts.Select(l => $"{s.Name}, {l.Code}"))], columns, cells);
            }
        }
        else if (variants)
        {
            // as Settings.Variant gives them; a language's own text keeps the short text after it
            (string Name, string Code, string Country, string Tag, string Variant)[] layouts =
            [
                ("BG pho", "BG", "BG", "bg-BG", "pho"), ("BG typ", "BG", "BG", "bg-BG", "typ"), ("one layout", "BG", "BG", "bg-BG", ""),
                ("EN", "EN", "US", "en-US", ""), ("own text", "БГ", "BG", "bg-BG", "pho"),
            ];
            (uint Dpi, string Name)[] scales = [(96, "100 %"), (144, "150 %"), (192, "200 %")];
            (string Name, Settings Settings)[] looks =
            [
                ("Dark, flag and code", new()),
                ("Dark, code only", new() { Content = ContentChoice.CodeOnly }),
                ("Dark, flag only", new() { Content = ContentChoice.FlagOnly }),
                ("Light, flag and code", new() { Theme = ThemeChoice.Light }),
                ("Light, code only", new() { Theme = ThemeChoice.Light, Content = ContentChoice.CodeOnly }),
                ("Side bar", new() { LanguageColor = LanguageColorChoice.Bar }),
                ("Padding 2", new() { Padding = 2 }),
                ("Padding 12", new() { Padding = 12 }),
            ];
            for (int b = 0; b < backdrops.Length; b++)
                foreach ((uint dpi, string name) in scales)
                {
                    var cells = new BubbleImage[looks.Length, layouts.Length];
                    for (int l = 0; l < looks.Length; l++)
                        for (int c = 0; c < layouts.Length; c++)
                            cells[l, c] = Render(layouts[c].Code, layouts[c].Country,
                                looks[l].Settings.Style(windowsLight: false, null, layouts[c].Tag), dpi, layouts[c].Variant);
                    Panel(b, $"{backdrops[b].Name}, {name}", [.. looks.Select(l => l.Name)], [.. layouts.Select(l => l.Name)],
                        cells);
                }
        }
        else if (languages)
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
                ("none", LanguageColorChoice.None), ("bar", LanguageColorChoice.Bar), ("tint", LanguageColorChoice.Tint),
                ("border", LanguageColorChoice.Border),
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
                            Theme = themes[c / uses.Length].Theme, LanguageColor = uses[c % uses.Length].Use,
                            BackgroundColor = 0x12355B,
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
            BubbleStyle Style(Settings settings, ContrastColors? contrast = null) => settings.Style(windowsLight: false, contrast);
            (string Name, BubbleStyle Style)[] looks =
            [
                ("Flag and code", Style(new())),
                ("Code only", Style(new() { Content = ContentChoice.CodeOnly })),
                ("Flag only", Style(new() { Content = ContentChoice.FlagOnly })),
                ("Light, 85 %", Style(new() { Theme = ThemeChoice.Light })),
                ("Dark, 25 %", Style(new() { Opacity = 25 })),
                ("Light, 25 %", Style(new() { Theme = ThemeChoice.Light, Opacity = 25 })),
                // white on black, as a dark contrast theme gives them
                ("High contrast", Style(new(), new ContrastColors(0x000000, 0xFFFFFF))),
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
            ? WritePng(output, Png.Encode(sheet, width, height))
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

        // Premultiplied over opaque: the image's color plus what its alpha leaves of the sheet.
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

        static bool WritePng(string path, byte[] png)
        {
            try
            {
                File.WriteAllBytes(path, png);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }
    }
}
