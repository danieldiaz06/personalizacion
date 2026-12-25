#!/bin/bash
# Prueba en el emulador de GitHub Actions: la pantalla de ajustes y el fondo puesto.
set -e
P=com.misapps.reloj
mkdir -p capturas
adb root; sleep 2; adb wait-for-device
adb install -r "$1"
adb logcat -c
adb shell am start -W -n $P/.MainActivity
sleep 3
adb exec-out screencap -p > capturas/reloj-ajustes.png
# Se le dejan una imagen y su recorte, como si se hubieran elegido.
adb push Reloj/android/prueba/fondo.jpg /data/local/tmp/fondo
adb push Reloj/android/prueba/recorte.png /data/local/tmp/recorte
D=/data/data/$P/files
adb shell "mkdir -p $D; cp /data/local/tmp/fondo $D/fondo; cp /data/local/tmp/recorte $D/recorte; chown -R \$(stat -c %u:%g /data/data/$P) $D; restorecon -R $D"
adb shell am force-stop $P
adb shell am start -W -n $P/.MainActivity
sleep 3
adb exec-out screencap -p > capturas/reloj-imagen.png
tocar() {
  # Con la pantalla en movimiento, a la primera no siempre sale.
  for _ in 1 2 3 4 5 6; do adb shell uiautomator dump /sdcard/v.xml | grep -q dumped && break; sleep 1; done
  local z; z=$(adb shell cat /sdcard/v.xml | tr '>' '\n' | grep -iE "$1" | tail -1 | sed -E 's/.*bounds="\[([0-9]+),([0-9]+)\]\[([0-9]+),([0-9]+)\]".*/\1 \2 \3 \4/')
  test -n "$z"
  read -r a b c d <<< "$z"
  adb shell input tap $(((a + c) / 2)) $(((b + d) / 2))
  sleep 3
}
tocar 'text="Poner de fondo"'
adb exec-out screencap -p > capturas/reloj-poner.png
tocar 'text="Set wallpaper"'
tocar 'text="Home screen"' || true
adb shell input keyevent HOME
sleep 3
adb exec-out screencap -p > capturas/reloj-puesto.png
adb shell dumpsys wallpaper | grep -m1 "$P.Fondo"
if adb logcat -d -s AndroidRuntime:E | grep "$P"; then exit 1; fi
