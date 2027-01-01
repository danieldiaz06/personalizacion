<p align="center"><img src="assets/icono.png" width="112" alt="Dock icon"></p>

<h1 align="center">Dock</h1>

<p align="center">A macOS-style Dock that replaces the Windows 10/11 taskbar.</p>

<p align="center"><a href="README.md">Leer en español</a> · <a href="../README.en.md">Personalización</a></p>

![Dock](docs/screenshots/dock.png)

![The apps menu: open, and searching for "re"](docs/screenshots/menu.png)

## Features

- **Its own apps menu** instead of Start, from the Apps icon or the Windows key: search (also by initials), most used apps, all apps and power options. The search also finds apps by what they do, the tasks inside them, Windows settings and your files, and forgives a typo.
- **Pinned and open apps** with magnification, window-count dots and live window previews on hover.
- **System area** on the right, in the taskbar's order: now playing (cover art and an equalizer),
  timer, **Claude usage** (5-hour and weekly limits), tray icons, a file shelf, network / volume /
  battery and the clock. Each one opens its own panel.
- **Settings window** like the macOS Dock pane: size, magnification, icon shape, light / dark /
  colored tiles (or automatic, following the Windows mode), translucent or opaque, floating or docked, compact or full width,
  always visible or auto-hide (smart or always).
- Pins the Dock's apps to the Windows taskbar too, in the same order, as you add, remove or move them
  (Dock to taskbar only; folders and programs missing from the Start menu stay in the Dock). Can be turned off.
- Hides the Windows taskbar while it runs and gives it back exactly as it was on exit or uninstall.

## Install on Windows

Download `DockSetup.exe` from the [latest release](https://github.com/danieldiaz06/personalizacion/releases/latest) and run it (no admin rights). It installs to `%LOCALAPPDATA%\Programs\Dock`, adds a Start
menu entry and can start with Windows. Uninstall from *Settings → Apps*.

It updates itself: a new version is downloaded and installed while the computer is idle, keeping your settings.

## Linux

![The Dock and its app menu on Linux](docs/screenshots/linux.png)

**[Download Dock-x86_64](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Dock-x86_64)** and install it with `chmod +x Dock-x86_64 && ./Dock-x86_64 instalar`; it opens
at login, or right away with `~/.local/bin/dock`. Pinned and open apps with magnification, window menus, drag to reorder, the
app menu with the same search: apps by what they do, their actions, desktop settings panels and your files (`dock menu` toggles it: bind it to a shortcut), clock, battery and auto-hide. No window previews, media,
quick settings, tray or Claude usage. It works on X11 desktops; **not on GNOME or Plasma with Wayland**, which don't let an app
like this place itself or see other windows. Tested with Openbox on a virtual display, not on every desktop.

## Android

![The Dock on Android: home, app menu and search](docs/screenshots/android.jpg)

**[Download Dock.apk](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Dock.apk)** (Android 8 or later), open it and tap *Usar Dock como pantalla de inicio* to make it your
home screen. A dock with up to five apps, and the app menu with search (button or swipe up): apps, their shortcuts, Settings screens and, only if you grant access, your files by name. Long-press an app to pin, move or
uninstall it. No widgets, folders or notification badges.

## Privacy

No telemetry. It connects to GitHub to look for updates, and for the Claude usage meter (Windows only): it reads the
local Claude Code session and asks `api.anthropic.com` for the percentage every 3 minutes.

## Build

From the repository root:

```powershell
.\build.ps1 Dock
```

Windows 10/11 only (.NET Framework 4.8 ships with it). The first run downloads the official C#
compiler (Roslyn) from NuGet into `.tools\`. Output: `dist\Dock.exe` and `dist\DockSetup.exe`.
Code shared with the other Personalización apps lives in [`Shared\`](../Shared).

Full documentation (in Spanish): [README.md](README.md).

## License

[MIT](../LICENSE)
