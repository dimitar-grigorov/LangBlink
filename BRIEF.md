# LangBlink — brief for the first sessions

LangBlink shows the keyboard language for a moment when it changes, on Windows. It replaces
[LangCue](https://github.com/dimitar-grigorov/LangCue), which stays as a reference and gets archived.
This brief comes from a spoken brain-dump. Read it as direction, not a spec: everything below is a suggestion
unless it says **must**. Judge what to do first, and ask the owner when a choice is really theirs.

## Why a new project

- LangCue went too far. It put a badge right at the text caret, and finding the caret took most of the work and
  most of the bugs: VS Code, Windows 11 Explorer's controls, MSAA, UI Automation, timeouts.
- The owner has a small GNOME Shell extension that just shows a bubble in the middle of the screen and likes it a
  lot. It is in [`reference/gnome/`](reference/gnome/). LangBlink should start out looking and behaving like it,
  then go its own way. Ideas that grow here may later be ported back to GNOME.
- Other people (colleagues) should be able to use the Windows version. The GNOME one stays personal.
- C++ was picked for LangCue to keep memory low. The owner knows C# best, wants to get better at it, and comes from
  Delphi. They would switch to C# if memory allows.

## Must

- It must run on a fresh Windows 10 and Windows 11 install with nothing extra installed. The user installs no .NET
  runtime or VC++ redistributable.
- Idle memory must be at most about **15 MB** (private working set) in the tray. A little more is fine only for a
  good reason. Report the memory right after a bubble too, and say whether it drops back.
- No keyboard or mouse hooks and no simulated input. LangCue's `CLAUDE.md` and `docs/ROADMAP.md` → "Ruled out"
  explain why (EDR flags them).

## Suggested order

1. **Dev machine.** Propose what to install for development on this Windows machine: the latest .NET SDK with
   NativeAOT (.NET 11 if it is out, otherwise 10), the C++ toolchain for NativeAOT linking, Inno Setup, and what
   LangCue needs to build (LLVM-MinGW, Node.js). Say what is already there before installing anything.
2. **Measure, then pick the language.** Write a minimal C# NativeAOT tray app: a tray icon, a layered window with
   the bubble (`UpdateLayeredWindow` or similar, likely through CsWin32), polling the layout the way LangCue does.
   Measure it and LangCue on the same machine: at start, after 10 bubbles, and after an hour idle. Note the exe
   size too. Choose C# if it fits the limit with room to spare; otherwise stay on C++ and cut LangCue down.
   LangCue's numbers today: 2.7 MB at start, 9.6 MB after three bubbles. The jump comes from Direct2D/WARP, and a
   centred bubble may not need either.
3. **The indicator.** Copy the GNOME look and settings first (see below). LangCue's ROADMAP already plans a
   "from → to" text such as `EN → BG`; decide whether it is worth having.
4. **Installer.** LangCue has a working per-user Inno Setup installer (`installer/LangCue.iss`, no admin rights,
   autostart and desktop icon tasks, asks on uninstall whether to delete settings). Take it almost as it is.
5. **Updates.** LangCue's updater is already good: check daily or weekly (or never), one quiet prompt, a
   notification instead while in full screen, download with SHA-256 check, exe swap and restart, back-off on
   failure, `tools/fake-release-server.js` to test it. Take its behaviour. Then think about the bigger goal below.

## The update system as a pilot

The owner wants one update approach for all their future apps, mostly C# and Delphi. LangBlink is where it gets
worked out. Ideas, not decisions:

- What gets shared between apps and languages is a **protocol**, not code: how a release is published (the asset,
  a small manifest with version, URL, hashes and notes) and the rules for checking and asking. Each language then
  has its own client; for C# that is a reusable library.
- Sources: public GitHub releases first. Later public and private GitLab, and a plain HTTP server that always holds
  the latest version at a fixed place.
- GUI apps such as this one should remind the user without nagging: a configurable interval (daily, weekly,
  monthly), so a burst of releases does not mean a question every day. Apps with no user interaction (console,
  services) may update themselves silently when configured to.
- [mcp-file-tools](https://github.com/dimitar-grigorov/mcp-file-tools) (Go) has a simpler version: it only checks
  and tells the user. LangCue's is the better starting point.
- LangCue's ROADMAP has a plan for checking GitHub attestations (Sigstore). Worth keeping in mind, not for the
  first version.

## The GNOME reference

`reference/gnome/` is a copy of the owner's GNOME Shell 48 extension (JavaScript). Two features: **Layout OSD** is
the one to copy; **Remote Alt fix** (Alt+Shift in RealVNC) is GNOME-only and can be ignored. The folder is only here
to move the files to this machine. Delete it once what is useful is taken; the owner will rewrite history to drop it.

How the bubble looks and behaves (`features/layoutOsd.js`, defaults in `schemas/*.gschema.xml`), with the
owner's settings: [the bubble](reference/gnome/bubble.png) and [the settings window](reference/gnome/settings.png).

| Setting | Default | Meaning |
|---|---|---|
| show flag / show text | on / on | Flag emoji, then the short code (EN, BG) in bold |
| flag size / text size | 16 / 18 pt | Two sizes inside one bubble |
| duration | 800 ms | On screen before a 150 ms fade-out |
| position | 70 % | Vertical position as % of the monitor height, centred horizontally |
| background opacity | 85 % (the owner uses 25 %) | Dark grey `rgba(30,30,30)` behind white text, 14 px radius, padding 6×14 px |
| border | 0 px | Optional `rgba(255,255,255,0.4)` border |

Behaviour worth keeping: the bubble never takes focus or clicks, it shows on the monitor in use and over other
windows, every change in settings shows a live preview, and the settings window has a "Reset all to defaults"
button and warns when both flag and text are off. The fade runs on a timer because GNOME turns animations off in
remote sessions; the owner mostly works over remote desktop, so check the Windows version over RDP as well.

**Windows has no colour flag emoji**: Segoe UI Emoji draws "BG" letters instead. The flags would have to ship as
small images.

## Inspiration

On macOS, [Input Source Pro](https://github.com/runjuu/input-source-pro) does this nicely but is far too heavy.
Similar Windows tools: Layin, GlowTyping, Layout Indicator, KeyboardPopup.

## Where things are

- LangCue: `gh repo clone dimitar-grigorov/LangCue` (it may already be cloned on this machine). Start with
  `docs/ROADMAP.md` and `docs/DEVELOPMENT.md`, which hold the Windows findings and their evidence.
- When this brief has done its job, replace it with this repo's own README, ROADMAP and CLAUDE.md.
