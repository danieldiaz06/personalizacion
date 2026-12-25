<h1 align="center">Personalización</h1>

<p align="center">
  Native, lightweight, telemetry-free apps to make Windows, Linux and Android your own.<br>
  <a href="README.md">Leer en español</a>
</p>

<p align="center">
  <a href="https://github.com/danieldiaz06/personalizacion/releases/latest"><img src="https://img.shields.io/badge/download-latest%20release-0A84FF?style=flat-square" alt="Download"></a>
  <a href="https://github.com/danieldiaz06/personalizacion/actions/workflows/compilar.yml"><img src="https://github.com/danieldiaz06/personalizacion/actions/workflows/compilar.yml/badge.svg" alt="Build"></a>
  <img src="https://img.shields.io/badge/Windows%20%7C%20Linux%20%7C%20Android-555?style=flat-square" alt="Windows, Linux and Android">
  <img src="https://img.shields.io/badge/C%23%20%7C%20Rust%20%7C%20Kotlin-512bd4?style=flat-square" alt="C#, Rust and Kotlin">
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

| App | Windows | Linux | Android |
|---|---|---|---|
| Dock | [DockSetup.exe](https://github.com/danieldiaz06/personalizacion/releases/latest/download/DockSetup.exe) | [Dock-x86_64](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Dock-x86_64) | [Dock.apk](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Dock.apk) |
| Reloj | [RelojSetup.exe](https://github.com/danieldiaz06/personalizacion/releases/latest/download/RelojSetup.exe) | [Reloj-x86_64](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Reloj-x86_64) | [Reloj.apk](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Reloj.apk) |

Windows gets an installer and Android an APK: just open them. Linux gets a single file, installed with
`chmod +x Dock-x86_64 && ./Dock-x86_64 instalar`. The Linux and Android versions are simpler than the Windows one; each
app's README says what they include.

- **No admin rights**: per-user install (on Windows, in `%LOCALAPPDATA%\Programs`), with a clean uninstall.
- **Automatic updates**: on start and every 6 hours they check this repository's releases, download a new version, verify
  its SHA-256 and install it while you are not using the computer. On Android the first update asks for permission; from
  Android 12 on, later ones install themselves. Linux needs `curl`.
- **No telemetry**: no analytics or trackers. Updating only connects to GitHub and sends no data.

## How it's built

- **Windows: C# and WPF on .NET Framework 4.8**, which ships with Windows: nothing to install, executables of a few hundred KB.
- **Linux: Rust**, as a static executable of about 2 MB that runs on any x86_64 distribution.
- **Android: Kotlin with no libraries**: each APK is under 1 MB.
- **No Visual Studio needed**: `build.ps1` downloads the official compiler (Roslyn) from NuGet and builds everything from PowerShell.
- **Low-level Windows integration** (Win32, WinRT, the notification area, the wallpaper) via P/Invoke, in `Shared\`.
- **GitHub Actions CI**: every push to `main` is built on Windows and Linux, tested on a virtual display and an Android emulator, and published as a new version.
- **Built with AI**: I design the behaviour and test it on my machine; Claude Code writes much of the code.

## Build

```powershell
.\build.ps1          # every app
.\build.ps1 Reloj    # just one
```

That builds the Windows apps. The others: `cargo build --release` in `<App>/linux` and `gradle assembleRelease` in `<App>/android`.

## License

[MIT](LICENSE) · Daniel Díaz
