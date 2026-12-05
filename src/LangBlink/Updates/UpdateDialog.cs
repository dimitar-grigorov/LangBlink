using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Updates;

// One page of the update dialog: what it says and which buttons it has.
internal sealed class DialogPage
{
    public required string Instruction { get; init; }
    public string Content { get; init; } = "";
    // Behind "See details": an error's detail for the log, in English.
    public string? Details { get; init; }
    // The "What is new" link; the only markup of the dialog.
    public string? Footer { get; init; }
    // Ids and texts, in order; UpdateDialog.IdCancel takes Escape and the close box.
    public (int Id, string Text)[] Buttons { get; init; } = [];
    public int DefaultButton { get; init; }
    public bool Warning { get; init; }
    // A progress bar from 0 to ProgressRange.
    public bool Progress { get; init; }
}

// The update in one task dialog: the question, the download with its progress, an error or an answer. The dialog runs
// its own message loop, so Show never opens it: it posts a message whose handler, Run, does, and the code that called
// Show has finished by then. While it shows, Show navigates it to the next page.
internal sealed unsafe class UpdateDialog
{
    // tools/WinTest presses them with TDM_CLICK_BUTTON.
    public const int IdCancel = 2, IdUpdate = 100, IdNotNow = 101, IdTryAgain = 102, IdOpenPage = 103;
    public const int ProgressRange = 1000;
    // The id the C# compiler gives the ApplicationIcon among the exe's resources, as in Window.
    const ushort AppIconId = 32512;
    // The progress text's buffer, so that the dialog never holds a freed one.
    const int ProgressChars = 128;

    // Where Show posts the message that opens the dialog.
    readonly HWND window;
    readonly uint openMessage;
    // A click on a button: true keeps the dialog open, as for the progress that follows.
    readonly Func<int, bool> pressed;
    readonly Action linked;
    HWND hwnd, owner;
    bool running, closing;
    DialogPage? page;
    // The page the posted message opens; also one that came while a closing dialog was still going.
    DialogPage? waiting;
    // Native copies of the shown page's texts and buttons, which the dialog reads while it shows them.
    readonly List<nint> memory = [];
    char* progressText;
    // What the callback finds this by; a navigated page needs it as much as the first.
    nint self;

    public UpdateDialog(HWND window, uint openMessage, Func<int, bool> pressed, Action linked)
    {
        this.window = window;
        this.openMessage = openMessage;
        this.pressed = pressed;
        this.linked = linked;
    }

    // Also true while its message is on the way, and false once a click ended it, while its window is still going.
    public bool IsOpen => Showing || waiting is not null;

    public DialogPage? Page => Showing ? page : waiting;

    bool Showing => running && !closing;

    public void Show(DialogPage next)
    {
        if (Showing && !hwnd.IsNull)
        {
            List<nint> old = [.. memory];
            memory.Clear();
            TASKDIALOGCONFIG config = Config(next, owner);
            SendMessage(hwnd, (uint)TASKDIALOG_MESSAGES.TDM_NAVIGATE_PAGE, 0, (nint)(&config));
            Free(old);
            return;
        }
        bool posted = waiting is not null;
        waiting = next;
        // a dialog that is still going posts it when it has gone
        if (!posted && !running)
            PostMessage(window, openMessage, 0, 0);
    }

    // The message Show posted. owner: the settings window while it is open, so that the dialog sits on it; otherwise
    // none, which gives the dialog its own taskbar button.
    public void Run(HWND owner)
    {
        if (running || waiting is not DialogPage next)
            return;
        waiting = null;
        running = true;
        closing = false;
        this.owner = owner;
        GCHandle handle = GCHandle.Alloc(this);
        self = GCHandle.ToIntPtr(handle);
        try
        {
            progressText = (char*)NativeMemory.AllocZeroed(ProgressChars, sizeof(char));
            TASKDIALOGCONFIG config = Config(next, owner);
            Log.Line($"update dialog opened{(owner.IsNull ? "" : " over the settings window")}: {next.Instruction}" +
                (DefaultText(next) is string text ? $", default button \"{text}\"" : ""));
            HRESULT result = TaskDialogIndirect(in config, out _, out _, out _);
            if (result.Failed)
                Log.Line($"update dialog not shown, error {result.Value:X8}");
        }
        finally
        {
            handle.Free();
            self = 0;
            Free(memory);
            memory.Clear();
            NativeMemory.Free(progressText);
            progressText = null;
            hwnd = owner = default;
            running = closing = false;
            page = null;
            Log.Line("update dialog closed");
            if (waiting is not null)
                PostMessage(window, openMessage, 0, 0);
        }
    }

    public void Front()
    {
        if (!hwnd.IsNull)
            SetForegroundWindow(hwnd);
    }

    // As a click on Cancel or Close, which ends the dialog; a page on its way does not open.
    public void Close()
    {
        waiting = null;
        if (!hwnd.IsNull && !closing)
            SendMessage(hwnd, (uint)TASKDIALOG_MESSAGES.TDM_CLICK_BUTTON, IdCancel, 0);
    }

