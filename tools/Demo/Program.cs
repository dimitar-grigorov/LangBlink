// Usage: dotnet run --project tools/Demo -- <LangBlink.exe> <folder> [hero | live]; icon, hero.gif, settings and tray PNGs.
using System.Diagnostics;
using System.Runtime.InteropServices;
using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Settings;
using LangBlink.Tray;
using Microsoft.Win32;

static partial class Program
{
    const string Profile = "demo";

    static int Main(string[] args)
    {
        if (args.Length is < 2 or > 3 || args.Length == 3 && args[2] is not ("hero" or "live"))
        {
            Console.Error.WriteLine("Demo <LangBlink.exe> <folder> [hero | live]");
            return 2;
        }
        Directory.CreateDirectory(args[1]);
        string part = args.Length == 3 ? args[2] : "";
        if (part != "live")
        {
            Icon(Path.Combine(args[1], "icon.png"));
            Hero(Path.Combine(args[1], "hero.gif"));
        }
        return part == "hero" ? 0 : Live(Path.GetFullPath(args[0]), args[1]);
    }

    // The app icon's 64 px image, which the README shows at 32 px for sharp high-DPI screens; app.ico holds PNGs.
    static void Icon(string file)
    {
        byte[] ico = File.ReadAllBytes(Path.Combine("src", "LangBlink", "Assets", "app.ico"));
        for (int i = 0, count = BitConverter.ToUInt16(ico, 4); i < count; i++)
        {
            int entry = 6 + i * 16;
            if (ico[entry] != 64)
                continue;
            int size = BitConverter.ToInt32(ico, entry + 8), offset = BitConverter.ToInt32(ico, entry + 12);
            File.WriteAllBytes(file, ico[offset..(offset + size)]);
            Console.WriteLine($"{file} 64x64");
            return;
        }
        throw new InvalidOperationException("app.ico has no 64 px image");
    }

    // ---- The hero animation ----

    // Western Europe, then east and north, then Asia, the Middle East and back to the start's language.
    static readonly string[] Tags =
    [
        "en-US", "de-DE", "fr-FR", "it-IT", "es-ES", "pt-PT", "pt-BR", "nl-NL", "pl-PL", "cs-CZ", "hu-HU", "ro-RO", "bg-BG",
        "el-GR", "sv-SE", "nb-NO", "da-DK", "fi-FI", "hr-HR", "uk-UA", "ru-RU", "tr-TR", "ja-JP", "ko-KR", "zh-CN",
        "ar-SA", "he-IL", "en-GB",
    ];

    const int HeroWidth = 640, HeroHeight = 360, TaskbarHeight = 40;
    // 150 %: large enough to read in a README, as a person sees it on a laptop
    const uint HeroDpi = 144;
    // A switch every quarter second, quicker than the bubble's hold, so it stays and changes in place as in the app.
    const int QuickMs = 250, FadeFrameMs = 30;

    static void Hero(string file)
    {
        var settings = new Settings();
        InputLayout[] layouts = [.. Tags.Select(LayoutNames.ForTag)];
        Canvas desktop = Desktop(HeroWidth, HeroHeight, TaskbarHeight);
        // the tray icon at 16 px scaled for 150 %, before the clock
        int side = 24, trayX = HeroWidth - 96, trayY = HeroHeight - TaskbarHeight + (TaskbarHeight - side) / 2;
        var gif = new Gif(HeroWidth, HeroHeight);
        int tray = layouts.Length - 1;

        void Frame(int shown, float alpha, int ms)
        {
            Canvas frame = desktop.Copy();
            using (BubbleImage icon = TrayRenderer.Render(settings.Tray(layouts[tray], layouts, false, false), side)
                ?? throw new InvalidOperationException("tray icon not drawn"))
                frame.Draw(icon, trayX, trayY);
            if (shown >= 0)
            {
                InputLayout layout = layouts[shown];
                BubbleStyle style = settings.Style(windowsLight: false, null, layout.Tag);
                using BubbleImage bubble = BubbleRenderer.Render(settings.Code(layout), settings.Country(layout), style, HeroDpi)
                    ?? throw new InvalidOperationException($"{layout.Tag} not drawn");
                // Placement.Place's center at the style's position on a monitor the size of the picture
                int x = (int)Math.Floor(HeroWidth * style.PositionX / 100.0 - bubble.Width / 2.0 + 0.5);
                int y = (int)Math.Floor(HeroHeight * style.PositionY / 100.0 - bubble.Height / 2.0 + 0.5);
                frame.Draw(bubble, x, y, alpha);
            }
            gif.Add(frame.Pixels, ms);
        }

        // as Bubble.Fade: ease-out over FadeOutMs after the hold, the alpha read at each step
        void Fade(int shown)
        {
            for (int t = FadeFrameMs; t < settings.FadeOutMs; t += FadeFrameMs)
            {
                float p = t / (float)settings.FadeOutMs;
                Frame(shown, 1 - p * (2 - p), FadeFrameMs);
            }
        }

        Frame(-1, 0, 900);
        for (int i = 0; i < 2; i++)
        {
            tray = i;
            Frame(i, 1, settings.DurationMs + FadeFrameMs);
            Fade(i);
            Frame(-1, 0, 900);
        }
        for (int i = 2; i < layouts.Length; i++)
        {
            tray = i;
            Frame(i, 1, i < layouts.Length - 1 ? QuickMs : settings.DurationMs + FadeFrameMs);
        }
        Fade(layouts.Length - 1);
        Frame(-1, 0, 1200);
        long bytes = gif.Save(file);
        Console.WriteLine($"{file} {HeroWidth}x{HeroHeight}, {gif.Frames} frames, {gif.DurationMs / 1000.0:F1} s, {bytes / 1024} KB");
    }

