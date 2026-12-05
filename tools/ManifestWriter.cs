using System.Buffers;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;

// update.json as docs/UPDATE-PROTOCOL.md, "The manifest", describes it. tools/manifest.cs writes a release's with it,
// tools/FakeUpdateServer.cs also broken ones; the test project compiles this file too.
sealed class ManifestWriter
{
    public const string Usage = "usage: dotnet run --file tools/manifest.cs -- --out <update.json> --app <id> --version <x.y.z>" +
        " [--published <yyyy-MM-ddTHH:mm:ssZ>] [--page <url>] [--notes <text>] --asset <kind> <os> <arch> <file> <url> ...";

    static readonly string[] Kinds = ["exe", "setup", "archive"], Systems = ["windows"], Architectures = ["x64", "arm64", "x86"];

    public int Protocol { get; set; } = 1;
    public required string App { get; set; }
    public required string Version { get; set; }
    public string? Published { get; set; }
    public string? Page { get; set; }
    public string? Notes { get; set; }
    public List<ManifestAsset> Assets { get; } = [];

    // tools/manifest.cs's arguments; null, with the reason in error, when they do not describe a release.
    public static ManifestWriter? FromArgs(string[] args, out string? output, out string? error)
    {
        output = error = null;
        string? app = null, version = null, published = null, page = null, notes = null;
        var assets = new List<ManifestAsset>();
        for (int i = 0; i < args.Length; i++)
        {
            int left = args.Length - i - 1;
            switch (args[i])
            {
                case "--out" when left >= 1: output = args[++i]; break;
                case "--app" when left >= 1: app = args[++i]; break;
                case "--version" when left >= 1: version = args[++i]; break;
                case "--published" when left >= 1: published = args[++i]; break;
                case "--page" when left >= 1: page = args[++i]; break;
                case "--notes" when left >= 1: notes = args[++i]; break;
                case "--asset" when left >= 5:
                    string kind = args[++i], os = args[++i], arch = args[++i], file = args[++i], url = args[++i];
                    if (!Kinds.Contains(kind) || !Systems.Contains(os) || !Architectures.Contains(arch))
                    {
                        error = $"--asset {kind} {os} {arch}: the protocol knows {string.Join("/", Kinds)}, " +
                            $"{string.Join("/", Systems)} and {string.Join("/", Architectures)}";
                        return null;
                    }
                    if (!File.Exists(file))
                    {
                        error = "no such file: " + file;
                        return null;
                    }
                    assets.Add(ManifestAsset.ForFile(file, kind, os, arch, url));
                    break;
                default:
                    error = "unknown or incomplete argument: " + args[i];
                    return null;
            }
        }
        if (output is null || app is null || version is null)
        {
            error = "--out, --app and --version are required";
            return null;
        }
        var manifest = new ManifestWriter { App = app, Version = version, Published = published, Page = page, Notes = notes };
        manifest.Assets.AddRange(assets);
        return manifest;
    }

    // UTF-8, indented like the protocol's example, with LF line ends; text other than JSON's own syntax unescaped.
    public byte[] ToJson()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var options = new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (var json = new Utf8JsonWriter(buffer, options))
        {
            json.WriteStartObject();
            json.WriteNumber("protocol", Protocol);
            json.WriteString("app", App);
            json.WriteString("version", Version);
            if (Published is not null)
                json.WriteString("published", Published);
            if (Page is not null)
                json.WriteString("page", Page);
            if (Notes is not null)
                json.WriteString("notes", Notes);
            json.WriteStartArray("assets");
            foreach (ManifestAsset a in Assets)
            {
                json.WriteStartObject();
                json.WriteString("kind", a.Kind);
                json.WriteString("os", a.Os);
                json.WriteString("arch", a.Arch);
                json.WriteString("url", a.Url);
                json.WriteNumber("size", a.Size);
                if (a.Sha256 is not null)
                    json.WriteString("sha256", a.Sha256);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        buffer.Write("\n"u8);
        return buffer.WrittenSpan.ToArray();
    }
}

// One file of a release. A null Sha256 leaves the field out, as the fake server's mode nohash needs.
sealed record ManifestAsset(string Kind, string Os, string Arch, string Url, long Size, string? Sha256)
{
    public static ManifestAsset ForFile(string path, string kind, string os, string arch, string url)
    {
        using FileStream file = File.OpenRead(path);
        return new(kind, os, arch, url, file.Length, Convert.ToHexStringLower(SHA256.HashData(file)));
    }

    public static ManifestAsset ForBytes(byte[] data, string kind, string os, string arch, string url) =>
        new(kind, os, arch, url, data.Length, Convert.ToHexStringLower(SHA256.HashData(data)));
}
