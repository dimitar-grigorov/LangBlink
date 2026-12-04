# Roadmap

State on 2026-12-04: steps 1 to 4 are done (the build skeleton; the app shell with tray icon, menu, command line
and single instance; layout detection with `--simulate`; the bubble with the code), and so are the defects the
review found in the exe (a crash line in the log, retries of the tray icon and the lock messages, the session's
display state): 848 KB, 1.6 MB private working set at start. Steps 10 and 11 are done too (the update library:
protocol logic, WinHTTP transport, verified download and the exe swap, with the fake update server; done early in
a git worktree with the owner's leave for a second agent). Owner check 1 waits for the owner. The review the owner
asked for (architecture, organisation of code and documents, this plan; 2026-12-04) marked its changes to the
plan "review" below. In progress, at the owner's word to run more subagents (2026-12-04), each in its own
worktree: step 5's first sitting (the settings model) and the update library's defects listed under step 12.
`reference/gnome/` is the look to copy; the owner removes it later. The design is in [ARCHITECTURE.md](ARCHITECTURE.md). Work the steps in
order; update this file when a step is done or a decision is made, and remove what is finished.

## How to work a step

- Each step is one sitting. It is done when its **Verify** lines pass and `build test` is green.
- Memory gates are private working set from `node tools/measure.js LangBlink`, read 10 s after the state is
  reached, **without** the security product's DLLs. When `measure.js` reports the DLL loaded, add 2.2 MB (4.3 MB for
  commit). Record each measured number with its date in [DEVELOPMENT.md](DEVELOPMENT.md) and in the memory budget
  table of ARCHITECTURE.md.
- Tests run under `--profile test`, never against the owner's settings.
- A step marked **Owner check** stops there after its own verification: put the block to the owner as written and
  go on with steps that do not depend on the answer.
- A failed gate is reported, not worked around.
- Each step reports the exe size. Under the 2 MB gate, steps 5, 7 and 9 share about 300 KB: 848 KB now, up to
  450 KB for flags and 400 KB for the updater (review, 2026-12-04).

## Steps to the first release

The order: the bubble and its settings first (steps 1 to 7), then the installer so the owner can live with it
(8), the settings window's look (9), the updater (10 to 12), hardening and the release (13 to 15). The updater
is complete before the first build that reaches anyone but the owner. The tray icon's styles come right after
the release (step 16): they need the owner's eye and nothing else waits for them.

> **Owner check 1: the bubble's look and the first real switches.**
> *What it is about:* the bubble now exists with the language code only, no flag yet. It should look like your
> GNOME bubble (`reference\gnome\bubble.png`) without the flag: bold white code on a dark rounded rectangle,
> a little below the middle of the screen, 0.8 s, then a short fade.
> *Run:* `& "D:\Open Source\LangBlink\bin\LangBlink.exe"` and switch the layout a few times in Notepad, in cmd, in
> Windows Terminal and in a browser, once over remote desktop. Then open
> `D:\Open Source\LangBlink\bin\sheet-bubble.bmp`.
> *You should see:* a bubble on every switch, on the monitor with the active window, never taking focus. In the
> sheet: the same bubble at three scales, in dark and light colours.
> *Question:* is the look right, or what should change (size, weight of the font, roundness, position)?
> *Recommendation:* accept when it reads as the GNOME bubble; fine tuning costs little now and more after the
> settings window exists.
> *A yes:* fixes the constants in `BubbleStyle` and step 6 builds the flag on top.

### 5. Settings without a window

Two sittings (review): first the model with its tests (`Settings`, `Schema`, `SettingsStore`, `Migrations`,
`Autostart`), then the wiring (`App.ApplySettings`, the parts reading the settings, the two rules, the tray menu).

- **From step 4:** `BubbleStyle` already uses the settings' names (`Opacity`, `TextSize`, `BorderWidth`,
  `PositionX`, `PositionY`, `DurationMs`, `FadeOutMs`); `Theme` picks `BubbleStyle.Dark` or `.Light`. The
  window-change and full-screen rules go where the comment in `App.OnLayoutChanged` marks the spot.

- **Build:** `Settings/Settings`, `Schema` (all rows of both tabs), `SettingsStore` (non-default storage, clamp,
  `State` subkey, profiles), `Migrations` (the step list with version 1, `ISettingsBag`, backup, stamping),
  `Autostart`. `App.ApplySettings`; the bubble, the watcher and the tray read the settings. `FullScreen` and the
  window-change rule. Tray menu: "Show the indicator", "Start with Windows".
