#!/bin/bash
# Ставит APK на виртуальный телефон, входит по цифрам и нажимает кнопки. Запускать из корня проекта
O=android/out; S=$O/shots; mkdir -p $S; python3 android/pc.py & PC=$!; sleep 2; R=0
shot() { adb exec-out screencap -p > $S/$1.png; }
dump() { adb shell uiautomator dump /sdcard/u.xml > /dev/null 2>&1; adb pull /sdcard/u.xml $O/u.xml > /dev/null 2>&1; }
tap() {
  for i in $(seq 20); do dump; P=$(python3 android/find.py "$1"); [ -n "$P" ] && { adb shell input tap $P; echo "OK нажато: $1"; return 0; }; sleep 2; done
  echo "НЕТ на экране: $1"; cp $O/u.xml "$S/no-$R.xml"; R=$((R+1)); return 0
}
tapin() { for i in $(seq 10); do dump; P=$(python3 android/find.py "~$1"); [ -n "$P" ] && { adb shell input tap $P; echo "OK нажато: $1"; return 0; }; sleep 2; done; echo "НЕТ на экране: $1"; R=$((R+1)); }
open_app() { adb shell am start -W -n app.ostrovok.remote/.MainActivity; }
adb shell settings put global hide_error_dialogs 1 # чужие зависания виртуального телефона не должны закрывать экран
adb install -r "$1" || R=$((R+1)); adb logcat -c; open_app
tap 4; shot 1-pin; tap 2; sleep 5; shot 2-music
tap Клавиши; sleep 2; shot 3-keys; tap COPYKEY; tap ПК; sleep 2; shot 4-pc
tap Файлы; sleep 2; shot 7-files; tapin Привет.txt; sleep 1; tap "Отправить в приложение"; sleep 5; shot 8-share; adb shell dumpsys activity activities | grep -iE 'topResumedActivity|mResumedActivity' | head -3; adb shell input keyevent BACK; sleep 2
adb shell am force-stop app.ostrovok.remote; open_app; sleep 8; shot 5-again; tap Мышка
adb shell input keyevent HOME; sleep 2; adb shell input swipe 540 1700 540 400; sleep 3; shot 6-apps
adb logcat -d -s AndroidRuntime chromium Ostrovok > $O/logcat.txt; grep -q FATAL $O/logcat.txt && R=$((R+1))
adb shell dumpsys package app.ostrovok.remote | grep -E 'versionName|targetSdk'; cat $O/pc.log; kill $PC
echo "ИТОГ: ошибок $R"; [ "$R" = 0 ]
