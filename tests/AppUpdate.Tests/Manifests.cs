using System.Text;
using System.Text.Json.Nodes;

namespace AppUpdate.Tests;

// The example of UPDATE-PROTOCOL.md with whole digests; a test changes one thing in it at a time.
static class Manifests
{
    public const string Example = """
        {
          "protocol": 1,
          "app": "LangBlink",
          "version": "0.2.0",
          "published": "2026-12-20T09:30:00Z",
          "page": "https://github.com/dimitar-grigorov/LangBlink/releases/tag/v0.2.0",
          "notes": "Flags next to the language code.",
          "assets": [
            {
              "kind": "exe",
              "os": "windows",
              "arch": "x64",
              "url": "https://github.com/dimitar-grigorov/LangBlink/releases/download/v0.2.0/LangBlink.exe",
              "size": 1433600,
              "sha256": "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08"
            },
            {
              "kind": "setup",
              "os": "windows",
              "arch": "x64",
              "url": "https://github.com/dimitar-grigorov/LangBlink/releases/download/v0.2.0/LangBlink-Setup.exe",
              "size": 2311168,
              "sha256": "60303ae22b998861bce3b28f33eec1be758a213c86c93c076dbe9f558c11c752"
            }
          ]
        }
        """;

    public const string Page = "https://github.com/dimitar-grigorov/LangBlink/releases/tag/v0.2.0";

    public static byte[] Bytes(string json) => Encoding.UTF8.GetBytes(json);

    public static byte[] With(Action<JsonObject> change)
    {
        JsonObject manifest = JsonNode.Parse(Example)!.AsObject();
        change(manifest);
        return Bytes(manifest.ToJsonString());
    }

    public static JsonObject Asset(JsonObject manifest, int index) => manifest["assets"]![index]!.AsObject();
}

sealed class MemoryState : IUpdateState
{
    public DateTimeOffset? LastCheck { get; set; }
    public AppVersion? NotifiedVersion { get; set; }
    public AppVersion? LastVersion { get; set; }
}
