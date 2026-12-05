# Roadmap

State on 2026-12-04: steps 1 to 11 are done (the build skeleton; the app shell with tray icon, menu, command
line and single instance; layout detection with `--simulate`; the bubble; settings without a window; the flags;
the settings window with both tabs, the tray menu, the hidden icon, high contrast and the log switch; the
installer; the update library with WinHTTP, the verified download, the exe swap and the fake update server), with
the defects the review found: 1,254 KB, 1.7 MB private working set at start, 1.7 MB after 40 bubbles, 2.2 MB
with the settings window open. The look is accepted (owner checks 1 and 2, below); the owner ran the installer by
hand and it works (owner check 3). Waiting for the owner: the hand check of step 5, owner check 4. The review
the owner asked for (2026-12-04) marked its changes to the plan "review" below. The comment and document pass is
done (2026-12-04). Next, one agent at a time (the owner): the second review and its fix sitting are done
(2026-12-05), and so are the faster live checks (`tools/live.js`, 2026-12-05). The settings window's memory growth is
fixed (2026-12-05). Next: the first-run welcome (step 9, owner's note, the owner
said yes), then steps 12 to 14. One local commit per verified step, never a push (the owner, 2026-12-04, for
this session). The owner's goal for the morning of 2026-12-05: a working app with most features done, short and
well-kept documents, a well-ordered project.
`reference/gnome/` is the look to copy; the owner removes it later. The design is in
[ARCHITECTURE.md](ARCHITECTURE.md). Work the steps in order; update this file when a step is done or a decision
is made, and remove what is finished.

## How to work a step

- Each step is one sitting. It is done when its **Verify** lines pass and `build test` is green.
- Memory gates are private working set of the test instance, read 3 s after the state is reached (they settle
  within 1 s, DEVELOPMENT.md), **without** the security product's DLLs. Live checks run through `tools/live.js`,
  not a scratch script per step. When `measure.js` reports the DLL loaded, add 2.2 MB (4.3 MB for
  commit). Record each measured number with its date in [DEVELOPMENT.md](DEVELOPMENT.md) and in the memory budget
  table of ARCHITECTURE.md.
- Tests run under `--profile test`, never against the owner's settings.
- A step marked **Owner check** stops there after its own verification: put the block to the owner as written and
  go on with steps that do not depend on the answer.
