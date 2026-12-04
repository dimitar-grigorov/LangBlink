using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlinkProto;

// The centred bubble: GDI into a premultiplied 32-bpp DIB, shown with UpdateLayeredWindow.
static unsafe class Bubble
{
    const uint VisibleMs = 800, FadeMs = 150, FadeStepMs = 15;
    const float PointSize = 18, PaddingX = 14, PaddingY = 6, Radius = 14, Position = 0.70f, Opacity = 0.85f;
    const byte Grey = 30;

    static HWND window, timerOwner;
    static nuint hideTimer, fadeTimer;
    static ulong fadeStart;

    public static void Create(HWND owner, nuint hideTimerId, nuint fadeTimerId, ushort windowClass)
    {
        timerOwner = owner;
        hideTimer = hideTimerId;
        fadeTimer = fadeTimerId;
        window = CreateWindowEx(
            WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW
                | WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
            (char*)windowClass, null, WINDOW_STYLE.WS_POPUP, 0, 0, 0, 0, default, default, default, null);
    }

    // Draws and shows the bubble; dumpPath, when set, gets the composed pixels as a 32-bpp BMP.
    public static void Show(string text, string? dumpPath = null)
    {
        KillTimer(timerOwner, hideTimer);
        KillTimer(timerOwner, fadeTimer);

        HMONITOR monitor = MonitorFromWindow(GetForegroundWindow(), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
        MONITORINFO mi = new() { cbSize = (uint)sizeof(MONITORINFO) };
        GetMonitorInfo(monitor, ref mi);
        if (GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _).Failed)
            dpi = 96;
        float scale = dpi / 96f;

        HDC dc = CreateCompatibleDC(default);
        HFONT font = CreateFont(-(int)MathF.Round(PointSize * dpi / 72), 0, 0, 0, 700, 0, 0, 0,
            FONT_CHARSET.DEFAULT_CHARSET, FONT_OUTPUT_PRECISION.OUT_TT_PRECIS, FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS,
            FONT_QUALITY.ANTIALIASED_QUALITY, 0, "Segoe UI");
        HGDIOBJ oldFont = SelectObject(dc, font);
        fixed (char* p = text)
        {
            SIZE extent;
            GetTextExtentPoint32W(dc, p, text.Length, &extent);
            int padX = (int)MathF.Round(PaddingX * scale), padY = (int)MathF.Round(PaddingY * scale);
            int w = extent.cx + 2 * padX, h = extent.cy + 2 * padY;

            BITMAPINFO bi = default;
            bi.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
            bi.bmiHeader.biWidth = w;
            bi.bmiHeader.biHeight = -h;  // top-down
            bi.bmiHeader.biPlanes = 1;
            bi.bmiHeader.biBitCount = 32;
            void* bits;
            HBITMAP bitmap = CreateDIBSection(dc, &bi, DIB_USAGE.DIB_RGB_COLORS, &bits, default, 0);
            HGDIOBJ oldBitmap = SelectObject(dc, bitmap);

            // white on the zeroed (black) DIB: the grey level of each pixel is the text's coverage
            SetTextColor(dc, new COLORREF(0x00FFFFFF));
            SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
            RECT r = new() { left = padX, top = padY, right = w - padX, bottom = h - padY };
            DrawText(dc, p, text.Length, &r, DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_NOPREFIX | DRAW_TEXT_FORMAT.DT_NOCLIP);
            GdiFlush();
            Compose((uint*)bits, w, h, MathF.Min(Radius * scale, h / 2f));
            if (dumpPath != null)
                Files.WriteBmp(dumpPath, (byte*)bits, w, h);

            RECT m = mi.rcMonitor;
            var pos = new System.Drawing.Point(m.left + (m.right - m.left - w) / 2,
                m.top + (int)((m.bottom - m.top) * Position) - h / 2);
            var size = new SIZE(w, h);
            var src = new System.Drawing.Point(0, 0);
            var blend = new BLENDFUNCTION { BlendOp = 0 /* AC_SRC_OVER */, SourceConstantAlpha = 255, AlphaFormat = 1 /* AC_SRC_ALPHA */ };
            SetWindowPos(window, HWND.HWND_TOPMOST, 0, 0, 0, 0,
                SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
            UpdateLayeredWindow(window, default, &pos, &size, dc, &src, new COLORREF(0), &blend, UPDATE_LAYERED_WINDOW_FLAGS.ULW_ALPHA);
            ShowWindow(window, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);

            // the window keeps its own copy of the pixels, so nothing of ours stays allocated while it shows
            SelectObject(dc, oldBitmap);
            DeleteObject(bitmap);
        }
        SelectObject(dc, oldFont);
        DeleteObject(font);
        DeleteDC(dc);
        SetTimer(timerOwner, hideTimer, VisibleMs, null);
    }

    public static void OnTimer(nuint id)
    {
        if (id == hideTimer)
        {
            KillTimer(timerOwner, hideTimer);
            fadeStart = GetTickCount64();
            SetTimer(timerOwner, fadeTimer, FadeStepMs, null);
            return;
        }
        // a timer, not a DWM animation: animations are off over RDP
        float t = (GetTickCount64() - fadeStart) / (float)FadeMs;
        if (t >= 1)
        {
            KillTimer(timerOwner, fadeTimer);
            ShowWindow(window, SHOW_WINDOW_CMD.SW_HIDE);
            return;
        }
        var blend = new BLENDFUNCTION { SourceConstantAlpha = (byte)(255 * (1 - t * (2 - t))), AlphaFormat = 1 };
        UpdateLayeredWindow(window, default, null, null, default, null, new COLORREF(0), &blend, UPDATE_LAYERED_WINDOW_FLAGS.ULW_ALPHA);
    }

    // Text coverage over the rounded rectangle, written back as premultiplied BGRA.
    static void Compose(uint* px, int w, int h, float radius)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                uint p = px[y * w + x];
                float text = ((p >> 8) & 0xFF) / 255f;
                float bg = Opacity * Coverage(x + 0.5f, y + 0.5f, w, h, radius) * (1 - text);
                uint a = (uint)((text + bg) * 255 + 0.5f);
                uint c = (uint)(text * 255 + bg * Grey + 0.5f);
                px[y * w + x] = a << 24 | c << 16 | c << 8 | c;
            }
    }

    // Area of the pixel inside the rounded rectangle, approximated by the distance from its centre to the edge.
    static float Coverage(float x, float y, int w, int h, float r)
    {
        float dx = MathF.Max(MathF.Max(r - x, x - (w - r)), 0);
        float dy = MathF.Max(MathF.Max(r - y, y - (h - r)), 0);
        return Math.Clamp(r - MathF.Sqrt(dx * dx + dy * dy) + 0.5f, 0, 1);
    }
}
