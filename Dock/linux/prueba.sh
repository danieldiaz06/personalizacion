#!/bin/bash
# Prueba en una pantalla virtual: ampliación, abrir una app, menús y cierre. prueba.sh <programa> <carpeta de capturas>
set -e
D=$1; C=$2; AQUI=$PWD
mkdir -p "$C"
export HOME XDG_RUNTIME_DIR; HOME=$(mktemp -d); XDG_RUNTIME_DIR=$HOME
unset XDG_CONFIG_HOME XDG_DATA_HOME XDG_CURRENT_DESKTOP WAYLAND_DISPLAY
# Apps de prueba con los iconos de este repositorio.
A=$HOME/.local/share/applications; mkdir -p "$A" "$HOME/.config/dock"
app() { printf '[Desktop Entry]\nType=Application\nName=%s\nExec=%s\nIcon=%s\n%s\n' "$2" "$3" "$4" "$5" > "$A/$1.desktop"; }
app dock Dock true "$AQUI/../assets/icono.png"
app reloj Reloj "xclock -name reloj" "$AQUI/../../Reloj/assets/icono.png" StartupWMClass=XClock
app calculadora Calculadora xcalc nada StartupWMClass=XCalc
app zorro Firefox "xmessage zorro" nada 'Categories=Network;WebBrowser;
Actions=privada;
[Desktop Action privada]
Name=New Private Window
Name[es]=Nueva ventana privada
Exec=xmessage -name privada hola'
app panel-bluetooth Bluetooth "xmessage -name ajuste bluetooth" nada 'NoDisplay=true
Categories=Settings;'
mkdir -p "$HOME/Documentos/Redes"; touch "$HOME/Documentos/Práctica de redes.pdf"
for n in Fotos Música Mapas "Visual Studio Code" Terminal; do app "x-${n// /-}" "$n" true nada; done
printf 'app = dock\napp = reloj\napp = calculadora\n' > "$HOME/.config/dock/dock.conf"

Xvfb :8 -noreset -screen 0 1280x720x24 &
trap 'kill $(jobs -p) 2> /dev/null' EXIT
sleep 2
export DISPLAY=:8
xsetroot -solid '#3a5a7a'
openbox & sleep 1
$D & N=$!
sleep 3.5
foto() { import -window root "$C/dock-$1.png"; }
ventana() { xdotool search --onlyvisible --class "$1" | tail -1; }
foto 1-reposo
V=$(xdotool search --class '^dock$' | head -1)
eval "$(xdotool getwindowgeometry --shell "$V")"
# Las casillas miden 56 y empiezan tras el hueco de la placa: el Reloj es la tercera.
CX=$((X + WIDTH / 2)); CY=$((Y + HEIGHT - 40))
kill -0 $N
xdotool mousemove $((CX - 40)) $CY; sleep 0.5
foto 2-ampliado
# Se busca en el menú y se abre con Intro.
$D menu; sleep 0.8
foto 3-menu
xdotool type --delay 60 calc; sleep 0.3
foto 4-buscar
xdotool key Return; sleep 2
test -n "$(ventana XCalc)"
# Lo que hay dentro de una app, un ajuste, por lo que hace y archivos.
buscar() { $D menu; sleep 0.6; xdotool type --delay 60 "$1"; sleep 0.4; foto "$2"; }
buscar "ventana privada" 7-dentro
xdotool key Return; sleep 1.5
test -n "$(xdotool search --onlyvisible --classname '^privada$')"
buscar bluetooth 8-ajuste
xdotool key Return; sleep 1.5
test -n "$(xdotool search --onlyvisible --classname '^ajuste$')"
buscar navegador 9-uso; xdotool key Escape
buscar redes 10-archivos; xdotool key Escape
buscar frefox 11-errata; xdotool key Escape
killall xmessage 2> /dev/null || pkill xmessage || true
sleep 0.5
xdotool mousemove 300 200; sleep 0.8
foto 5-abierta
# El segundo aviso cierra el menú.
$D menu; sleep 0.5; $D menu; sleep 0.5
# Clic derecho en un hueco del Dock: las opciones.
eval "$(xdotool getwindowgeometry --shell "$V")"
xdotool mousemove $((X + WIDTH / 2 + 125)) $((Y + HEIGHT - 40)); sleep 0.4; xdotool click 3; sleep 0.5
foto 6-opciones
xdotool key Escape; sleep 0.3
# Una ventana maximizada respeta el sitio del Dock.
xdotool windowactivate "$(ventana XCalc)"; sleep 0.3
! $D 2> /dev/null # ya hay una copia abierta
$D salir
wait $N
