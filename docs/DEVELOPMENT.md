# Development

How to build, test and measure LangBlink, and what was learned about NativeAOT and Windows on the way. The design
is in [ARCHITECTURE.md](ARCHITECTURE.md); the rules for contributions in [CONTRIBUTING.md](../CONTRIBUTING.md).

## What the build needs

Windows x64. The build, the tests, the installer and the release need only these two:

```
winget install --id Microsoft.DotNet.SDK.11
winget install --id Microsoft.VisualStudio.2022.BuildTools --override "--quiet --wait --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"
```

- The .NET 11 SDK; `global.json` pins 11.0.100 and takes later patches.
- The Visual Studio 2022 C++ build tools with a Windows SDK: NativeAOT links the exe with them (17.14 with SDK
  26100 works; no newer Visual Studio is needed). They need admin rights once to install.

Only for development:

```
winget install --id Git.Git
winget install --id OpenJS.NodeJS.LTS     live.js, measure.js and flags.js
winget install --id GitHub.cli            releases, CI logs, gh attestation verify
```

Helper scripts are Node `.js`. Line endings are LF in the repository and the working tree; `*.cmd` is CRLF.

The tool chain goes to the network only for nuget.org on restore (CsWin32, the ILCompiler pack, xUnit, Inno Setup),
the npm registry when `tools/flags.js` regenerates the flags, and github.com for git and `gh`. `build.cmd` and the
workflows turn off the telemetry of the dotnet CLI and of the test platform that xUnit v3 brings
(`DOTNET_CLI_TELEMETRY_OPTOUT`, `TESTINGPLATFORM_TELEMETRY_OPTOUT`).

## Build

`build.cmd` runs `dotnet msbuild Build.proj -restore -t:<targets>`; in PowerShell type `.\build test`. The arguments
combine.

```
build                  bin\LangBlink.exe and its .pdb, NativeAOT for win-x64
build test             also runs the tests of LangBlink.slnx
build setup            also bin\LangBlink-Setup.exe from installer\LangBlink.iss
build smoke            also runs the published exe as CI does; it shows three bubbles, so it is not part of "test"
build --version 99.0.0 that version into bin\99.0.0\, never over bin\LangBlink.exe; not with setup
```

- Close LangBlink first: a running `bin\LangBlink.exe` cannot be overwritten, and the build says so.
- Warnings are errors, the trim and AOT analyzers' and the native linker's included.
- The version lives in `Directory.Build.props` only.
- `build setup` takes Inno Setup's compiler from the NuGet package `Tools.InnoSetup`, pinned in `Build.proj`, so
  nothing needs installing. It is an unofficial repack by Václav Slavík; its files are byte for byte those of Inno
  Setup from jrsoftware.org.
- Every other package is pinned exactly in `Directory.Packages.props`, so there are no lock files (the ILCompiler
  pack follows the SDK, and a lock file would fail at each SDK patch).
- The tests run on CoreCLR in Debug and reach the exe's internal code through `InternalsVisibleTo`, so the exe's
  publish settings (invariant globalization, the heap limit) do not apply to them. `build smoke` covers the
  NativeAOT exe.
- With `Build.proj` at the root, a bare `dotnet build` or `dotnet test` there needs the solution named.
- `src/LangBlink/NativeMethods.txt` is CsWin32's list of the Win32 APIs to generate; a new API goes there, never
  into a hand-written `DllImport`.

`Build.proj` also has `Manifest` (`bin\update.json` for the tag in `-p:Tag`, through `tools/manifest.cs`),
`CheckTag` and `Size`.

### Release

Set the version in `Directory.Build.props`, commit to `main`, then `git tag v1.2.3 && git push origin v1.2.3`. The
release workflow (`.github/workflows/release.yml`) checks that the tag's commit is on `main` and the tag against the
version, runs `Publish;Test;Smoke;Setup;Manifest`, attests `LangBlink.exe` and `LangBlink-Setup.exe` in a job that
runs no repository code, and publishes them with `update.json`; a re-run replaces the draft a failed run left.
`LangBlink.pdb`, which turns a crash line's stack offsets into names, stays a workflow artifact for 90 days. A tag
with a suffix (`v1.2.3-rc1`) becomes a pre-release, which the update check never offers. Check a download with
`gh attestation verify LangBlink.exe -R dimitar-grigorov/LangBlink`, the same for `LangBlink-Setup.exe`. How
releases and the manifest work is in [UPDATE-PROTOCOL.md](UPDATE-PROTOCOL.md).

