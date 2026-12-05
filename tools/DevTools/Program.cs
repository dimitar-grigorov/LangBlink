// LangBlink's helpers for tests, review and release: dotnet run --project tools/DevTools -- <command>; see the switch below.
return args.Length > 0 ? args[0] switch
{
    "sheet" => Sheet.Run(args[1..]),
    "trigger" => Trigger.Run(args[1..]),
    "manifest" => Manifest.Run(args[1..]),
    _ => WindowDriver.Run(args),
} : WindowDriver.Run(args);
