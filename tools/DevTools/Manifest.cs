using AppUpdate;

// Writes a release's update.json (docs/UPDATE-PROTOCOL.md, "The manifest") with each file's size and SHA-256; the
// build's Manifest target runs it:
//   dotnet run --project tools/DevTools -- manifest --out bin/update.json --app LangBlink --version 0.2.0 --page <url>
//     --asset exe windows x64 bin/LangBlink.exe https://github.com/<owner>/<repo>/releases/download/v0.2.0/LangBlink.exe
static class Manifest
{
    public static int Run(string[] args)
    {
        ManifestWriter? manifest = ManifestWriter.FromArgs(args, out string? output, out string? error);
        if (manifest is null)
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine(ManifestWriter.Usage);
            return 2;
        }
        byte[] json = manifest.ToJson();
        // the client's own reading: a manifest it would reject is not written
        CheckResult check = CheckResult.FromManifest(json, manifest.App, new AppVersion(0, 0, 0));
        if (check.Status == CheckStatus.Failed)
        {
            Console.Error.WriteLine($"The client would reject this manifest: {check.Error}, {check.Detail}");
            return 1;
        }
        File.WriteAllBytes(output!, json);
        Console.WriteLine($"{output}: {manifest.App} {manifest.Version}, {manifest.Assets.Count} file(s)");
        return 0;
    }
}
