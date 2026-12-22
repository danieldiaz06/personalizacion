<h1 align="center">Personalización</h1>

<p align="center">
  Native, lightweight, telemetry-free apps to make Windows 10/11 your own.<br>
  <a href="README.md">Leer en español</a>
</p>

<p align="center">
  <a href="https://github.com/danieldiaz06/personalizacion/releases/latest"><img src="https://img.shields.io/badge/download-latest%20release-0A84FF?style=flat-square" alt="Download"></a>
  <a href="https://github.com/danieldiaz06/personalizacion/actions/workflows/compilar.yml"><img src="https://github.com/danieldiaz06/personalizacion/actions/workflows/compilar.yml/badge.svg" alt="Build"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-555?style=flat-square&logo=windows" alt="Windows 10 | 11">
  <img src="https://img.shields.io/badge/C%23-WPF-512bd4?style=flat-square" alt="C# WPF">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-555?style=flat-square" alt="MIT"></a>
</p>

![The Dock and the Clock on the desktop](docs/escritorio.png)

Software I built for my own PC because the existing options were too heavy, needed admin rights or
sent data who knows where. Each app is independent (installs and uninstalls on its own), but they
all share the same style, icons and base code. The apps' UI is in Spanish.

## Apps

| | App | What it does |
|---|---|---|
| <img src="Dock/assets/icono.png" width="48" alt=""> | [**Dock**](Dock/README.en.md) | A macOS-style Dock that replaces the taskbar and the Start menu: app search, magnification, live window previews, now playing, quick settings, tray icons and Claude usage. |
| <img src="Reloj/assets/icono.png" width="48" alt=""> | [**Reloj**](Reloj/README.en.md) (Clock) | The time inside your wallpaper, with the photo's subject in front of the digits, like the iPhone lock screen. |

## Install

Download the installer you want (`DockSetup.exe`, `RelojSetup.exe`) from the
[latest release](https://github.com/danieldiaz06/personalizacion/releases/latest) and run it.
No admin rights (per-user install in `%LOCALAPPDATA%\Programs`), clean uninstall from
*Settings → Apps*, and no telemetry, analytics or update checks.

## How it's built

- **C# and WPF on .NET Framework 4.8**, which ships with Windows: nothing to install, executables of a few hundred KB.
- **No Visual Studio needed**: `build.ps1` downloads the official compiler (Roslyn) from NuGet and builds everything from PowerShell.
- **Low-level Windows integration** (Win32, WinRT, the notification area, the wallpaper) via P/Invoke, in `Shared\`.
- **GitHub Actions CI**: every push to `main` is built on Windows and the installers are published to the *ultima* release.
- **Built with AI**: I design the behaviour and test it on my machine; Claude Code writes much of the code.

## Build

```powershell
.\build.ps1          # every app
.\build.ps1 Reloj    # just one
```

## License

[MIT](LICENSE) · Daniel Díaz
