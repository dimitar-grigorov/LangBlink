// LangBlink's helpers for tests, review and release. From the repository root:
//   dotnet run --project tools/DevTools -- <command>
//   [--profile <name>] wait | shot | click | set | close | list | send | command | idle | state | trayrect
//                       drive a running LangBlink's windows by messages and take their pictures (WindowDriver.cs)
//   sheet [languages | layouts | tray] [<file>]   the bubble or the tray icon in each look, for review (Sheet.cs)
//   trigger [--count N] ...                       real layout switches in a window of its own (Trigger.cs)
//   manifest --out <update.json> ...              a release's update.json; the build's Manifest target (Manifest.cs)
return args.Length > 0 ? args[0] switch
{
    "sheet" => Sheet.Run(args[1..]),
    "trigger" => Trigger.Run(args[1..]),
    "manifest" => Manifest.Run(args[1..]),
    _ => WindowDriver.Run(args),
} : WindowDriver.Run(args);
