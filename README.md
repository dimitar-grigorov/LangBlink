# <img src="docs/media/icon.png" width="32" height="32" alt=""> LangBlink

Your keyboard language, shown for a moment when it changes.

LangBlink is a small Windows tray app. When you switch the keyboard layout, a bubble with the flag and the language
code (EN, BG, DE...) appears on the screen you are working on and fades out. One small exe, a few megabytes of
memory, nothing else to install, and it never reads what you type.

```
winget install DimitarGrigorov.LangBlink
```

Then start LangBlink from the Start menu; from the next sign-in it starts with Windows.

<p align="center">
  <img src="docs/media/hero.gif" width="640" alt="The bubble showing the flag and the code of each language as the keyboard layout changes through 28 languages">
</p>

<p align="center">
  <a href="https://github.com/dimitar-grigorov/LangBlink/actions/workflows/ci.yml"><img src="https://github.com/dimitar-grigorov/LangBlink/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://github.com/microsoft/winget-pkgs/tree/master/manifests/d/DimitarGrigorov/LangBlink"><img src="https://img.shields.io/winget/v/DimitarGrigorov.LangBlink?label=winget" alt="Version in winget"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0-blue" alt="License: GPL-3.0"></a>
</p>

## Download

Install it with winget, as shown above, or get `LangBlink-Setup.exe` from the
[latest release](https://github.com/dimitar-grigorov/LangBlink/releases/latest) and run it.
It installs for the current user and needs no admin rights. `LangBlink.exe` also runs on its own from any folder.
Windows 10 and 11, 64-bit.

## Features

- The bubble shows on the monitor of the window you work in, never takes the focus, and clicks pass through it.
- It shows the flag and the code, the code alone or the flag alone.
- A language with two layouts gets a short text after the code, such as BG pho and BG typ.
- You choose the colors, the size, the opacity and where on the screen the bubble goes.
- Each language can have its own color, its own text (such as БГ) and another country's flag.
- The tray icon shows the current language's flag, its code or the LangBlink icon, or it can be hidden.
- Full-screen games and presentations hide the bubble.
- A new version is announced by one notification, and it installs only when you agree.

## Screenshots

<table>
  <tr>
    <td valign="top"><img src="docs/media/settings.png" width="452" alt="The settings window on its Appearance tab: colors, language color, opacity, border, flag size, text size and padding"></td>
    <td valign="top"><img src="docs/media/tray.png" width="300" alt="The taskbar corner with the flag tray icon and its menu: Show the indicator, Settings, Exit"></td>
  </tr>
</table>

More in [the screenshots of every tab](docs/SCREENSHOTS.md).

## Privacy

LangBlink uses no keyboard hooks and never reads what you type: it asks Windows which window is in front and which
keyboard layout that window uses. Its only network traffic is the update check against GitHub and a download you
agreed to. The details are in the [user guide](docs/USER-GUIDE.md#privacy).

## Documentation

- [User guide](docs/USER-GUIDE.md): the settings, the tray icon, updates and the command line.
- [Development](docs/DEVELOPMENT.md): how to build LangBlink, test it and contribute.

## License

[GPL-3.0](LICENSE). Flags from [flag-icons](https://github.com/lipis/flag-icons) (MIT).