CI (`ci.yml`) runs `Publish;Test;Smoke` on every push to `main` and on pull requests. Dependabot proposes action
and NuGet updates monthly; it does not see the SDK in `global.json` or Inno Setup's `PackageDownload` in
`Build.proj`, which are updated by hand.

## Running for tests

Tests never touch your own settings: run under a profile.

```
bin\LangBlink.exe --profile test --log bin\test.log                                 its own settings and instance
bin\LangBlink.exe --profile test --simulate bg-BG,en-US --every 1200 --count 40     scripted layout changes
bin\LangBlink.exe --profile test --simulate bg-BG,en-US --count 1 --dump bin\dump   each bubble as a BMP
bin\LangBlink.exe --profile test --simulate en-US,bg-BG:00040402,bg-BG:00000402    two layouts of one language
bin\LangBlink.exe --profile test --exit                                             closes that instance
```

- `--profile <name>` keeps settings in `HKCU\Software\LangBlink.<name>` and the log folder in
  `%LOCALAPPDATA%\LangBlink.<name>`, runs its own instance and never writes the autostart entry.
- `--simulate` replaces the layout read with a script and produces no input. It takes two or more locales, each
  different from the next; changes come `--every` ms apart (default 1200, at least 200), `--count` of them
  (default one per locale). A locale may name a layout by its KLID after a colon, `bg-BG:00040402`; without one it
  takes the language's own layout. The script's layouts stand in for Windows' list in that run, for the layouts'
  short texts, the tray icon and the Languages tab.
- `--dump` writes premultiplied BMPs, which viewers show with dark edges; judge the look on the contact sheet from
  `dotnet run --project tools/Sheet [-- [languages | layouts | tray] [<file>]]`; `layouts` draws two layouts of one
  language with their short texts (`bin\sheet-layouts.png`), `tray` the tray styles at each icon size, as they are
  and enlarged.
- `tools/WinTest` (`dotnet build tools/WinTest`) takes `PrintWindow` screenshots of LangBlink's windows and sends
  them messages, for one profile's instance only. Run it without arguments for its commands. `state` exits 0 only
  when a bubble can show (session unlocked, display on); `idle <s>` waits for that long without input. The control
  ids are in `Settings/SettingsWindow.cs` and `Settings/SettingsForm.cs`. A task dialog button is pressed with
  `send #32770 0x466 <id>` (`TDM_CLICK_BUTTON`).
- `node tools/live.js --profile <name> <check>...` runs a live check on a copy of `bin\LangBlink.exe` in
  `%TEMP%\langblink-live\<profile>` (or under `LANGBLINK_LIVE_DIR`): one instance with its own log, a memory reading 3 s after each state, and at
  the end always `--exit`, the profile's key deleted and a check that no instance is left. Its header lists the
  checks (`start`, `settings`, `cycle`, `bubbles`, `welcome`, `update <mode>`, `auto <mode>`).
