# LangBlink

LangBlink shows the keyboard language for a moment when it changes: a small bubble with the flag and the code
(EN, BG, DE...) in the middle of the screen, a little below the centre. It does that one thing, quietly: one small
exe, a few megabytes of memory, nothing to install besides it.

**In development, not released yet.** This page describes the first release; the plan is in the
[roadmap](docs/ROADMAP.md).

## Install

`LangBlink-Setup.exe` from the [releases](https://github.com/dimitar-grigorov/LangBlink/releases) installs for
the current user without admin rights, into `%LOCALAPPDATA%\Programs\LangBlink`. Its last page asks whether to
start LangBlink with Windows and whether to launch it now. It uninstalls from Apps in Windows Settings, which asks
whether to delete your settings too. `LangBlink.exe` alone also runs from any folder.

Windows 10 and 11, 64-bit. No .NET runtime or other package is needed.

## What it does

- When the keyboard layout changes, a bubble with the new language appears on the monitor you are working on,
  stays for under a second and fades out. It never takes focus and clicks pass through it.
- It also appears when you switch to a window that uses another language.
- It stays hidden over full-screen games and presentations.
- The tray icon's tooltip names the current language and layout. The icon can be hidden; starting LangBlink
  again from the Start menu then opens the settings.

## How it finds the layout

Windows has no event for a layout change in another program, so LangBlink asks for the layout of the focused
window every 50 ms while you work. After a minute without input it only checks every 250 ms whether you are back,
and while the screen is locked or off it does nothing.

## Privacy

LangBlink reads which window is in front and which keyboard layout it uses. Nothing else.

- It sets no keyboard or mouse hooks, reads no keys, uses no raw input and simulates no input, the patterns
  endpoint security tools flag as keyloggers.
- It collects nothing and sends nothing about you. Its only network traffic is the update check:
  `GET https://github.com/dimitar-grigorov/LangBlink/releases/latest/download/update.json`, weekly by default
  (never, daily, weekly or monthly in the settings) and when you choose "Check for updates". It sends a
  `LangBlink/<version>` User-Agent, no cookies and no identifiers, through the system proxy.
- When you agree to an update, it downloads that release's `LangBlink.exe` from GitHub. Nothing is installed
  unless its size and SHA-256 match the release's manifest.
- The diagnostic log is off by default and stays on your disk.

## Updates

A new version is announced once, in a small dialog, or in a notification while you are in full screen or
presenting; the tray menu keeps offering it. "Update and restart" shows the download, checks it, swaps the exe and
restarts LangBlink. "Install updates without asking" does the same on its own. How releases are published and
checked is described in [UPDATE-PROTOCOL.md](docs/UPDATE-PROTOCOL.md).

## Settings

Left-click the tray icon, or start LangBlink again, for the settings; right-click for the menu. Every change
applies at once and shows a preview. "Reset all to defaults" is at the bottom of the window.

**Basic**

| Setting | Default | Meaning |
|---|---|---|
| Show the indicator | In the centre of the screen | Or never |
| Content | Flag and code | Or code only, or flag only |
| Horizontal, vertical position | 50 %, 70 % | Where the bubble's centre sits on the monitor |
| Colours | Dark | Dark, light, or match Windows |
| Background opacity | 85 % | |
| Flag size, text size | 16 pt, 18 pt | |
| Border | 0 px | A thin outline, up to 4 px (pixels at 100 % scale, more on a scaled display) |
| Start with Windows | as chosen in setup | Respects the Startup apps page of Windows Settings |
| Check for updates | Weekly | Never, daily, weekly, monthly |

**Advanced**

| Setting | Default | Meaning |
|---|---|---|
| Duration | 800 ms | Time on screen before the fade |
| Fade-out | 150 ms | |
| Also show when switching to a window with another language | on | |
| Hide in games and presentations | on | |
| Tray icon | LangBlink icon | Or hidden |
| Install updates without asking | off | |
| Write a diagnostic log | off | To `%LOCALAPPDATA%\LangBlink\LangBlink.log` |

Settings live in `HKCU\Software\LangBlink`. Only values that differ from the defaults are stored, so a new
version's better defaults reach you. Deleting the key while LangBlink is closed resets everything.

## Command line

```
LangBlink.exe [--settings | --exit] [--log [file]]
```

`--settings` opens the settings, starting LangBlink if needed; `--exit` closes the running one; `--help` (or `-h`,
`/?`) shows this.

## Building

Needs the .NET 11 SDK and the Visual Studio 2022 C++ build tools; `build test` builds `bin\LangBlink.exe` and
runs the tests, `build setup` also the installer. Machine setup, the test tools, the measurements and what was learned about
Windows are in [DEVELOPMENT.md](docs/DEVELOPMENT.md); the design is in [ARCHITECTURE.md](docs/ARCHITECTURE.md).

C# on .NET 11, compiled ahead of time into one native exe; plain Win32 and GDI. Flags from
[flag-icons](https://github.com/lipis/flag-icons) (MIT). LangBlink follows
[LangCue](https://github.com/dimitar-grigorov/LangCue), its C++ predecessor.
