<p align="center"><img src="assets/icono.png" width="112" alt="Icono de Dock"></p>

<h1 align="center">Dock</h1>

<p align="center">Un Dock al estilo de macOS que sustituye a la barra de tareas de Windows 10/11. También para Linux y como pantalla de inicio de Android.</p>

<p align="center"><a href="README.en.md">Read in English</a> · <a href="../README.md">Personalización</a></p>

![Dock](docs/screenshots/dock.png)

Un Dock minimalista al estilo de macOS abajo en el centro, a juego con el resto de mis apps: placa translúcida, iconos que crecen al pasar el ratón y el nombre de la app en una pastilla. En Windows, el Dock, su menú y sus ventanas son **claros u oscuros según el modo de Windows** (*Configuración > Personalización > Colores*) y cambian con él al momento.

## Instalar en Windows

Descarga `DockSetup.exe` de la [última versión](https://github.com/danieldiaz06/personalizacion/releases/latest) y ejecútalo (no pide permisos de administrador). Instala el Dock en `%LOCALAPPDATA%\Programs\Dock`, lo arranca, lo añade al menú Inicio y, si dejas marcada la opción, lo inicia con Windows. Se desinstala desde *Configuración > Aplicaciones* o volviendo a abrir el instalador; al desinstalarlo vuelve la barra de tareas de Windows.

Se actualiza solo: cuando sale una versión nueva la descarga y la instala con el equipo sin usar, sin cambiar tus ajustes.

Lo que sigue describe la versión de **Windows**. Las de [Linux](#linux) y [Android](#android) son más sencillas.

## Qué tiene

De izquierda a derecha:

- **Apps**: abre el menú de apps del Dock (ver abajo).
- **Apps del Dock**: la primera vez, lo que tenías anclado a la barra de tareas.
- **Apps abiertas** que no están en el Dock, tras una línea.
- **La zona del sistema**, tras otra línea, como el extremo derecho de la barra de tareas de Windows (ver abajo).

Los **puntos** debajo indican cuántas ventanas tiene abiertas la app (uno por ventana, hasta tres). Al dejar el ratón sobre una app abierta aparece, como en la barra de Windows, una **vista previa en directo de cada ventana** con su título: clic para traerla al frente, × o clic central para cerrarla.

## El menú de apps

![El menú de apps: abierto y buscando «re»](docs/screenshots/menu.png)

Sustituye al menú Inicio. Se abre en el centro de la pantalla con el icono **Apps** o con la **tecla Windows**:

- **Buscar**: escribe nada más abrirlo. No distingue acentos, vale el principio de cualquier palabra y también las iniciales (`vsc` → Visual Studio Code), y perdona una errata (`exel` → Excel). Encuentra:
  - **Apps**, por su nombre o por lo que hacen (`navegador`, `captura`, `juegos`).
  - **Lo que hay dentro de las apps**: las tareas de su menú de la barra de Windows (`incógnito` → nueva ventana de incógnito de Chrome).
  - **Configuración** de Windows y Panel de control, con las mismas palabras que el menú Inicio (`bluetooth`, `modo oscuro`, `variables de entorno`), y abre la página exacta.
  - **Archivos y carpetas** de tu carpeta de usuario, por su nombre. No usa el índice de Windows: funciona aunque esté apagado.
  - Al final, buscar en el Explorador o en Google. Nada de lo que escribes sale del PC salvo que elijas esta última.
- **Más usadas**: las que más abres y no están ya en el Dock. Sale del recuento que lleva Windows y de lo que abres desde el menú (`%APPDATA%\Dock\menu.json`); no sale del PC.
- **Todas las apps**, por orden alfabético y con los iconos del Dock.
- **Clic derecho** en una app: abrir, ejecutar como administrador, añadir o quitar del Dock, mostrar en la carpeta y desinstalar.
- Abajo, Configuración y **energía**: bloquear, suspender, cerrar sesión, reiniciar y apagar.

Con el teclado: flechas para moverse, Intro para abrir, Esc para borrar la búsqueda o cerrar.

La tecla Windows solo cuenta si se pulsa sola: Win+E, Win+L y las demás siguen igual, y no hace nada en juegos a pantalla completa. El menú Inicio de Windows sigue en `Ctrl+Esc`, y en *Ajustes del Dock* se puede volver a él del todo.

## La zona del sistema

A la derecha del Dock, en el orden de la barra de Windows:

- lo que **suena** (carátula y un ecualizador del color de la portada), mientras suena o hasta 8 s después de pausar;
- el **temporizador**, si hay uno en marcha;
- el **uso de Claude**: porcentaje del límite de 5 horas y su anillo (al pasar el ratón, también el semanal);
- **^**: los iconos de la bandeja del sistema, también los ocultos;
- la **bandeja de archivos**, si tiene alguno;
- **red, volumen y batería**: Wi‑Fi o Ethernet (en rojo sin conexión), el altavoz según el volumen y la batería. La rueda del ratón encima sube o baja el volumen;
- la **hora y la fecha**.

Cada parte abre su propia ventana encima de ella, del tamaño de lo que muestra (como los paneles de la barra de Windows); un clic en la misma parte, en cualquier otro sitio o Esc la cierra, y un clic en otra parte abre la suya en su lugar:

| Ventana | Qué tiene |
|---|---|
| Música | Carátula (clic para abrir la app), título, barra de progreso (clic para saltar), anterior / reproducir / siguiente |
| Controles | Wi‑Fi (con la red), Bluetooth (con el dispositivo), modo avión, accesibilidad, ahorro de energía y subtítulos en directo; brillo y volumen; batería y salida de audio (clic en el nombre para elegir otra salida o el micrófono). Clic derecho en Wi‑Fi, Bluetooth o modo avión abre su página de Configuración |
| Calendario | Fecha y hora, el mes (flechas o rueda; clic en el mes para volver a hoy) y una sesión de concentración de 5 a 240 minutos |
| Iconos | Los iconos de la bandeja. Clic, doble clic y clic derecho funcionan como en la barra de tareas |
| Claude | Límite de 5 horas y semanal, con la hora de reinicio (clic para actualizar) |
| Temporizador | 1, 5, 10, 15, 25, 45 o 60 minutos, u otro tiempo; cuenta atrás y cancelar |
| Bandeja | Archivos que sueltas en la zona del sistema para tenerlos a mano; luego los arrastras a otra carpeta. Doble clic los abre; clic derecho para quitarlos |

**Avisos**, en una tarjeta pequeña encima de la zona: canción nueva; enchufar o desenchufar y batería baja (20, 10 y 5 %); Claude al 75/90/100 % del límite de 5 horas y al 80/95/100 % del semanal; fin del temporizador. No salen sobre juegos o vídeos a pantalla completa.

**Clic derecho** en la zona (o el engranaje del panel): mostrar u ocultar el uso de Claude, red/volumen/batería y la hora. Se guarda en `%APPDATA%\Dock\sistema.json` (la primera vez se trae la bandeja del antiguo notch).

**Uso de Claude**: se lee con la sesión de Claude Code del PC (`%USERPROFILE%\.claude\.credentials.json`). El token solo se envía a `api.anthropic.com` para pedir el porcentaje, cada 3 minutos. Si no hay sesión o ha caducado, el panel lo dice; basta con abrir Claude Code.

**Detalles**: Windows no deja activar su modo avión desde otra app, así que se apagan todas las radios y al desactivarlo se encienden las que estaban encendidas. El ahorro de energía solo se puede cambiar desde Configuración, que es lo que abre su botón. El brillo tiene un deslizador por pantalla (la del portátil y cada monitor con DDC/CI, con su nombre); con la tapa cerrada solo salen los monitores. Para los iconos de la bandeja el Dock crea una segunda ventana de bandeja invisible delante de la de Windows: las apps le mandan sus iconos y el Dock se los pasa intactos a la barra de tareas.

## Cómo se usa

| Acción | Qué hace |
|---|---|
| Clic | Abre la app; si ya está abierta la trae al frente; si ya está al frente, pasa a su siguiente ventana o la minimiza |
| Clic central o Mayús + clic | Abre una ventana nueva |
| Clic derecho en una app | Sus ventanas, nueva ventana, *Mantener en el Dock*, mostrar en la carpeta, **Cambiar icono…** (un .ico o .png propio; *Icono original* lo deshace), cerrar y **Finalizar tarea** (cierra la app al momento, como en la barra de Windows; útil si se ha colgado) |
| Arrastrar un icono | Lo cambia de sitio; arrastrado hacia arriba y fuera del Dock, lo quita |
| Soltar programas, accesos directos o carpetas en el Dock | Los añade |
| Arrastrar la línea separadora arriba o abajo, o Ctrl + rueda | Cambia el tamaño del Dock |
| Clic derecho en el Dock | Menú rápido (fijo o cuándo ocultarse, todo el ancho, ampliación, saltos, translúcido, flotante) y **Ajustes del Dock…** |

**Ajustes del Dock** (una ventana como el panel Dock de macOS; los cambios se ven al momento y se guardan en `%APPDATA%\Dock`):

- **Tamaño del Dock**: de 32 a 96 px (también arrastrando la línea separadora o con Ctrl + rueda).
- **Tamaño de los iconos**: cuánto ocupa cada icono dentro de su sitio (60–100 %).
- **Ampliación** y **cuánto crece** el icono bajo el ratón (×1,1 a ×2).
- **Forma de los iconos**: *Cuadrados (macOS)*, todos como el cuadrado redondeado de macOS, u *Originales*, los de Windows tal cual.
- **Apariencia**: los iconos que ya son cuadrados se recortan a la forma de macOS; los demás (Chrome, Spotify, carpetas…) se ponen sobre una placa *clara*, *oscura* o *de su color*. En **Automática** (la de serie) es clara u oscura según el modo de Windows y cambia con él al momento. Los que son un dibujo blanco sobre un color liso (Claude…) se invierten: el dibujo en su color sobre la misma placa que el resto. En **Oscura** (modo oscuro, como en macOS) además los iconos cuadrados con fondo blanco (Notas, Calendario…) pasan al mismo gris oscuro que las placas y conservan sus colores. El botón de apps también sigue la apariencia elegida.
- **Ajuste al cuadrado**: cuánto llenan su cuadrado los iconos que no son cuadrados (Chrome, Spotify, carpetas…), de *con margen* (50 %) a *hasta el borde* (100 %, recortados a la forma de macOS). Por defecto, 86 %.
- **Fondo**: *Translúcido* (se ve el escritorio a través, como en macOS) u *Opaco* (placa sólida).
- **Posición**: *Flotante* (separado del borde de abajo y con todas las esquinas redondeadas) o *Pegado al borde* (apoyado en el borde de la pantalla, como el Dock clásico de macOS).
- **Ancho**: *Compacto* (lo que ocupan sus iconos) o *Todo el ancho* (de lado a lado de la pantalla, con las apps en el centro y la zona del sistema a la derecha, como la barra de Windows 11).
- Cuándo ocultarse, deslizamiento, saltos al abrir una app, ocultar la barra de tareas de Windows, iniciar con Windows, *Restablecer* y *Salir del Dock*.

Cuándo ocultarse:

- **Fijo (las ventanas se ajustan)**: el Dock se reserva su franja de pantalla y las ventanas maximizadas se quedan encima de él. Si Windows pierde ese hueco (a veces lo acepta y no lo aplica), el Dock lo recupera solo.
- **Ocultar si una ventana lo tapa**: se esconde cuando alguna ventana está maximizada o llega a la zona del Dock, aunque no sea la activa, y vuelve en cuanto ninguna lo tapa (o al minimizarlas o ir al escritorio). Cambiar de una ventana a otra no lo hace parpadear.
- **Ocultar siempre**: está escondido.

En los dos últimos, las ventanas usan toda la pantalla y el Dock sale al tocar el borde de abajo: enseguida justo debajo del Dock, y con algo más de espera en el resto del borde o con el botón pulsado, para que no salga sin querer. Al apartar el ratón se va antes cuanto más lejos esté. Los avisos (canción nueva, batería…) salen solos, sin levantar el Dock.

**Fijo** y a **todo el ancho** a la vez, equivale a una barra de tareas clásica.

**Animaciones**: el *salto* del icono al abrir una app y el *deslizamiento* al ocultarse se activan por separado. Sin deslizamiento, el Dock aparece y desaparece al instante. La ampliación tiene su propio interruptor.
- No sale sobre juegos o vídeos a pantalla completa.

## La barra de tareas de Windows

Por defecto el Dock la esconde (y activa su opción de ocultarse sola para que no ocupe sitio). El reloj, la bandeja del sistema, la configuración rápida y el calendario están en la zona del sistema del propio Dock. Al salir del Dock o desinstalarlo, la barra vuelve tal como estaba.

**Mismas apps en los dos sitios**: las apps del Dock se anclan también a la barra de tareas, en el mismo orden, y lo que añades, quitas o mueves en el Dock cambia al momento en la barra. Va del Dock a la barra, no al revés: lo que ancles solo en Windows se queda en la barra, sin tocarlo. Las carpetas y los programas que no están en el menú Inicio solo salen en el Dock. Se desactiva en *Ajustes del Dock > Anclar las apps del Dock a la barra de tareas*. Windows no ofrece una forma pública de hacerlo, así que una actualización suya podría romperlo.

Si el Dock se cierra de golpe (por ejemplo, desde el Administrador de tareas), la barra se queda oculta: vuelve al abrir el Dock y salir desde su menú, o al desinstalarlo.

## Linux

![El Dock y su menú de apps en Linux](docs/screenshots/linux.png)

**[Descarga Dock-x86_64](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Dock-x86_64)** e instálalo (se abrirá al iniciar sesión):

```bash
chmod +x Dock-x86_64 && ./Dock-x86_64 instalar
~/.local/bin/dock
```

- Apps fijadas y abiertas, con ampliación, un punto en las abiertas y el nombre al pasar el ratón. La primera vez pone el
  navegador, los archivos, la terminal y otras que tengas.
- **Clic** abre, trae al frente, pasa a la siguiente ventana o minimiza; **clic central**, ventana nueva; **clic derecho**, sus
  ventanas, fijar o quitar y cerrar; **arrastrar** cambia el orden.
- Menú de apps con el mismo buscador: por lo que hace cada app, sus acciones («ventana privada»), los paneles de ajustes de tu escritorio y los archivos de tu carpeta personal. `dock menu` lo abre y lo cierra: asígnalo a un atajo de tu escritorio.
- Hora, fecha y batería. Clic derecho en ellas: tamaño, ampliación, ocultarse solo y suspender, reiniciar o apagar.
- `dock salir` lo cierra y `dock desinstalar` lo quita. Los ajustes están en `~/.config/dock/dock.conf`.

No tiene vistas previas, música, controles rápidos, bandeja del sistema ni uso de Claude. Funciona en escritorios X11 (Cinnamon,
MATE, XFCE, Plasma con X11, Openbox, i3…). **En GNOME y Plasma con Wayland no sirve**: no dejan que una app así se coloque en el
borde ni vea las ventanas de las demás. Está probado con Openbox en una pantalla virtual, no en cada escritorio.

## Android

![El Dock en Android: inicio, menú de apps y buscador](docs/screenshots/android.jpg)

**[Descarga Dock.apk](https://github.com/danieldiaz06/personalizacion/releases/latest/download/Dock.apk)** (Android 8 o posterior), ábrelo y pulsa *Usar Dock como pantalla de inicio*.

- El Dock abajo, con el botón de apps y hasta cinco apps; la primera vez, teléfono, mensajes, navegador y cámara.
- **Apps** o deslizar hacia arriba abre el menú, con el mismo buscador: apps, sus accesos directos y pantallas de Ajustes. Intro abre lo primero.
- **Buscar también en tus archivos** es opcional: pide el permiso de acceso a los archivos, y solo se usa para encontrarlos por su nombre.
- **Mantener pulsada** una app: añadirla o quitarla del Dock, moverla, ver su información o desinstalarla. En un hueco del
  inicio: cambiar el fondo o volver a otra pantalla de inicio.

No tiene widgets, carpetas ni avisos en los iconos. Los atajos de gestos del fabricante pueden ir algo menos fluidos con
una pantalla de inicio que no es la suya.

## Código

La versión de Linux está en [`linux/`](linux) y la de Android en [`android/`](android). La de Windows:


- `src\DockApp.cs`: arranque, una sola instancia y devolver la barra de tareas al salir.
- `src\DockWindow.cs`: el Dock, la ampliación, los clics, arrastrar y soltar, los menús, ocultarse y la franja reservada.
- `src\HideLogic.cs`: cuándo se esconde y cuándo vuelve.
- `src\DockIcons.cs`: los iconos en formato macOS (forma, placa y color).
- `src\DockSettingsWindow.cs`: la ventana de ajustes.
- `src\AppMenu.cs`: el menú de apps.
- `src\MenuSearch.cs`: lo que encuentra el menú además de los nombres de las apps.
- `src\WinKey.cs`: la tecla Windows.
- `src\SystemPanel.cs`: la zona del sistema, sus ventanas y los avisos.
- `src\Media.cs`, `src\QuickSettings.cs`, `src\TrayIcons.cs`, `src\ClaudeUsage.cs`, `src\SystemServices.cs`: lo que suena, la configuración rápida, los iconos de la bandeja, el uso de Claude, la batería y los ajustes de la zona.
- `src\DockModel.cs`: ajustes, apps del Dock y ventanas abiertas agrupadas por app.
- `src\TaskbarPins.cs`: anclar las apps del Dock a la barra de tareas de Windows.
- `Shared\WinTaskbar.cs`: esconder y devolver la barra de tareas de Windows (lo usa también el desinstalador).
- `setup\DockSetup.cs`: el instalador.

Para revisar el diseño sin tocar la pantalla, `Dock.exe --shot captura.png` guarda una imagen del Dock y se cierra; `Dock.exe --settings-shot captura.png`, la de la ventana de ajustes; `Dock.exe --panel-shot captura.png music|controls|calendar|apps|claude|timer|shelf|battery`, la de esa ventana; `Dock.exe --menu-shot captura.png [búsqueda]`, la del menú de apps (con `--demo`, solo apps de ejemplo). Con `--tile auto|claro|oscuro|color`, `--opaque`, `--edge`, `--expanded`, `--light` o `--dark` se prueba un aspecto sin guardarlo.

## Compilar

Desde la raíz del repositorio:

```powershell
.\build.ps1 Dock
```

Solo hace falta Windows 10/11 (.NET Framework 4.8 viene de serie). La primera vez descarga el
compilador oficial de C# (Roslyn) de NuGet en `.tools\`. Genera `dist\Dock.exe` y su instalador
`dist\DockSetup.exe`. El código común con las demás apps de Personalización (interop con Win32,
tema oscuro, diálogos e instalador) está en [`Shared\`](../Shared).

## Licencia

[MIT](../LICENSE)