- A failed gate is reported, not worked around.
- Each step reports the exe size. The gate is 2 MB; the updater may add up to 400 KB (review, 2026-12-04). Sizes
  by step are in [DEVELOPMENT.md](DEVELOPMENT.md#measurements).

## Steps to the first release

Steps 1 to 11 are done; what is left of them is below. Then the updater in the app (12), hardening and the
release (13 to 15). The updater is complete before the first build that reaches anyone but the owner. The tray
icon's styles come right after the release (step 16): they need the owner's eye and nothing else waits for them.

Owner checks 1 and 2 (the bubble's look, the flags): accepted by the manager for the owner (2026-12-04). Open,
nobody's call yet: on the light colours a flag's white parts merge with the bubble (Japan becomes a red dot); a
thin outline would fix it. The real switches of owner check 1 are in the hand check of step 5.

### 5. Settings without a window

Done 2026-12-04. Left: the hand check below. No automated run can open the tray menu, so its two items ("Show the
indicator", "Start with Windows") have only been compiled and unit-tested in parts; "Hide in games and
presentations" has only its unit test.

- **Risk (review):** "switched" against "window changed" is new in LangBlink (LangCue's watcher had no reason) and
  has only been seen in unit tests and under `--simulate`. A probe of `LayoutWatcher.Observe` (2026-12-04) showed:
  when some other window holds the foreground for longer than the settle time between the old layout and the new
  one (a language picker, perhaps the taskbar's indicator), the change is reported as "window changed", and so is
  a switch made within 300 ms after another window came to the front. With "Also show when switching to a window
  with another language" off, such a switch would show no bubble. The hand check below finds out which real
  switches are affected.

> **By hand at step 5: how real switches are named, and two special windows.**
> *What it is about:* LangBlink tells "you switched the language" from "another window with another language came
> to the front", and step 5 adds a setting that hides the bubble for the second. A switch of yours must never be
> taken for the second. The same run shows whether the bubble appears over an elevated window and over the Start
> menu, which no automated test can see (moved here from the release checklist: a no there changes the design, so
> it is better known early).
> *Run:* if the installed LangBlink runs, close it first, or every switch shows two bubbles:
> `& "$env:LOCALAPPDATA\Programs\LangBlink\LangBlink.exe" --exit`. Then
> `& "D:\Open Source\LangBlink\bin\LangBlink.exe" --profile test --log "D:\Open Source\LangBlink\bin\hand.log"`
> then, in Notepad, switch the language five ways with a few seconds between them: your keyboard shortcut; Win+Space
> pressed once; Win+Space with Win held for two seconds before letting go; a click on the language indicator of
> the taskbar and on a language there; the shortcut right after Alt+Tab to another window. Then switch once in Task
> Manager started as administrator, once with the Start menu open, once each in cmd, Windows Terminal and a
> browser, and, if you use remote desktop, once there too.
> Last, right-click the LangBlink tray icon, untick "Show the indicator" and switch once (no bubble), then tick it
> again and switch once (a bubble). Close with `& "D:\Open Source\LangBlink\bin\LangBlink.exe" --profile test --exit`.
> *You should see:* a bubble each time except the one switch with the indicator off. The agent then reads
> `hand.log`: every one of the first five should end in `switched`.
> *Question:* did a bubble appear every time it should?
> *Recommendation:* none needed; this is a measurement.
> *A yes with five `switched` lines:* the window-change rule stands as built. Otherwise the agent reports which way
> of switching was misread, and the watcher gets a fix.

### 6. Flags

Done 2026-12-04; the comparison with PNG through WIC is in ARCHITECTURE.md, Flags. Known and accepted for now: 46
flags lose a few emblem shades, a flag enlarged past 72 px is blocky.

### 7. Settings window, Basic tab

Done 2026-12-04. "Install updates without asking" is stored but acts only from step 12; "Check now" is not built.

- **Not seen at run time** (one DPI here, no input allowed): Tab order, mnemonics, typing, the up-down arrows, an
  open list, a DPI change with rows, Escape, the tray icon's click and Enter. They go into owner check 4.

### 8. Installer

Done 2026-12-04. The setup is for the owner's machine only until step 12 is done.

- **Known, accepted for now:** a silent uninstall while a `--profile` copy (or a copy in another Windows session)
  runs leaves the exe behind; the uninstaller has no Restart Manager step, and the wizard asks to close it and
  Retry. A real user runs no profile. Adding the Restart Manager to the uninstaller is about 20 lines of `[Code]`.
- **Known:** a request in the first milliseconds of a start, before the mutex exists, still finds no instance (1 of
  40 `--exit` right after a start).
- **Seen by the owner** (owner check 3, 2026-12-04): the wizard's pages, the upgrade and the uninstall with their
  LangBlink running; it works.

### 9. Settings window: look, Advanced tab, the rest of the tray

Done 2026-12-04. Not built: the first-run welcome below.

- **Memory after closing:** 2.2 MB 30 s after closing the window, at the target (1.7 before opening + 0.5;
  DEVELOPMENT.md). Far inside the owner's limits (ARCHITECTURE.md, Memory budget), so the window stays in the
  process. The growth with each open and close (about 12.8 KB, 2026-12-05) was garbage the GC had not collected:
  fixed with a `GC.Collect()` at close (about 80 µs); flat over 50 opens since (DEVELOPMENT.md).
- **Not seen at run time:** 125 to 200 % (one monitor at 100 %, and a posted `WM_DPICHANGED` is not delivered), a
  real contrast theme, Ctrl+Tab, the notice's toast. All in owner check 4.
- **Owner's note (2026-12-04): show that LangBlink started, and help get its icon visible.** Windows 11 puts a
  new tray icon among the hidden ones (under ^), so after an install nobody sees that LangBlink runs; not at every
  sign-in; done the way well-made apps do it, no hack. The owner said yes to this proposal as written
  (2026-12-04, late evening); a small sitting builds it before step 12:
  - The first start the user makes (the setup's "Launch LangBlink now" or the Start menu; the `Run` value gets an
    `--autostart` argument to tell them apart, the repair at start adds it to an old value) opens the settings
    window with a welcome bar on top, once, plus a preview bubble. Text: "LangBlink is running. It shows the keyboard
    language for a moment when you switch it. Its icon is with the hidden icons: click ^ next to the clock. To keep
    it in view, drag it onto the taskbar, or turn on LangBlink under Other system tray icons in the taskbar
    settings." Buttons "Open taskbar settings" (`ms-settings:taskbar`) and "OK". A stored flag records that it
    was shown. EarTrumpet, Twinkle Tray, Greenshot and PowerToys show a first-run window once in the same way.
  - The tray icon row on the Advanced tab always carries "Can't see the icon? Open taskbar settings".
  - No reading or writing of `HKCU\Control Panel\NotifyIconSettings`: Microsoft's notification area guidelines
    say only the user promotes an icon and a program has no way to do it; a tray balloon is for asynchronous news,
    is transient on Windows 11 and dropped in quiet time. Greenshot's welcome window has a button that writes
    `IsPromoted` 1, and its own PR #1551 (October 2026) reports Explorer ignoring that on Insider build 26300.

> **Owner check 4: the settings window.**
> *What it is about:* the window has two tabs. Basic: where the indicator appears, its content (flag and code,
> code only, flag only), position, colours, opacity and sizes, start with Windows, update check. Advanced:
> duration, fade-out, behaviour, tray icon, automatic updates, log. Every change applies at once and shows a
> preview bubble; there is no OK or Cancel.
> *Run:* first close the installed LangBlink, or the start below only opens its older window:
> `& "$env:LOCALAPPDATA\Programs\LangBlink\LangBlink.exe" --exit`, then
> `& "D:\Open Source\LangBlink\bin\LangBlink.exe" --settings` and change a few values. Also: move through
> the window with Tab and the arrow keys, switch tabs with Ctrl+Tab and Ctrl+Shift+Tab, and close it with Escape;
> open it again with a click on the tray icon and once by selecting the icon with the keyboard (Win+B, arrows,
> Enter); right-click the icon for the menu; on the Advanced tab choose "Hidden" for the tray icon, see the icon
> go, start LangBlink again from the line above and see the settings open, then set it back; press "Open log
> folder". With the window open, turn a contrast theme on and off (Left Alt + Left Shift + Print Screen), and
> change the display scale in Windows Settings or drag the window to a monitor with another scale. Afterwards
> close it with the same line with `--exit` and start the installed one again from the Start menu. Screenshots are in `D:\Open Source\LangBlink\bin\settings-basic.png` and
> `settings-advanced.png`.
> *You should see:* a standard light Windows window with two tabs (black on a contrast theme, every text readable);
> the bubble previews on your monitor at each change; "Reset all to defaults" at the bottom; after a scale change
> nothing cut off and the arrows of the number fields still there; the menu with the version, Show the indicator,
> Start with Windows, Settings... in bold, Exit.
> Choices the steps made without you: "Reset all to defaults" leaves "Start with Windows" as it is; typing 25
> into a number field applies 2, then 25, each with a bubble; a preview bubble shows even for a change that hides
> the indicator or does not touch the bubble; the hint under "Tray icon" always shows; "Updated from version X"
> also shows after a downgrade; `--log` on the command line wins over the log switch.
> *Question:* is each setting on the right tab, are the labels clear, is anything missing or too much? Are the
> choices above right?
> *Recommendation:* judge the labels as a colleague who has never seen the app would.
> *A yes:* freezes the registry value names; after the first release a rename needs a migration step.

### Fixes after the second review

Done 2026-12-05 (592 tests; exe 1,286,656 bytes; 1.6 MB at start, read while the session was locked): the bubble
before the tray update, a dead window's thread read as no layout, the setup taking over a `Run` value of another
copy, no network probe at start, the high contrast bubble (system colours, opaque, a 1 DIP border), the settings
change as `SettingsEffects` with a table test, `BubbleStyle` with no defaults of its own, one loopback rule, and
the documents brought in line with the code.

- **Not seen at run time:** no bubble since this sitting (the session was locked), the high contrast bubble only
  on the contact sheet. The next live check covers both.
- **For the first-run welcome:** the setup's `AutostartHere` matches the exact quoted exe; when the `Run` value
  gets `--autostart`, the setup writes and compares that form too.
- **README.md** still describes "Check for updates" as built; step 14's README rewrite settles it.
- **Tests:** the review's list of tests to remove or merge (about 137 of 574 cases, 24 methods, 300 lines) waits
  for the owner: `D:\Open Source\LangBlink\REVIEW-tests.md`. Missing and worth more: `TrayIcon` state, `App`'s
  settings change, `SettingsForm.Edited`.

### 12. Updates in the app

- **Build:** `Updates/UpdateController` (hourly tick, worker thread, result message, swap on the UI thread,
  restart with `--restarted`, `DisplayVersion`), `UpdateDialog` (question, progress, error), the notification
  path, the tray menu item, "Check now", `--update-url`.
- **From the second review (2026-12-05):** the controller's decisions as one pure function (state and event give
  the action) with a table test. Under a `--profile` no automatic check unless `--update-url` is given, so tests
  stay offline and step 13's idle hour is not disturbed; a build of version 0.0.0 does not update itself. The task
  dialog runs its own message loop: decide its owner (the settings window when open) and verify Tab and Escape in
  the open window and `--exit` while the dialog shows. The restarted copy claims the instance with
  `Instance.Claim(waitMs)`, never the plain second-start path, which finds nothing while the old one exits.
  `LastVersion` has two readers (`App.cs` and `RegistryUpdateState`): keep the library's. One `WinHttpOpen` per
  request, not per redirect hop. The wait for the old process (10 s in UPDATE-PROTOCOL.md) as a constant in
  `Tuning.cs`. Find out which message the Restart Manager sends a window app before handling
  `WM_QUERYENDSESSION`, so the installer's close keeps working. `JsonDocument` pools its buffers: measure twice
  before calling the memory after a check a leak.
- **From steps 10 and 11:** `Check` and `Download` block, so they run on the worker thread, which also gets the
  progress. A new install's first start calls `UpdateSchedule.StampFirstStart`. `UpdateClient` takes the app's own
  releases page, and `CheckResult.Page` is the page to offer (no write access, a newer protocol, no asset).
  `RateLimited` carries `RetryAt` for `UpdateSchedule`. After `ExeSwap.Apply`, start the new exe with
  `--restarted`; the new process waits for the old one itself, since `Cleanup` retries `.old` for only about 2 s.
  `Apply` may wait up to a second on the UI thread while a scanner holds `.new`; if its rollback fails too, only
  `.old` remains and the error says so. `UpdatePolicy.Decide` takes the version whose silent install failed. A
  proposal, not decided: keep it in memory for the run of the process, so such a version is tried once per run and
  announced once; storing it would need a new value in the protocol's state table, and would also stop the retry
  after a passing network failure.
- **Known gaps of the library:** Cancel is read between WinHTTP steps, so a stalled step ends only at its timeout
  (at most 30 s); a proxy that asks for authentication (407) is not answered; any 403 with `X-RateLimit-Reset`
  counts as a rate limit; mode `noasset` offers an `arm64` asset, which would match on an ARM64 machine; a leftover
  `.new` that cannot be deleted (a folder of that name, a restrictive ACL) still reads as no write access; a
  manifest at `https://localhost` may name plain http loopback URLs too.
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
- **Garbage between collections (2026-12-05):** the first gen0 collection comes only after about 2.6 MB of
  allocation, and garbage until then is fresh pages counted as private working set. Each bubble leaves about
  2.5 KB, so a day of switches can sit up to 2.6 MB over the start value before the GC runs. Try a smaller gen0
  budget (`GCgen0MaxBudget`) for the whole app against the idle hour and the 40 bubbles; if it holds, the
  `GC.Collect()` at the settings window's close can go.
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
  list and the gain in DEVELOPMENT.md. The app icon's PNG frames bring WIC in at start; BMP frames for the tray
  sizes (16 to 32 px, about 9 KB) saved 0.09 MB at start in a step 6 probe.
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
