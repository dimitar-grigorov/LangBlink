using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// A window whose messages reach OnMessage. The procedure is one static UnmanagedCallersOnly function, so no delegate
// is marshalled; the object reaches it as a GC handle through CreateWindowEx, kept in GWLP_USERDATA until WM_NCDESTROY.
internal abstract unsafe class Window
{
    // The exe's module, for classes and resources.
    public static readonly HINSTANCE Module = (HINSTANCE)GetModuleHandle(default(PCWSTR)).Value;

    GCHandle self;

    public HWND Hwnd { get; private set; }

    // The id the C# compiler gives the ApplicationIcon among the exe's resources.
    const ushort AppIconId = 32512;

    // The exe's icon at a size, for the caller to destroy; null when the exe has none.
    public static HICON AppIcon(int size) =>
        (HICON)LoadImage(Module, (char*)AppIconId, GDI_IMAGE_TYPE.IMAGE_ICON, size, size, IMAGE_FLAGS.LR_DEFAULTCOLOR).Value;

    // Registers a class of this process whose windows dispatch to their Window object. A window the user sees
    // needs the cursor and the background; registering a class again fails harmlessly.
    protected static bool Register(string className, HCURSOR cursor = default, HBRUSH background = default)
    {
        fixed (char* name = className)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &Procedure,
                hInstance = Module,
                hCursor = cursor,
                hbrBackground = background,
                lpszClassName = name,
            };
            return RegisterClassEx(in wc) != 0;
        }
    }

    protected bool Create(string className, string title, WINDOW_STYLE style, WINDOW_EX_STYLE exStyle)
    {
        self = GCHandle.Alloc(this);
        HWND hwnd = CreateWindowEx(exStyle, className, title, style, 0, 0, 0, 0, default, default, Module,
            (void*)GCHandle.ToIntPtr(self));
        // a failure after WM_NCCREATE has freed the handle already, in WM_NCDESTROY
        if (hwnd.IsNull && self.IsAllocated)
            self.Free();
        return !hwnd.IsNull;
    }

    protected abstract LRESULT OnMessage(uint msg, WPARAM wp, LPARAM lp);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static LRESULT Procedure(HWND hwnd, uint msg, WPARAM wp, LPARAM lp)
    {
        try
        {
            return Dispatch(hwnd, msg, wp, lp);
        }
        catch (Exception e)
        {
            // the runtime would end the process here without a word: the exe has no stack trace data
            string text = $"crash in a window procedure, message {msg:X4}: {e.GetType()}: {e.Message}";
            Log.Crash(text);
            Environment.FailFast(text, e);
            return default;
        }
    }

    static LRESULT Dispatch(HWND hwnd, uint msg, WPARAM wp, LPARAM lp)
    {
        if (msg == WM_NCCREATE)
            SetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWLP_USERDATA, (nint)((CREATESTRUCTW*)lp.Value)->lpCreateParams);
        nint data = GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWLP_USERDATA);
        // messages before WM_NCCREATE, such as WM_GETMINMAXINFO, have no object yet
        if (data == 0)
            return DefWindowProc(hwnd, msg, wp, lp);
        var window = (Window)GCHandle.FromIntPtr(data).Target!;
        if (msg == WM_NCCREATE)
            window.Hwnd = hwnd;
        LRESULT result = window.OnMessage(msg, wp, lp);
        if (msg == WM_NCDESTROY)
        {
            SetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWLP_USERDATA, 0);
            window.Hwnd = default;
            window.self.Free();
        }
        return result;
    }
}
