<p align="center"><img src="assets/icono.png" width="112" alt="Reloj icon"></p>

<h1 align="center">Reloj</h1>

<p align="center">The time inside your wallpaper, with the photo's subject in front of the digits.</p>

<p align="center"><a href="README.es.md">Leer en español</a></p>

![Reloj](docs/screenshots/clock.jpg)

*Reloj* is Spanish for clock.

## Features

- Big clock drawn into the desktop wallpaper, like the iPhone lock screen or Wallpaper Engine.
- **Subject in front of the time**: cut it out with Paint's *Remove background* (the app opens it
  for you and picks up the result when you save) or choose your own transparent PNG.
- Position, size, weight, color (matched to the image, white or black) and an optional date line.
- Redraws once a minute and sets the wallpaper for the current session only: your usual wallpaper
  comes back when you quit or restart. 0 % CPU in between.

## Install

Run `RelojSetup.exe` (no admin rights). It installs to `%LOCALAPPDATA%\Programs\Reloj` and can start
with Windows. Settings live in `%APPDATA%\Reloj`. Uninstall from *Settings → Apps*.

## Build

```powershell
.\build.ps1
```

Windows 10/11 only (.NET Framework 4.8 ships with it). The first run downloads the official C#
compiler (Roslyn) from NuGet into `.tools\`. Output: `dist\Reloj.exe` and `dist\RelojSetup.exe`.

Part of my app family (Calendario, Recordatorios, Notas, Música, Archivos, Dock, Reloj, Juegos):
each one is independent, all share the same style and icons. Full documentation (in Spanish):
[README.es.md](README.es.md).

## License

[MIT](LICENSE)
