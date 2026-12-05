using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

internal enum InstanceCommand : uint { OpenSettings = 1, Exit = 2, CheckForUpdates = 3 }

// What a later start does about the first one's main window: send to it, look again after a pause, or leave.
internal enum SignalStep { Send, Wait, GiveUp }

// One LangBlink per profile and session: the first start owns a named mutex, a later one hands its request to the
// first one's main window and leaves.
internal sealed unsafe class Instance(string appName)
{
    // The main window's class. A later start finds the window by it and by the title, which is the app name.
    public const string WindowClass = "LangBlink.Main";

    // The registered message the main window receives, with the command in wParam.
    public static readonly uint Message = RegisterWindowMessage("LangBlink.Command");

    HANDLE mutex;

    string MutexName => @"Local\" + appName;

    // True when this process is the one; waitMs lets a restarted process wait for its predecessor.
    public bool Claim(uint waitMs = 0)
    {
        // owned from its creation, so that a later start never finds the mutex of a running instance free
        mutex = CreateMutex(null, true, MutexName);
        if (mutex.IsNull)
            return false;
        if ((WIN32_ERROR)Marshal.GetLastPInvokeError() != WIN32_ERROR.ERROR_ALREADY_EXISTS)
            return true;
        return WaitForSingleObject(mutex, waitMs) is WAIT_EVENT.WAIT_OBJECT_0 or WAIT_EVENT.WAIT_ABANDONED;
    }

    // The first instance holds the mutex before its window exists, so a start right after it waits for the window.
    internal static SignalStep Next(bool windowFound, bool firstGone, uint waitedMs) =>
        windowFound ? SignalStep.Send
        : firstGone || waitedMs >= Tuning.StartWaitMs ? SignalStep.GiveUp
        : SignalStep.Wait;

    // Asks the running instance to act; false when none runs. With wait, true only once it has exited.
    public bool Signal(InstanceCommand command, bool wait)
    {
        HWND main = FindMain();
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

    // A command to this process's own main window, for a part that does not know App: the settings window's buttons.
    public static bool PostOwn(InstanceCommand command)
    {
        uint self = GetCurrentProcessId();
        // every profile's main window has the class; only this process's is ours
        for (HWND main = default; !(main = FindWindowEx(default, main, WindowClass, null)).IsNull;)
            if (GetWindowThreadProcessId(main, out uint pid) != 0 && pid == self)
                return PostMessage(main, Message, (nuint)command, default);
        return false;
    }

    // The running instance's main window, waited for while that instance is still starting; null when none runs.
    HWND FindMain()
    {
        // --exit never claimed, so it opens the mutex; none means no instance
        HANDLE first = mutex.IsNull
            ? OpenMutex(SYNCHRONIZATION_ACCESS_RIGHTS.SYNCHRONIZATION_SYNCHRONIZE | SYNCHRONIZATION_ACCESS_RIGHTS.MUTEX_MODIFY_STATE, false, MutexName)
            : mutex;
        for (uint waited = 0; ; waited += Tuning.StartPollMs)
        {
            HWND main = FindWindow(WindowClass, appName);
            // the wait on the mutex is the pause between two looks; getting it means the first instance is gone
            bool gone = main.IsNull && (first.IsNull || WaitForSingleObject(first, Tuning.StartPollMs) != WAIT_EVENT.WAIT_TIMEOUT);
            SignalStep step = Next(!main.IsNull, gone, waited);
            if (step == SignalStep.Wait)
                continue;
            if (gone && !first.IsNull)
                ReleaseMutex(first);
            if (first != mutex && !first.IsNull)
                CloseHandle(first);
            return step == SignalStep.Send ? main : default;
        }
    }
}
