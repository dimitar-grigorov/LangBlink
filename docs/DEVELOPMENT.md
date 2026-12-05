# Development

LangBlink is C# on .NET 11, compiled with NativeAOT into one exe that talks to Windows through plain Win32 generated
by CsWin32. This page covers the build, the rules, the design decisions and what was learned about Windows.

## Build and test

Windows x64 with the .NET 11 SDK and the Visual Studio 2022 C++ build tools, which NativeAOT links with (admin
rights once). Node, Git and `gh` are needed only for the helper scripts and releases.

```
winget install --id Microsoft.DotNet.SDK.11
winget install --id Microsoft.VisualStudio.2022.BuildTools --override "--quiet --wait --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"
```

`build.cmd` runs `Build.proj`; in PowerShell type `.\build test`. The arguments combine.

```
build                  bin\LangBlink.exe and its .pdb
build test             also the tests of LangBlink.slnx
build setup            also bin\LangBlink-Setup.exe from installer\LangBlink.iss
build smoke            also runs the NativeAOT exe with scripted layout changes; it shows three bubbles
build --version 99.0.0 that version into bin\99.0.0\, for update tests
```

- Close LangBlink first: Windows does not let the build overwrite a running exe.
- Warnings are errors, trim, AOT and native linker warnings included. A pull request is ready when `build test`
  passes.
- The version lives only in `Directory.Build.props`. Packages are pinned in `Directory.Packages.props`, Inno Setup
  in `Build.proj` (the `Tools.InnoSetup` NuGet package, so nothing needs installing).
- The tests run on CoreCLR; `build smoke` covers the NativeAOT exe, and CI runs it on every push.
- The tool chain goes online only for nuget.org, npm (when the flags are regenerated) and github.com. `build.cmd`
  and the workflows turn off the dotnet and test platform telemetry.

To release, set the version in `Directory.Build.props`, commit to `main`, and push a tag `v1.2.3`. The release
workflow checks that the tag is on `main` and matches the version, builds and tests, attests the exe and the setup,
and publishes them with `update.json` ([UPDATE-PROTOCOL.md](UPDATE-PROTOCOL.md)). A tag with a suffix (`v1.2.3-rc1`)
becomes a pre-release. Verify a download with `gh attestation verify LangBlink.exe -R dimitar-grigorov/LangBlink`.

## Repository layout

```
src/LangBlink/      the exe; folders are namespaces: Platform, Layouts, Indicator, Tray, Settings, Updates
src/AppUpdate/      the update client library, with no reference to LangBlink
tests/              xUnit tests for both
tools/DevTools/     drives the app's windows, renders review sheets, switches layouts, writes update.json
tools/FakeUpdateServer/  a release host on loopback with a mode for each failure; the update tests run it
tools/scripts/      Node: live.js (live checks), measure.js (memory), flags.js (regenerates the flags)
installer/          the Inno Setup script
```

A folder in `src/LangBlink` may use only the ones listed before it, and only `App.cs` knows them all. A feature is a
folder plus a few calls in `App.cs`.

## Rules

LangBlink must never look like a keylogger to security software, and the tray must stay responsive.

- No keyboard or mouse hooks, no raw input, no simulated input (`SendInput`, `keybd_event`, `mouse_event`), no UI
  Automation on Chromium windows, nothing that reads what the user types. The app's own shortcuts would use
  `RegisterHotKey`.
- No network request other than the update check and a download the user agreed to.
- No `Task`, `async`, thread pool, `HttpClient`, reflection or WinForms in the exe: they cost threads, memory or
  NativeAOT size a tray app does not need.
- No blocking call into another process or the network on the UI thread.
- A setting is a field in `Settings/Settings.cs` plus its row in `Settings/Schema.cs`. A registry value name is
  never reused: a changed unit, type or meaning gets a new name and a step in `Settings/Migrations.cs` with a test.
- User-facing text lives in `Strings.cs`, internal constants in `Tuning.cs`, Win32 APIs in `NativeMethods.txt`.
- A decision is a pure function with a unit test; Win32 calls stay at the edges.
- Comments are one line and say why, not what.

## Running for tests

Run under a profile, never against your own settings:

```
bin\LangBlink.exe --profile test --log bin\test.log                               own settings key and instance
bin\LangBlink.exe --profile test --simulate bg-BG,en-US --every 1200 --count 40   scripted layout changes
bin\LangBlink.exe --profile test --simulate en-US,bg-BG:00040402 --dump bin\dump  each bubble as a BMP
bin\LangBlink.exe --profile test --exit
```

- `--profile <name>` uses `HKCU\Software\LangBlink.<name>` and `%LOCALAPPDATA%\LangBlink.<name>` and never writes
  the autostart entry. `--simulate` replaces the layout read with a script (a locale, optionally `:KLID`) and makes
  no input; everything after the read is the real code.
- `dotnet run --project tools/DevTools` lists its commands. The window commands (`shot`, `set`, `click`, `send`,
  `state`, `idle`...) work on one profile's windows by message; the control ids are in `SettingsWindow.cs` and
  `SettingsForm.cs`. `sheet` renders the bubble, the languages' colors, the layouts or the tray icon for review.
  `trigger` switches layouts for real, and only when a person starts it (the foreground lock).
- `node tools/scripts/live.js --profile <name> <check>` runs a copy of `bin\LangBlink.exe` through a check, reads its
  memory and always cleans up; the file's header lists the checks.
