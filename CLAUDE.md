# LangBlink

Windows tray app that shows the keyboard language for a moment when it changes. C# on .NET 11 NativeAOT, plain
Win32 through CsWin32, built by `tools/build.js`.

- Start with [docs/ROADMAP.md](docs/ROADMAP.md): the steps in order, the owner checks, the open decisions. Update
  it when a step is done or a decision is made.
- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) is the design; [docs/UPDATE-PROTOCOL.md](docs/UPDATE-PROTOCOL.md)
  the update rules shared with other apps; [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) machine setup, test tools,
  measurements and Windows findings with their evidence.
- `D:\Open Source\LangCue` is the C++ predecessor: read-only reference, port from it, never edit it.
  `reference/gnome/` is the look to copy, also read-only.

## Build and done

- `build test` with LangBlink closed. A change is done when it passes with no warnings (trim and AOT warnings
  included) and the roadmap step's Verify lines and memory gates hold.
- Measure with `node tools/measure.js LangBlink` and write the number with its date into DEVELOPMENT.md. Note
  whether the security product's DLL was loaded; compare only runs from the same folder.
- A failed gate or a blocked step is reported, not worked around.
- A file or folder the permission check does not let you delete is moved to `D:\_delete` instead.

## Never

- Keyboard or mouse hooks, raw input (`RIDEV_INPUTSINK`), simulated input (`SendInput`, `mouse_event`,
  `keybd_event`), UI Automation on `Chrome_*` windows, anything that reads what the user types. The only way to
  react to a key combination is `RegisterHotKey` for the app's own shortcuts.
- A blocking call into another process or the network on the UI thread.
- `Task`, `async`, the thread pool, `HttpClient`, reflection or WinForms in the exe.
- A network request other than the update check and the download the user agreed to.
- A push the owner did not ask for in their last message. A commit only when the owner asked for it, or under
  a standing permission the owner gave for the session (such as one local commit per verified roadmap step).

## Testing

- Run the app under `--profile test` (its own registry key and instance); never touch `HKCU\Software\LangBlink`.
- Layout changes come from `--simulate`, the app's own windows are driven by messages (`tools/WinTest`).
- A test that shows only bubbles runs at any time (the bubble never takes the focus). A test that opens a window
  waits for 10 s without user input first, so the window cannot take keys meant for another one (owner, 2026-12-04).
- Screenshots only of LangBlink's own windows.
- If the endpoint security flags anything, stop and find out why.
- Helper scripts are Node `.js`, never `.ps1`.

## Code

- A setting exists only as a field in `Settings/Settings.cs` plus its row in `Settings/Schema.cs`. A registry
  value name is never reused with another meaning: a changed unit, type or meaning gets a new name and a step in
  `Settings/Migrations.cs` with a unit test. A changed default needs no step.
- Internal tunables are constants in `Tuning.cs`, not settings.
- Every text the user sees lives in `Strings.cs`.
- A decision is a pure function with a test (`Observe`, `Place`, `Render`, the schedule); Win32 calls stay at the
  edges.
- A new Win32 API goes into `NativeMethods.txt`; no hand-written `DllImport` in the exe.
- Comments: one line, the non-obvious why, not what the code does. Two or three lines only at a truly complex spot.
- Before writing something new, look at how LangCue or the neighbouring file does it, at similar projects in
  `D:\Open Source` (for Win32 details `win32/vanara` and `win32/microsoftdocs-win32`) and at Microsoft's
  documentation: to learn from, not to depend on.

## Asking the owner

The owner runs several tasks at once and does not carry this one in their head. A decision or a visual check is
put as one question that stands on its own:

- what it is about, in plain words;
- an example: a mock-up, a concrete value, or what they will see;
- for a visual check, the exact line to run in PowerShell or the full path of the file to open, and what they
  should see;
- your recommendation, and what a yes changes.

One question at a time, the thing they must do first. No labels coined in the session; link the file or name the
setting. The owner checks in the roadmap are written this way: use them as they are.
