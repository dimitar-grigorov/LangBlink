using System.Text;
using LangBlink.Platform;

namespace LangBlink.Tests;

// The log is one file for the whole process, so these run apart from the tests whose code writes lines.
[CollectionDefinition(nameof(LogTests), DisableParallelization = true)]
public class LogCollection;

[Collection(nameof(LogTests))]
public sealed class LogTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), $"LangBlink.unit-tests.{Environment.ProcessId}.log");
    readonly string file;

    public LogTests()
    {
        Directory.CreateDirectory(folder);
        file = Path.Combine(folder, "test.log");
    }

    public void Dispose()
    {
        Log.Enable(null);
        Directory.Delete(folder, recursive: true);
    }

    string[] Lines() => File.ReadAllText(file, Encoding.UTF8).Split("\r\n");

    [Theory]
    [InlineData(false, null, false, null)]
    [InlineData(false, null, true, "default")]
    [InlineData(true, null, false, "default")]
    [InlineData(true, null, true, "default")]
    [InlineData(true, "asked", false, "asked")]
    [InlineData(true, "asked", true, "asked")]
    public void TheCommandLinesLogWinsOverTheSetting(bool commandLine, string? path, bool setting, string? target) =>
        Assert.Equal(target, Log.Target(commandLine, path, setting, () => "default"));

    [Fact]
    public void TheDefaultLogFileIsNotAskedForWhileTheLogIsOff()
    {
        Assert.Null(Log.Target(false, null, false, () => throw new InvalidOperationException()));
        Assert.Equal("asked", Log.Target(true, "asked", true, () => throw new InvalidOperationException()));
    }

    [Fact]
    public void EachLineGoesAfterTheLocalTimeAndNothingWhileOff()
    {
        Log.Line("before");
        Log.Enable(file);
        Log.Line("first");
        Log.Line("второ");
        Log.Enable(null);
        Log.Line("after");
        string[] lines = Lines();
        Assert.Equal(3, lines.Length);
        Assert.Equal("", lines[2]);
        Assert.Matches(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3} first$", lines[0]);
        Assert.EndsWith(" второ", lines[1]);
    }

    [Fact]
    public void ALongLineIsCut()
    {
        Log.Enable(file);
        Log.Line(new string('я', 2 * Tuning.LogMaxChars));
        string line = Lines()[0];
        Assert.Equal(Tuning.LogMaxChars, line.Length);
        Assert.EndsWith("яяя", line);
    }

    [Fact]
    public void AFullFileMovesToOldAndStartsOver()
    {
        File.WriteAllText(file + ".old", "older");
        File.WriteAllBytes(file, new byte[Tuning.LogMaxBytes + 1]);
        Log.Enable(file);
        Log.Line("fresh");
        Assert.Equal(Tuning.LogMaxBytes + 1, new FileInfo(file + ".old").Length);
        string[] lines = Lines();
        Assert.Equal(2, lines.Length);
        Assert.EndsWith(" fresh", lines[0]);
        // a file at the limit is not full yet
        File.WriteAllBytes(file, new byte[Tuning.LogMaxBytes]);
        Log.Line("appended");
        Assert.Equal(Tuning.LogMaxBytes + 1, new FileInfo(file + ".old").Length);
        Assert.True(new FileInfo(file).Length > Tuning.LogMaxBytes);
    }

    [Fact]
    public void AFileOpenElsewhereCanStillBeWrittenAndRead()
    {
        Log.Enable(file);
        Log.Line("one");
        using (var reader = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            Log.Line("two");
            Assert.Equal(2, new StreamReader(reader).ReadToEnd().Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        }
    }

    // An x64 address.
    static nint At(long address) => (nint)address;

    [Fact]
    public void ACrashLineNamesTheVersionAndTheOffsetsIntoTheExe()
    {
        Assert.Equal("crash in a window procedure, message 0113, version 1.2.3: System.InvalidOperationException: boom;"
            + " at +0x2D4BD +0x2D481 0x7FF6B21D0000",
            Log.CrashText("a window procedure, message 0113", "1.2.3", "System.InvalidOperationException: boom",
                [(At(0x7FF6B21DD4BD), At(0x7FF6B21B0000)), (At(0x7FF6B21DD481), At(0x7FF6B21B0000)),
                    (At(0x7FF6B21D0000), 0)]));
        Assert.EndsWith("boom; at no frames", Log.CrashText("the worker update", "1.2.3", "System.Exception: boom", []));
    }

    [Fact]
    public void ACrashLineOfAThrownExceptionHasItsTypeAndMessage()
    {
        try
        {
            throw new InvalidOperationException("thrown");
        }
        catch (Exception e)
        {
            Assert.StartsWith($"crash in a test, version {BuildInfo.Version}: System.InvalidOperationException: thrown; at ",
                Log.CrashText("a test", e));
        }
    }
}
