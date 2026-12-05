using Windows.Win32.Foundation;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// One blocking job on a thread of its own, as an update check: a plain thread, no pool, gone when the job ends. It
// tells the window by a posted message, so its result is read on the UI thread.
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
                // the runtime would end the process here without a word, as in a window procedure
                string text = $"crash in the worker {name}: {e.GetType()}: {e.Message}";
                Log.Crash(text);
                Environment.FailFast(text, e);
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