    // A dark wallpaper, a light app window with a few lines of text and a dark taskbar.
    static Canvas Desktop(int width, int height, int taskbar)
    {
        var c = new Canvas(width, height);
        c.Wallpaper(0x24456B, 0x101C2C, 0x5C86B0);
        // the window: title bar, then the page with gray lines standing for text
        float left = 70, top = 36, w = width - 140, h = height - taskbar - 62;
        c.Shadow(left, top + 4, w, h, 8, 18, 0.45f);
        c.RoundRect(left, top, w, h, 8, 0xFFFFFF);
        c.RoundRect(left, top, w, 32, 8, 0xEEEEEE);
        c.RoundRect(left, top + 24, w, 8, 0, 0xEEEEEE);
        c.RoundRect(left + 14, top + 12, 90, 8, 4, 0xA8A8A8);
        for (int b = 0; b < 3; b++)
            c.RoundRect(left + w - 92 + b * 30, top + 15, 10, 2, 1, 0x707070);
        int[] lines = [72, 88, 64, 0, 80, 92, 58, 0, 84, 70];
        for (int i = 0; i < lines.Length; i++)
            if (lines[i] > 0)
                c.RoundRect(left + 28, top + 56 + i * 18, (w - 56) * lines[i] / 100f, 7, 3.5f, 0xDADADA);
        // the taskbar: a few app tiles in the middle, the clock at the right
        c.RoundRect(0, height - taskbar, width, taskbar, 0, 0x1C1C1C, 0.96f);
        c.RoundRect(0, height - taskbar, width, 1, 0, 0x2E2E2E);
        uint[] tiles = [0x3A7BD5, 0xE8A33D, 0x4CAF7A, 0x8E6BD8];
        for (int i = 0; i < tiles.Length; i++)
            c.RoundRect(width / 2f - 70 + i * 36, height - taskbar + 8, 24, 24, 5, tiles[i], 0.9f);
        c.RoundRect(width - 60, height - taskbar + 12, 40, 6, 3, 0xD0D0D0);
        c.RoundRect(width - 64, height - taskbar + 23, 48, 6, 3, 0x9A9A9A);
        return c;
    }

    // ---- The live windows ----

