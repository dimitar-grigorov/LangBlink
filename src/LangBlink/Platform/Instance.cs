using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

internal enum InstanceCommand : uint { OpenSettings = 1, Exit = 2 }

// One LangBlink per profile and session: the first start owns a named mutex, a later one hands its request to the
// first one's main window and leaves.
internal sealed unsafe class Instance(string appName)
{
    // The main window's class. A later start finds the window by it and by the title, which is the app name.
    public const string WindowClass = "LangBlink.Main";

    // The registered message the main window receives, with the command in wParam.
    public static readonly uint Message = RegisterWindowMessage("LangBlink.Command");

    HANDLE mutex;

    // True when this process is the one; waitMs lets a restarted process wait for its predecessor.
    public bool Claim(uint waitMs = 0)
    {
        mutex = CreateMutex(null, false, @"Local\" + appName);
        WAIT_EVENT wait = mutex.IsNull ? WAIT_EVENT.WAIT_FAILED : WaitForSingleObject(mutex, waitMs);
        return wait is WAIT_EVENT.WAIT_OBJECT_0 or WAIT_EVENT.WAIT_ABANDONED;
    }

    // Asks the running instance to act; false when none runs. With wait, true only once it has exited.
    public bool Signal(InstanceCommand command, bool wait)
    {
        HWND main = FindWindow(WindowClass, appName);
        if (main.IsNull || GetWindowThreadProcessId(main, out uint pid) == 0)
            return false;
        // a process the user started may bring a window forward; the running one may not unless allowed
        AllowSetForegroundWindow(pid);
        HANDLE process = wait ? OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_SYNCHRONIZE, false, pid) : default;
        bool done = PostMessage(main, Message, (nuint)command, default);
        if (wait)
        {
            done = done && !process.IsNull && WaitForSingleObject(process, Tuning.ExitWaitMs) == WAIT_EVENT.WAIT_OBJECT_0;
            if (!process.IsNull)
                CloseHandle(process);
        }
        return done;
    }
}