    static string? DefaultText(DialogPage page)
    {
        foreach ((int id, string text) in page.Buttons)
            if (id == page.DefaultButton)
                return text.Replace("&", "");
        return null;
    }

    // On the progress page: the bar and the text.
    public void Progress(int position, string text)
    {
        if (hwnd.IsNull || page is not { Progress: true })
            return;
        SendMessage(hwnd, (uint)TASKDIALOG_MESSAGES.TDM_SET_PROGRESS_BAR_POS, (nuint)position, 0);
        SetProgressText(text);
        SendMessage(hwnd, (uint)TASKDIALOG_MESSAGES.TDM_SET_ELEMENT_TEXT, (nuint)TASKDIALOG_ELEMENTS.TDE_CONTENT,
            (nint)progressText);
    }

    void SetProgressText(string text)
    {
        int n = Math.Min(text.Length, ProgressChars - 1);
        text.AsSpan(0, n).CopyTo(new Span<char>(progressText, n));
        progressText[n] = '\0';
    }

    TASKDIALOGCONFIG Config(DialogPage next, HWND owner)
    {
        page = next;
        var config = new TASKDIALOGCONFIG
        {
            cbSize = (uint)sizeof(TASKDIALOGCONFIG),
            hwndParent = owner,
            hInstance = Window.Module,
            dwFlags = TASKDIALOG_FLAGS.TDF_ALLOW_DIALOG_CANCELLATION
                | (next.Footer is null ? 0 : TASKDIALOG_FLAGS.TDF_ENABLE_HYPERLINKS)
                | (owner.IsNull ? 0 : TASKDIALOG_FLAGS.TDF_POSITION_RELATIVE_TO_WINDOW)
                | (next.Progress ? TASKDIALOG_FLAGS.TDF_SHOW_PROGRESS_BAR : 0),
            pszWindowTitle = Text(Strings.Title),
            pszMainInstruction = Text(next.Instruction),
            pszContent = next.Progress ? progressText : Text(next.Content),
            pszExpandedInformation = next.Details is null ? null : Text(next.Details),
            pszFooter = next.Footer is null ? null : Text(next.Footer),
            nDefaultButton = next.DefaultButton,
            pfCallback = &Callback,
            lpCallbackData = self,
        };
        config.Anonymous1.pszMainIcon = next.Warning ? TD_WARNING_ICON : (char*)AppIconId;
        if (next.Progress)
            SetProgressText(next.Content);
        var buttons = (TASKDIALOG_BUTTON*)Alloc(next.Buttons.Length * sizeof(TASKDIALOG_BUTTON));
        for (int i = 0; i < next.Buttons.Length; i++)
            buttons[i] = new TASKDIALOG_BUTTON { nButtonID = next.Buttons[i].Id, pszButtonText = Text(next.Buttons[i].Text) };
        config.pButtons = buttons;
        config.cButtons = (uint)next.Buttons.Length;
        return config;
    }

    char* Text(string text)
    {
        var copy = (char*)Alloc((text.Length + 1) * sizeof(char));
        text.AsSpan().CopyTo(new Span<char>(copy, text.Length));
        copy[text.Length] = '\0';
        return copy;
    }

    void* Alloc(int bytes)
    {
        void* block = NativeMemory.Alloc((nuint)Math.Max(bytes, 1));
        memory.Add((nint)block);
        return block;
    }

    static void Free(List<nint> blocks)
    {
        foreach (nint block in blocks)
            NativeMemory.Free((void*)block);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static HRESULT Callback(HWND hwnd, uint msg, WPARAM wp, LPARAM lp, nint data)
    {
        try
        {
            return ((UpdateDialog)GCHandle.FromIntPtr(data).Target!).OnNotification(hwnd, msg, wp);
        }
        catch (Exception e)
        {
            // as in a window procedure: the runtime would end the process without a word
            string text = Log.CrashText($"the update dialog, notification {msg}", e);
            Log.Crash(text);
            Environment.FailFast(text, e);
            return default;
        }
    }

    HRESULT OnNotification(HWND dialog, uint msg, WPARAM wp)
    {
        switch ((TASKDIALOG_NOTIFICATIONS)msg)
        {
            case TASKDIALOG_NOTIFICATIONS.TDN_CREATED or TASKDIALOG_NOTIFICATIONS.TDN_NAVIGATED:
                hwnd = dialog;
                if (page is { Progress: true })
                    SendMessage(hwnd, (uint)TASKDIALOG_MESSAGES.TDM_SET_PROGRESS_BAR_RANGE, 0, ProgressRange << 16);
                break;
            case TASKDIALOG_NOTIFICATIONS.TDN_DESTROYED:
                hwnd = default;
                break;
            case TASKDIALOG_NOTIFICATIONS.TDN_HYPERLINK_CLICKED:
                // the link's own target is never opened: the controller opens the release's page
                linked();
                break;
            case TASKDIALOG_NOTIFICATIONS.TDN_BUTTON_CLICKED:
                // S_FALSE keeps the dialog open
                if (pressed((int)wp.Value))
                    return new HRESULT(1);
                closing = true;
                break;
        }
        return new HRESULT(0);
    }
}
