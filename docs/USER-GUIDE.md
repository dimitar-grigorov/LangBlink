# LangBlink user guide

## Install

Run `winget install DimitarGrigorov.LangBlink`, or `LangBlink-Setup.exe` from the
[releases](https://github.com/dimitar-grigorov/LangBlink/releases). It installs
for the current user, without admin rights, into `%LOCALAPPDATA%\Programs\LangBlink`, and its last page asks whether
to start LangBlink with Windows. `LangBlink.exe` also runs on its own from any folder. It needs Windows 10 (1607 or
later) or 11, 64-bit, and no .NET runtime.

At the first start the bubble shows your language and a notification says the tray icon may be under the ^ arrow by
the clock. Click the notification to open the settings. Starting LangBlink again while it runs also opens them.

## The bubble

When the keyboard layout changes, a bubble with the flag and the language code (EN, BG, DE...) shows for under a
second and fades out. It never takes the focus and clicks pass through it. It also shows when you switch to a window
that uses another language.

A language with two or more layouts in Windows gets a short text after the code, such as "BG pho" and "BG typ". It
is the first three letters of what the layout's name adds to the language's name ("Bulgarian (Phonetic
Traditional)" gives "pho"). Two that would read the same use the initials of their words instead. A layout named
just like the language shows the code alone.

## The tray icon

Left-click opens the settings. Right-click opens a menu with "Show the indicator", "Settings...", "Exit", and a line
for a new version while one waits. The tooltip names the language and the layout. If Windows put the icon under the
^ arrow, drag it onto the taskbar.

"Tray icon" on the App tab chooses what it shows: the language's flag (the default), the LangBlink icon, the code on
the language's color, the code alone in the taskbar's text color, or nothing. The code is the same size for all your
languages, so the icon does not jump. With the icon hidden, start LangBlink again to open the settings.

## Settings

Every change applies at once and shows a preview bubble. OK, Escape and the close button keep the changes; Cancel
puts back what was there when the window opened. "Keep preview shown" keeps the bubble next to the window while you
try settings. "Restore defaults" resets everything except "Start with Windows".

Most settings explain themselves. The ones that need a word:

- "Show on" (Indicator): the monitor of the active window (the default), the one under the mouse pointer, the
  primary monitor, or all of them.
- "Hide in games and presentations" (Indicator): a full-screen game hides the bubble on its own monitor,
  presentation mode on all of them. A window that merely fills the screen, such as a browser in F11, still gets it.
- "Language color" (Appearance): off by default. Otherwise each language's color shows as a bar before the flag,
  a tinted background or a colored border. Automatic colors are the same for a language on every PC (English is
  blue), and you can set your own on the Languages tab.
- "Padding" (Appearance): the background above and below the flag and the text; the sides get about twice as
  much.
- "Colors" (Appearance): "Follow Windows" follows the Windows app mode. Under a contrast theme the bubble uses
  the theme's colors.

The Languages tab lists each keyboard language in Windows. Select one to give it its own color, its own text
(up to six characters, such as БГ) and its flag (automatic, none, or another country's). A language with several
layouts has a row for each, indented under it, where you can set that layout's short text. The settings belong to
the language, not to its place in the list, and stay when you remove it from Windows until you reset them.

On the App tab, "Report a problem" opens a new GitHub issue in your browser with the diagnostic info filled in,
and "Copy diagnostic info" puts the same text on the clipboard: the version, the Windows build, the display scale and
the keyboard layouts.

## Updates

LangBlink checks [its GitHub releases](https://github.com/dimitar-grigorov/LangBlink/releases) weekly by default
("Check for updates" on the App tab). A new install waits one full interval before its first check, and
pre-releases are never offered.

A new version is announced once, by a notification. Click it, or the version's line in the tray menu, to choose
"Update and restart" or "Not now". After "Not now" LangBlink does not ask again about that version, but the menu
still offers it. The update downloads the new `LangBlink.exe`, checks its size and SHA-256, swaps it in and
restarts. A file that does not match is deleted. A copy in a folder it cannot write to, such as Program Files, offers
the release page instead.

With "Install updates without asking" on, LangBlink downloads the new version itself and restarts into it when you
are away: after a minute without input, or with the session locked or the display off.

## Command line

```
LangBlink.exe [--settings | --exit] [--log [file]]
```

- `--settings` opens the settings, starting LangBlink if needed.
- `--exit` closes the running LangBlink.
- `--log [file]` writes a diagnostic log, by default to `%LOCALAPPDATA%\LangBlink\LangBlink.log`. Past 1 MB it
  moves to `LangBlink.log.old` and starts over.
- `--help` shows this.

## Where settings live

Under `HKCU\Software\LangBlink`, each language under `Languages\<tag>` and each of its layouts under
`Languages\<tag>\Layouts\<KLID>`. Only values that differ from the defaults are stored. Deleting the key while
LangBlink is closed resets everything. "Start with Windows" is the `LangBlink` value under
`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.

## Uninstall

Uninstall LangBlink from Apps in Windows Settings; it asks whether to delete your settings and log too. For a copy
without setup, turn off "Start with Windows", run `LangBlink.exe --exit` and delete the exe.

## Privacy

LangBlink never reads what you type. It reads which window is in front and that window's keyboard layout, the time
of the last input (not the input) to poll less often when you are away, whether the session is locked or the display
off, and whether a full-screen game or presentation runs. Windows has no event for a layout change in another
program, so LangBlink asks every 50 ms while there is input, every 250 ms after a minute without it, and not at all
while the session is locked or the display is off.

Its only network request is the update check, `GET
https://github.com/dimitar-grigorov/LangBlink/releases/latest/download/update.json`, through the system proxy with a
`LangBlink/<version>` User-Agent, no cookies and no identifiers. The only download is a new `LangBlink.exe` you
agreed to, or allowed with "Install updates without asking". "Report a problem" only opens a page in your browser.
The diagnostic log is off by default and stays on your disk.
