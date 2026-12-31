# Development

LangBlink is C# on .NET 11, compiled with NativeAOT into one exe that calls plain Win32 through CsWin32.

## Build and test

Windows x64 with the .NET 11 SDK and the Visual Studio 2022 C++ build tools, which NativeAOT links with (admin
rights once). Node 22.2 or newer, Git and `gh` are needed only for the helper scripts and releases.

```
winget install --id Microsoft.DotNet.SDK.11
winget install --id Microsoft.VisualStudio.2022.BuildTools --override "--quiet --wait --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"
```

`build.cmd` runs `build/Build.proj`; in PowerShell type `.\build test`, with LangBlink closed, since Windows does not let
the build overwrite a running exe. The arguments combine.

```
build                  bin\LangBlink.exe and its .pdb
build test             also the tests of src/LangBlink.slnx
build setup            also bin\LangBlink-Setup.exe from installer\LangBlink.iss
build smoke            also runs the NativeAOT exe with scripted layout changes; it shows three bubbles
build demo             also the README pictures in docs\media; opens the settings window and tray menu of a copy
build --version 99.0.0 that version into bin\99.0.0\, for update tests
```

- Warnings are errors, trim, AOT and native linker warnings included. A pull request is ready when `build test`
  passes. The tests run on CoreCLR, so CI also runs `build smoke` on every push.
- The version lives only in `Directory.Build.props`, package versions in `Directory.Packages.props`, Inno Setup as
  the pinned `Tools.InnoSetup` NuGet package in `build/Build.proj`, so nothing needs installing.
- The tool chain goes online only for nuget.org, npm (for the flags and the icon) and github.com, with the dotnet and
  test platform telemetry turned off.

To release, set the version in `Directory.Build.props`, commit to `main` and push a tag `v1.2.3` (`v1.2.3-rc1` makes a
pre-release). The release workflow checks the tag against `main` and the version, builds, tests, attests and
publishes the exe, the setup and `update.json` ([UPDATE-PROTOCOL.md](UPDATE-PROTOCOL.md)). A failed run leaves a
draft release; delete it before running again. Verify a download with
`gh attestation verify LangBlink.exe -R dimitar-grigorov/LangBlink`.

## Repository layout

```
src/LangBlink/      the exe; folders are namespaces: Platform, Layouts, Indicator, Tray, Settings, Updates
src/AppUpdate/      the update client library, with no reference to LangBlink
tests/              xUnit tests for both
tools/Demo/         renders the README pictures with the app's own renderers
tools/DevTools/     drives the app's windows, renders review sheets, switches layouts, writes update.json
tools/FakeUpdateServer/  a release host on loopback with a mode for each failure; the update tests run it
tools/scripts/      Node: live.js (live checks), measure.js (memory), flags.js and icon.js (pictures)
installer/          the Inno Setup script
build/              Build.proj, the targets build.cmd and CI run
```

A folder in `src/LangBlink` may use only the ones listed before it, and only `App.cs` knows them all. A feature is a
folder plus a few calls in `App.cs`.

## Rules

LangBlink must never look like a keylogger to security software, and the tray must stay responsive.

- No keyboard or mouse hooks, raw input, simulated input (`SendInput`, `keybd_event`, `mouse_event`), UI Automation
  on Chromium windows or anything that reads what the user types; the app's own shortcuts would use `RegisterHotKey`.
- No network request other than the update check and a download the user agreed to.
- No `Task`, `async`, thread pool, `HttpClient`, reflection or WinForms in the exe: they cost threads, memory or
  NativeAOT size a tray app does not need.
- No blocking call into another process or the network on the UI thread.
- A setting is a field in `Settings/Settings.cs` plus its row in `Settings/Schema.cs`, which drives load, save, the
  window and the log; only values that differ from the default are stored, so a better default reaches everyone. A
  registry value name is never reused: a changed unit, type or meaning gets a new name and a step in `Migrations.cs`.
- User-facing text lives in `Strings.cs`, internal timings in `Tuning.cs` (a user cannot judge them), Win32 APIs in
  `NativeMethods.txt`.
- A decision is a pure function with a unit test; Win32 calls stay at the edges.
- Comments are one line and say why, not what.

## Running for tests

```
bin\LangBlink.exe --profile test --log bin\test.log                               own settings key and instance
bin\LangBlink.exe --profile test --simulate bg-BG,en-US --every 1200 --count 40   scripted layout changes
bin\LangBlink.exe --profile test --simulate en-US,bg-BG:00040402 --dump bin\dump  each bubble as a BMP
bin\LangBlink.exe --profile test --exit
```

- Run under a profile, never against your own settings: `--profile <name>` uses `HKCU\Software\LangBlink.<name>`
  and `%LOCALAPPDATA%\LangBlink.<name>` and never writes the autostart entry. `--simulate` replaces the layout read
  with a script (a locale, optionally `:KLID`) and makes no input; everything after the read is the real code.
- `dotnet run --project tools/DevTools` lists its commands: window commands that drive one profile's windows by
  message, `sheet` for review images, and `trigger`, which switches layouts for real when a person starts it.
- `node tools/scripts/live.js --profile <name> <check>` runs a copy of `bin\LangBlink.exe` through a check, reads its
  memory and always cleans up; the file's header lists the checks.
- `dotnet run --project tools/FakeUpdateServer -- <newer exe>` serves releases and faults for `--update-url
  http://127.0.0.1:8765/update.json?mode=good`. Test on a copy outside `bin\`, since the update replaces the exe.
- A test that opens a window first waits with `DevTools idle 10`, so it cannot take keys meant for another window.
- `node tools/scripts/measure.js LangBlink` reads private working set and commit, idle in the tray about 1.7 and
  2.7 MB; security software that injects DLLs adds about 2 MB, so compare runs from the same folder. Memory that
  grows with each repetition is a defect at any size.

## Pictures

None is edited by hand. The scripts need `npm ci --ignore-scripts` in `tools/scripts` once.

```
node tools/scripts/icon.js    app.ico and docs/media/icon.png from src/LangBlink/Assets/app.svg
node tools/scripts/flags.js   the flags, from the pinned flag-icons package
build demo                    the README's animation and screenshots
```

## Design

- One UI thread runs everything; an update check or download runs on a worker thread that reports by `PostMessage`.
- Detection polls: Windows has no event for a layout change in another process, and in tests `HSHELL_LANGUAGE`, a
  TSF sink, MSAA and IME events caught none. `LayoutReader` reads the focused thread's layout, `LayoutWatcher.Observe`
  decides when it changed, and `Activity` sets the pace.
- `BubbleRenderer` is a pure function to a premultiplied image, so tests and `DevTools sheet` render without a
  window. A layered window per monitor shows it, drawn with GDI: a Direct3D device costs about 30 MB, WARP about 3 MB.
- Every update decision is `UpdateFlow.Next(event, view)`, a pure function with a table test; the task dialog opens
  from a message of its own, so no code runs after a nested modal loop.
