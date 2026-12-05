using System.Drawing;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Indicator;

// One monitor's bubble: layered, topmost, never active, and clicks pass through it. Its timers belong to Bubble.
internal sealed unsafe class BubbleWindow(Action<nuint> timer) : Window
{
    const string ClassName = BuildInfo.Name + ".Bubble";

    public bool Create()
    {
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

    // False with the error from UpdateLayeredWindow still to be read.
    public bool Put(BubbleImage image, Point at)
    {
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
            return false;
        ShowWindow(Hwnd, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
        return true;
    }

    public void Fade(byte alpha)
    {
        var blend = new BLENDFUNCTION
        {
            BlendOp = (byte)AC_SRC_OVER, SourceConstantAlpha = alpha, AlphaFormat = (byte)AC_SRC_ALPHA,
        };
        UpdateLayeredWindow(Hwnd, default, null, null, default, null, new COLORREF(0), &blend,
            UPDATE_LAYERED_WINDOW_FLAGS.ULW_ALPHA);
    }

    public void Hide() => ShowWindow(Hwnd, SHOW_WINDOW_CMD.SW_HIDE);

    protected override LRESULT OnMessage(uint msg, WPARAM wp, LPARAM lp)
    {
        if (msg == WM_TIMER)
        {
            timer(wp.Value);
            return default;
        }
        return DefWindowProc(Hwnd, msg, wp, lp);
    }
}
