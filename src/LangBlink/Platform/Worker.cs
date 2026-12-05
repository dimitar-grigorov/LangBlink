using Windows.Win32.Foundation;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// One blocking job on a plain thread of its own, gone when it ends; a posted message tells the window, so the UI reads the result.
internal static class Worker
{
    // False when no thread could be made.
    public static bool Start(string name, Action job, HWND window, uint doneMessage)
    {
        var thread = new Thread(() =>
        {
            try
            {
                job();
            }
            catch (Exception e)
            {
                Log.FailFast($"the worker {name}", e);
            }
            // fails only when the window is gone, as at exit, and then nobody waits
            PostMessage(window, doneMessage, default, default);
        }, Tuning.WorkerStackBytes) { IsBackground = true, Name = name };
        try
        {
            thread.Start();
            return true;
        }
        catch (OutOfMemoryException)
        {
            return false;
        }
    }
}
