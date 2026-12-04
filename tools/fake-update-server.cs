#!/usr/bin/env dotnet
#:include FakeUpdateServer.cs
#:include ManifestWriter.cs
// Serves a newer exe as a release on 127.0.0.1, for testing an app's update by hand:
//   dotnet run tools/fake-update-server.cs -- <newer exe> [port]
// then point the app at http://127.0.0.1:8765/update.json?mode=good. The modes are in docs/UPDATE-PROTOCOL.md.
using System.Diagnostics;

if (args.Length is < 1 or > 2 || !File.Exists(args[0]) || (args.Length == 2 && !ushort.TryParse(args[1], out _)))
{
    Console.Error.WriteLine("usage: dotnet run tools/fake-update-server.cs -- <newer exe> [port]");
    return 2;
}
int port = args.Length == 2 ? ushort.Parse(args[1]) : 8765;
// the exe's version resource; a file without one is offered as 99.0.0
FileVersionInfo info = FileVersionInfo.GetVersionInfo(args[0]);
string version = info.FileMajorPart + info.FileMinorPart + info.FileBuildPart == 0
    ? "99.0.0"
    : $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}";

using var server = new FakeUpdateServer(File.ReadAllBytes(args[0]), Path.GetFileName(args[0]), version, port, Console.WriteLine);
Console.WriteLine($"Serving {args[0]} as version {version} at {server.ManifestUrl("good")}");
Console.WriteLine($"Modes: {string.Join(", ", FakeUpdateServer.Modes)}. Switch with {server.Url("/mode?mode=slow")}.");
Console.WriteLine("Ctrl+C stops.");
using var stop = new ManualResetEventSlim();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Set();
};
stop.Wait();
return 0;
