<h1 align="center">Personalización</h1>

<p align="center">
  Apps nativas, ligeras y sin telemetría para dejar Windows 10/11 a tu gusto.<br>
  <a href="README.en.md">Read in English</a>
</p>

<p align="center">
  <a href="https://github.com/danieldiaz06/personalizacion/releases/latest"><img src="https://img.shields.io/badge/descargar-última%20versión-0A84FF?style=flat-square" alt="Descargar"></a>
  <a href="https://github.com/danieldiaz06/personalizacion/actions/workflows/compilar.yml"><img src="https://github.com/danieldiaz06/personalizacion/actions/workflows/compilar.yml/badge.svg" alt="Compilar"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-555?style=flat-square&logo=windows" alt="Windows 10 | 11">
  <img src="https://img.shields.io/badge/C%23-WPF-512bd4?style=flat-square" alt="C# WPF">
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

Descarga el instalador de la app que quieras (`DockSetup.exe`, `RelojSetup.exe`) de la
[última versión](https://github.com/danieldiaz06/personalizacion/releases/latest) y ábrelo.

- **Sin permisos de administrador**: se instala solo para tu usuario, en `%LOCALAPPDATA%\Programs`.
- **Se desinstala limpio** desde *Configuración > Aplicaciones* y deja Windows como estaba.
- **Sin telemetría**: no hay analíticas, ni rastreadores, ni comprobación de actualizaciones.

## Cómo está hecho

- **C# y WPF sobre .NET Framework 4.8**, que ya viene con Windows: no hay que instalar nada y los
  ejecutables pesan unos cientos de KB.
- **Sin Visual Studio**: `build.ps1` descarga el compilador oficial (Roslyn) de NuGet y compila
  todo desde PowerShell.
- **Integración con Windows** a bajo nivel (Win32, WinRT, la bandeja del sistema, el fondo de
  pantalla) con P/Invoke, en `Shared\`.
- **CI con GitHub Actions**: cada cambio en `main` se compila en Windows y publica los
  instaladores en la release *ultima*.
- **Hecho con IA**: diseño el comportamiento y lo pruebo en mi equipo; Claude Code escribe gran
  parte del código.

```
personalizacion/
├── build.ps1        compila todas las apps (o una: .\build.ps1 Dock)
├── Shared/          código común: Win32, tema oscuro, diálogos e instalador
├── Dock/            src/, setup/, assets/, docs/ y su README
└── Reloj/           ídem
```

## Compilar

```powershell
.\build.ps1          # todas las apps
.\build.ps1 Reloj    # solo una
```

Genera en `dist\` cada app y su instalador. Para añadir una app nueva basta con crear su carpeta
(`src\`, `setup\`, `assets\icono.ico`) y una línea en el catálogo de `build.ps1`.

## Licencia

[MIT](LICENSE) · Daniel Díaz
