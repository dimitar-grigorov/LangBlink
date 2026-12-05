using System.Drawing;
using System.Runtime.InteropServices;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using static Windows.Win32.PInvoke;

namespace LangBlink.Indicator;

// The bubble on one monitor or on several, a window on each, drawn once per DPI. The first window carries the timers,
// so every window holds and fades as one.
internal sealed unsafe class Bubble(string? dumpFolder)
{
    const nuint TimerHold = 1, TimerFade = 2;
    // Beside the settings window, where the preview stays until it is hidden.
    const int BesideGap = 12;

    // The first one always exists; the others are made for a show on more monitors and go with the next show on fewer.
    readonly List<BubbleWindow> windows = [];
    int shown;
    uint fadeOutMs;
    ulong fadeStart;
    int drawn;

    HWND Timers => windows[0].Hwnd;

    public bool Create()
    {
        if (dumpFolder is not null)
            CreateDirectory(dumpFolder, null);
        return Add();
    }

    bool Add()
    {
        var window = new BubbleWindow(OnTimer);
        if (!window.Create())
            return false;
        windows.Add(window);
        return true;
    }

    public void Close()
    {
        foreach (BubbleWindow window in windows)
            window.Close();
        windows.Clear();
    }

    // A bubble on screen is held from the start again; beside: a window to stay next to until Hide, without a fade.
    public void Show(string code, string variant, string country, BubbleStyle style, Anchor[] anchors,
        RECT? beside = null)
    {
        if (windows.Count == 0)
            return;
        KillTimer(Timers, TimerHold);
        KillTimer(Timers, TimerFade);
        // drawn at the first monitor of each DPI, the others take that one's
        var images = new BubbleImage?[anchors.Length];
        int count = 0;
        for (int i = 0; i < anchors.Length; i++)
        {
            Anchor anchor = anchors[i];
            int first = 0;
            while (anchors[first].Dpi != anchor.Dpi)
                first++;
            if (first == i)
                images[i] = Render(code, variant, country, style, anchor.Dpi);
            if (images[first] is not BubbleImage image)
                continue;
            if (count == windows.Count && !Add())
            {
                Log.Line($"bubble {code} not shown on a monitor: no window, error {Marshal.GetLastPInvokeError()}");
                break;
            }
            Point at = beside is RECT window
                ? Placement.Beside(window, anchor.Monitor, image.Width, image.Height, Dpi.Scale(BesideGap, anchor.Dpi))
                : Placement.Place(anchor, image.Width, image.Height, style.PositionX, style.PositionY);
            if (!windows[count].Put(image, at))
            {
                Log.Line($"bubble {code} not shown, error {Marshal.GetLastPInvokeError()}");
                continue;
            }
            count++;
            Log.Line($"bubble {code} at {at.X},{at.Y}, {image.Width}x{image.Height}, {anchor.Dpi} dpi" +
                (beside is null ? "" : ", kept beside the settings window"));
        }
        foreach (BubbleImage? image in images)
            image?.Dispose();
        Keep(count);
        if (count == 0)
        {
            Hide();
            return;
        }
        fadeOutMs = style.FadeOutMs;
        if (beside is null)
            SetTimer(Timers, TimerHold, style.DurationMs, null);
    }

    BubbleImage? Render(string code, string variant, string country, BubbleStyle style, uint dpi)
    {
        BubbleImage? image = BubbleRenderer.Render(code, country, style, dpi, variant);
        if (image is null)
        {
            Log.Line($"bubble {code} not drawn at {dpi} dpi: GDI is out of resources");
            return null;
        }
        drawn++;
        if (dumpFolder is not null)
            Dump(image, variant.Length > 0 ? code + "-" + variant : code);
        return image;
    }

    // The windows from count on are hidden, and all but the first released.
    void Keep(int count)
    {
        for (int i = windows.Count - 1; i >= count; i--)
            if (i == 0)
                windows[0].Hide();
            else
            {
                windows[i].Close();
                windows.RemoveAt(i);
            }
        shown = count;
    }

    // A monitor went away or came: a bubble may stand where no monitor is now, and the extra windows wait for nothing.
    public void Release()
    {
        Hide();
        Keep(0);
    }

    void OnTimer(nuint timer)
    {
        if (timer == TimerHold)
        {
            KillTimer(Timers, TimerHold);
            if (fadeOutMs == 0)
            {
                Hide();
            }
            else
            {
                fadeStart = GetTickCount64();
                SetTimer(Timers, TimerFade, Tuning.FadeStepMs, null);
            }
        }
        else if (timer == TimerFade)
            Fade();
    }

    // A timer, not a DWM animation: animations are off over remote desktop.
    void Fade()
    {
        float t = (GetTickCount64() - fadeStart) / (float)fadeOutMs;
        if (t >= 1)
        {
            Hide();
            return;
        }
        // ease-out, as GNOME's EASE_OUT_QUAD: most of the fade happens early
        byte alpha = (byte)(255 * (1 - t * (2 - t)));
        for (int i = 0; i < shown; i++)
            windows[i].Fade(alpha);
    }

    public void Hide()
    {
        if (windows.Count == 0)
            return;
        KillTimer(Timers, TimerHold);
        KillTimer(Timers, TimerFade);
        foreach (BubbleWindow window in windows)
            window.Hide();
        shown = 0;
        Log.Line("bubble hidden");
    }

    // The pixels as they go to the window: premultiplied, with their alpha.
    void Dump(BubbleImage image, string code)
    {
        string file = $@"{dumpFolder}\bubble-{drawn:D3}-{code}.bmp";
        if (!Bmp.Write(file, image.Span, image.Width, image.Height, alpha: true))
            Log.Line($"bubble not written to {file}, error {Marshal.GetLastPInvokeError()}");
    }
}
