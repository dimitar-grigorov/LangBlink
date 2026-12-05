using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

// A release host on 127.0.0.1 (docs/UPDATE-PROTOCOL.md, "Testing a client"): the mode from ?mode=, else the current one
// that GET /mode?mode=... switches; the app and the running version from the client's User-Agent, <app>/<version>.
// Program.cs runs it alone; the client's tests reference this project and run it in-process.
sealed class FakeUpdateServer : IDisposable
{
    // The protocol's table, plus badredirect: a 302 to plain http on another host, which a client must not follow.
    public static readonly string[] Modes =
    [
        "good", "same", "older", "badhash", "badsize", "nohash", "wrongapp", "protocol2", "noasset", "slow", "redirect",
        "ratelimit", "garbage", "badredirect",
        // the network's faults: the manifest's, then the download's
        "noanswer", "reset", "refused", "http500", "http503", "http503retry", "bigmanifest",
        "stall", "resetfile", "short", "long", "trickle",
    ];

    public const int RetryAfterSeconds = 1800;
    // Mode http503retry's wait.
    public const int UnavailableRetrySeconds = 120;
    // Mode bigmanifest's size: one byte over the protocol's 64 KB.
    public const int BigManifestBytes = 64 * 1024 + 1;
    // Mode long's bytes after the Content-Length.
    public const int ExtraBytes = 1000;
    // Mode trickle's part.
    const int TricklePart = 1024;
    // How long a held connection waits for the client to give up: longer than any client deadline.
    const int HoldMs = 15 * 60 * 1000;

    readonly TcpListener listener;
    readonly Thread acceptor;
    readonly TcpListener? tlsListener;
    readonly Thread? tlsAcceptor;
    readonly X509Certificate2? certificate;
    // bound but not listening, so a connection to its port is refused and no other program takes the port meanwhile
    readonly Socket refused;
    readonly byte[] file;
    readonly string fileName, version;
    readonly ManifestAsset asset;
    readonly Action<string>? log;
    readonly ConcurrentQueue<string> requests = new();
    volatile string mode = "good";

    // file is the newer exe, offered as version under fileName; port 0 takes a free one. tlsPort, 0 for a free one,
    // also answers TLS handshakes there with a self-signed certificate that no client trusts.
    public FakeUpdateServer(byte[] file, string fileName, string version, int port = 0, Action<string>? log = null,
        int? tlsPort = null)
    {
        this.file = file;
        this.fileName = fileName;
        this.version = version;
        this.log = log;
        asset = ManifestAsset.ForBytes(file, "exe", "windows", "x64", "");
        refused = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        refused.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        RefusedPort = ((IPEndPoint)refused.LocalEndPoint!).Port;
        listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        acceptor = new Thread(Accept) { IsBackground = true, Name = "fake update server" };
        acceptor.Start();
        if (tlsPort is { } tls)
        {
            certificate = SelfSigned();
            tlsListener = new TcpListener(IPAddress.Loopback, tls);
            tlsListener.Start();
            TlsPort = ((IPEndPoint)tlsListener.LocalEndpoint).Port;
            tlsAcceptor = new Thread(AcceptTls) { IsBackground = true, Name = "fake update server TLS" };
            tlsAcceptor.Start();
        }
    }

    public int Port { get; }

    // 0 without TLS.
    public int TlsPort { get; }

    // Where nothing listens: mode refused redirects there.
    public int RefusedPort { get; }

    public string Mode
    {
        get => mode;
        set => mode = Modes.Contains(value) ? value : throw new ArgumentException("no such mode: " + value);
    }

    // How long the file takes in mode slow.
    public TimeSpan SlowTime { get; set; } = TimeSpan.FromSeconds(5);

    // How long the file takes in mode trickle.
    public TimeSpan TrickleTime { get; set; } = TimeSpan.FromSeconds(3);

    // "GET /update.json?mode=good LangBlink/0.1.0": each request's line and User-Agent, in order.
    public string[] Requests => requests.ToArray();

    public string Url(string pathAndQuery) => "http://127.0.0.1:" + Port + pathAndQuery;

    public string TlsUrl(string pathAndQuery) => "https://127.0.0.1:" + TlsPort + pathAndQuery;

    public string ManifestUrl(string mode) => Url("/update.json?mode=" + mode);

    public void Dispose()
    {
        listener.Stop();
        acceptor.Join();
        tlsListener?.Stop();
        tlsAcceptor?.Join();
        certificate?.Dispose();
        refused.Dispose();
    }