- `dotnet run --project tools/FakeUpdateServer -- <newer LangBlink.exe> [port]` serves releases and network faults
  for `--update-url http://127.0.0.1:8765/update.json?mode=good`; the modes are in
  [UPDATE-PROTOCOL.md](UPDATE-PROTOCOL.md#testing-a-client). `build --version 99.0.0` makes the newer exe. Test on
  a copy outside `bin\`, since the update replaces the exe.
- `tools/layout-trigger` switches the layout of its own window with `ActivateKeyboardLayout`. It works only when a
  person starts it from a terminal (see the foreground lock under [Windows findings](#windows-findings)).

A bubble never takes the focus, so a test that shows only bubbles can run at any time. A test that opens the
settings window first waits with `WinTest idle 10`, so the window cannot catch keys meant for another one. A test
that needs a bubble checks `WinTest state` first; screenshots of the settings window work while locked.

## Measuring memory

```
node tools/measure.js LangBlink                                            one reading
node tools/measure.js LangBlink --every 60 --for 3600 --csv bin\idle.csv   a series
node tools/measure.js --pid <n>                                            that process only
node tools/measure.js LangBlink --dll <name>                               also whether that DLL is loaded
```

It reads "Working Set - Private" and "Private Bytes" (commit) through `typeperf`. A name sums every process of
that name. Readings are final within 0.05 MB from 1 s after a state is reached; idle threads that end 10 to 60 s
later take off up to 0.06 MB, so a reading at 3 s errs high by at most that.

Security software can change the numbers. Some products inject DLLs into processes started from certain folders,
adding about 2 MB private working set. Compare only runs from the same folder.

### Numbers

Windows 11 26100, MB of private working set / commit, measured 2026-12-05:

| LangBlink | Private WS / commit |
|---|---|
| At start, in the tray | 1.65 / 2.73 |
| Settings window opened and closed 50 times | 2.10 to 2.14 / 3.33 to 3.47, flat |
| After one update check over http | 2.16 / 3.21 |

The exe is 1,749,504 bytes (1,708 KB, 2026-12-05).

For comparison, the C++ predecessor, the C++ predecessor with Direct2D on WARP,
took 2.8 / 4.0 at start and 4.7 / 17.0 after two hours of normal work (2026-12-04). Windows trims the working set
over time, so commit is the steadier figure.

What moved the numbers:

- Workstation, non-concurrent GC and `System.GC.HeapHardLimit` of 32 MB: commit from 3.17 to 2.41 MB. The GC sizes
  its bookkeeping to the limit; the heap itself stays under 1 MB.
- `IlcDehydrate=false`: about 0.07 MB less private working set for 36 KB more exe.
- No effect: `GCgen0size`, `GCConserveMemory`, `GCRegionRange`. Worse: a smaller `GCRegionSize`.
- Plain Win32 file writes for the log instead of `System.IO` streams, to keep buffers out of the process.
- A `GC.Collect()` when the settings window closes (81 µs median). With the heap limit and the workstation GC the
  first gen0 collection comes after about 2.6 MB of allocation, so each open of the window had added about 12 KB of
  garbage counted as private memory, without end.

## NativeAOT and CsWin32 findings

- Boxing an enum (a `record` with an enum field, an enum in an interpolated string) pulls in enum formatting and
  reflection metadata: about 69 KB of exe. The parsed command line is a class for that reason.
- `Math.Round(double, MidpointRounding)` adds 66,560 bytes (its exception path formats the enum), so `Dpi.Scale`
  rounds with integers. `Math.Clamp(float)` adds nothing.
- `DateTimeOffset.UtcNow` added 54 KB; `GetSystemTimeAsFileTime` replaces it. `JsonElement.TryGetDateTimeOffset`
  added 213 KB (it brings `TimeZoneInfo`), so the manifest's `published` has a parser of its own.
  `IncrementalHash` cost 65,024 bytes more than calling BCrypt for SHA-256 directly.
- The update library adds 220,160 bytes for the protocol (about 46 KB of it `System.Text.Json`, about 38 KB enum
  formatting from its exception messages, read from the map file) and 87,552 for transport and install.
- `DirectPInvoke` pays off only when every imported DLL is bound by the linker: one lazily bound DLL keeps
  NativeAOT's lazy binder, about 50 KB. Binding the KnownDLLs alone saved 4.6 KB.
- The runtime imports `bcrypt.dll` statically (only `BCryptGenRandom`), and it is not a KnownDLL; it loads a few
  statements into `Main` in every run. `/DEPENDENTLOADFLAG:0x800` keeps it in System32: with a planted copy beside
  a probe exe, the static import loaded the copy without the flag and stopped with 0xC0000135 with it. A delay
  load ignores the flag (MSVC's helper calls `LoadLibraryEx(name, NULL, 0)`) and stays in System32 only after
  `SetDefaultDllDirectories`.
- comctl32 is delay-loaded: only the settings window needs it, and its first open loads eight more DLLs that stay.
- Control Flow Guard costs 14.8 KB of exe; kept.
- The flags are a packed byte literal (313 KB), not PNGs: decoding PNG through WIC was 54 KB smaller in the exe but
  0.12 MB more memory after 40 bubbles. A managed resource would need `GetManifestResourceStream`, so `flags.bin`
  becomes a byte literal at build time.
- CsWin32's struct COM methods throw on a failed HRESULT unless listed under `comInterop.preserveSigMethods` in
  `NativeMethods.json`.
- The tray tooltip holds at most 127 characters; a longer one throws when copied into CsWin32's fixed buffer.
- Lock and display-off detection (`WTSRegisterSessionNotification`, `RegisterPowerSettingNotification`) leave two
  more threads in the process: about 0.15 MB private working set and 0.3 MB commit.
- The native link is not reproducible yet: two clean builds give different SHA-256 values (the link timestamp).

## Windows findings

Seen on Windows 11; most first in the predecessor, and they hold for LangBlink.

- There is no cross-process event for a layout change. Of four tries each, polling the foreground thread's layout
  caught every change; `HSHELL_LANGUAGE`, a TSF sink, MSAA and IME events caught none. Hence polling, every 50 ms
  while there is input and every 250 ms after a minute without it.
- In a console the layout is read from the thread of conhost's IME window (`ImmGetDefaultIMEWnd`), not the console
  window's own thread. Seen switching both ways in cmd and in Windows Terminal.
- A newly focused thread can report a stale layout for a moment, hence the settle time after a window change and
  two equal readings before a change counts.
- An `HKL` is sign-extended on x64 (`F0AF0402` arrives as `FFFFFFFFF0AF0402`), so compare and print its low 32
  bits. A variant layout (high word `Fnnn`, such as Bulgarian Phonetic) has no registry key of its own number: it
  is the key under `Keyboard Layouts` whose `Layout Id` is `nnn`. Its name is `Layout Display Name`, a reference
  into a system DLL that `RegLoadMUIString` resolves. `LocaleNameToLCID` gives 0x1000 (`LOCALE_CUSTOM_UNSPECIFIED`),
  not 0, for a well-formed name Windows does not know.
- Windows can list a layout substituted under `Keyboard Layout\Substitutes` beside its substitute: with `Preload`
  00000402 substituted by 00040402, `GetKeyboardLayoutList` gave both `04020402` (Typewriter) and `F0AF0402`
  (Phonetic Traditional). That list is what Windows switches through, so LangBlink shows each layout in it.
- The foreground lock stops a background process from taking the foreground, so an automated tool cannot switch
  the layout of a foreground window. Unattended tests use `--simulate`.
- GDI is enough for the bubble. `UpdateLayeredWindow` with a premultiplied DIB keeps its own copy of the pixels, so
  nothing of ours stays allocated while it shows. A hardware Direct3D device costs about 30 MB, WARP about 3 MB plus
  what Direct2D adds per popup.
- Fades need a timer over remote desktop, where DWM animations are off.
- Windows drops a tray balloon silently when its `hBalloonIcon` is destroyed right after `Shell_NotifyIcon`; the
  icon must live as long as the tray icon.
- The tray menu needs `SetForegroundWindow` before `TrackPopupMenu`, or it does not close on a click elsewhere, and
  `PostMessage(WM_NULL)` after it, so that a second right click opens it again.
- A hidden top-level window receives the `TaskbarCreated` broadcast; a message-only one does not.
- Task Manager keeps its own autostart switch beside the `Run` value, under `Explorer\StartupApproved\Run`; the
  first byte is odd while the entry is disabled.
- Explorer on build 26100 ignores an outside write to `NotifyIconSettings\IsPromoted`, so an app cannot put its own
  tray icon on the taskbar; the settings link to "Other system tray icons" instead. Windows 11 never shows an icon
  from the overflow for a while either, so the first start's notification says where to find it.
- Up-down controls hide themselves when told their buddy a second time, so a second layout shows them again. A
  `WM_DPICHANGED` sent from another process does not arrive: a scale change is tested only by hand.
- Inno Setup runs `CurPageChanged` in silent mode too, and `ValueType: none` with `deletevalue` does not delete a
  `Run` value, so the uninstaller deletes it from `[Code]`. The uninstaller removes only a folder it created, not one
  that existed before the first install. `unins000.exe` returns at once and its temp copy works on, so a script
  waits for `unins000.exe` to vanish. A test's silent run carries `/SUPPRESSMSGBOXES` too, or a failure waits on a
  message box.
- Some hardening costs nothing: DLLs from System32 only, heap termination on corruption, image load policy, Control
  Flow Guard.
- For a caret position later, the sources that work: the Win32 caret for Notepad++, WinForms and Delphi; MSAA
  `OBJID_CARET` for Chromium, Chrome and Teams; Firefox shows a system caret only after `OBJID_CARET` was asked, so
  it needs a retry after 50 ms; UI Automation text selection for Windows Terminal and XAML apps. Never UI Automation
  on `Chrome_*` windows: a UIA client makes Chromium build its whole accessibility tree.

Prior art looked at: caret-lang-indicator, HoldSwitch, ahk-layout-switch, Glimule, CaretCue,
KeyboardLayoutIndicator, PowerToys, 3RVX; on macOS Input Source Pro; on Windows Layin, GlowTyping, Layout
Indicator, KeyboardPopup.
