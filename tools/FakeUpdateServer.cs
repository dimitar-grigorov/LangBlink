using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

// A release host on 127.0.0.1 (docs/UPDATE-PROTOCOL.md, "Testing a client"): the mode from ?mode=, else the current one
// that GET /mode?mode=... switches; the app and the running version from the client's User-Agent, <app>/<version>.
// tools/fake-update-server.cs runs it alone; the test project compiles this file and runs it in-process.
sealed class FakeUpdateServer : IDisposable
{
    // The protocol's table, plus badredirect: a 302 to plain http on another host, which a client must not follow.
    public static readonly string[] Modes =
    [
        "good", "same", "older", "badhash", "badsize", "nohash", "wrongapp", "protocol2", "noasset", "slow", "redirect",
        "ratelimit", "garbage", "badredirect",
    ];

    public const int RetryAfterSeconds = 1800;

    readonly TcpListener listener;
    readonly Thread acceptor;
    readonly byte[] file;
    readonly string fileName, version;
    readonly ManifestAsset asset;
    readonly Action<string>? log;
    readonly ConcurrentQueue<string> requests = new();
    volatile string mode = "good";

    // file is the newer exe, offered as version under fileName; port 0 takes a free one.
    public FakeUpdateServer(byte[] file, string fileName, string version, int port = 0, Action<string>? log = null)
    {
        this.file = file;
        this.fileName = fileName;
        this.version = version;
        this.log = log;
        asset = ManifestAsset.ForBytes(file, "exe", "windows", "x64", "");
        listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        acceptor = new Thread(Accept) { IsBackground = true, Name = "fake update server" };
        acceptor.Start();
    }

    public int Port { get; }

    public string Mode
    {
        get => mode;
        set => mode = Modes.Contains(value) ? value : throw new ArgumentException("no such mode: " + value);
    }

    // How long the file takes in mode slow.
    public TimeSpan SlowTime { get; set; } = TimeSpan.FromSeconds(5);

    // "GET /update.json?mode=good LangBlink/0.1.0": each request's line and User-Agent, in order.
    public string[] Requests => requests.ToArray();

    public string Url(string pathAndQuery) => "http://127.0.0.1:" + Port + pathAndQuery;

    public string ManifestUrl(string mode) => Url("/update.json?mode=" + mode);

    public void Dispose()
    {
        listener.Stop();
        acceptor.Join();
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
                Respond(stream, line[0], line[1], agent);
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                // the client went away, as a cancelled download does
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

    void Respond(NetworkStream stream, string method, string target, string agent)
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
            Manifest(stream, m, agent, redirected);
        else if (path == "/" + fileName)
            File(stream, m, redirected);
        else if (path == "/release")
            Reply(stream, 200, "text/plain", "The release's page.\n"u8.ToArray());
        else
            Reply(stream, 404, "text/plain", "not found\n"u8.ToArray());
    }

    void Manifest(NetworkStream stream, string m, string agent, bool redirected)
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
        Reply(stream, 200, "application/json", manifest.ToJson());
    }

    void File(NetworkStream stream, string m, bool redirected)
    {
        if (m == "redirect" && !redirected)
            // absolute, as GitHub sends it
            Redirect(stream, Url("/redirected/" + fileName));
        else if (m == "slow")
            Slow(stream);
        else
            Reply(stream, 200, "application/octet-stream", file);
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

    static void Redirect(NetworkStream stream, string location) =>
        stream.Write(Encoding.ASCII.GetBytes(
            "HTTP/1.1 302 Found\r\nLocation: " + location + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));

    static void Reply(NetworkStream stream, int status, string type, byte[] body, string headers = "")
    {
        string reason = status switch { 200 => "OK", 404 => "Not Found", 405 => "Method Not Allowed", _ => "Too Many Requests" };
        stream.Write(Encoding.ASCII.GetBytes("HTTP/1.1 " + status + " " + reason + "\r\nContent-Type: " + type +
            "\r\nContent-Length: " + body.Length + "\r\n" + headers + "Connection: close\r\n\r\n"));
        stream.Write(body);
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
