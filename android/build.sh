#!/bin/bash
# Собирает APK без Gradle, запускать из корня проекта. Подписывается APK отдельно: ключа в проекте нет
set -euo pipefail
SDK=${ANDROID_HOME:?}; BT=$(ls -d "$SDK"/build-tools/3[4-9]* | sort -V | tail -1); JAR="$SDK/platforms/android-34/android.jar"
[ -f "$JAR" ] || (yes || true) | "$SDK"/cmdline-tools/latest/bin/sdkmanager "platforms;android-34" > /dev/null
read -r CODE NAME < android/version
OUT=android/out; rm -rf $OUT; mkdir -p $OUT/classes $OUT/dex $OUT/assets; cp docs/index.html docs/icon-192.png $OUT/assets/
mkdir -p $OUT/res/values $OUT/res/mipmap-anydpi-v26 $OUT/res/mipmap-xxxhdpi $OUT/res/drawable-nodpi; cp android/styles.xml $OUT/res/values/; cp android/icon.xml $OUT/res/mipmap-anydpi-v26/; cp docs/icon-192.png $OUT/res/mipmap-xxxhdpi/icon.png; cp docs/icon-512.png $OUT/res/drawable-nodpi/icon_full.png
"$BT/aapt2" compile --dir $OUT/res -o $OUT/res.zip
"$BT/aapt2" link -I "$JAR" --manifest android/AndroidManifest.xml -A $OUT/assets --min-sdk-version 24 --target-sdk-version 34 --version-code "$CODE" --version-name "$NAME" -o $OUT/base.apk $OUT/res.zip
javac -encoding UTF-8 -source 11 -target 11 -classpath "$JAR" -d $OUT/classes android/MainActivity.java android/Files.java
"$BT/d8" --release --lib "$JAR" --min-api 24 --output $OUT/dex $(find $OUT/classes -name '*.class')
(cd $OUT/dex && zip -q "$OLDPWD/$OUT/base.apk" classes.dex)
"$BT/zipalign" -f -p 4 $OUT/base.apk $OUT/ostrovok-unsigned.apk
"$BT/aapt2" dump badging $OUT/ostrovok-unsigned.apk | head -8 || true
ls -l $OUT/*.apk
