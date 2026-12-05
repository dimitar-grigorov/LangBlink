# Development

## A new machine

Windows 11 x64 (Windows 10 works too). Everything installs with winget:

```
winget install --id Git.Git
winget install --id Microsoft.DotNet.SDK.11          11.0.100 used; global.json pins it
winget install --id Microsoft.VisualStudio.2022.BuildTools --override "--quiet --wait --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"
                                                      the NativeAOT linker: VC tools and a Windows 11 SDK (17.14 with SDK 26100 used)
winget install --id OpenJS.NodeJS.LTS                only the development helpers live.js, measure.js, flags.js (24.x used)
winget install --id GitHub.cli                       releases, CI logs, "gh attestation verify"
```

.NET 11 NativeAOT links with VS Build Tools 2022 17.14; no newer Visual Studio is needed (seen 2026-12-04).
The Build Tools need admin rights once; the rest installs per user.

Also on the development machine, not needed for LangBlink: .NET SDK 10.0.404, and LLVM-MinGW 22.1.8-20260616 for
building the predecessor (not on PATH).

Helper scripts are Node `.js`, never `.ps1`: company policy blocks unsigned PowerShell 5.1 scripts.
Line endings are LF in the repository and the working tree; `*.cmd` is CRLF.

Network use of the tool chain: nuget.org on restore (CsWin32, the ILCompiler pack, xUnit, Inno Setup), the npm
registry only when `tools/flags.js` regenerates the flags, github.com for git and `gh`. The test platform that xUnit
v3 brings has a telemetry extension; `build.cmd` and the workflows turn it and the dotnet CLI's telemetry off
(`TESTINGPLATFORM_TELEMETRY_OPTOUT`, `DOTNET_CLI_TELEMETRY_OPTOUT`, either one suffices per Microsoft's
"Microsoft.Testing.Platform telemetry" page, read 2026-12-04). This machine also sets the second for the user.

## Build

`build.cmd` runs `dotnet msbuild Build.proj -restore -t:<targets>` (`.\build test` in PowerShell); the arguments
combine. The build, the tests, the setup, the release and CI need only the .NET SDK and the C++ build tools: no Node.

```
build                  bin\LangBlink.exe and its .pdb: dotnet publish src/LangBlink -c Release, NativeAOT for win-x64
build test             also dotnet test for the test projects of LangBlink.slnx
build setup            also bin\LangBlink-Setup.exe from installer\LangBlink.iss
build smoke            also runs the published exe as CI does (three bubbles, so not part of "build test")
build --version 99.0.0 the exe with that version into bin\99.0.0\, never over bin\LangBlink.exe; not with setup
```

`Build.proj` has the targets: `Publish`, `Test`, `Smoke`, `Setup`, `Manifest` (`bin\update.json` through
`tools/manifest.cs`, for the tag in `-p:Tag`), `CheckTag` and `Size`. Close LangBlink before building: a running
`bin\LangBlink.exe` cannot be overwritten, and the build says so. Warnings are errors, including the trim and AOT
analysers' and the native linker's. The version lives in `Directory.Build.props` only;
`dotnet msbuild Build.proj -t:CheckTag -p:Tag=v1.2.3` fails a tag that differs.

`build setup` takes Inno Setup's compiler from the NuGet package `Tools.InnoSetup`, pinned in `Build.proj`: an
unofficial repack by Václav Slavík whose files are byte for byte those of Inno Setup 6.7.1 as installed from
jrsoftware.org (checked 2026-12-05). No Inno Setup install is needed. Every other package version is pinned
in `Directory.Packages.props`, so there are no lock files; the ILCompiler pack follows the SDK.
`Build.proj` beside the solution means a bare `dotnet build` or `dotnet test` at the root needs the solution named,
and a file-based app runs with `dotnet run --file`. The tests reach the
exe's internal code through `InternalsVisibleTo` and run on CoreCLR in Debug, so the exe's publish settings
(invariant globalization, the heap limit) do not apply to them.

## Running for tests

```
bin\LangBlink.exe --profile test --log bin\test.log                                 its own settings key and instance
bin\LangBlink.exe --profile test --simulate bg-BG,en-US --every 1200 --count 40     scripted layout changes, real pipeline
bin\LangBlink.exe --profile test --simulate bg-BG,en-US --count 1 --dump bin\dump   writes each rendered bubble as a BMP
bin\LangBlink.exe --profile test --exit                                             closes that instance
```

