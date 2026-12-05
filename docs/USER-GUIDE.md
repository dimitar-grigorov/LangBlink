# LangBlink user guide

## Install

`LangBlink-Setup.exe` from the [releases](https://github.com/dimitar-grigorov/LangBlink/releases) installs for the
current user without admin rights, into `%LOCALAPPDATA%\Programs\LangBlink`. Its last page asks whether to start
LangBlink when you sign in to Windows and whether to launch it now.

`LangBlink.exe` also runs on its own from any folder. It updates itself only where it can write to its folder.

LangBlink runs on Windows 10 (version 1607 or later) and Windows 11, 64-bit. It needs no .NET runtime or other
package.

The first time you start it, the bubble shows your current language and a notification says that the tray icon
may be under the ^ arrow by the clock. Click the notification to open the settings. Starting LangBlink again while it
runs opens the settings.

## The bubble

When the keyboard layout changes, a bubble with the flag and the language code (EN, BG, DE...) appears, stays for
under a second and fades out. It never takes the focus, and clicks pass through it. It also appears when you
switch to a window that uses another language. It stays hidden over full-screen games and in presentation mode.

A switch between two layouts of one language, such as Bulgarian Phonetic and Bulgarian Typewriter, shows the bubble
too. While a language has two or more layouts in Windows, a small lowercase text after the code tells them apart:
"BG pho", "BG typ". It is the first three letters of what the layout's name adds to the language's, "Bulgarian
(Phonetic Traditional)" giving "pho"; two that would read the same take the first letters of their words instead
("pho" and "ptr" for Phonetic and Phonetic Traditional). A layout named just like the language, such as
"Bulgarian", shows the code alone. A language with one layout shows the code alone. You can set each layout's text
on the Languages tab. The tray icon shows the code or the flag only; its tooltip names the layout.

## The tray icon

The icon sits in the notification area by the clock; its tooltip names the current language and layout. If
Windows has put it under the ^ arrow, drag it onto the taskbar.

"Tray icon" on the App tab chooses what the icon shows:

- Flag: the current language's flag, as the bubble shows it. A language without a flag shows its code instead.
- LangBlink icon: the app's own icon.
- Code on language color: the code, or the language's own text, on a square of the language's color.
- Code only: the code alone, as large as it fits, dark on a light taskbar and white on a dark one.
- Hidden: no icon.

The codes of all your languages take the same size, so the icon does not jump when you switch.

- Left-click: the settings.
- Right-click: a menu with "Show the indicator" (turns the bubble off and on), "Settings...", "Exit", and a line
  for a new version while one waits.

While the icon is hidden, start LangBlink again from the Start menu to open the settings.

## Settings

Every change applies at once and shows the bubble as a preview. OK keeps the changes, and so do Escape and the
window's close button; Cancel puts back what was there when the window opened. "Restore defaults" asks first,
resets every tab including the languages, and leaves "Start with Windows" as it is.

"Keep preview shown", beside "Restore defaults", keeps the bubble beside the settings window while you try settings
on any tab. It hides while the window is minimized and comes back when you restore it.

### Indicator

| Setting | Default | Choices |
|---|---|---|
| Show the indicator | on | In the center of the screen, or off |
| Content | Flag and code | Flag and code, Code only, Flag only |
| Show on | Active window's monitor | Also the mouse pointer's monitor, the primary monitor, or all monitors |
| Position: Horizontal, Vertical | 50 %, 70 % | Where the bubble's center sits, in percent of the monitor's width and height |
| Duration | 800 ms | 200 to 5000 ms on screen before the fade |
| Fade-out | 150 ms | 0 to 2000 ms |
| Also show when switching windows changes the language | on | |
| Hide in games and presentations | on | A full-screen game hides the bubble on its own monitor only; presentation mode on all |

### Appearance

| Setting | Default | Choices |
|---|---|---|
| Colors | Dark | Dark, Light, Follow Windows (the Windows app mode), Custom (your own background and text color) |
| Language color | Off | Off, or each language's color as a Side bar before the flag, a Tinted background, or a Colored border |
| Background opacity | 85 % | 0 to 100 % |
| Border | 0 px | 0 to 4 px, more on a scaled display |
| Flag size, Text size | 16 pt, 18 pt | 8 to 48 pt |
| Padding | 6 px | 0 to 20 px of background above and below the flag and text; the sides get about twice as much |

Under a Windows contrast theme the bubble uses the theme's colors.

### Languages

One row for each keyboard language installed in Windows, with its color, text and flag. Select one to give it its
own color, its own text (up to six characters, such as БГ) and its flag (automatic, none, or another country's). The
settings follow the language, not the layout's place in the list; a language removed from Windows keeps them until
you reset it.

A language with two or more layouts has a row for each of them, indented under it, which shows the code with the
layout's short text. Select one to set that layout's own short text in Text (up to six characters; empty for the
automatic one, which the hint names). Color and flag stay the language's. A language's own text, such as БГ, stays
in place of the code, with the layout's text after it.

"Reset this language" clears the selected language's own settings, its layouts' included, "Reset all languages"
every language's; Cancel brings them back. A language or layout you add in Windows while the window is open shows
in the list at once.

Automatic colors are the same for a language everywhere (English is always blue) and readable on every theme.

### App

| Setting | Default | Choices |
|---|---|---|
| Start with Windows | as chosen in setup | Also follows the Startup apps page of Windows Settings and Task Manager |
| Tray icon | Flag | Flag, LangBlink icon, Code on language color, Code only, Hidden; see [The tray icon](#the-tray-icon) |
| Check for updates | Weekly | Never, Daily, Weekly, Monthly; another number of days up to 60 set in the registry shows as "Every N days". "Check now" checks at once |
| Install updates without asking | off | See [Updates](#updates) |
| Write a diagnostic log | off | "Open log folder" shows the file |

Below them, "Report a problem" opens a new GitHub issue in your browser with the diagnostic info filled in, and
"Copy diagnostic info" puts the same text on the clipboard: the LangBlink version, the Windows version, the
display scale and the keyboard layouts.

## Updates

LangBlink checks [its GitHub releases](https://github.com/dimitar-grigorov/LangBlink/releases) as often as "Check
for updates" says, weekly by default. A new install waits one full interval before its first check. After a start
it waits 1 to 5 minutes, then looks once an hour whether a check is due. A failed check is tried again after 1, 2,
4... hours. Pre-releases are never offered.

A new version is announced once, with a notification by the tray icon. Click the notification, or the version's
line in the tray menu, to see what is new and choose "Update and restart" or "Not now". After "Not now" LangBlink
does not ask about that version again, but the tray menu keeps offering it. While the tray icon is hidden, the
question opens on its own only after 10 seconds without input, with "Not now" as the default, so it does not catch
keys meant for another window.

"Update and restart" downloads the new `LangBlink.exe`, checks its size and SHA-256 against the release's
manifest, puts it in place of the old one and restarts LangBlink. A file that does not match is deleted, and
nothing is installed. A copy in a folder it cannot write to, such as Program Files, offers the release page instead.

With "Install updates without asking" on, LangBlink downloads and checks the new version by itself and restarts
into it when you are away: after a minute without input, with the session locked or the display off.

How releases are published and checked is in [UPDATE-PROTOCOL.md](UPDATE-PROTOCOL.md).

## Command line

```
LangBlink.exe [--settings | --exit] [--log [file]]
```

| | |
|---|---|
| `--settings` | Open the settings, starting LangBlink if needed |
| `--exit` | Close the running LangBlink |
| `--log [file]` | Write a diagnostic log, by default to `%LOCALAPPDATA%\LangBlink\LangBlink.log` |
| `--help`, `-h`, `/?` | Show this |

The options for tests are in [DEVELOPMENT.md](DEVELOPMENT.md#running-for-tests).

## Where things are kept

- Settings: `HKCU\Software\LangBlink`, each language's under `Languages\<tag>` there and each of its layouts' under
  `Languages\<tag>\Layouts\<KLID>`, the layout's id as Windows names it (00040402). Only values that differ from
  the defaults are stored, so a new version's better defaults reach you. Deleting the key while LangBlink is closed
  resets everything.
- Start with Windows: the `LangBlink` value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
- The diagnostic log: `%LOCALAPPDATA%\LangBlink\LangBlink.log`. Past 1 MB it moves to `LangBlink.log.old` and
  starts over.

## Uninstall

Uninstall LangBlink from Apps in Windows Settings. It asks whether to delete your settings and the log folder too.

A copy without setup: turn off "Start with Windows" if it is on, run `LangBlink.exe --exit`, then delete the exe
and, if you like, the settings key and the log folder.

## Privacy

LangBlink reads:

- which window is in front, and the keyboard layout that window uses;
- the time of the last keyboard or mouse input, not the input itself, to check less often when you are away;
- whether the session is locked and whether the display is on, to do nothing then;
- whether a full-screen game or presentation runs, from the same Windows call that holds notifications back.

Windows has no event for a layout change in another program, so LangBlink asks for the layout every 50 ms while
there is input, every 250 ms after a minute without it, and not at all while the session is locked or the display
is off.

What it never does, such as hooks or reading keys, is in the
[contributing rules](../CONTRIBUTING.md#what-langblink-never-does).

Its only network request is the update check: `GET
https://github.com/dimitar-grigorov/LangBlink/releases/latest/download/update.json` through the system proxy, with
a `LangBlink/<version>` User-Agent, no cookies and no identifiers. The only download is the release's
`LangBlink.exe`, when you agree to an update or have turned on "Install updates without asking". "Report a problem"
only opens a page in your browser; LangBlink itself sends nothing.

The diagnostic log is off by default and stays on your disk.
