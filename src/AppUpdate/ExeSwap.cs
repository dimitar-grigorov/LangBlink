using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using static Windows.Win32.PInvoke;

namespace AppUpdate;

// Puts a verified download in place of the running exe (UPDATE-PROTOCOL.md, "Installing", step 4): a running exe
// cannot be overwritten, but it can be renamed, and its replacement then takes the name.
public static class ExeSwap
{
    // A scanner may hold a new .new open for a moment: the second rename is tried this often, a second in all.
    const int RenameAttempts = 5, RenameWaitMs = 250;

    // Renames exePath to <exe>.old, then <exe>.new to exePath; when the second rename keeps failing, the first is
    // undone. False, with the reason in error, when exePath was not replaced; the error names a .new that could not
    // be deleted either. Sleeps up to a second while another program holds .new.
    public static bool Apply(string exePath, out string? error)
    {
        string fresh = exePath + ".new", old = exePath + ".old";
        error = null;
        if (!MoveFileEx(exePath, old, MOVE_FILE_FLAGS.MOVEFILE_REPLACE_EXISTING))
            error = Win32.Describe("Rename " + exePath + " to .old", Win32.LastError);
        else
        {
            int failure = 0;
            for (int attempt = 1; !MoveFileEx(fresh, exePath, 0); attempt++)
            {
                failure = Win32.LastError;
                // only a file in use is worth the wait; a missing .new stays missing
                if (attempt == RenameAttempts ||
                    failure is not ((int)WIN32_ERROR.ERROR_SHARING_VIOLATION or (int)WIN32_ERROR.ERROR_ACCESS_DENIED))
                    break;
                failure = 0;
                Thread.Sleep(RenameWaitMs);
            }
            if (failure != 0)
            {
                error = Win32.Describe("Rename .new to " + exePath, failure);
                if (!MoveFileEx(old, exePath, 0))
                    error += "; " + Win32.Describe("rename .old back", Win32.LastError);
            }
        }
        if (error is not null && !Remove(fresh, 1))
            error += "; " + Win32.Describe(fresh + " is left", Win32.LastError);
        return error is null;
    }

    // Removes <exe>.old and <exe>.new. The image of an exe that has just exited can stay locked for a moment, so .old
    // is tried for up to 2 s. True when neither is left.
    public static bool Cleanup(string exePath)
    {
        bool old = Remove(exePath + ".old", 10);
        bool fresh = Remove(exePath + ".new", 1);
        return old && fresh;
    }

    static bool Remove(string path, int attempts)
    {
        for (int attempt = 1; ; attempt++)
        {
            if (DeleteFile(path))
                return true;
            if (Win32.LastError is (int)WIN32_ERROR.ERROR_FILE_NOT_FOUND or (int)WIN32_ERROR.ERROR_PATH_NOT_FOUND)
                return true;
            if (attempt == attempts)
                return false;
            Thread.Sleep(200);
        }
    }
}
