#!/usr/bin/env bash
# Installs the app on a running emulator and uses it like a person would.
# Usage: checks/android.sh <apk> <phone|tv> <folder for screenshots>
set -uo pipefail
apk=${1:?apk} kind=${2:?phone or tv} out=${3:?folder}
pkg=io.github.n_teddy.netodometer
mkdir -p "$out"
work=$(mktemp -d) # the system clears this
problems=0
problem() { echo "FAILED: $*"; problems=$((problems + 1)); }
shot() { adb exec-out screencap -p > "$out/$kind-$1.png"; }
key() { for k in "$@"; do adb shell input keyevent "$k"; sleep 0.6; done; }
running() { adb shell pidof $pkg | grep -q '[0-9]' || problem "not running $1"; }
open() {
  local category=LAUNCHER; [[ $kind == tv ]] && category=LEANBACK_LAUNCHER
  adb shell am start -W -a android.intent.action.MAIN -c android.intent.category.$category -n $pkg/.MainActivity | tr -d '\r' | grep -E 'Error|TotalTime' || true
}
echo "Android API $(adb shell getprop ro.build.version.sdk | tr -d '\r'), $(adb shell getprop ro.product.model)"
adb logcat -G 8M; adb logcat -c
adb install -r "$apk" || { echo "FAILED: install"; exit 1; }
if [[ $kind == tv ]]; then adb shell dumpsys package $pkg | grep -q LEANBACK_LAUNCHER || problem "the TV home screen would not list it"; fi

echo "== First start, usage access not allowed yet"
open; sleep 15; running "after the first start"; shot 1-first-start

echo "== Usage access allowed while the app is in the background"
key 3
adb shell appops set $pkg GET_USAGE_STATS allow
size=0
if adb shell 'command -v curl' | grep -q curl; then
  size=$(adb shell "curl -sSL -o /dev/null -w '%{size_download}' https://github.com/dotnet/runtime/archive/refs/tags/v9.0.0.tar.gz" | tr -d '\r'); size=${size%%.*}
fi
[[ $size =~ ^[0-9]+$ ]] || { echo "download on the device failed: $size"; size=0; }
echo "downloaded $size bytes"
sleep 3; open; sleep 12; running "after access was allowed"; shot 2-with-access

if [[ $kind == tv ]]; then
  echo "== Remote control only"
  key 21; shot 3-left           # left: another period
  key 23; sleep 2; shot 4-ok    # OK
  key 20 20 20 20; shot 5-down
  key 23; sleep 2; shot 6-chosen
  key 4; sleep 1; running "after Back"; shot 7-back
else
  adb shell input swipe 500 1500 500 400 300; sleep 2; shot 3-scrolled
  adb shell settings put system accelerometer_rotation 0; adb shell settings put system user_rotation 1; sleep 4
  running "after turning the screen"; shot 4-turned
  adb shell settings put system user_rotation 0; sleep 2
fi

echo "== What it recorded"
key 3; sleep 2
adb root; sleep 4; adb wait-for-device
if [[ $(adb shell id -u | tr -d '\r') == 0 ]]; then
  files=/data/data/$pkg/files
  adb shell am force-stop $pkg
  for f in $(adb shell ls $files | tr -d '\r' | grep '^usage.db'); do adb pull "$files/$f" "$work/$f" >/dev/null; done
  query() { sqlite3 "$work/usage.db" "$1"; }
  query "SELECT n.name, sum(received), sum(sent) FROM hour_usage h JOIN network n ON n.key=h.network GROUP BY 1; SELECT 'app', app, sum(received) FROM app_usage GROUP BY 2 ORDER BY 3 DESC LIMIT 6;"
  counted=$(query "SELECT coalesce(sum(received),0) FROM hour_usage")
  apps=$(query "SELECT coalesce(sum(received),0) FROM app_usage")
  (( counted >= size )) || problem "counted $counted of $size bytes"
  (( apps >= size )) || problem "apps add up to $apps of $size bytes"

  if (( size > 0 )); then
    echo "== Limit warning from the hourly background check, with the app closed"
    adb shell pm grant $pkg android.permission.POST_NOTIFICATIONS
    owner=$(adb shell stat -c %u:%g $files | tr -d '\r')
    query "UPDATE network SET monthly_limit=1000000; PRAGMA wal_checkpoint(TRUNCATE); PRAGMA journal_mode=DELETE;" >/dev/null
    adb shell rm -f /data/data/$pkg/files/usage.db-wal /data/data/$pkg/files/usage.db-shm
    adb push "$work/usage.db" $files/usage.db >/dev/null; adb shell chown "$owner" $files/usage.db; adb shell restorecon -R $files
    adb shell cmd package unstop $pkg 2>/dev/null || true
    adb shell cmd jobscheduler run -f $pkg 1; sleep 15
    adb shell dumpsys notification --noredact | grep -E "android.(title|text)=" | grep -i limit | sort -u | grep . || problem "no limit warning"
  fi
else
  echo "SKIPPED: this image doesn't let checks read the app's files"
fi

adb logcat -d > "$work/log.txt"
if grep -qE "ANR in $pkg|Background check failed|Process: $pkg|>>> $pkg" "$work/log.txt"; then
  problem "it crashed, stopped responding or failed in the background"
  grep -A40 -E "ANR in $pkg|FATAL EXCEPTION|Background check failed|>>> $pkg" "$work/log.txt" | head -120
fi
grep -iE "$pkg|mono|dotnet|avalonia" "$work/log.txt" | tail -300 > "$out/$kind-log.txt"
(( problems == 0 )) && echo PASSED || exit 1
