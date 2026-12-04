namespace AppUpdate.Tests;

// tools/FakeUpdateServer.cs on a free port, one per test class, offering NewExe as LangBlink.exe 0.2.0.
public sealed class ServerFixture : IDisposable
{
    // big enough for mode slow to send it in 50 parts
    public static readonly byte[] NewExe = Bytes(200_000, 11);

    internal FakeUpdateServer Server { get; } = new(NewExe, "LangBlink.exe", "0.2.0");

    public void Dispose() => Server.Dispose();

    static byte[] Bytes(int length, int seed)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }
}

// A temporary folder with the installed LangBlink.exe that an update replaces; deleted afterwards.
sealed class ExeFolder : IDisposable
{
    public static readonly byte[] OldExe = "the exe of version 0.1.0"u8.ToArray();

    public ExeFolder()
    {
        Path = Directory.CreateTempSubdirectory("AppUpdate.Tests-").FullName;
        Exe = System.IO.Path.Combine(Path, "LangBlink.exe");
        File.WriteAllBytes(Exe, OldExe);
    }

    public string Path { get; }
    public string Exe { get; }
    public string New => Exe + ".new";
    public string Old => Exe + ".old";

    // The exe as installed, and neither a download nor a swap left anything beside it.
    public void AssertUnchanged()
    {
        Assert.Equal(OldExe, File.ReadAllBytes(Exe));
        Assert.False(File.Exists(New) || Directory.Exists(New));
        Assert.False(File.Exists(Old));
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}

// A transport that answers every request with one body and notes what was asked.
sealed class FixedTransport(byte[] body) : IUpdateTransport
{
    public List<string> Urls { get; } = [];

    public TransferResult Get(string url, long maxBytes, TimeSpan limit, BodySink sink, CancelFlag? cancel = null,
        Action<long>? progress = null)
    {
        Urls.Add(url);
        return sink(body) ? TransferResult.Done : TransferResult.Failed(UpdateError.WriteFailed);
    }
}
