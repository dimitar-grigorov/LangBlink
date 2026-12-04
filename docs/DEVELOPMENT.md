# Development

## A new machine

Windows 11 x64 (Windows 10 works too). Everything installs with winget:

```
winget install --id Git.Git
winget install --id Microsoft.DotNet.SDK.11          11.0.100 used; global.json pins it
winget install --id Microsoft.VisualStudio.2022.BuildTools --override "--quiet --wait --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"
                                                      the NativeAOT linker: VC tools and a Windows 11 SDK (17.14 with SDK 26100 used)
winget install --id OpenJS.NodeJS.LTS                build and test scripts (24.x used)
winget install --id JRSoftware.InnoSetup             only for "build setup" (6.7.1 used, user scope)
winget install --id GitHub.cli                       releases, CI logs, "gh attestation verify"
```

.NET 11 NativeAOT links with VS Build Tools 2022 17.14; no newer Visual Studio is needed (seen 2026-12-04).
The Build Tools need admin rights once; the rest installs per user.

Also on the owner's machine, not needed for LangBlink: .NET SDK 10.0.404, and LLVM-MinGW 22.1.8-20260616 for
building LangCue (not on PATH of agent processes).

Helper scripts are Node `.js`, never `.ps1`: company policy blocks unsigned PowerShell 5.1 scripts.
Line endings are LF in the repository and the working tree; `*.cmd` is CRLF.

Network use of the tool chain: nuget.org on restore (CsWin32, the ILCompiler pack, xUnit), the npm registry only
when `tools/flags.js` regenerates the flags, github.com for git and `gh`. The test platform that xUnit v3 brings
has a telemetry extension; `tools/build.js` turns it and the dotnet CLI's telemetry off
(`TESTINGPLATFORM_TELEMETRY_OPTOUT`, `DOTNET_CLI_TELEMETRY_OPTOUT`, either one suffices per Microsoft's
"Microsoft.Testing.Platform telemetry" page, read 2026-12-04). This machine also sets the second for the user.

## Build

`build.cmd` runs `node tools/build.js` (`.\build test` in PowerShell); the arguments combine:

```
build                  bin\LangBlink.exe and its .pdb: dotnet publish src/LangBlink -c Release -r win-x64, NativeAOT
build test             also dotnet test for the test projects of LangBlink.slnx
build setup            also bin\LangBlink-Setup.exe from installer\LangBlink.iss
```

Close LangBlink before building: a running `bin\LangBlink.exe` cannot be overwritten, and the script says so.
Warnings are errors, including the trim and AOT analysers' and the native linker's. The version lives in
`Directory.Build.props` only; `node tools/version.js --check v1.2.3` fails a tag that differs. The tests reach the
exe's internal code through `InternalsVisibleTo` and run on CoreCLR in Debug, so the exe's publish settings
(invariant globalization, the heap limit) do not apply to them.

Until step 4 of the roadmap removes it, the prototype builds with
`dotnet publish proto/LangBlinkProto -c Release -r win-x64`.

## Running for tests

```
bin\LangBlink.exe --profile test --log bin\test.log                               its own settings key and instance
bin\LangBlink.exe --profile test --simulate bg-BG,en-US --every 1200 --count 40   scripted layout changes, real pipeline
bin\LangBlink.exe --profile test --simulate bg-BG --count 1 --dump bin\dump       writes the rendered bubble as an image
bin\LangBlink.exe --profile test --exit                                           closes that instance
```

- `--profile <name>` keeps settings in `HKCU\Software\LangBlink.<name>`, has its own instance and log folder
  (`%LOCALAPPDATA%\LangBlink.<name>`) and never writes the autostart entry.
