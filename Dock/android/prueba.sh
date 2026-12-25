#!/bin/bash
# Prueba en el emulador de GitHub Actions: el Dock como inicio, el menú y la búsqueda.
set -e
P=com.misapps.dock
mkdir -p capturas
adb install -r "$1"
adb logcat -c
adb shell am start -W -n $P/.MainActivity
sleep 3
adb exec-out screencap -p > capturas/dock-aviso.png
for _ in 1 2 3 4 5 6; do adb shell uiautomator dump /sdcard/v.xml | grep -q dumped && break; sleep 1; done
adb shell cat /sdcard/v.xml | grep -q 'Usar Dock como pantalla de inicio'
adb shell cmd package set-home-activity $P/.MainActivity
adb shell input keyevent HOME
sleep 3
adb exec-out screencap -p > capturas/dock-inicio.png
adb shell dumpsys activity activities | grep -E "ResumedActivity" | grep -q $P
tocar() {
  for _ in 1 2 3 4 5 6; do adb shell uiautomator dump /sdcard/v.xml | grep -q dumped && break; sleep 1; done
  local z; z=$(adb shell cat /sdcard/v.xml | tr '>' '\n' | grep -E "$1" | head -1 | sed -E 's/.*bounds="\[([0-9]+),([0-9]+)\]\[([0-9]+),([0-9]+)\]".*/\1 \2 \3 \4/')
  test -n "$z"
  read -r a b c d <<< "$z"
  adb shell input tap $(((a + c) / 2)) $(((b + d) / 2))
  sleep 2
}
tocar 'content-desc="Apps"'
adb exec-out screencap -p > capturas/dock-menu.png
tocar 'text="Buscar apps"'
adb shell input text settin
sleep 2
adb exec-out screencap -p > capturas/dock-buscar.png
adb shell input keyevent ENTER
sleep 3
adb shell dumpsys activity activities | grep -E "ResumedActivity" | grep -q com.android.settings
adb shell input keyevent HOME
sleep 2
adb exec-out screencap -p > capturas/dock-vuelta.png
if adb logcat -d -s AndroidRuntime:E | grep "$P"; then exit 1; fi
