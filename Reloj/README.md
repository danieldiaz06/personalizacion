<p align="center"><img src="assets/icono.png" width="112" alt="Icono de Reloj"></p>

<h1 align="center">Reloj</h1>

<p align="center">La hora dentro del fondo de pantalla, con el sujeto de la foto por delante de los números. Para Windows, Linux y Android.</p>

<p align="center"><a href="README.en.md">Read in English</a> · <a href="../README.md">Personalización</a></p>

![Reloj](docs/screenshots/clock.jpg)

La hora en grande dentro del fondo de pantalla, como en Wallpaper Engine o en la pantalla de bloqueo del iPhone, con el sujeto de la imagen (un coche, una persona, una montaña) **por delante** de los números.

## Instalar en Windows

Descarga `RelojSetup.exe` de la [última versión](https://github.com/danieldiaz06/personalizacion/releases/latest) y ejecútalo (no pide permisos de administrador). Instala el reloj en `%LOCALAPPDATA%\Programs\Reloj`, lo añade al menú Inicio y, si dejas marcada la opción, lo inicia con Windows. Se desinstala desde *Configuración > Aplicaciones* o volviendo a abrir el instalador.

Se actualiza solo: cuando sale una versión nueva la descarga y la instala con el equipo sin usar.

## Cómo se usa

Al abrirlo, la hora aparece sobre tu fondo de Windows. Sus opciones están en su icono de la bandeja (junto a la hora del Dock o de la barra de tareas), con clic izquierdo o derecho.

**Poner algo delante de la hora:**

1. *Fondo > Elegir imagen…* (o deja el fondo de Windows).
2. *Delante de la hora > Recortar el sujeto con Paint…*: la imagen se abre en Paint.
3. En Paint, *Quitar fondo* y guarda con `Ctrl+S`. En cuanto guardas, lo que queda de la imagen se pone delante de los números.

Si ya tienes el recorte hecho en otro programa (la misma imagen, con el fondo transparente, en PNG), usa *Elegir recorte (PNG transparente)…*. Si cambias de imagen, el recorte anterior deja de usarse porque ya no encaja.

| Opción | Qué hace |
|---|---|
| Fondo | El fondo de Windows (lo sigue si lo cambias) o una imagen tuya |
| Delante de la hora | Recortar con Paint, elegir un recorte o nada |
| Posición | Arriba, detrás del centro, centro o abajo |
| Tamaño | Mediano, grande o enorme |
| Grosor | Fina, normal o gruesa |
| Color | A juego con el fondo (un tono más claro u oscuro de la propia imagen), blanco o negro |
| Fecha encima de la hora | `Domingo, 13 de diciembre` sobre los números |

Los ajustes y el recorte de Paint se guardan en `%APPDATA%\Reloj`. Cada minuto dibuja la imagen con la hora y se la da a Windows como fondo, solo para esta sesión: tu fondo de siempre sigue guardado, y vuelve al salir del reloj o al reiniciar. Con varias pantallas, todas muestran la misma imagen (la de la principal).

## Linux

![Reloj en Linux](docs/screenshots/linux.jpg)

**[Descarga Reloj-x86_64](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Reloj-x86_64)** e instálalo (se abrirá al iniciar sesión):

```bash
chmod +x Reloj-x86_64 && ./Reloj-x86_64 instalar
reloj fondo ~/Imágenes/foto.jpg
reloj recorte ~/Imágenes/foto-recortada.png
reloj
```

Se maneja desde el terminal, y los cambios se ven al momento: `reloj posicion centro`, `reloj tamano grande`, `reloj color auto`,
`reloj fecha no`… `reloj ayuda` las enseña todas. `reloj salir` devuelve el fondo que tenías. El recorte se hace con
cualquier editor que guarde PNG con transparencia.

Pone el fondo en GNOME, Cinnamon, MATE, Plasma y XFCE, y con `swaybg` (Sway) o `feh` (otros con X11). Está probado con `feh` en una
pantalla virtual y con un GNOME simulado, no en cada escritorio.

## Android

![Reloj en Android: los ajustes y el fondo puesto](docs/screenshots/android.jpg)

**[Descarga Reloj.apk](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Reloj.apk)** (Android 8 o posterior), elige la imagen y pulsa *Poner de fondo*. Es un fondo animado que
solo se dibuja una vez por minuto, mientras se ve, así que apenas gasta batería.

Para que algo quede por delante de la hora hace falta la misma imagen en PNG sin el fondo. En muchos móviles la galería
la saca manteniendo pulsado el sujeto; tiene que conservar el tamaño de la foto original para que encaje.

## Código

La versión de Linux está en [`linux/`](linux) y la de Android en [`android/`](android). La de Windows:


- `src\RelojApp.cs`: arranque y una sola instancia.
- `src\Wallpaper.cs`: los ajustes, la escena (imagen, hora, recorte), pintarla y ponerla de fondo cada minuto, y el menú de la bandeja. (Meter una ventana detrás de los iconos, como Wallpaper Engine, no se ve en Windows 11 24H2 y posteriores.)
- `setup\RelojSetup.cs`: el instalador.

Para revisar el diseño sin tocar la pantalla, `Reloj.exe --shot captura.png [fondo] [recorte]` guarda una imagen de 1920×1080 y se cierra. `Reloj.exe --probe captura.png` arranca normal y, a los 3 segundos, guarda lo que está poniendo de fondo.

## Compilar

Desde la raíz del repositorio:

```powershell
.\build.ps1 Reloj
```

Solo hace falta Windows 10/11 (.NET Framework 4.8 viene de serie). La primera vez descarga el
compilador oficial de C# (Roslyn) de NuGet en `.tools\`. Genera `dist\Reloj.exe` y su instalador
`dist\RelojSetup.exe`. El código común con las demás apps de Personalización (interop con Win32,
tema oscuro, diálogos e instalador) está en [`Shared\`](../Shared).

## Licencia

[MIT](../LICENSE)