- `dotnet run --project tools/FakeUpdateServer -- <newer exe>` serves releases and faults for `--update-url
  http://127.0.0.1:8765/update.json?mode=good`. Test on a copy outside `bin\`, since the update replaces the exe.
- A test that opens a window first waits with `DevTools idle 10`, so it cannot take keys meant for another window.

`node tools/scripts/measure.js LangBlink` reads private working set and commit. Idle in the tray LangBlink takes
about 1.7 MB of the first and 2.7 MB of the second; memory that grows with each repetition is a defect at any size.
Security software that injects DLLs adds about 2 MB, so compare runs from the same folder.

## Design

- One UI thread runs everything: polling, rendering, tray, settings, the update dialog and the exe swap. An update
  check or download runs on a plain worker thread that reports back by `PostMessage`.
- Detection polls, since Windows has no event for a layout change in another process. `LayoutReader` reads the
  thread with keyboard focus in the foreground window; `LayoutWatcher.Observe` (pure) waits out a settle time after
  a window change and wants two equal readings. `Activity` sets the pace: 50 ms with input, 250 ms after a minute
  idle, stopped while locked or with the display off.
- The bubble is a GNOME-style rounded rectangle. `BubbleRenderer` is a pure function to a premultiplied image, so
  tests and `DevTools sheet` render without a window. One layered window per monitor shows it through
  `UpdateLayeredWindow`; the fade is a timer, because DWM animations are off over remote desktop.
- The flags come from flag-icons. `flags.js` writes 96x72 PNGs to `src/LangBlink/Assets/Flags` for review and
  packs them into `Assets/flags.bin`, which the build turns into a byte literal mapped straight from the exe.
- Settings are `int` fields; `Schema` has one row per setting and drives load, save, clamping, the window and the
  log. Only values that differ from the default are stored, so a better default reaches everyone. Language settings
  are keyed by tag, a layout's by its KLID within the language. `SettingsVersion` stamps the key; migration steps are
  data, run in order after a one-generation backup.
- The settings window is plain Win32, created on open and destroyed on close followed by a `GC.Collect`: with the
  small heap limit each open would otherwise leave garbage counted as private memory. Every change applies at once.
- The tray icon draws only the look on show, sized for the taskbar's monitor; Explorer forgets it on restart, so it
  is added again on `TaskbarCreated` and retried while Explorer refuses it at sign-in.
- Every update decision is `UpdateFlow.Next(event, view)`, a pure function with a table test. The task dialog opens
  from a message of its own, never inside the handler that asked, so no code runs after a nested modal loop.

Ruled out: Direct2D or WARP for the bubble (megabytes; GDI costs almost nothing), WinForms or WPF (not supported
under NativeAOT), hooks or raw input (what keyloggers use, and polling catches every switch), settings for internal
timings (a user cannot judge them), WIC for the flags (smaller exe, more memory).

## NativeAOT findings

- Boxing an enum (a `record` with an enum field, an enum in an interpolated string) adds about 69 KB of formatting
  and metadata. `Math.Round(double, MidpointRounding)` adds 66 KB, `DateTimeOffset.UtcNow` 54 KB,
  `JsonElement.TryGetDateTimeOffset` 213 KB, `IncrementalHash` 65 KB over calling BCrypt.
- The linker and GC choices in `src/LangBlink/LangBlink.csproj` carry their measured effect in comments.
- CsWin32's struct COM methods throw on a failed HRESULT unless listed under `preserveSigMethods`. The tray tooltip
  holds at most 127 characters; a longer one throws in CsWin32's fixed buffer.

## Windows findings

- Of four tries each, polling the foreground thread's layout caught every change; `HSHELL_LANGUAGE`, a TSF sink,
  MSAA and IME events caught none.
- In a console the layout is on the thread of conhost's IME window (`ImmGetDefaultIMEWnd`), not the console's.
- A newly focused thread can report a stale layout for a moment.
- An `HKL` is sign-extended on x64; compare its low 32 bits. A variant layout (high word `Fnnn`) is the key under
  `Keyboard Layouts` whose `Layout Id` is `nnn`. `LocaleNameToLCID` gives 0x1000, not 0, for an unknown name.
- `GetKeyboardLayoutList` can list a substituted layout beside its substitute; it is what Windows switches through.
- A hardware Direct3D device costs about 30 MB and WARP about 3 MB; `UpdateLayeredWindow` keeps its own copy of the
  pixels, so nothing of ours stays allocated.
- A tray balloon is dropped silently when its icon is destroyed right after `Shell_NotifyIcon`. The tray menu needs
  `SetForegroundWindow` before `TrackPopupMenu` and `PostMessage(WM_NULL)` after it.
- A hidden top-level window receives `TaskbarCreated`; a message-only one does not.
- Task Manager's autostart switch is under `Explorer\StartupApproved\Run`; an odd first byte means disabled.
- Explorer ignores an outside write to `NotifyIconSettings\IsPromoted`, so an app cannot pin its own tray icon.
- Up-down controls hide when given their buddy twice. A `WM_DPICHANGED` sent from another process does not arrive.
- Inno Setup runs `CurPageChanged` in silent mode too, and `deletevalue` does not delete a `Run` value, so the
  uninstaller does it in `[Code]`. `unins000.exe` returns at once while its temp copy works on.
