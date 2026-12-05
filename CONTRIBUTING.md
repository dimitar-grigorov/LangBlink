# Contributing

Bug reports and pull requests are welcome. For a larger change, open an issue first so we can agree on the
approach. A security problem goes through [SECURITY.md](SECURITY.md), not an issue.

## Build and test

[DEVELOPMENT.md](docs/DEVELOPMENT.md) has the tools and the commands. In short: close LangBlink, run `build test`,
and a change is ready when it passes with no warnings (trim and AOT warnings included). Run the app for tests under
`--profile test`, never against your own settings. The design is in [ARCHITECTURE.md](docs/ARCHITECTURE.md).

## What LangBlink never does

These keep it from looking like a keylogger to security software, and keep the tray responsive. A pull request
that breaks one is not merged.

- No keyboard or mouse hooks, no raw input, no simulated input (`SendInput`, `keybd_event`, `mouse_event`), no UI
  Automation on Chromium windows, nothing that reads what the user types. The app's own shortcuts would use
  `RegisterHotKey`.
- No network request other than the update check and the download the user agreed to.
- No `Task`, `async`, thread pool, `HttpClient`, reflection or WinForms in the exe.
- No blocking call into another process or the network on the UI thread.

## Code rules

- A setting is a field in `Settings/Settings.cs` plus its row in `Settings/Schema.cs`; a language's setting is a
  field of `LanguageSettings` plus its row in `Schema.LanguageRows`.
- A registry value name is never reused with another meaning. A changed unit, type or meaning gets a new name and a
  step in `Settings/Migrations.cs` with a test.
- Every text the user sees lives in `Strings.cs`.
- A decision is a pure function with a unit test; Win32 calls stay at the edges.
- Internal constants go in `Tuning.cs`, not into settings.
- A new Win32 API goes into `NativeMethods.txt` for CsWin32, not into a hand-written `DllImport`.
- Comments are one line and say why, not what the code does.
