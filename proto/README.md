# LangBlinkProto

A throwaway C# NativeAOT tray app whose only job is to measure memory against LangCue (C++). It polls the
keyboard layout the way LangCue does (50 ms with input, 250 ms after 60 s without input, conhost fix included,
no caret lookup) and shows a GNOME-style bubble on each change: short code in bold Segoe UI 18 pt, rgb(30,30,30)
at 85 %, 14 px radius, 6x14 px padding, scaled by DPI, centred at 70 % of the height of the monitor with the
foreground window, 800 ms then a 150 ms timer fade. The bubble is a layered, click-through, no-activate window
drawn with plain GDI into a premultiplied DIB; no Direct2D, DirectWrite or WARP. No hooks, no simulated input.

## Build

Needs the .NET 11 SDK and the VS 2022 C++ build tools with a Windows SDK (the NativeAOT linker).

```
dotnet publish LangBlinkProto -c Release -r win-x64
```

The single exe is `LangBlinkProto\bin\Release\net11.0-windows\win-x64\publish\LangBlinkProto.exe`; it runs on
Windows 10 and 11 with nothing installed.

## Command line

| Switch | Effect |
|---|---|
| `--log` | Appends start, poll-mode changes and each bubble to `LangBlinkProto.log` beside the exe |
| `--log=<path>` | The same, to that file |
| `--demo`, `--demo=<n>` | Shows the current code once, or n times 1.2 s apart, to check rendering and memory |
| `--dump=<path>` | With `--demo`: writes the first bubble's premultiplied pixels to a 32-bpp BMP |
| `--exit` | Closes the running instance cleanly (posts WM_CLOSE), so the tray icon goes away |

A second start while one is running exits at once.

## Measuring

```
typeperf "\Process(LangBlinkProto)\Working Set - Private" "\Process(LangBlinkProto)\Private Bytes" -sc 1
```

Run both apps from the same folder or drive: on this machine a security product injects its own DLLs into
processes started from `D:\`, but not from the temp folder on `C:\`, which adds about 2.2 MB of private working set
and 4 MB of commit.
