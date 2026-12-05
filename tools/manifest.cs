#!/usr/bin/env dotnet
#:include ManifestWriter.cs
#:project ../src/AppUpdate/AppUpdate.csproj
// Writes a release's update.json (docs/UPDATE-PROTOCOL.md, "The manifest"), with each file's size and SHA-256; the
// build's Manifest target runs it. --file, since at the root Build.proj would take the argument as its own:
//   dotnet run --file tools/manifest.cs -- --out bin/update.json --app LangBlink --version 0.2.0 --page <url> --notes <text>
//     --asset exe windows x64 bin/LangBlink.exe https://github.com/<owner>/<repo>/releases/download/v0.2.0/LangBlink.exe
using AppUpdate;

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