    void Accept()
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = listener.AcceptTcpClient();
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                // Stop ends the wait
                return;
            }
            new Thread(() => Serve(client)) { IsBackground = true, Name = "fake update server request" }.Start();
        }
    }

    void Serve(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = client.SendTimeout = 10_000;
                NetworkStream stream = client.GetStream();
                string[]? head = ReadHead(stream);
                string[]? line = head?[0].Split(' ');
                if (line is not [_, _, _])
                    return;
                string agent = head!.Skip(1).Where(h => h.StartsWith("User-Agent:", StringComparison.OrdinalIgnoreCase))
                    .Select(h => h["User-Agent:".Length..].Trim()).FirstOrDefault() ?? "";
                requests.Enqueue(line[0] + " " + line[1] + " " + agent);
                log?.Invoke(line[0] + " " + line[1] + " " + agent);
                Respond(client.Client, stream, line[0], line[1], agent);
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
            {
                // the client went away, as a cancelled download does, or a mode reset the connection
            }
        }
    }

    // The request line and the headers, up to the empty line; a GET has no body.
    static string[]? ReadHead(NetworkStream stream)
    {
        var head = new byte[8192];
        int length = 0;
        while (length < head.Length)
        {
            int n = stream.Read(head, length, head.Length - length);
            if (n == 0)
                return null;
            length += n;
            int end = head.AsSpan(0, length).IndexOf("\r\n\r\n"u8);
            if (end >= 0)
                return Encoding.ASCII.GetString(head, 0, end).Split("\r\n");
        }
        return null;
    }

    void Respond(Socket socket, NetworkStream stream, string method, string target, string agent)
    {
        int query = target.IndexOf('?');
        string path = query < 0 ? target : target[..query];
        string? asked = query < 0 ? null : target[(query + 1)..].Split('&')
            .Where(p => p.StartsWith("mode=", StringComparison.Ordinal)).Select(p => p["mode=".Length..]).FirstOrDefault();
        if (method != "GET")
        {
            Reply(stream, 405, "text/plain", "GET only\n"u8.ToArray());
            return;
        }
        string m = asked ?? mode;
        if (!Modes.Contains(m))
        {
            Reply(stream, 404, "text/plain", Encoding.UTF8.GetBytes("no such mode: " + m + "\n"));
            return;
        }
        if (path == "/mode")
        {
            mode = m;
            Reply(stream, 200, "text/plain", Encoding.UTF8.GetBytes("mode " + m + "\n"));
            return;
        }
        // where mode redirect sends the client
        bool redirected = path.StartsWith("/redirected/", StringComparison.Ordinal);
        if (redirected)
            path = path["/redirected".Length..];
        if (path == "/update.json")
            Manifest(socket, stream, m, agent, redirected);
        else if (path == "/" + fileName)
            File(socket, stream, m, redirected);
        else if (path == "/release")
            Reply(stream, 200, "text/plain", "The release's page.\n"u8.ToArray());
        else
            Reply(stream, 404, "text/plain", "not found\n"u8.ToArray());
    }

    void Manifest(Socket socket, NetworkStream stream, string m, string agent, bool redirected)
    {
        switch (m)
        {
            case "ratelimit":
                Reply(stream, 429, "application/json", "{\"message\":\"rate limit exceeded\"}"u8.ToArray(),
                    "Retry-After: " + RetryAfterSeconds + "\r\n");
                return;
            case "garbage":
                Reply(stream, 200, "text/html", "<html><body>Sign in to continue</body></html>"u8.ToArray());
                return;
            case "redirect" when !redirected:
                // relative, as a host may send it
                Redirect(stream, "/redirected/update.json?mode=redirect");
                return;
            case "badredirect":
                Redirect(stream, "http://127.0.0.2:" + Port + "/update.json?mode=good");
                return;
            case "noanswer":
                Hold(socket);
                return;
            case "reset":
                Reset(socket);
                return;
            case "refused":
                // from this machine to plain http on this machine, which a client follows
                Redirect(stream, "http://127.0.0.1:" + RefusedPort + "/update.json");
                return;
            case "http500":
                Reply(stream, 500, "text/plain", "Internal Server Error\n"u8.ToArray());
                return;
            case "http503":
                Reply(stream, 503, "text/plain", "Service Unavailable\n"u8.ToArray());
                return;
            case "http503retry":
                Reply(stream, 503, "text/plain", "Service Unavailable\n"u8.ToArray(),
                    "Retry-After: " + UnavailableRetrySeconds + "\r\n");
                return;
        }
        (string app, string running) = Client(agent);
        var manifest = new ManifestWriter
        {
            Protocol = m == "protocol2" ? 2 : 1,
            App = m == "wrongapp" ? "SomeOtherApp" : app,
            Version = m switch { "same" => running, "older" => Older(running), _ => version },
            Published = "2026-12-20T09:30:00Z",
            Page = Url("/release"),
            Notes = "A release of the fake update server in mode " + m + ".",
        };
        manifest.Assets.Add(asset with
        {
            Arch = m == "noasset" ? "arm64" : "x64",
            Url = Url("/" + fileName + "?mode=" + m),
            Size = m == "badsize" ? file.Length + 1 : file.Length,
            Sha256 = m switch { "badhash" => new string('0', 64), "nohash" => null, _ => asset.Sha256 },
        });
        byte[] json = manifest.ToJson();
        if (m == "bigmanifest")
        {
            // a valid manifest, its notes padded to the size; 'x' takes one byte in JSON
            manifest.Notes += new string('x', BigManifestBytes - json.Length);
            json = manifest.ToJson();
        }
        Reply(stream, 200, "application/json", json);
    }

    void File(Socket socket, NetworkStream stream, string m, bool redirected)
    {
        switch (m)
        {
            case "redirect" when !redirected:
                // absolute, as GitHub sends it
                Redirect(stream, Url("/redirected/" + fileName));
                break;
            case "slow":
                Slow(stream);
                break;
            case "trickle":
                Trickle(socket, stream);
                break;
            case "stall":
                Half(stream);
                Hold(socket);
                break;
            case "resetfile":
                Half(stream);
                Reset(socket);
                break;
            case "short":
                // the close that follows ends the body early
                Half(stream);
                break;
            case "long":
                Reply(stream, 200, "application/octet-stream", file);
                stream.Write(new byte[ExtraBytes]);
                break;
            default:
                Reply(stream, 200, "application/octet-stream", file);
                break;
        }
    }

    // The file in 50 parts over SlowTime, without a Content-Length: the body ends when the connection closes.
    void Slow(NetworkStream stream)
    {
        stream.Write(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nConnection: close\r\n\r\n"));
        int part = (file.Length + 49) / 50;
        for (int at = 0; at < file.Length; at += part)
        {
            Thread.Sleep(SlowTime / 50);
            stream.Write(file, at, Math.Min(part, file.Length - at));
        }
    }

    // The file with its Content-Length in 1 KB parts, each at its time within TrickleTime; Sleep's 15 ms steps
    // would add up over a thousand parts, the schedule does not.
    void Trickle(Socket socket, NetworkStream stream)
    {
        socket.NoDelay = true;
        Head(stream, 200, "application/octet-stream", file.Length);
        var clock = Stopwatch.StartNew();
        for (int at = 0; at < file.Length; at += TricklePart)
        {
            TimeSpan due = TrickleTime * ((double)at / file.Length) - clock.Elapsed;
            if (due > TimeSpan.Zero)
                Thread.Sleep(due);
            stream.Write(file, at, Math.Min(TricklePart, file.Length - at));
        }
    }

    // The headers of the whole file and its first half.
    void Half(NetworkStream stream)
    {
        Head(stream, 200, "application/octet-stream", file.Length);
        stream.Write(file, 0, file.Length / 2);
    }

    // Says nothing more until the client gives up, which is what its deadline is for.
    static void Hold(Socket socket)
    {
        socket.ReceiveTimeout = HoldMs;
        var buffer = new byte[256];
        while (socket.Receive(buffer) > 0)
        {
        }
    }

    // A linger of 0 makes the close an RST, as a middlebox that drops the connection sends it.
    static void Reset(Socket socket)
    {
        socket.LingerState = new LingerOption(true, 0);
        socket.Close();
    }

    static void Redirect(NetworkStream stream, string location) =>
        stream.Write(Encoding.ASCII.GetBytes(
            "HTTP/1.1 302 Found\r\nLocation: " + location + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));

    static void Reply(NetworkStream stream, int status, string type, byte[] body, string headers = "")
    {
        Head(stream, status, type, body.Length, headers);
        stream.Write(body);
    }

    static void Head(NetworkStream stream, int status, string type, long length, string headers = "")
    {
        string reason = status switch
        {
            200 => "OK", 404 => "Not Found", 405 => "Method Not Allowed", 429 => "Too Many Requests",
            500 => "Internal Server Error", _ => "Service Unavailable",
        };
        stream.Write(Encoding.ASCII.GetBytes("HTTP/1.1 " + status + " " + reason + "\r\nContent-Type: " + type +
            "\r\nContent-Length: " + length + "\r\n" + headers + "Connection: close\r\n\r\n"));
    }

    void AcceptTls()
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = tlsListener!.AcceptTcpClient();
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }
            using (client)
            {
                try
                {
                    using var stream = new SslStream(client.GetStream());
                    stream.AuthenticateAsServer(certificate!);
                    log?.Invoke("TLS handshake done");
                }
                catch (Exception e) when (e is IOException or AuthenticationException)
                {
                    log?.Invoke("TLS handshake failed, as it should: " + e.Message);
                }
            }
        }
    }

    static X509Certificate2 SelfSigned()
    {
        using RSA key = RSA.Create(2048);
        var request = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        // SChannel takes a key only from a certificate loaded with it
        return X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx), null);
    }

    // The app and its version from "<app>/<version>"; else the file's name and 0.0.0.
    (string App, string Version) Client(string agent)
    {
        string[] parts = agent.Split(' ')[0].Split('/');
        return parts is [{ Length: > 0 } app, { } running] && running.Split('.').Length == 3
            ? (app, running)
            : (Path.GetFileNameWithoutExtension(fileName), "0.0.0");
    }

    // One step below: 0.2.0 gives 0.1.0, 1.0.0 gives 0.0.0; 0.0.0 has nothing below it and stays.
    static string Older(string running)
    {
        int[] parts = running.Split('.').Select(p => int.TryParse(p, out int n) ? n : 0).ToArray();
        int last = Array.FindLastIndex(parts, p => p > 0);
        if (last >= 0)
            parts[last]--;
        return string.Join(".", parts);
    }
}