- **Port from LangCue:** `settings/*`, `app/autostart.cpp`, `tests/settings_test.cpp`.
- **Verify:** unit tests: load over defaults, clamp, only non-defaults written, a fresh key is stamped without
  steps, a made-up step (rename, convert, remove) on an in-memory bag, a step is not repeated after a simulated
  crash, a newer stamp is left alone, a backup is written once. `reg add "HKCU\Software\LangBlink.test" /v Opacity
  /t REG_DWORD /d 25 /f`, then `bin\LangBlink.exe --profile test --simulate bg-BG,en-US --count 1 --dump bin\dump`:
  the dumped background pixel has alpha 64.
- **Verify, added by the review:** whether a change shows a bubble is one pure function (the `Indicator` setting,
  the reason of the change with `ShowOnWindowChange`, the full-screen state with `HideInFullScreen`, a preview
  always) with a unit test per row; `--simulate` cannot test it, since its changes all count as the user's switch.
  `Autostart` against a scratch key: on, off, switched off in Task Manager (first byte odd), a `Run` value that
  points at another exe. The theme choice ("Match Windows" from a given app mode) is tested here, where `Theme` is
  wired, not in step 9.
- **Risk (review):** "switched" against "window changed" is new in LangBlink (LangCue's watcher had no reason) and
  has only been seen in unit tests and under `--simulate`. A probe of `LayoutWatcher.Observe` (2026-12-04) showed:
  when some other window holds the foreground for longer than the settle time between the old layout and the new
  one (a language picker, perhaps the taskbar's indicator), the change is reported as "window changed", and so is
  a switch made within 300 ms after another window came to the front. With "Also show when switching to a window
  with another language" off, such a switch would show no bubble. The hand check below finds out which real
  switches are affected, before the rule is built on it.

> **By hand at step 5: how real switches are named, and two special windows.**
> *What it is about:* LangBlink tells "you switched the language" from "another window with another language came
> to the front", and step 5 adds a setting that hides the bubble for the second. A switch of yours must never be
> taken for the second. The same run shows whether the bubble appears over an elevated window and over the Start
> menu, which no automated test can see (moved here from the release checklist: a no there changes the design, so
> it is better known early).
> *Run:* `& "D:\Open Source\LangBlink\bin\LangBlink.exe" --profile test --log "D:\Open Source\LangBlink\bin\hand.log"`
> then, in Notepad, switch the language five ways with a few seconds between them: your keyboard shortcut; Win+Space
> pressed once; Win+Space with Win held for two seconds before letting go; a click on the language indicator of
> the taskbar and on a language there; the shortcut right after Alt+Tab to another window. Then switch once in Task
> Manager started as administrator, and once with the Start menu open; if you use remote desktop, once there too. Close with
> `& "D:\Open Source\LangBlink\bin\LangBlink.exe" --profile test --exit`.
> *You should see:* a bubble each time. The agent then reads `hand.log`: every one of the first five should end in
> `switched`.
> *Question:* did a bubble appear every time?
> *Recommendation:* none needed; this is a measurement.
> *A yes with five `switched` lines:* the rule is built as planned. Otherwise the agent reports which way of
> switching was misread, and the rule waits for a fix of the watcher.

### 6. Flags

- **Build:** `tools/flags.js` (pinned flag-icons version, 4x3 SVG to 96x72 PNG, pack to `flags.bin`),
  `assets/flags/*.png`, `Indicator/Flags` (index lookup, WIC decode and scale, cache), the renderer's flag part and
  the `Content` setting, `THIRD-PARTY-NOTICES.txt` with the MIT text. Extend `tools/Sheet`: flag and code, code
  only, flag only for BG, US, GB, DE, RU, JP, plus a locale without a country.
- **From step 4:** `BubbleRenderer.Render` takes only the code string, so the flag needs a content type. Put
  `tools/Sheet` into `LangBlink.slnx` so that `build test` compiles it.
- **Network:** the owner allowed `tools/flags.js` to download pinned `flag-icons` and `@resvg/resvg-js` from
  registry.npmjs.org (2026-12-04).
- **Format:** the owner asked whether PNG is the best choice, and not to overdo the comparison. Use palette PNG at
  maximum compression where it is smaller than plain PNG, and report the pack size and the memory WIC adds. The
  app icon's frames are PNG too, so the tray icon loads WIC at start already: try BMP frames for its small sizes
  and measure whether WIC then stays out until the first flag.
- **Verify:** unit tests: country lookup for known and unknown codes, the fallback to the code, the flag region of
  a rendered BG bubble has white, green and red rows. Simulate 40 changes over four locales.
  **Gates:** exe grows by at most 450 KB over step 5; private working set after the run at most start + 1.0 MB.
  If the size gate fails, repack at 64x48. If the memory gate fails, decode through `CreateIconFromResourceEx`
  (PNG into an icon, no COM) with an area-average scale in our code, and measure again.
- **Review, 2026-12-04:** that second fallback probably keeps `windowscodecs.dll` in the process, since Windows
  decodes a PNG icon with it (inferred from the tray icon's PNG frames loading WIC at start; not measured). If so,
  the fallback that needs no DLL at all is a pack of our own: each flag as a palette and run lengths, written by
  `tools/flags.js` and decoded and scaled by our code, about 40 lines. Flat flags pack well that way; measure the
  pack against the PNG one before choosing. WIC is COM: whatever DLL only the flags need (`windowscodecs`, and
  `ole32` if nothing else needs it by then) is delay-loaded like wtsapi32, so the numbers at start do not move;
  add "private working set at start unchanged against step 5" to the gates.

> **Owner check 2: the flags.**
> *What it is about:* flags come from the MIT-licensed flag-icons set, shown left of the code as flat 4:3
> rectangles with slightly rounded corners. GNOME draws a waving emoji flag; ours is flat.
> *Open:* `D:\Open Source\LangBlink\bin\sheet-bubble.bmp`, then run
> `& "D:\Open Source\LangBlink\bin\LangBlink.exe" --profile look --simulate bg-BG,en-US,en-GB,de-DE --every 2000 --count 8`.
> *You should see:* in the sheet, rows for "flag and code", "code only" and "flag only"; live, eight bubbles two
> seconds apart with the Bulgarian, US, UK and German flags.
> *Question:* is the flag's size against the text right, and is the flat style acceptable? The measured cost is
> in the step's report (exe size and memory).
> *Recommendation:* accept the flat style; it stays sharp at every scale.
> *A yes:* closes the bubble's design. A no on the style means another flag set, with the licence check repeated.

### 7. Settings window, Basic tab

- **Build:** `Settings/SettingsWindow` and `SettingsForm` (tab control, rows from the schema, instant apply,
  preview on every change, "Reset all to defaults", DPI change, keyboard access), opened by `--settings`, a second
  start and a left click on the tray icon. `tools/WinTest`: `shot <window class> <file.png>` with `PrintWindow`,
  `click <class> <control id>`, `set <class> <control id> <value>`, `wait <class>`, for windows of LangBlink only.
- **Port from LangCue:** ideas from `app/settings_form.cpp` and `settings_window.cpp`, `tools/shot.cpp`.
- **Verify:** after one minute without user input: open with `--profile test --settings`, `WinTest set` the
  opacity to 25 and the content to "Code only", then `reg query "HKCU\Software\LangBlink.test"` shows `Opacity`
  0x19 and `Content` 0x1; "Reset all to defaults" leaves only `SettingsVersion`. The log shows a preview bubble
  per change. `WinTest shot` saves `bin\settings-basic.png`.
  **Gates:** window open at most start + 2.5 MB; 30 s after closing at most the value before opening + 0.5 MB.
  If the second gate fails, move the window into its own process as ARCHITECTURE.md describes.
- **Review, 2026-12-04:** two sittings: `tools/WinTest` with the empty window that opens, closes and scales, then
  the rows and instant apply. The DLLs only the window needs (`comctl32`, and `uxtheme` or `dwmapi` if used) are
  delay-loaded, or binding them at load time would bring them in at every start; add "private working set at
  start unchanged against step 6" to the gates. Opening must do nothing when the window is already open: the tray
  icon reports a key press on it twice (`NIN_KEYSELECT`).

### 8. Installer

The setup from this step is for the owner's machine only: it has no updater yet, and whoever installed it would
stay on it. Nothing is handed to anyone else before step 12 is done.

- **Before building:** look at how popular .NET desktop apps with Inno Setup set up their installer, and at Inno
  Setup's own documentation (owner, 2026-12-04).
- **Build:** `installer/LangBlink.iss` as described in ARCHITECTURE.md; `build setup`.
- **Port from LangCue:** `installer/LangCue.iss`.
- **Verify:** `build setup` produces `bin\LangBlink-Setup.exe`. Only when `reg query
  "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\LangBlink_is1"` finds nothing (no real install to
  disturb): run the setup with `/VERYSILENT /AUTOSTART=0`, check the exe in `%LOCALAPPDATA%\Programs\LangBlink`,
  the Start menu shortcut, no `Run` value; run it again with `/AUTOSTART=1` and check the `Run` value; run
  `unins000.exe /VERYSILENT` and check that the folder, the shortcut and the `Run` value are gone and
  `HKCU\Software\LangBlink` was left alone.
- **Verify, added by the review:** the upgrade with the app running, which is what every later setup does: start
  the installed `LangBlink.exe`, run the setup again with `/VERYSILENT`: the old process is gone before the exe is
  replaced, a new one runs afterwards, the `Run` value is as it was. The same for `unins000.exe /VERYSILENT` with
  the app running. An agent never starts the installed copy without a profile (that is the owner's settings key):
  either this run becomes part of owner check 3, or the setup also closes a copy started with `--profile` (Inno
  Setup's close-applications step works on any process using the file) and the agent tests it with such a copy.
  `--exit` closes only the instance without a profile, so the setup must cope with a file in use either way.
  A second start or `--exit` during the first one's start-up is lost: the mutex is held before the window exists,
  so `--exit` returns 1 while the exe is still in use (review, reasoned); `Instance.Signal` should wait briefly for
  the window.

> **Owner check 3: the installer by hand.**
> *What it is about:* the silent paths are tested; the wizard's pages need a person.
> *Run:* `& "D:\Open Source\LangBlink\bin\LangBlink-Setup.exe"`.
> *You should see:* no admin prompt; a ready page, a short progress, then a finish page with two ticked boxes,
> "Start LangBlink when I sign in to Windows" and "Launch LangBlink now". Afterwards LangBlink runs, is in the
> Start menu and under Apps in Windows Settings. Uninstall from there asks "Also delete your LangBlink
> settings?" with No as the default.
> *Question:* are the pages and texts right? Windows may show a SmartScreen warning because the setup is not
> signed; that is the code signing decision below.
> *A yes:* the installer is ready; you can use LangBlink daily from here on, and it goes to colleagues after the
> updater (step 12).

### 9. Settings window: look, Advanced tab, the rest of the tray

- **Build:** a pass over the window's look (spacing, alignment, group titles, tab order, 100 to 200 % scaling),
  the Advanced tab rows, "Hidden" tray icon with the hint text, the complete tray menu, high contrast
  colours, the diagnostic log switch and "Open log folder", the "updated from" and first-run notices.
- **Verify:** unit tests for the theme choice. With `TrayStyle` 3 in the test profile the log says no icon was
  added, and a second start with the same profile opens the settings window (`WinTest wait`).
  `WinTest shot` saves `bin\settings-advanced.png`.

> **Owner check 4: the settings window.**
> *What it is about:* the window has two tabs. Basic: where the indicator appears, its content (flag and code,
> code only, flag only), position, colours, opacity and sizes, start with Windows, update check. Advanced:
> duration, fade-out, behaviour, tray icon, automatic updates, log. Every change applies at once and shows a
> preview bubble; there is no OK or Cancel.
> *Run:* `& "D:\Open Source\LangBlink\bin\LangBlink.exe" --settings` and change a few values. Screenshots are in
> `D:\Open Source\LangBlink\bin\settings-basic.png` and `settings-advanced.png`.
> *You should see:* a standard light Windows window with two tabs; the bubble previews on your monitor at each
> change; "Reset all to defaults" at the bottom.
> *Question:* is each setting on the right tab, are the labels clear, is anything missing or too much?
> *Recommendation:* judge the labels as a colleague who has never seen the app would.
> *A yes:* freezes the registry value names; after the first release a rename needs a migration step.

### 12. Updates in the app

- **Build:** `Updates/UpdateController` (hourly tick, worker thread, result message, swap on the UI thread,
  restart with `--restarted`, `DisplayVersion`), `UpdateDialog` (question, progress, error), the notification
  path, the tray menu item, "Check now", `--update-url`.
- **From steps 10 and 11:** `Check` and `Download` block, so they run on the worker thread, which also gets the
  progress. A new install's first start calls `UpdateSchedule.StampFirstStart`. After `ExeSwap.Apply`, start the
  new exe with `--restarted`; the new process waits for the old one itself, since `Cleanup` retries `.old` for only
  about 2 s. `NoWriteAccess` means offering the manifest's page; `RateLimited` carries `RetryAt` for
  `UpdateSchedule`. If `Apply`'s rollback fails too, only `.old` remains and the error says so.
- **Known gaps of the library (step 11):** Cancel is read between WinHTTP steps, so a stalled step ends only at its
  timeout (at most 30 s); a proxy that asks for authentication (407) is not answered; any 403 with
  `X-RateLimit-Reset` counts as a rate limit; mode `noasset` offers an `arm64` asset, which would match on an ARM64
  machine.
- **Found by the review in the library (2026-12-04), to fix here; proposed, not decided:**
  - Plain http to this machine is accepted everywhere, not only in tests: in a manifest's `url` and `page` and
    as the target of a redirect from an https host (`UpdateSource.IsAllowedUrl`; a manifest with
    `http://127.0.0.1:9/x.exe` parsed as available in a probe). A release host could point the client at a
    service on the user's machine. Allow it only when the manifest's own URL is on this machine, and say so in
    UPDATE-PROTOCOL.md.
  - A manifest may name any `size` (1 TB passed in a probe) and `Download` writes until then or for 10 minutes.
    Give the client a cap the app sets, 100 MB by default.
  - `ExeSwap.Apply` gives up at the first failure. With `.new` held open by another program for a moment (a
    scanner; a probe held it without delete sharing) the swap failed with error 32, rolled back correctly, and
    left `.new` behind although the comment says none is left. Try the second rename a few times over a second
    before rolling back, and name the leftover in the error.
  - `UpdateClient.Download` reports `NoWriteAccess` ("offer the page") for every access-denied error, also when
    only an old `.new` is read-only (probe). Delete a leftover `.new` first and keep `NoWriteAccess` for a folder
    that cannot be written.
  - A `progress` callback that throws leaves `.new` behind (probe); delete it in the `finally`.
  - A manifest under a newer protocol without `page` gives "available" with nothing to offer (probe): the app
    falls back to its own releases page.
  - `UpdatePolicy.Decide` answers "install" at every due check while "Install updates without asking" is on,
    also after that version failed to install (no write access, a wrong hash). Announce it once instead.
  - `UpdateManifest` copies the downloaded buffer before parsing (`UpdateManifest.cs:88`): pass it as it is,
    64 KB less garbage per check.
- **Risks the review adds (2026-12-04):**
  - *Memory after a check.* WinHTTP over https brings its own DLLs (TLS, certificates, sockets) and thread pool
    threads into the process, and none of it leaves. The loopback tests do not show this. Measure a check against
    a real https URL in the first hour of this step. If the gate of + 1.0 MB fails: run the check and the
    download in a short-lived second process of the same exe (the result through its exit code and the `State`
    subkey), the same move ARCHITECTURE.md plans for the settings window.
  - *Binding.* Add `winhttp` and `bcrypt` to `DirectPInvoke`, or NativeAOT's lazy binder comes back (about 50 KB,
    DEVELOPMENT.md), and delay-load `winhttp.dll`, or it loads at every start. Gate: private working set at start
    unchanged against step 9.
  - *The notes are text from the network.* A task dialog with hyperlinks enabled reads `<a href>` in its content,
    expanded text and footer (Microsoft's `TASKDIALOGCONFIG` page warns about unsafe sources). Show `notes` with
    the angle brackets made harmless or in a dialog without hyperlinks, and on a click open only the manifest's
    `page`, never the link's own target.
  - *Start order.* `ExeSwap.Cleanup` runs only after the instance is claimed: a second start must not delete the
    `.new` the first one has just verified.
  - *The restart.* The new process gets the old one's `--profile`, `--log` and `--update-url`. When the new exe
    does not start, the old process is still running from `.old`: say so in a notification, as LangCue did, and
    decide here whether to swap back (the library has no call for that yet).
  - *The end of the session.* The swap and the restart must not start once `WM_QUERYENDSESSION` has arrived.
- **Port from LangCue:** `app/update_flow.cpp`, `update_dialog.cpp`, `Restart` and `Notify` in `app.cpp`.
- **Verify, added by the review:** with `noasset` and with `protocol2` the dialog offers the page and installs
  nothing; with `ratelimit` the log names the time of the next check; with "Install updates without asking" set in
  the test profile and `good`, the swap happens without a dialog; a second "Check now" while the dialog is open
  opens no second dialog.
- **Verify:** build a second exe with version 99.0.0 (`build` with the version property overridden) and serve it
  with the fake server. Copy `bin\LangBlink.exe` to a temp folder and start it with `--profile test --update-url
  http://127.0.0.1:8765/update.json?mode=good`. Trigger "Check now" by message; `WinTest shot` the dialog to
  `bin\update-ask.png`; press "Update and restart" with `TDM_CLICK_BUTTON`: within 30 s a LangBlink process runs
  whose file version is 99.0.0 and no `.old` is left. Repeat with `badhash` (error page, version unchanged) and
  `slow` (Cancel leaves the old exe). **Gates:** exe grows by at most 400 KB over step 9; 30 s after a check at
  most the value before + 1.0 MB. If the size gate fails, replace `System.Text.Json` with a port of LangCue's
  `update/json.cpp`. `tools/build.js` passes no MSBuild property through yet; the 99.0.0 build needs that. The
  size gate is tight: the library alone adds about 300 KB to a probe (DEVELOPMENT.md, NativeAOT findings), before
  the controller and the dialog.

> **Owner check 5: the update question.**
> *What it is about:* when a newer version is found, LangBlink asks once in a small dialog: "LangBlink 0.2.0 is
> available", buttons "Update and restart" and "Not now", a link "What is new". In full screen it sends a
> notification instead. After "Not now" it does not ask again about that version; the tray menu keeps the offer.
> *Open:* `D:\Open Source\LangBlink\bin\update-ask.png`.
> *You should see:* the dialog as described, with the app icon.
> *Question:* is the wording right, and is asking once per version the behaviour you want for all your apps?
> *Recommendation:* yes; it is what LangCue did and it cannot nag.
> *A yes:* fixes this rule in UPDATE-PROTOCOL.md for the Delphi client too.

### 13. Robustness and the long idle run

- **Build:** fixes only. Check DPI change and a second monitor in code paths with unit tests where pure; session
  lock and display off stop the timer (log lines); explorer restart handled by `TaskbarCreated`.
- **Publish settings:** the owner asked whether they are too aggressive (2026-12-04). Weigh each against what it
  costs in diagnosis: the 32 MB heap limit (an out-of-memory crash instead of growth), no stack trace data (crash
  logs without method names), system resource keys (exception messages as keys). Keep one only when its measured
  saving is worth that.
- **Threads:** lock and display-off detection leave two Windows threads, about 0.15 MB private working set and
  0.3 MB commit (step 3). Look for a cheaper way if the start gate (2.0 MB) gets tight. One way (review, a
  suggestion): drop both notifications and let the idle poll slow down instead, 250 ms after a minute without
  input and 1 s after five. The process then wakes once a second while locked instead of never, and loses the two
  threads, the wtsapi32 delay load and the question which display state counts over remote desktop.
- **Crashes (review):** the crash line in the log names the exception's type and message but no method. Keep
  each release's `LangBlink.pdb` (step 14) and log the exception's stack addresses, so a crash can be read against
  it; test once with a thrown exception under `--profile test`.
- **Start-up DLLs (review):** list what a fresh start has loaded (`tasklist /m /fi "imagename eq LangBlink.exe"`)
  and delay-load what the first bubble does not need (`ole32` serves only the default log path today). Record the
  list and the gain in DEVELOPMENT.md.
- **Log (review):** `Platform/Log` (rotation, truncation) has no test; add one against a temp file.
- **Verify:** start with `--profile test`, then `node tools/measure.js LangBlink --every 60 --for 3600 --csv
  bin\idle.csv`. **Gate:** after one hour at most start + 0.5 MB, commit flat within 0.5 MB.
  After using everything once (40 bubbles with flags, the settings window opened and closed): at most 5.0 MB.

### 14. CI, release workflow and documents

- **Build:** `.github/workflows/ci.yml` and `release.yml` as described in ARCHITECTURE.md, actions pinned by
  commit hash as in LangCue. Bring README.md up to what was built; remove "in development" only at the release.
  Two loose ends from step 1: the native link is not reproducible (the link timestamp; try the linker's
  `/Brepro`), and the version resource gives `LangBlink.dll` as the original file name. Open decision 8 (JavaScript
  in the build and CI) is settled before the workflows are written.
- **From the owner (2026-12-04):** a README read at a glance: what it does, a small GIF of the bubble appearing and
  fading (rendered from our own frames), install in a line or two, a short privacy note, the licence, a settings
  screenshot further down; no milliseconds and such. Settings, install folder, updates, command line and the
  privacy details go to one document for those who want them; building goes to DEVELOPMENT.md. DEVELOPMENT.md says
  which tools the build and the release need and which are only for development, and in a line what
  `NativeMethods.txt` is (CsWin32's list of the Win32 APIs to generate; `D:\Open Source\win32\vanara` is the lookup
  for constants and structs). Before writing the workflows, look at how popular .NET desktop apps build and
  release, and at GitHub's and Microsoft's guidance; the owner's `dimitar-grigorov/vss2git` is one reference, older.
- **Review, 2026-12-04:** the unit tests run on CoreCLR in Debug, so nothing automated runs the NativeAOT exe:
  a trimmed-away path or a DLL that does not bind would pass CI. Add a smoke run of the published exe to CI:
  `bin\LangBlink.exe --profile ci --log bin\ci.log --simulate bg-BG,en-US --count 3 --dump bin\ci-dump`, wait,
  `--profile ci --exit` with exit code 0, three BMP files and three `change` lines (it shows three bubbles, so it
  is for the runner, not for `build test` on the owner's machine). The release keeps `LangBlink.pdb` as a
  workflow artifact. `tools/manifest.cs` refuses an exe whose version resource is not the `--version` it was
  given, so a release cannot offer a file that would be offered again after it was installed. The workflows can
  do without any script of ours: `dotnet msbuild src/LangBlink/LangBlink.csproj -getProperty:Version` prints the
  version (checked 2026-12-04), and `build.js` is three commands; this is one more option for open decision 8.
- **Documents (review, 2026-12-04; proposals for the owner, put to them with the README):** one home per fact,
  linked from the others (the "never" list is in five places, the settings table in two, the polling numbers in
  four, measured memory in three); the memory budget table keeps the gates only; DEVELOPMENT.md's NativeAOT
  findings get their own heading; the later ideas below become a list.
- **Verify:** `gh workflow run` is not possible before a push, so: validate both files with `gh api` after the
  owner pushes, and watch the first CI run with `gh run watch`. The release workflow's first real run is the
  release itself; a tag `v0.1.0-rc1` exercises it as a pre-release first.

### 15. First release, v0.1.0

Needs the owner: the decisions "Licence", "Repository visibility" and "Windows 10" below, owner checks 1 to 5, the
hand check of step 5, and the push of the tag. Checklist:

- LICENSE in the repository, named in the installer and the README.
- The repository is public (the update check reads it without a token).
- A run on Windows 10 22H2: install, switch layouts, settings, uninstall.
- The README's privacy section names everything the app reads: besides the window in front and its layout also
  the time of the last input, whether the session is locked and whether the display is on (review).
- Tag `v0.1.0-rc1`, check the workflow, the assets and `gh attestation verify LangBlink.exe -R
  dimitar-grigorov/LangBlink`; then `v0.1.0`.
- Install 0.1.0 from GitHub, publish 0.1.1 and watch the update arrive from the real host.

## After the first release

16. **Tray styles.** The code as text on a transparent background and the flag, as `TrayStyle` choices.
    `tools/Sheet` renders both at 16, 20, 24 and 32 px on a light and a dark taskbar colour into
    `bin\sheet-tray.bmp` for the owner to judge before anything ships.
17. **Caret placement.** The module in `Indicator/Caret/` behind the two caret choices of the `Indicator`
    setting, ported from LangCue's `detect/caret*` with its findings. Measure its memory separately. Carry the
    foreground window in `LayoutChange` instead of asking again in `CenterAnchor` (review), so both read the same
    window.
18. **Update protocol, next sources.** GitLab public and private (verify the permalink with a token first), a
    plain web server; then the Delphi client.
19. **Update trust.** Authenticode same-publisher check once the app is signed; then the attestation check
    (LangCue's `docs/ROADMAP.md` point 5 has the plan with CryptoAPI and CNG).
20. **Ask the owner once LangBlink is ahead of LangCue:** should features be ported back to the C++ app, or is
    LangCue archived?

Later ideas, not planned: "from, to" content (`EN → BG`), a sound on each switch, custom colours, a dark settings
window, a Bulgarian interface, an ARM64 build, a winget package, a per-language flag override, policies. From the
owner (2026-12-04): LangCue's accent bar as an option, a short vertical bar left of the code in a colour per layout
(`src/ui/skin_card.cpp`, 4 by 16 DIPs, radius 2), and later a setting for each language's colour. LangCue colours
by position among the layouts set up in Windows (`src/ui/palette.cpp`, English always blue); a setting would list
those layouts and store the colour by language tag, so adding a language moves no colour (a suggestion). Another
way to see a change, should Windows ever offer one (owner, 2026-12-04): `LayoutReader` is the only place that
reads, and `ScriptedLayouts` already stands in for it; what LangCue tried is under "Windows findings" in
DEVELOPMENT.md. Low priority, from the owner (2026-12-04): a 32-bit build and older Windows versions. To check
first: whether NativeAOT on .NET 11 builds `win-x86`, and the oldest Windows that .NET 11 supports (a web search
on 2026-12-04 did not settle either); a Windows older than that needs another runtime. The owner's idea for it: a
separate csproj over the same sources, on another .NET version or library if needed; not now. The update manifest
already allows `x86` assets. From the review (2026-12-04, a suggestion): two layouts of one language, such as
Bulgarian Phonetic and Bulgarian, show the same bubble (`BG`), so a switch between them looks like no change; a
small mark or the layout's name could tell them apart.

## Open decisions for the owner

Each stands on its own. The first three block the release, the eighth is wanted before step 14, the rest block
nothing.

1. **Licence of the repository.** There is none, and a public repository without one gives nobody the right to
   use the code. The owner leans to GPL-3.0 (2026-12-04). *Example:* GPL-3.0 in one file `LICENSE`; flag-icons'
   MIT allows that. *Recommendation:* GPL-3.0 for the app, MIT for the update library (`src/AppUpdate`), which is
   meant for all the owner's apps, so a closed one can use it too. *A yes:* the files are added, named in the
   README and installer, and SignPath's free signing stays possible (GPL-3.0 is an OSI licence).
2. **Repository visibility.** The update check downloads
   `https://github.com/dimitar-grigorov/LangBlink/releases/latest/download/update.json` without a token, which
   works only for a public repository. *Recommendation:* make it public just before the first tag.
   *A yes:* nothing to build. A no means the private-source work (step 18) moves before the release.
3. **Windows 10.** The app must run there, and this machine has Windows 11 only. *Example:* a Windows 10 22H2
   virtual machine, or a colleague's PC, for the ten-minute run in step 15. *Recommendation:* a colleague's PC;
   no VM to maintain. *A yes:* names who runs it.
4. **Code signing.** Unsigned, the setup shows a SmartScreen warning ("Windows protected your PC") until enough
   people have run it. Options: SignPath Foundation (free for open source with an OSI licence, a public
   repository and an automated build; apply at signpath.org), Azure Artifact Signing (about 10 USD a month;
   for individuals only in the USA and Canada, for organisations also in the EU, per Microsoft's page read
   2026-12-04), or stay unsigned. *Recommendation:* release 0.1.0 unsigned to colleagues and apply to SignPath
   once the repository is public. *A yes:* adds a signing step to the release workflow and makes update trust
   level 2 possible.
5. **Group Policy.** An administrator could fix settings under `HKLM\Software\Policies\LangBlink`. *Example:*
   IT sets `UpdateCheckDays` to 0 for everyone. It cost LangCue about 100 lines in 11 files, and the same value
   under `HKCU\Software\LangBlink` already does it per user. *Recommendation:* not now. *A yes:* adds a policy
   source to `SettingsStore`, locked rows in the settings window and tests, about one step.
6. **Should the tray icon show the language?** In the first release the tray shows the app icon (or is hidden)
   and the tooltip names the language. *Example of the alternative:* the letters "BG" in the taskbar's text
   colour on a transparent background, next to Windows' own indicator. *Recommendation:* decide after seeing the
   sheet from step 16; nothing is lost by waiting. *A yes:* makes step 16 the first work after the release.
7. **Default opacity.** GNOME's default is 85 %, your own setting there is 25 %. *Example:* owner check 1 shows
   85 %; the sheet shows both. *Recommendation:* keep 85 % as the default, it reads better on busy backgrounds.
   *A yes to 25 %:* one number in `Settings`.
8. **JavaScript in the build, the release and CI.** The owner would rather not depend on it there, but whether
   all-C# tools are an over-complication is still to be seen (2026-12-04). `build.js`, `version.js` and
   `measure.js` are Node, following the owner's rule for the agents' helper scripts during development; since
   .NET 10 a single C# file runs with `dotnet run tools/x.cs` (checked with SDK 11). Step 11 tried it: the fake server and
   the manifest writer are single C# files run with `dotnet run`, and the tests compile the same code; both built
   and ran without warnings (2026-12-04). *Recommendation:* decide before step 14 from how step 11 went.
   *A yes to C#:* `build.js` and `version.js` become C# files before CI; `flags.js` and `measure.js` stay Node as
   development helpers.

## Ruled out

- **Keyboard or mouse hooks, raw input, simulated input:** endpoint security flags them as keylogging, and in one
  LangCue test simulated input sent focus to a chat window while the user typed. LangBlink polls.
- **UI Automation on `Chrome_*` windows:** a UIA client makes Chromium build its whole accessibility tree.
- **Watching the system's layout shortcut:** only possible with a hook or by taking the shortcut over with
  `RegisterHotKey`.
- **Direct2D, DirectWrite, DirectComposition, WARP for the bubble:** about 5 MB after the first popup in LangCue
  (2.8 to 7.8 MB, 2026-12-04) against 0.1 MB for GDI.
- **WinForms, WPF, WinUI:** not available under NativeAOT, and far over the memory budget.
- **`HttpClient`, `Task` and the thread pool in the exe:** megabytes of code and extra threads for one GET a week.
- **Coloured tiles in the tray (LangCue's look):** the owner finds them ugly; frames and 3D effects fail at 16 px.
- **Two check boxes for flag and text:** they allow "nothing shown". One list of valid combinations replaces them.
- **Polling cadence, settle time, caret timeouts and the release-notes link as settings:** internal; they
  confused LangCue's settings window.
- **Twemoji and region-flags as the flag source:** CC-BY attribution to maintain; public domain only for most flags.
- **The exe installing itself into AppData with a Run key:** looks like persistence to endpoint security. NSIS
  and MSI lost to Inno Setup in LangCue: longer scripts, more false alarms.
- **The GitHub releases API for the update check:** 60 requests an hour per address without an account, and a
  reply format only GitHub has. The manifest at the fixed download URL replaces it.
- **A desktop icon and a second "Settings" shortcut:** a tray app needs neither; a second start opens the settings.
