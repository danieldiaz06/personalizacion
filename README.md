<p align="center"><img src="assets/icono.png" width="112" alt="Dock icon"></p>

<h1 align="center">Dock</h1>

<p align="center">A macOS-style Dock that replaces the Windows 10/11 taskbar.</p>

<p align="center"><a href="README.es.md">Leer en español</a></p>

![Dock](docs/screenshots/dock.png)

## Features

- **Pinned and open apps** with magnification, window-count dots and live window previews on hover.
- **System area** on the right, in the taskbar's order: now playing (cover art and an equalizer),
  timer, **Claude usage** (5-hour and weekly limits), tray icons, a file shelf, network / volume /
  battery and the clock. Each one opens its own panel.
- **Settings window** like the macOS Dock pane: size, magnification, icon shape, light / dark /
  colored tiles, translucent or opaque, floating or docked, auto-hide modes.
- Hides the Windows taskbar while it runs and gives it back exactly as it was on exit or uninstall.

## Install

Run `DockSetup.exe` (no admin rights). It installs to `%LOCALAPPDATA%\Programs\Dock`, adds a Start
menu entry and can start with Windows. Uninstall from *Settings → Apps*.

## Privacy

No telemetry, no update checks. The only network request is the Claude usage meter: it reads the
local Claude Code session and asks `api.anthropic.com` for the percentage every 3 minutes.

## Build

```powershell
.\build.ps1
```

Windows 10/11 only (.NET Framework 4.8 ships with it). The first run downloads the official C#
compiler (Roslyn) from NuGet into `.tools\`. Output: `dist\Dock.exe` and `dist\DockSetup.exe`.
`Shared\` holds the code common to my Windows apps; each app carries its own copy so it builds alone.

Part of my app family (Calendario, Recordatorios, Notas, Música, Archivos, Dock, Reloj, Juegos):
each one is independent, all share the same style and icons. Full documentation (in Spanish):
[README.es.md](README.es.md).

## License

[MIT](LICENSE)
