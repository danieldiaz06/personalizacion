<h1 align="center">Personalización</h1>

<p align="center">
  Apps nativas, ligeras y sin telemetría para dejar Windows, Linux y Android a tu gusto.<br>
  <a href="README.en.md">Read in English</a>
</p>

<p align="center">
  <a href="https://github.com/danieldiaz06/personalizacion/releases/latest"><img src="https://img.shields.io/badge/descargar-última%20versión-0A84FF?style=flat-square" alt="Descargar"></a>
  <a href="https://github.com/danieldiaz06/personalizacion/actions/workflows/compilar.yml"><img src="https://github.com/danieldiaz06/personalizacion/actions/workflows/compilar.yml/badge.svg" alt="Compilar"></a>
  <img src="https://img.shields.io/badge/Windows%20%7C%20Linux%20%7C%20Android-555?style=flat-square" alt="Windows, Linux y Android">
  <img src="https://img.shields.io/badge/C%23%20%7C%20Rust%20%7C%20Kotlin-512bd4?style=flat-square" alt="C#, Rust y Kotlin">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licencia-MIT-555?style=flat-square" alt="MIT"></a>
</p>

![El Dock y el Reloj en el escritorio](docs/escritorio.png)

Software que he hecho para mi propio PC porque lo que había no me convencía: o pesaba demasiado,
o pedía permisos de administrador, o mandaba datos a quién sabe dónde. Cada app es independiente
(se instala y se desinstala sola), pero todas comparten estilo, iconos y código base.

## Apps

<table>
<tr>
<td align="center" width="50%" valign="top">
<a href="Dock"><img src="Dock/assets/icono.png" width="88" alt=""><br><b>Dock</b></a><br>
Un Dock al estilo de macOS que sustituye a la barra de tareas y al menú Inicio: buscador de apps, ampliación, vistas previas de
ventanas, música, controles rápidos, bandeja del sistema y el uso de Claude.
</td>
<td align="center" width="50%" valign="top">
<a href="Reloj"><img src="Reloj/assets/icono.png" width="88" alt=""><br><b>Reloj</b></a><br>
La hora dentro del fondo de pantalla, con el sujeto de la foto por delante de los números,
como en la pantalla de bloqueo del iPhone.
</td>
</tr>
</table>

## Instalar

| App | Windows | Linux | Android |
|---|---|---|---|
| Dock | [DockSetup.exe](https://github.com/danieldiaz06/personalizacion/releases/latest/download/DockSetup.exe) | [Dock-x86_64](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Dock-x86_64) | [Dock.apk](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Dock.apk) |
| Reloj | [RelojSetup.exe](https://github.com/danieldiaz06/personalizacion/releases/latest/download/RelojSetup.exe) | [Reloj-x86_64](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Reloj-x86_64) | [Reloj.apk](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Reloj.apk) |

En Windows es un instalador y en Android un APK: basta con abrirlos. En Linux es un solo archivo, que se instala con
`chmod +x Dock-x86_64 && ./Dock-x86_64 instalar`. Las versiones de Linux y Android son más sencillas que la de Windows;
el README de cada app dice qué tiene cada una.

- **Sin permisos de administrador**: se instala solo para tu usuario (en Windows, en `%LOCALAPPDATA%\Programs`).
- **Se desinstala limpio**: en Windows, desde *Configuración > Aplicaciones*, y deja todo como estaba.
- **Se actualizan solas**: al arrancar y cada 6 horas miran si hay una versión nueva en las *Releases* de este repositorio;
  si la hay, la descargan, comprueban su SHA-256 y la instalan cuando no estás usando el equipo. En Android, la primera
  vez hay que dar permiso; desde Android 12 las siguientes se instalan solas. En Linux hace falta `curl`.
- **Sin telemetría**: no hay analíticas ni rastreadores. Para actualizarse solo se conectan a GitHub, sin enviar datos.

## Cómo está hecho

- **Windows: C# y WPF sobre .NET Framework 4.8**, que ya viene con Windows: no hay que instalar nada y los
  ejecutables pesan unos cientos de KB.
- **Linux: Rust**, en un ejecutable estático de unos 2 MB que vale para cualquier distribución x86_64.
- **Android: Kotlin sin ninguna librería**: cada APK pesa menos de 1 MB.
- **Sin Visual Studio**: `build.ps1` descarga el compilador oficial (Roslyn) de NuGet y compila
  todo desde PowerShell.
- **Integración con Windows** a bajo nivel (Win32, WinRT, la bandeja del sistema, el fondo de
  pantalla) con P/Invoke, en `Shared\`.
- **CI con GitHub Actions**: cada cambio en `main` se compila en Windows y Linux, se prueba en una pantalla
  virtual y en un emulador de Android, y se publica como una versión nueva.
- **Hecho con IA**: diseño el comportamiento y lo pruebo en mi equipo; Claude Code escribe gran
  parte del código.

```
personalizacion/
├── build.ps1        compila todas las apps (o una: .\build.ps1 Dock)
├── Shared/          código común: Win32, tema oscuro, diálogos, instalador y actualización
├── Dock/            src/ y setup/ (Windows), linux/, android/, assets/, docs/ y su README
└── Reloj/           ídem
```

## Compilar

```powershell
.\build.ps1          # todas las apps
.\build.ps1 Reloj    # solo una
```

Genera en `dist\` cada app de Windows y su instalador. Las otras: `cargo build --release` en `<App>/linux` y
`gradle assembleRelease` en `<App>/android`. Para añadir una app nueva basta con crear su carpeta
(`src\`, `setup\`, `assets\icono.ico`) y una línea en el catálogo de `build.ps1`.

## Licencia

[MIT](LICENSE) · Daniel Díaz
