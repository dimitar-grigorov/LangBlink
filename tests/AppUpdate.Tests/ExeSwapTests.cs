namespace AppUpdate.Tests;

// UPDATE-PROTOCOL.md, "Installing", step 4, and the cleanup at the next start, on files in a temporary folder.
public sealed class ExeSwapTests : IDisposable
{
    static readonly byte[] NewExe = "the exe of version 0.2.0"u8.ToArray();
    readonly ExeFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void MovesTheDownloadInAndKeepsTheOldExe()
    {
        File.WriteAllBytes(folder.New, NewExe);
        Assert.True(ExeSwap.Apply(folder.Exe, out string? error), error);
        Assert.Null(error);
        Assert.Equal(NewExe, File.ReadAllBytes(folder.Exe));
        Assert.Equal(ExeFolder.OldExe, File.ReadAllBytes(folder.Old));
        Assert.False(File.Exists(folder.New));
    }

    [Fact]
    public void ReplacesAnOldExeLeftFromBefore()
    {
        File.WriteAllBytes(folder.Old, "the exe of version 0.0.1"u8.ToArray());
        File.WriteAllBytes(folder.New, NewExe);
        Assert.True(ExeSwap.Apply(folder.Exe, out string? error), error);
        Assert.Equal(NewExe, File.ReadAllBytes(folder.Exe));
        Assert.Equal(ExeFolder.OldExe, File.ReadAllBytes(folder.Old));
    }

    [Fact]
    public void PutsTheExeBackWhenTheDownloadCannotTakeItsName()
    {
        Assert.False(ExeSwap.Apply(folder.Exe, out string? error));
        Assert.StartsWith("Rename .new to ", error);
        folder.AssertUnchanged();
    }

    [Fact]
    public void ChangesNothingWhenTheExeCannotBeRenamed()
    {
        File.WriteAllBytes(folder.New, NewExe);
        // open without FILE_SHARE_DELETE, which a rename needs
        using (File.Open(folder.Exe, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(ExeSwap.Apply(folder.Exe, out string? error));
            Assert.StartsWith("Rename " + folder.Exe + " to .old: ", error);
        }
        folder.AssertUnchanged();
    }

    [Fact]
    public void CleanupRemovesWhatAnUpdateLeft()
    {
        File.WriteAllBytes(folder.Old, ExeFolder.OldExe);
        File.WriteAllBytes(folder.New, NewExe);
        Assert.True(ExeSwap.Cleanup(folder.Exe));
        Assert.False(File.Exists(folder.Old));
        Assert.False(File.Exists(folder.New));
        Assert.Equal(ExeFolder.OldExe, File.ReadAllBytes(folder.Exe));
        // nothing left is no failure
        Assert.True(ExeSwap.Cleanup(folder.Exe));
    }

    [Fact]
    public void CleanupWaitsForAnOldExeThatIsReleasedSoon()
    {
        File.WriteAllBytes(folder.Old, ExeFolder.OldExe);
        FileStream open = File.Open(folder.Old, FileMode.Open, FileAccess.Read, FileShare.Read);
        // as the image of an exe that has just exited
        var release = new Thread(() =>
        {
            Thread.Sleep(500);
            open.Dispose();
        });
        release.Start();
        Assert.True(ExeSwap.Cleanup(folder.Exe));
        release.Join();
        Assert.False(File.Exists(folder.Old));
    }

    [Fact]
    public void CleanupReportsAnOldExeStillInUse()
    {
        File.WriteAllBytes(folder.Old, ExeFolder.OldExe);
        using (File.Open(folder.Old, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.False(ExeSwap.Cleanup(folder.Exe));
        Assert.True(File.Exists(folder.Old));
    }

    // A scanner opens a new file for a moment, without sharing it for a rename.
    [Fact]
    public void WaitsForADownloadThatIsReleasedSoon()
    {
        File.WriteAllBytes(folder.New, NewExe);
        FileStream open = File.Open(folder.New, FileMode.Open, FileAccess.Read, FileShare.Read);
        var release = new Thread(() =>
        {
            Thread.Sleep(400);
            open.Dispose();
        });
        release.Start();
        Assert.True(ExeSwap.Apply(folder.Exe, out string? error), error);
        release.Join();
        Assert.Equal(NewExe, File.ReadAllBytes(folder.Exe));
        Assert.Equal(ExeFolder.OldExe, File.ReadAllBytes(folder.Old));
        Assert.False(File.Exists(folder.New));
    }

    [Fact]
    public void PutsTheExeBackAndNamesADownloadThatStaysInUse()
    {
        File.WriteAllBytes(folder.New, NewExe);
        using (File.Open(folder.New, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(ExeSwap.Apply(folder.Exe, out string? error));
            Assert.StartsWith("Rename .new to ", error);
            Assert.Contains("; " + folder.New + " is left: ", error);
        }
        Assert.Equal(ExeFolder.OldExe, File.ReadAllBytes(folder.Exe));
        Assert.False(File.Exists(folder.Old));
        Assert.True(File.Exists(folder.New));
    }
}
