using System.Text;

namespace AppUpdate.Tests;

// The release's manifest writer: what it writes is a manifest the client reads, with each file's size and SHA-256.
public sealed class ManifestWriterTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("AppUpdate.Tests-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    string Write(string name, byte[] content)
    {
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    [Fact]
    public void WritesAManifestTheClientReads()
    {
        string x64 = Write("LangBlink.exe", "abc"u8.ToArray()), arm64 = Write("LangBlink-arm64.exe", "x"u8.ToArray());
        const string notes = "Знамена до кода на езика, \"в кавички\"\nи на нов ред.";
        ManifestWriter? writer = ManifestWriter.FromArgs(
        [
            "--out", "update.json", "--app", "LangBlink", "--version", "0.2.0", "--published", "2026-12-20T09:30:00Z",
            "--page", Manifests.Page, "--notes", notes,
            "--asset", "exe", "windows", "x64", x64, "https://example.com/v0.2.0/LangBlink.exe",
            "--asset", "exe", "windows", "arm64", arm64, "https://example.com/v0.2.0/LangBlink-arm64.exe",
        ], out string? output, out string? error);
        Assert.True(writer is not null, error);
        Assert.Equal("update.json", output);

        byte[] json = writer.ToJson();
        UpdateManifest? manifest = UpdateManifest.Parse(json, "LangBlink", out UpdateError parseError, out string? detail);
        Assert.True(manifest is not null, parseError + ": " + detail);
        Assert.Equal((1, new AppVersion(0, 2, 0)), (manifest.Protocol, manifest.Version));
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 9, 30, 0, TimeSpan.Zero), manifest.Published);
        Assert.Equal((Manifests.Page, notes), (manifest.Page, manifest.Notes));
        UpdateAsset first = manifest.Find("exe", "windows", "x64")!;
        Assert.Equal("https://example.com/v0.2.0/LangBlink.exe", first.Url);
        // FIPS 180-2's example, the SHA-256 of "abc"
        Assert.Equal((3L, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"), (first.Size, first.Sha256));
        UpdateAsset second = manifest.Find("exe", "windows", "arm64")!;
        Assert.Equal((1L, "2d711642b726b04401627ca9fbac32f5c8530fb1903cc4db02258717921a4881"), (second.Size, second.Sha256));

        string text = Encoding.UTF8.GetString(json);
        // the notes as written, not as \u escapes; LF line ends and a last one
        Assert.Contains("Знамена", text);
        Assert.DoesNotContain("\r", text);
        Assert.EndsWith("}\n", text);
    }

    [Theory]
    [InlineData("--app LangBlink --version 0.2.0", "--out, --app and --version are required")]
    [InlineData("--out update.json --app LangBlink", "--out, --app and --version are required")]
    [InlineData("--out update.json --app LangBlink --version 0.2.0 --channel beta", "unknown or incomplete argument: --channel")]
    [InlineData("--out update.json --app LangBlink --version", "unknown or incomplete argument: --version")]
    [InlineData("--out update.json --app LangBlink --version 0.2.0 --asset exe windows x64 {exe}",
        "unknown or incomplete argument: --asset")]
    [InlineData("--out update.json --app LangBlink --version 0.2.0 --asset exe windows x86_64 {exe} https://example.com/f.exe",
        "--asset exe windows x86_64: the protocol knows")]
    [InlineData("--out update.json --app LangBlink --version 0.2.0 --asset msi windows x64 {exe} https://example.com/f.exe",
        "--asset msi windows x64: the protocol knows")]
    [InlineData("--out update.json --app LangBlink --version 0.2.0 --asset exe windows x64 {missing} https://example.com/f.exe",
        "no such file: ")]
    public void RefusesArgumentsThatDescribeNoRelease(string args, string error)
    {
        string exe = Write("LangBlink.exe", "abc"u8.ToArray()), missing = Path.Combine(folder, "missing.exe");
        string[] list = args.Split(' ').Select(a => a switch { "{exe}" => exe, "{missing}" => missing, _ => a }).ToArray();
        Assert.Null(ManifestWriter.FromArgs(list, out _, out string? actual));
        Assert.StartsWith(error, actual);
    }
}
