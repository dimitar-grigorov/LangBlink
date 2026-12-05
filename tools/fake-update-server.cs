#!/usr/bin/env dotnet
#:include FakeUpdateServer.cs
#:include ManifestWriter.cs
// Serves a newer exe as a release on 127.0.0.1, for testing an app's update by hand:
//   dotnet run --file tools/fake-update-server.cs -- <newer exe> [port] [--tls]
// then point the app at http://127.0.0.1:8765/update.json?mode=good. The modes are in docs/UPDATE-PROTOCOL.md.
// --tls also answers TLS handshakes on the next port with a self-signed certificate made at start, which no client
// trusts: the client's TLS stack loads as against a real host, and the request fails, which is all it is for.
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

bool tls = args.Contains("--tls");
string[] rest = args.Where(a => a != "--tls").ToArray();
if (rest.Length is < 1 or > 2 || !File.Exists(rest[0]) || (rest.Length == 2 && !ushort.TryParse(rest[1], out _)))
{
    Console.Error.WriteLine("usage: dotnet run --file tools/fake-update-server.cs -- <newer exe> [port] [--tls]");
    return 2;
}
int port = rest.Length == 2 ? ushort.Parse(rest[1]) : 8765;
// the exe's version resource; a file without one is offered as 99.0.0
FileVersionInfo info = FileVersionInfo.GetVersionInfo(rest[0]);
string version = info.FileMajorPart + info.FileMinorPart + info.FileBuildPart == 0
    ? "99.0.0"
    : $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}";

using var server = new FakeUpdateServer(File.ReadAllBytes(rest[0]), Path.GetFileName(rest[0]), version, port, Console.WriteLine);
Console.WriteLine($"Serving {rest[0]} as version {version} at {server.ManifestUrl("good")}");
Console.WriteLine($"Modes: {string.Join(", ", FakeUpdateServer.Modes)}. Switch with {server.Url("/mode?mode=slow")}.");
if (tls)
{
    var listener = new TcpListener(IPAddress.Loopback, port + 1);
    listener.Start();
    using RSA key = RSA.Create(2048);
    var request = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    using X509Certificate2 made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
    // SChannel takes a key only from a certificate loaded with it
    X509Certificate2 certificate = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx), null);
    new Thread(() =>
    {
        while (true)
        {
            using TcpClient client = listener.AcceptTcpClient();
            try
            {
                using var stream = new SslStream(client.GetStream());
                stream.AuthenticateAsServer(certificate);
                Console.WriteLine("TLS handshake done");
            }
            catch (Exception e) when (e is IOException or AuthenticationException)
            {
                Console.WriteLine($"TLS handshake failed, as it should: {e.Message}");
            }
        }
    }) { IsBackground = true }.Start();
    Console.WriteLine($"TLS with a self-signed certificate at https://127.0.0.1:{port + 1}/update.json");
}
Console.WriteLine("Ctrl+C stops.");
using var stop = new ManualResetEventSlim();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Set();
};
stop.Wait();
return 0;
