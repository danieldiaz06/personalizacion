<p align="center"><img src="assets/icono.png" width="112" alt="Reloj icon"></p>

<h1 align="center">Reloj</h1>

<p align="center">The time inside your wallpaper, with the photo's subject in front of the digits.</p>

<p align="center"><a href="README.md">Leer en español</a> · <a href="../README.en.md">Personalización</a></p>

![Reloj](docs/screenshots/clock.jpg)

*Reloj* is Spanish for clock.

## Features

- Big clock drawn into the desktop wallpaper, like the iPhone lock screen or Wallpaper Engine.
- **Subject in front of the time**: cut it out with Paint's *Remove background* (the app opens it
  for you and picks up the result when you save) or choose your own transparent PNG.
- Position, size, weight, color (matched to the image, white or black) and an optional date line.
- Redraws once a minute and sets the wallpaper for the current session only: your usual wallpaper
  comes back when you quit or restart. 0 % CPU in between.

## Install on Windows

Download `RelojSetup.exe` from the [latest release](https://github.com/danieldiaz06/personalizacion/releases/latest) and run it (no admin rights). It installs to `%LOCALAPPDATA%\Programs\Reloj` and can start
with Windows. Settings live in `%APPDATA%\Reloj`. Uninstall from *Settings → Apps*.

It updates itself: a new version is downloaded and installed while the computer is idle.

## Linux

![Reloj on Linux](docs/screenshots/linux.jpg)

**[Download Reloj-x86_64](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Reloj-x86_64)** and install it with `chmod +x Reloj-x86_64 && ./Reloj-x86_64 instalar`. It is
controlled from the terminal and changes apply at once: `reloj fondo IMAGE`, `reloj recorte CUTOUT.png`, `reloj posicion centro`…
(`reloj ayuda` lists them). `reloj salir` restores your wallpaper. Works on GNOME, Cinnamon, MATE, Plasma and XFCE, and with
`swaybg` or `feh`. Tested with `feh` on a virtual display and a simulated GNOME, not on every desktop.

## Android

![Reloj on Android: settings and the wallpaper](docs/screenshots/android.jpg)

**[Download Reloj.apk](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Reloj.apk)** (Android 8 or later), pick an image and tap *Poner de fondo*. It is a live wallpaper that
draws once a minute and only while visible. To put something in front of the time, pick the same image as a PNG without its
background, at the original size.

## Build

From the repository root:

```powershell
.\build.ps1 Reloj
```

Windows 10/11 only (.NET Framework 4.8 ships with it). The first run downloads the official C#
compiler (Roslyn) from NuGet into `.tools\`. Output: `dist\Reloj.exe` and `dist\RelojSetup.exe`.
Code shared with the other Personalización apps lives in [`Shared\`](../Shared).

Full documentation (in Spanish): [README.md](README.md).

## License

[MIT](../LICENSE)
