namespace AppUpdate.Tests;

// Open loopback only when a test needs the real transport.
public sealed class ServerFixture : IDisposable
{
    // big enough for mode slow to send it in 50 parts
    public static readonly byte[] NewExe = Bytes(200_000, 11);

    readonly Lazy<FakeUpdateServer> server = new(() => Start());

    internal FakeUpdateServer Server => server.Value;

    internal static FakeUpdateServer Start(bool tls = false) =>
        new(NewExe, "LangBlink.exe", "0.2.0", tlsPort: tls ? 0 : null);

    public void Dispose()
    {
        if (server.IsValueCreated)
            server.Value.Dispose();
    }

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

    public void AssertInstalled(byte[] expected)
    {
        Assert.Equal(expected, File.ReadAllBytes(Exe));
        Assert.Equal(OldExe, File.ReadAllBytes(Old));
        Assert.False(File.Exists(New));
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

// The real transport with a shorter deadline than the client asks for, so a fault that runs into it ends in seconds.
sealed class Deadline(IUpdateTransport transport, TimeSpan most) : IUpdateTransport
{
    public TransferResult Get(string url, long maxBytes, TimeSpan limit, BodySink sink, CancelFlag? cancel = null,
        Action<long>? progress = null) =>
        transport.Get(url, maxBytes, limit < most ? limit : most, sink, cancel, progress);
}