    const uint WM_CANCELMODE = 0x001F, WM_CONTEXTMENU = 0x007B, WM_APP_TRAY = 0x8001;

    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindow(string cls, string title);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint hwnd, uint msg, nuint wp, nint lp);

    static int Live(string exe, string folder)
    {
        string key = @"Software\LangBlink." + Profile, temp = Path.Combine(Path.GetTempPath(), "LangBlink-demo");
        Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
        // no update check from this run
        using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(key))
            settings.SetValue("UpdateCheckDays", 0, RegistryValueKind.DWord);
        if (Driver("idle", "10") != 0)
            return 1;
        int result = 1;
        try
        {
            // one scripted switch to English, whatever this machine's layout; it also keeps the welcome away
            Start(exe, $"--profile {Profile} --simulate en-US,de-DE --count 1");
            Directory.CreateDirectory(temp);
            for (int i = 0; i < 100 && FindWindow("LangBlink.Main", "LangBlink." + Profile) == 0; i++)
                Thread.Sleep(100);
            nint main = FindWindow("LangBlink.Main", "LangBlink." + Profile);
            if (main == 0)
                throw new InvalidOperationException("the demo copy did not start");

            Start(exe, $"--profile {Profile} --settings");
            Check(Driver("wait", "LangBlink.Settings"));
            // tab index (Schema.Tabs order) and file; Appearance is settings.png for the README
            foreach ((string tab, string name) in new[] { ("1", "settings"), ("3", "settings-app"), ("0", "settings-indicator"), ("2", "settings-languages") })
            {
                Check(Driver("set", "LangBlink.Settings", "100", tab));
                // WM_CHANGEUISTATE hiding the focus rectangle and the underlines, which a tab set by message can show
                Check(Driver("send", "LangBlink.Settings", "0x0127", "0x30001"));
                Thread.Sleep(500);
                Check(Driver("shot", "LangBlink.Settings", Path.Combine(folder, name + ".png")));
            }
            Check(Driver("close", "LangBlink.Settings"));

            // the tray icon's right click as Explorer reports it (NOTIFYICON_VERSION_4); the menu opens at the point
            PostMessage(main, WM_APP_TRAY, 400u << 16 | 400u, (nint)WM_CONTEXTMENU);
            Check(Driver("wait", "#32768", "5"));
            Thread.Sleep(300);
            string menu = Path.Combine(temp, "menu.png");
            Check(Driver("shot", "#32768", menu));
            PostMessage(main, WM_CANCELMODE, 0, 0);
            Tray(Canvas.LoadPng(menu), Path.Combine(folder, "tray.png"));
            result = 0;
        }
        catch (InvalidOperationException e)
        {
            Console.Error.WriteLine(e.Message);
        }
        finally
        {
            Start(exe, $"--profile {Profile} --exit", wait: true);
            Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
        return result;
    }

    static int Driver(params string[] args) => WindowDriver.Run(args is ["idle", ..] ? args : ["--profile", Profile, .. args]);

    static void Check(int exit)
    {
        if (exit != 0)
            throw new InvalidOperationException("a step on the demo copy failed");
    }

    // Through the shell, so the copy inherits none of the build's handles.
    static void Start(string exe, string arguments, bool wait = false)
    {
        using Process process = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = true })!;
        if (wait)
            process.WaitForExit(10_000);
    }

    // ---- The tray corner ----

    static void Tray(Canvas menu, string file)
    {
        // narrow enough to stand beside the settings window in the README
        const int Taskbar = 48, Side = 16, Width = 300;
        int height = menu.Height + Taskbar + 40;
        var c = new Canvas(Width, height);
        c.Wallpaper(0x24456B, 0x101C2C, 0x5C86B0);
        c.RoundRect(0, height - Taskbar, Width, Taskbar, 0, 0x1C1C1C, 0.96f);
        c.RoundRect(0, height - Taskbar, Width, 1, 0, 0x2E2E2E);
        // LangBlink's icon under the hover of the right click, then the clock
        int iconX = Width - 104, iconY = height - Taskbar + (Taskbar - Side) / 2;
        c.RoundRect(iconX - 8, iconY - 8, Side + 16, Side + 16, 4, 0x3A3A3A);
        var settings = new Settings();
        InputLayout[] layouts = [LayoutNames.ForTag("en-US"), LayoutNames.ForTag("de-DE")];
        using (BubbleImage icon = TrayRenderer.Render(settings.Tray(layouts[0], layouts, false, false), Side)
            ?? throw new InvalidOperationException("tray icon not drawn"))
            c.Draw(icon, iconX, iconY);
        c.RoundRect(Width - 64, height - Taskbar + 15, 40, 6, 3, 0xD0D0D0);
        c.RoundRect(Width - 68, height - Taskbar + 27, 48, 6, 3, 0x9A9A9A);
        // the menu opens above the icon; PrintWindow gives square corners where Windows 11 rounds them
        int menuX = Math.Max(8, iconX + Side / 2 - menu.Width + 24), menuY = height - Taskbar - 12 - menu.Height;
        c.Shadow(menuX, menuY + 2, menu.Width, menu.Height, 8, 12, 0.4f);
        c.Draw(menu, menuX, menuY, radius: 8);
        c.SavePng(file);
        Console.WriteLine($"{file} {Width}x{height}");
    }
}