- `--profile <name>` keeps settings in `HKCU\Software\LangBlink.<name>`, has its own instance and log folder
  (`%LOCALAPPDATA%\LangBlink.<name>`) and never writes the autostart entry.
- `--simulate` produces no operating system input: it replaces the layout read with a script. It takes two or
  more locales, each different from the next and the last from the first. The run starts at the last locale, so
  the first change goes to the first; changes come `--every` ms apart (default 1200, at least 200) round the list,
  `--count` of them (default: one per locale), then the layout stays. `--every` or `--count` alone is an error.
- `--dump` writes `bubble-001-BG.bmp` and so on: premultiplied pixels with an alpha mask, which viewers show with
  slightly dark soft edges. Check values there; judge the look on the contact sheet.
- `dotnet run --project tools/Sheet [-- [languages] [<file>]]` renders the contact sheet of the bubble, by default
  `bin\sheet-bubble.bmp`; `languages` the language colours, by default `bin\sheet-languages.png`. A `.png` file is
  written as PNG, any other as BMP.
- `tools/WinTest\bin\Debug\net11.0-windows\WinTest.exe [--profile <name>] wait|shot|click|set|list|send|close
  <window class> ...` takes `PrintWindow` screenshots of LangBlink's windows and sends them messages, for that
  profile's instance only; `WinTest` without arguments lists the commands. The settings window's control ids: tabs
  100 (`set` 0, 1 or 2), "Reset all to defaults" 101, OK 1, Cancel 104, a setting's row 200 plus its index in
  `Schema.Rows` (Content 201, Opacity 213), a row's button or link 300 plus that index (the tray hint's link 318,
  "Check now" 319, "Open log folder" 321), "Keep the preview shown" 400, the two problem links 401, the about line
  402, the welcome's buttons 102 and 103. Reset's question is a `#32770` message box whose OK is 1. `list <class>` prints the controls in Z order with
  place and "hidden"; `send <class> <message> [wparam]` sends a message without a pointer. `idle <s>` waits until
  there has been no input for that long; `state` prints the lock and display state and exits 0 only when a bubble
  can show (unlocked, display on); `trayrect` prints the profile's tray icon rectangle (`Shell_NotifyIconGetRect`),
  which is the overflow button's while the icon is hidden.
- `node tools/live.js --profile <name> <check>...` runs a live check: a copy of `bin\LangBlink.exe` in
  `%TEMP%\langblink-live\<profile>` (no security DLLs there), one instance with its own log, a reading of
  that process 3 s after each state, and always `--exit`, the profile's key deleted and a check that no instance is
  left. Checks: `start`, `settings` (the three tabs' screenshots, a typed number applied only after the pause, the kept preview,
  Reset with its question, Cancel, close), `cycle [n]` (open and close
  n times), `bubbles` and `welcome` (each on its own; the others start with `--autostart`, so no welcome); `--series` reads from 1 to 60 s after each state. About 14 s for `start
  settings`, against about a minute for the earlier scratch scripts.
