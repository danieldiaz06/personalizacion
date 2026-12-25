#!/bin/bash
# Prueba en una pantalla virtual: pone la hora, cambia un ajuste y se cierra. prueba.sh <programa> <carpeta de capturas>
set -e
R=$1; C=$2; P=$PWD/../android/prueba
mkdir -p "$C"
export HOME; HOME=$(mktemp -d)
unset XDG_CONFIG_HOME XDG_DATA_HOME XDG_CURRENT_DESKTOP WAYLAND_DISPLAY
Xvfb :7 -noreset -screen 0 1280x720x24 & X=$!
trap 'kill $X' EXIT
sleep 2
export DISPLAY=:7
$R pantalla 1280x720
$R fondo "$P/fondo.jpg"
$R recorte "$P/recorte.png"
$R & N=$!
sleep 3
import -window root "$C/reloj-1.png"
$R color blanco
sleep 2
import -window root "$C/reloj-2.png"
# La captura no es negra y el cambio de color se ha aplicado.
test "$(identify -format '%[fx:mean>0.02]' "$C/reloj-1.png")" = 1
! cmp -s "$C/reloj-1.png" "$C/reloj-2.png"
! $R 2> /dev/null # ya hay una copia abierta
$R salir
wait $N