- `--simulate` produces no operating system input: it replaces the layout read with a script.
- `tools/WinTest` takes `PrintWindow` screenshots of LangBlink's windows and sends them messages (`BM_CLICK`,
  `TDM_CLICK_BUTTON`). `tools/Sheet` renders contact sheets of the bubble into `bin\`.
- `dotnet run tools/fake-update-server.cs -- <newer LangBlink.exe> [port]` with `--update-url
  http://127.0.0.1:8765/update.json?mode=good`; the modes are in [UPDATE-PROTOCOL.md](UPDATE-PROTOCOL.md). Test on
  a copy outside `bin\`, since the update replaces the exe.
- `tools/layout-trigger` switches the layout of its own window with `ActivateKeyboardLayout` (no simulated
  input). It only works when started by a person from a terminal: the foreground lock keeps a background process
  from bringing a window to the front, so an agent session cannot use it.

Rules from real incidents on a corporate machine with endpoint security:

- No simulated input. In one LangCue test the focus went to a chat window while the user typed.
- Interactive tests (anything that shows a window or a bubble) only after a minute without user input.
- Screenshots only of LangBlink's own windows.
- If the endpoint security flags anything, stop and find out why before going on.

## Measuring memory

```
node tools/measure.js LangBlink                                         one reading
node tools/measure.js LangBlink --every 60 --for 3600 --csv bin\idle.csv   a series
```

It reads "Working Set - Private" and "Private Bytes" (commit) through `typeperf` and says whether the security
product's `InProcessClient64.dll` is loaded in the process.

**The security product changes the numbers.** SentinelOne injects five DLLs into processes started from some
folders (anything on `D:`, and `%TEMP%\langblink-measure`) and not from others (a session scratch folder under
`%TEMP%\1\claude\`). That adds about 2.2 MB private working set and 4.3 MB commit, none of it the app's
(2026-12-04). Compare only runs from the same folder and note the DLL column.

### Measurements

Windows 11 26100, 2026-12-04, both apps started from the same folder, MB:

| | Start: private WS / commit | After 41 real layout switches | One hour idle | exe |
|---|---|---|---|---|
| LangCue (C++, Direct2D on WARP, caret lookup through UI Automation in Windows Terminal) | 2.8 / 4.0 | 7.8 / 14.8 | not measured yet | 529 KB |
| Prototype (C# NativeAOT, GDI) | 1.4 / 2.4 | 1.5 / 2.6 | not measured yet | 829 KB |
| LangBlink, step 2 (tray only) | 1.4 / 2.5; from `bin\` with the DLL 3.7 / 6.9 | | | 843 KB |

What moved the prototype's numbers (2026-12-04):

- Workstation, non-concurrent GC and `System.GC.HeapHardLimit` of 32 MB: commit 3.17 to 2.41 MB. The GC sizes
  its bookkeeping to the limit; the heap itself stays under 1 MB.
- `IlcDehydrate=false`: about 0.07 MB less private working set for 36 KB more exe.
- No effect: `GCgen0size`, `GCConserveMemory`, `GCRegionRange`. Worse: a smaller `GCRegionSize`.
- Plain Win32 file writes for the log instead of `System.IO` streams, to keep buffers out of the process.

New measurements go into this table with their date, and into the memory budget in
[ARCHITECTURE.md](ARCHITECTURE.md#memory-budget).

Exe size of LangBlink by roadmap step:

| Step | Date | Exe | Note |
|---|---|---|---|
| 1, skeleton (`Main` returns 0) | 2026-12-04 | 785,920 bytes | 771,072 without Control Flow Guard; CFG kept for 14.8 KB |
| 2, app shell | 2026-12-04 | 862,720 bytes | 809,984 with the system DLLs bound at load time (step 3 adopts it) |

The native link is not reproducible yet: two clean builds give different SHA-256 values (the link timestamp).

NativeAOT and CsWin32 findings (2026-12-04):

- Boxing an enum (a `record` with an enum field, an enum in an interpolated string) pulls in enum formatting and
  reflection metadata: about 69 KB of exe. The parsed command line is a class for that reason.
- The tray tooltip holds at most 127 characters; a longer one throws when copied into CsWin32's fixed buffer.
- `measure.js` prints "not running" in its DLL column when the process runs without the security product's DLL.
- The update library (step 10) adds 220,160 bytes to a NativeAOT probe with LangBlink's settings: about 46 KB is
  `System.Text.Json`, about 38 KB enum formatting its exception messages pull in (read from the map file).
  `JsonElement.TryGetDateTimeOffset` alone added 213 KB (it brings `TimeZoneInfo`), so `published` has a strict
  parser of its own; `DateTimeOffset.UtcNow` alone added 54 KB.

## Release

Set the version in `Directory.Build.props`, commit, then `git tag v1.2.3 && git push origin v1.2.3`. The release
workflow checks the tag against the version, builds and tests, writes `update.json`, attests `LangBlink.exe` and
`LangBlink-Setup.exe` and publishes them. A tag with a suffix (`v1.2.3-rc1`) becomes a pre-release, which the
update check never offers. Check a download with `gh attestation verify LangBlink.exe -R dimitar-grigorov/LangBlink`.

## Windows findings

From LangCue, measured or seen on Windows 11 between 2026-09-24 and 2026-09-26 unless dated otherwise. They hold
for LangBlink.

- **There is no cross-process event for a layout change.** Of four tries each, polling the foreground thread's
  layout caught every change; `HSHELL_LANGUAGE`, a TSF sink, MSAA and IME events caught none. Hence polling every
  50 ms while there is input, an input check every 250 ms after a minute idle, nothing while locked or with the
  display off.
- **Consoles:** the layout is read from the thread of conhost's IME window (`ImmGetDefaultIMEWnd`), not the
  console window's own thread. Seen switching both ways in cmd and in Windows Terminal.
- **A newly focused thread can report a stale layout** for a moment: 300 ms settle time after a window change,
  and two equal readings before a change counts.
- **The foreground lock** stops a background process from taking the foreground, so an automated tool cannot
  switch the layout of a foreground window (2026-12-04). Unattended tests use `--simulate`.
- **GDI is enough for the bubble.** `UpdateLayeredWindow` with a premultiplied DIB keeps its own copy of the
  pixels, so nothing of ours stays allocated while it shows. A hardware Direct3D device costs about 30 MB, WARP
  about 3 MB plus what Direct2D adds per popup.
- **Fades need a timer over remote desktop:** DWM animations are off there.
- **Tray balloons:** Windows drops a balloon silently when its `hBalloonIcon` is destroyed right after
  `Shell_NotifyIcon`; the icon must live as long as the tray icon.
- **Tray menu:** `SetForegroundWindow` before `TrackPopupMenu` or the menu does not close on a click elsewhere,
  and `PostMessage(WM_NULL)` after it so a second right click opens the menu again.
- **A hidden top-level window, not a message-only one,** receives the `TaskbarCreated` broadcast.
- **Autostart:** Task Manager keeps its own switch beside the `Run` value, under
  `Explorer\StartupApproved\Run`; the first byte is odd while the entry is disabled.
- **Inno Setup:** `CurPageChanged` runs in silent mode too; `ValueType: none` with `deletevalue` does not delete
  a `Run` value, so the uninstaller deletes it from `[Code]`.
- **Hardening that costs nothing:** DLLs from System32 only, heap termination on corruption, image load policy,
  Control Flow Guard.
- **Caret sources, for the caret module:** Win32 caret for Notepad++, WinForms and Delphi; MSAA `OBJID_CARET`
  for Chromium, Chrome and Teams; Firefox shows a system caret only after `OBJID_CARET` was asked, so it needs a
  retry after 50 ms; UI Automation text selection for Windows Terminal and XAML apps. Never UI Automation on
  `Chrome_*` windows: a UIA client makes Chromium build its whole accessibility tree.
- **Remote control, for the record:** a VNC viewer translates keys through the local layout and sends
  characters, so with Bulgarian locally Ctrl+V arrives as Ctrl+"ж". Keep both ends on one language.

Prior art looked at: caret-lang-indicator, HoldSwitch, ahk-layout-switch, Glimule, CaretCue,
KeyboardLayoutIndicator, PowerToys, 3RVX; on macOS Input Source Pro; on Windows Layin, GlowTyping, Layout
Indicator, KeyboardPopup.