- `dotnet run --project tools/FakeUpdateServer -- <newer LangBlink.exe> [port]` with `--update-url
  http://127.0.0.1:8765/update.json?mode=good` (`--tls` also answers on the next port with a self-signed certificate the app refuses, to
  measure the TLS stack's memory; `build --version 99.0.0` builds the newer exe into `bin\99.0.0\`); the modes, the
  network's faults among them, are in [UPDATE-PROTOCOL.md](UPDATE-PROTOCOL.md). Test on a copy outside `bin\`, since
  the update replaces the exe. `AppUpdate.Tests` references the project and runs it in-process; `NetworkFaultTests`
  drives each fault through the real `WinHttpTransport` with deadlines of seconds. `node tools/live.js --profile
  <name> update <mode>` takes any mode: the faults of the download press "Update and restart" and take the error's
  screenshot, `long` and `trickle` install. Four more check the app: `twice` (a second "Check now" and `--settings`
  while the dialog shows open no second window), `oversettings` (the dialog over the settings window, then
  `--exit`), `repeat` and `offline` (`--times` checks, a reading after each, against mode `same` or with no server).
  `auto <mode>` waits for an automatic check; `--silent` installs without asking, `--notray` waits for the question
  that opens unasked.
- `tools/layout-trigger` switches the layout of its own window with `ActivateKeyboardLayout` (no simulated
  input). It only works when started by a person from a terminal: the foreground lock keeps a background process
  from bringing a window to the front.

The rules for tests come from real incidents with security software. In practice:

- A bubble is `WS_EX_NOACTIVATE`, so it never takes the focus. The settings window takes the foreground, so a test
  that opens it first waits with `WinTest idle 10`.
- The idle time grows while the session is locked or the display is off too, when LangBlink polls nothing and
  shows no bubble: a test that needs a bubble checks `WinTest state`. `PrintWindow` screenshots of the settings
  window work while the session is locked and the display off (2026-12-05).

## Measuring memory

```
node tools/measure.js LangBlink                                         one reading
node tools/measure.js LangBlink --every 60 --for 3600 --csv bin\idle.csv   a series
node tools/measure.js --pid <n>                                         that process only
```

It reads "Working Set - Private" and "Private Bytes" (commit) through `typeperf` and says whether the security
product's DLL is loaded in the process. A name sums every process of that name; `--pid` reads
one.

Readings are final within 0.05 MB from 1 s after a state is reached (start, window open, window closed; three runs
each, 2026-12-05). Idle threads ending 10 to 60 s later take off up to 0.06 MB working set and 0.12 MB commit, so a
reading at 3 s errs high by at most that much.

**The security product changes the numbers.** It injects five DLLs into processes started from some
folders (such as `%TEMP%\langblink-measure`) and not from others (a scratch folder). That adds about 2.2 MB private working set and 4.3 MB commit, none of it the app's
(2026-12-04). Compare only runs from the same folder and note the DLL column.

### Measurements

Windows 11 26100, 2026-12-04, both apps started from the same folder, MB:

| | Start: private WS / commit | After 41 real layout switches | After 1 h / 2 h running | exe |
|---|---|---|---|---|
| the predecessor (C++, Direct2D on WARP, caret lookup through UI Automation in Windows Terminal) | 2.8 / 4.0 | 7.8 / 14.8 | 5.5 / 15.8; 4.7 / 17.0 | 529 KB |
| Prototype (C# NativeAOT, GDI) | 1.4 / 2.4 | 1.5 / 2.6 | 1.0 / 2.9; 0.5 / 2.9 | 829 KB |
| LangBlink, step 2 (tray only) | 1.4 / 2.5; from `bin\` with the DLL 3.7 / 6.9 | | | 843 KB |
| LangBlink, step 3 (layout detection) | 1.6 to 1.7 / 2.7 | | | 874 KB |
| LangBlink, step 4 (the bubble, code only) | 1.6 / 2.7 | 1.7 / 2.9 after 40 simulated bubbles | | 844 KB |
| LangBlink, the fixes from the review | 1.6 / 2.7 | | | 848 KB |
| LangBlink, step 5 (settings without a window) | 1.6 / 2.7 | | | 872 KB |
| LangBlink, step 6 (flags) | 1.6 / 2.7 | 1.7 / 2.9 after 40 simulated bubbles with flags | | 1,183 KB |
| LangBlink, step 7, first sitting (empty settings window) | 1.6 / 2.7 | 2.0 / 3.2 with the window open and 30 s after closing it | | 1,194 KB |
| LangBlink, step 8 (installer) | 1.6 | | | 1,195 KB |
| LangBlink, step 7, second sitting (the rows of both tabs) | | 2.0 with the window open, 1.9 30 s after closing it | | 1,223 KB |
| LangBlink, step 9 (window look, tray menu, high contrast, log switch) | 1.7 | 2.2 with the window open, 2.2 30 s after closing it (read twice; 1.9 in the step's own run) | | 1,254 KB |
| LangBlink, the fixes from the second review (2026-12-05) | 1.6 / 2.7 | 1.9 / 3.2 with the window open and 3 s after closing it; each open and close added about 11 KB with no plateau over 150 cycles (1.97 to 3.61): uncollected garbage | | 1,257 KB |
| LangBlink, a GC at the settings window's close (2026-12-05) | 1.66 / 2.72 | 2.10 to 2.14 / 3.33 to 3.47 after closes 11 to 50 of 50, flat | | 1,257 KB |
| LangBlink, step 12 (updates, 2026-12-05) | 1.65 / 2.73 | 2.16 / 3.21 after one http check; over 12 manual checks it levels off after 4 to 6: dialog alone 2.6 to 2.75, http 3.6 to 3.9, refused TLS 5.1 to 5.3 | | 1,605 KB |

The hour columns come from a 2.5 hour timeline (2026-12-04, 13:12 to 15:42, a reading a minute) during
normal use, both apps from one scratch folder without the security DLL. Windows trims the working set over
time, so commit is the steadier figure: the predecessor's grew from 4.0 to 15 to 17 MB, the prototype's stayed at 2.9.

What moved the prototype's numbers (2026-12-04):

- Workstation, non-concurrent GC and `System.GC.HeapHardLimit` of 32 MB: commit 3.17 to 2.41 MB. The GC sizes
  its bookkeeping to the limit; the heap itself stays under 1 MB.
- `IlcDehydrate=false`: about 0.07 MB less private working set for 36 KB more exe.
- No effect: `GCgen0size`, `GCConserveMemory`, `GCRegionRange`. Worse: a smaller `GCRegionSize`.
- Plain Win32 file writes for the log instead of `System.IO` streams, to keep buffers out of the process.

New measurements go into this table with their date, and into the memory budget in
[ARCHITECTURE.md](ARCHITECTURE.md#memory-budget).

Exe size of LangBlink by step:

| Step | Date | Exe | Note |
|---|---|---|---|
| 1, skeleton (`Main` returns 0) | 2026-12-04 | 785,920 bytes | 771,072 without Control Flow Guard; CFG kept for 14.8 KB |
| 2, app shell | 2026-12-04 | 862,720 bytes | 809,984 in a probe with every system DLL bound at load time |
| 3, layout detection | 2026-12-04 | 894,976 bytes | KnownDLLs bound at load time; 899,584 with none bound, 848,896 with wtsapi32 delay-loaded too, 844,800 with all bound |
| 4, the bubble, code only | 2026-12-04 | 864,256 bytes | every system DLL bound at load time or delay-loaded; no `Math.Round` with a `MidpointRounding` |
| Fixes from the review | 2026-12-04 | 868,352 bytes | the crash line, the retries of the tray icon and the lock messages |
| 5, settings without a window | 2026-12-04 | 892,928 bytes | the settings model 22,016 of it |
| 6, flags | 2026-12-04 | 1,211,392 bytes | the pack 313,353 of it; PNG through WIC was 54 KB smaller and 0.12 MB more after 40 bubbles |
| 7, first sitting: WinTest and the empty settings window | 2026-12-04 | 1,222,144 bytes | comctl32 delay-loaded; its first open loads eight more DLLs that stay |
| 8, installer | 2026-12-04 | 1,223,168 bytes | `Instance` waits for a starting instance; `LangBlink-Setup.exe` 2,573 KB |
| 7, second sitting: the rows of both tabs | 2026-12-04 | 1,251,840 bytes | uxtheme delay-loaded for the page colour |
| 9, window look, tray menu, high contrast, log switch | 2026-12-04 | 1,284,096 bytes | |
| First-run welcome | 2026-12-05 | 1,297,920 bytes | |
| 12, updates in the app | 2026-12-05 | 1,643,008 bytes | `DateTimeOffset.UtcNow` (55 KB) replaced with `GetSystemTimeAsFileTime`; the publish also copies `AppUpdate.pdb` |
| Fixes from the second review | 2026-12-05 | 1,286,656 bytes | the high contrast bubble, `SettingsEffects`; `LangBlink-Setup.exe` 2,594 KB |

The native link is not reproducible yet: two clean builds give different SHA-256 values (the link timestamp).

NativeAOT and CsWin32 findings (2026-12-04):

- Boxing an enum (a `record` with an enum field, an enum in an interpolated string) pulls in enum formatting and
  reflection metadata: about 69 KB of exe. The parsed command line is a class for that reason.
- The tray tooltip holds at most 127 characters; a longer one throws when copied into CsWin32's fixed buffer.
- `DirectPInvoke` pays off only when every imported DLL is bound: one lazily bound DLL (wtsapi32 in step 3) keeps
  NativeAOT's lazy binder, about 50 KB, so binding the KnownDLLs alone saved 4.6 KB.
- The runtime imports `bcrypt.dll` statically (only `BCryptGenRandom`), and it is not a KnownDLL. It is first loaded
  a few statements into `Main`, in every run (step 4). `/DEPENDENTLOADFLAG:0x800` keeps it in System32: with a
  planted copy beside a probe exe, a static import loaded the copy without the flag and stopped with 0xC0000135
  with it. A delay load ignores the flag (MSVC's helper calls `LoadLibraryEx(name, NULL, 0)`) and stays in System32
  only after `SetDefaultDllDirectories`.
- CsWin32's struct COM methods throw on a failed HRESULT unless listed under `comInterop.preserveSigMethods` in
  `NativeMethods.json` (step 6, in the WIC probe). A managed resource needs `GetManifestResourceStream`, so
  `flags.bin` becomes a byte literal at build time instead.
- `Math.Round(double, MidpointRounding)` adds 66,560 bytes (its exception path formats the enum), so `Dpi.Scale`
  rounds with integers; `Math.Clamp(float)` adds nothing (step 4).
- With the 32 MB heap limit and the workstation GC the first gen0 collection comes after about 2.6 MB of
  allocation, and garbage until then is fresh pages counted as private working set and commit: the settings
  window's 12.8 KB per open grew without end, so its close calls `GC.Collect()` (81 µs median, 2026-12-05).
- Lock and display-off detection (`WTSRegisterSessionNotification`, `RegisterPowerSettingNotification`) leave two
  more threads in the process: about 0.15 MB private working set and 0.3 MB commit (step 3).
- The update library adds 220,160 bytes for its protocol part (step 10) and 87,552 for transport and install
  (step 11) to a NativeAOT probe with LangBlink's settings (761,856 bytes without it, 1,069,568 with it). Of the
  protocol part about 46 KB is `System.Text.Json` and about 38 KB enum formatting its exception messages pull in
  (read from the map file). `JsonElement.TryGetDateTimeOffset` alone added 213 KB (it brings `TimeZoneInfo`), so
  `published` has a strict parser of its own. SHA-256 calls BCrypt directly: `IncrementalHash` cost 65,024 bytes
  more. `DateTimeOffset.UtcNow` added 54 KB to the protocol part alone, 3,584 bytes once the transport is in. The
  review's fixes in the library (2026-12-04) added 2,560 bytes, measured on another probe.

## Release

Set the version in `Directory.Build.props`, commit, then `git tag v1.2.3 && git push origin v1.2.3`. The release
workflow (`.github/workflows/release.yml`) runs `CheckTag`, then `Publish;Test;Smoke;Setup;Manifest` of
`Build.proj`, attests `LangBlink.exe` and `LangBlink-Setup.exe` in a job that runs no repository code, and publishes
them with `update.json`. `LangBlink.pdb`, which turns a crash line's stack offsets into names, stays a workflow
artifact for 90 days. A tag with a suffix (`v1.2.3-rc1`) becomes a pre-release, which the update check never
offers. Check a download with `gh attestation verify LangBlink.exe -R dimitar-grigorov/LangBlink`. CI
(`ci.yml`) runs `Publish;Test;Smoke` on every push to `main` and on pull requests. Dependabot proposes action and
NuGet updates monthly, one pull request each.

## Windows findings

From the predecessor, measured or seen on Windows 11 between 2026-09-24 and 2026-09-26 unless dated otherwise. They hold
for LangBlink.

- **There is no cross-process event for a layout change.** Of four tries each, polling the foreground thread's
  layout caught every change; `HSHELL_LANGUAGE`, a TSF sink, MSAA and IME events caught none. Hence polling (the
  cadence is in [ARCHITECTURE.md](ARCHITECTURE.md#layout-detection-layouts)).
- **Consoles:** the layout is read from the thread of conhost's IME window (`ImmGetDefaultIMEWnd`), not the
  console window's own thread. Seen switching both ways in cmd and in Windows Terminal.
- **A newly focused thread can report a stale layout** for a moment, hence the settle time after a window change
  and two equal readings before a change counts.
- **Layout handles** (2026-12-04): an `HKL` is sign-extended on x64 (`F0AF0402` arrives as `FFFFFFFFF0AF0402`), so
  compare and print its low 32 bits. A variant layout (high word `Fnnn`, such as Bulgarian Phonetic) has no
  registry key of its own number: it is the key under `Keyboard Layouts` whose `Layout Id` is `nnn`. Its name is
  `Layout Display Name`, a reference into a system DLL that `RegLoadMUIString` resolves. `LocaleNameToLCID` gives
  0x1000 (`LOCALE_CUSTOM_UNSPECIFIED`), not 0, for a well-formed name Windows does not know.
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
- **Up-down controls** hide themselves when told their buddy a second time, so a second layout shows them again.
  A `WM_DPICHANGED` sent from another process does not arrive: a scale change is seen only by hand.
- **Inno Setup:** `CurPageChanged` runs in silent mode too; `ValueType: none` with `deletevalue` does not delete
  a `Run` value, so the uninstaller deletes it from `[Code]`. The uninstaller removes only a folder it created,
  not one that existed before the first install. `unins000.exe` returns at once and its temp copy works on, so a
  script waits for `unins000.exe` to vanish. A test's silent run carries `/SUPPRESSMSGBOXES` too, or a failure
  waits on a message box.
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
