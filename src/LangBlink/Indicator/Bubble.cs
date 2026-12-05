using System.Drawing;
using System.Runtime.InteropServices;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Indicator;

// Layered, topmost, never active, and clicks pass through it; its own timers hold it and fade it out.
internal sealed unsafe class Bubble(string? dumpFolder) : Window
{
    const string ClassName = "LangBlink.Bubble";
    const nuint TimerHold = 1, TimerFade = 2;

    uint fadeOutMs;
    ulong fadeStart;
    int drawn;

    public bool Create()
    {
        if (dumpFolder is not null)
            CreateDirectory(dumpFolder, null);
        Register(ClassName);
        return Create(ClassName, "", WINDOW_STYLE.WS_POPUP,
            WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW
                | WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_NOACTIVATE);
    }

    public void Close()
    {
        if (!Hwnd.IsNull)
            DestroyWindow(Hwnd);
    }

    // Beside the settings window, where the preview stays until it is hidden.
    const int BesideGap = 12;

    // A bubble still on screen is drawn again and held from the start. beside: a window to stay next to, without the
    // hold and the fade, until Hide.
    public void Show(string code, string country, BubbleStyle style, Anchor anchor, RECT? beside = null)
    {
        KillTimer(Hwnd, TimerHold);
        KillTimer(Hwnd, TimerFade);
        using BubbleImage? image = BubbleRenderer.Render(code, country, style, anchor.Dpi);
        if (image is null)
        {
            Log.Line($"bubble {code} not drawn: GDI is out of resources");
            Hide();
            return;
        }
        Point at = beside is RECT window
            ? Placement.Beside(window, anchor.Monitor, image.Width, image.Height, Dpi.Scale(BesideGap, anchor.Dpi))
            : Placement.Place(anchor, image.Width, image.Height, style.PositionX, style.PositionY);
        var size = new SIZE(image.Width, image.Height);
        var origin = new Point(0, 0);
        var blend = new BLENDFUNCTION
        {
            BlendOp = (byte)AC_SRC_OVER, SourceConstantAlpha = 255, AlphaFormat = (byte)AC_SRC_ALPHA,
        };
        // back above windows made topmost after the bubble
        SetWindowPos(Hwnd, HWND.HWND_TOPMOST, 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        // the window keeps a copy of the pixels, so nothing of ours stays allocated while the bubble shows
        if (!UpdateLayeredWindow(Hwnd, default, &at, &size, image.Dc, &origin, new COLORREF(0), &blend,
                UPDATE_LAYERED_WINDOW_FLAGS.ULW_ALPHA))
        {
            Log.Line($"bubble {code} not shown, error {Marshal.GetLastPInvokeError()}");
            Hide();
            return;
        }
        ShowWindow(Hwnd, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
        fadeOutMs = style.FadeOutMs;
        if (beside is null)
            SetTimer(Hwnd, TimerHold, style.DurationMs, null);
        drawn++;
        Log.Line($"bubble {code} at {at.X},{at.Y}, {image.Width}x{image.Height}, {anchor.Dpi} dpi" +
            (beside is null ? "" : ", kept beside the settings window"));
        if (dumpFolder is not null)
            Dump(image, code);
    }

    protected override LRESULT OnMessage(uint msg, WPARAM wp, LPARAM lp)
    {
        if (msg == WM_TIMER && wp.Value == TimerHold)
        {
            KillTimer(Hwnd, TimerHold);
            if (fadeOutMs == 0)
            {
                Hide();
            }
            else
            {
                fadeStart = GetTickCount64();
                SetTimer(Hwnd, TimerFade, Tuning.FadeStepMs, null);
            }
            return default;
        }
        if (msg == WM_TIMER && wp.Value == TimerFade)
        {
            Fade();
            return default;
        }
        return DefWindowProc(Hwnd, msg, wp, lp);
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
        var blend = new BLENDFUNCTION
        {
            BlendOp = (byte)AC_SRC_OVER, SourceConstantAlpha = (byte)(255 * (1 - t * (2 - t))),
            AlphaFormat = (byte)AC_SRC_ALPHA,
        };
        UpdateLayeredWindow(Hwnd, default, null, null, default, null, new COLORREF(0), &blend,
            UPDATE_LAYERED_WINDOW_FLAGS.ULW_ALPHA);
    }

    public void Hide()
    {
        KillTimer(Hwnd, TimerHold);
        KillTimer(Hwnd, TimerFade);
        ShowWindow(Hwnd, SHOW_WINDOW_CMD.SW_HIDE);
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
