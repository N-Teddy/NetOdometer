#!/usr/bin/env bash
# Installs the app on a running emulator and uses it like a person would.
# Usage: checks/android.sh <apk> <phone|tv> <folder for screenshots> <newer apk> <its version>
set -uo pipefail
apk=${1:?apk} kind=${2:?phone or tv} out=${3:?folder} newer=${4:?newer apk} version=${5:?its version}
pkg=io.github.n_teddy.netodometer
mkdir -p "$out"
work=$(mktemp -d) # the system clears this
api=$(adb shell getprop ro.build.version.sdk | tr -d '\r')
# Said where GitHub shows it on the run's page. Not on stdout, which some callers read.
problem() { echo "FAILED: $*" >&2; [[ -n ${GITHUB_ACTIONS:-} ]] && echo "::error title=${GITHUB_JOB:-} $kind API ${api:-}::$*" >&2; echo x >> "$work/problems"; }
# Starts a part of the check. Everything after the device itself has died would only be noise, or wait forever.
part() {
  [[ $(timeout 20 adb get-state 2>/dev/null) == device ]] || { problem "the emulated device stopped working before: $*"; exit 1; }
  echo "== $*"
}
shot() { adb exec-out screencap -p > "$out/$kind-$1.png"; }
key() { for k in "$@"; do adb shell input keyevent "$k"; sleep 0.6; done; }
running() { adb shell pidof $pkg | grep -q '[0-9]' || problem "not running $1"; }
# How busy the app keeps one processor core while nobody touches it.
idle() {
  local pid a b; pid=$(adb shell pidof $pkg | tr -dc 0-9)
  ticks() { adb shell cat "/proc/$pid/stat" | tr -d '\r' | awk '{print $14 + $15}'; }
  a=$(ticks); sleep 10; b=$(ticks)
  echo "$1: $(( (${b:-0} - ${a:-0}) / 10 ))% of one core, untouched"
}
open() {
  local category=LAUNCHER; [[ $kind == tv ]] && category=LEANBACK_LAUNCHER
  adb shell am start -W -a android.intent.action.MAIN -c android.intent.category.$category -n $pkg/.MainActivity | tr -d '\r' | grep -E 'Error|TotalTime' || true
}
# press <words> [end of the package name] [screenshot]: presses a button, once it is on the screen.
press() {
  local spot left top right bottom
  for _ in $(seq 10); do
    adb shell uiautomator dump /sdcard/screen.xml >/dev/null 2>&1
    spot=$(adb shell cat /sdcard/screen.xml 2>/dev/null | tr '>' '\n' | grep -iE "text=\"($1)\"" | grep "package=\"[^\"]*${2:-}" | grep -oE 'bounds="[^"]*"' | tail -1 | tr -c '0-9\n' ' ')
    [[ -n $spot ]] && break
    sleep 3
  done
  [[ -n $spot ]] || return 1
  [[ -n ${3:-} ]] && shot "$3"
  read -r left top right bottom <<< "$spot"
  adb shell input tap $(((left + right) / 2)) $(((top + bottom) / 2))
}
# Fetches the file and says how many bytes arrived. 10.0.2.2 is this computer, as the emulator sees it.
download() { timeout 120 adb shell "printf 'GET /$1 HTTP/1.0\r\n\r\n' | nc 10.0.2.2 8000 | wc -c" | tr -dc 0-9; }
echo "Android API $api, $(adb shell getprop ro.product.model)"
adb logcat -G 8M; adb logcat -c
echo "Time on the device: $(adb shell date | tr -d '\r')"
# Now and then a freshly started emulator never answers the first request to install.
for try in 1 2 3; do
  timeout 120 adb install -r "$apk" && break
  (( try < 3 )) || { problem "couldn't install the app"; exit 1; }
  echo "installing again"; adb kill-server; timeout 60 adb wait-for-device
done
if [[ $kind == tv ]]; then adb shell dumpsys package $pkg | grep -q LEANBACK_LAUNCHER || problem "the TV home screen would not list it"; fi

part "First start, usage access not allowed yet"
open; sleep 15; running "after the first start"; shot 1-first-start; idle "first start"

part "Usage access allowed while the app is in the background"
key 3
adb shell appops set $pkg GET_USAGE_STATS allow
sleep 2; open; sleep 14; running "after access was allowed"; shot 2-with-access
if [[ $kind == phone ]] && (( api < 28 )); then # these need the phone permission to read mobile data records
  press Continue "" 2-phone-explained || problem "it didn't explain the phone permission"
  press Allow packageinstaller 2-phone-permission || problem "Android didn't ask for the phone permission"
  sleep 6; running "after the phone permission"
fi
[[ $kind == phone ]] && { key 4; sleep 2; shot 2a-walkthrough-left; running "after leaving the walkthrough"; } # on a TV this is left to the remote, below

part "A 60 MB download on the device"
head -c 60000000 /dev/urandom > "$work/blob"
python3 -m http.server 8000 --directory "$work" >/dev/null 2>&1 & server=$!
sleep 1
size=$(download blob)
echo "downloaded ${size:=0} bytes"
(( size >= 60000000 )) || problem "the download didn't work, so the figures below prove nothing"
sleep 14; shot 2b-after-download; idle "after the download"

if [[ $kind == tv ]]; then
  part "Remote control only"
  key 21; shot 3-left           # left: another period
  key 23; sleep 2; shot 4-ok    # OK
  key 20 20 20 20; shot 5-down
  key 23; sleep 2; shot 6-chosen
  key 4; sleep 1; running "after Back"; shot 7-back
else
  # The emulator's own touch input. "adb shell input" poses as a mouse on older versions, and a mouse doesn't scroll by dragging.
  drag() {
    local y
    adb emu event mouse 500 "$1" 0 1 >/dev/null
    for y in $(seq "$1" -40 "$2"); do adb emu event mouse 500 "$y" 0 1 >/dev/null; done
    adb emu event mouse 500 "$2" 0 0 >/dev/null
  }
  drag 1300 700; sleep 2; shot 3-scrolled-from-chart
  drag 1500 300; sleep 2; shot 3-scrolled-further
  adb shell settings put system accelerometer_rotation 0; adb shell settings put system user_rotation 1; sleep 4
  running "after turning the screen"; shot 4-turned
  adb shell settings put system user_rotation 0; sleep 2
fi

part "What it recorded"
key 3; sleep 20
copy() { for f in usage.db usage.db-wal; do adb exec-out run-as $pkg cat files/$f > "$work/$f"; done; }
query() { sqlite3 "$work/usage.db" "$1" || problem "couldn't read the history"; }
# Ends the app the way Android does when it needs the memory. Older versions ignore the first request.
end() {
  adb shell am kill $pkg; sleep 2
  local pid; pid=$(adb shell pidof $pkg | tr -dc 0-9)
  [[ -n $pid ]] && adb shell run-as $pkg kill -9 "$pid" && sleep 1
  adb shell pidof $pkg | grep -q '[0-9]' && problem "couldn't close the app, so the rest proves little"
}
# Runs the hourly check with the app closed, and waits until it has saved what it read.
background() {
  local synced="SELECT coalesce(max(synced_utc),0) FROM network" before
  adb shell dumpsys netstats --poll >/dev/null # Android 7 brings its records up to date only now and then
  end; copy; before=$(query "$synced")
  adb shell cmd jobscheduler run -f $pkg 1
  for _ in $(seq 20); do
    sleep 3; copy
    (( $(query "$synced") > before )) && { sleep 3; copy; return; }
  done
  problem "the background check didn't finish within a minute"
}
background
query "SELECT n.name, sum(rx), sum(tx) FROM hour_usage h JOIN network n ON n.key=h.network GROUP BY 1; SELECT 'app', app, sum(rx) FROM app_usage GROUP BY 2 ORDER BY 3 DESC LIMIT 6;"
counted=$(query "SELECT coalesce(sum(rx),0) FROM hour_usage")
received() { adb shell cat /proc/net/dev | tr -d '\r' | awk '$1 != "lo:" && NR > 2 {sum += $2} END {printf "%d", sum}'; }
compare() { # what the app recorded, against what went through the device's adapters since it started
  local real; real=$(received)
  echo "recorded $1 bytes, the adapters received $real"
  (( $1 <= real + real / 50 )) || problem "recorded more than was received"
}
compare "$counted"
if (( counted < size )); then
  problem "counted $counted of $size bytes. Android's own records: $(adb shell dumpsys netstats | tr -d '\r' | sed '/^UID stats/,$d; 1,/^Xt stats/d' | grep -oE 'type=[A-Za-z]+|rb=[0-9]+' | tr '\n' ' ')"
  echo "What Android itself counted:"
  adb shell "cat /proc/net/dev; ip route get 10.0.2.2; dumpsys connectivity | grep -E 'NetworkAgentInfo|Active default'; dumpsys netstats | head -40" | cut -c1-230
fi
if (( $(query "SELECT coalesce(sum(rx),0) FROM hour_usage WHERE network IN ('android:wifi','android:mobile')") >= size )); then # Android has no app records for cables
  # The download ran as Android's own shell, which does next to nothing else.
  shell=$(query "SELECT coalesce(sum(rx),0) FROM app_usage WHERE app='com.android.shell'")
  echo "the app that downloaded is down for $shell bytes"
  (( shell >= size && shell <= size + size / 10 )) || problem "that should be close to $size"
fi

part "A second download"
download blob; echo
background
# Android files traffic in blocks of two hours, so what matters here is how far into one this runs.
echo "Time on the device: $(adb shell date | tr -d '\r')"
query "SELECT datetime(hour_utc,'unixepoch'), network, rx FROM hour_usage ORDER BY 1"
later=$(query "SELECT coalesce(sum(rx),0) FROM hour_usage")
compare "$later"
(( later >= counted + size )) || problem "the second download is missing"

if [[ $kind == phone ]]; then
  part "Mobile data, with Wi-Fi off"
  head -c 20000000 "$work/blob" > "$work/small"
  on_wifi() { adb shell dumpsys netstats | awk '/Active UID/ {exit} /iface=wlan/ {n++} END {exit !n}'; }
  # Some older versions ignore this unless it comes from the root user.
  for as in "" "su 0" "su root"; do
    adb shell $as svc wifi disable; sleep 10
    on_wifi || break
  done
  on_wifi && problem "Wi-Fi is still on, so this proves nothing"
  mobile() { query "SELECT coalesce(sum(rx),0) FROM hour_usage WHERE network='android:mobile'"; }
  over_mobile() { # what it says about a download over mobile data, checked in the background
    local before got after
    background; before=$(mobile); got=$(download small); background; after=$(mobile)
    echo "$1: downloaded ${got:=0}, recorded $((after - before)) as mobile data"
    (( got >= 20000000 )) || problem "the mobile download didn't work"
    (( after - before >= got && after - before <= got + got / 10 )) || problem "$1: recorded $((after - before)) of $got bytes of mobile data"
  }
  over_mobile "From Android's records"
  shell=$(query "SELECT coalesce(sum(rx),0) FROM app_usage WHERE app='com.android.shell' AND network='android:mobile'")
  (( shell >= 20000000 )) || problem "the app that used mobile data is down for $shell bytes"
  if (( api < 28 )); then
    adb shell pm revoke $pkg android.permission.READ_PHONE_STATE
    over_mobile "Without the phone permission"
    adb shell pm grant $pkg android.permission.READ_PHONE_STATE
  fi

  part "From mobile data to Wi-Fi during a download, with the app open"
  # Android files the last of the mobile traffic after the switch, when the app is already on Wi-Fi.
  total="SELECT coalesce(sum(rx),0) FROM hour_usage"
  before=$(query "$total"); open; sleep 10
  adb shell $as svc wifi enable; sleep 2; got=$(download blob)
  for _ in $(seq 10); do sleep 10; copy; after=$(query "$total"); (( after - before >= got )) && break; done
  echo "downloaded ${got:=0}, the open app recorded $((after - before))"
  (( got >= size )) || problem "the download during the switch didn't work"
  (( after - before >= got )) || problem "the open app recorded $((after - before)) of $got bytes while the network changed"
  compare "$after"
fi
kill $server

part "Limit warning from the background check, with the app closed"
adb shell pm grant $pkg android.permission.POST_NOTIFICATIONS 2>/dev/null
end
copy
query "UPDATE network SET monthly_limit=1000000; PRAGMA wal_checkpoint(TRUNCATE); PRAGMA journal_mode=DELETE;" >/dev/null
adb shell "run-as $pkg rm -f files/usage.db-wal files/usage.db-shm"
adb shell "run-as $pkg sh -c 'cat > files/usage.db'" < "$work/usage.db"
adb shell cmd jobscheduler run -f $pkg 1; sleep 15
adb shell dumpsys notification --noredact | grep -E "android.(title|text)=" | grep -i limit | sort -u | grep . || problem "no limit warning"

part "Update to $version, confirmed on Android's own screen"
end
before=$(copy; query "SELECT coalesce(sum(rx),0) FROM hour_usage")
adb shell appops set $pkg REQUEST_INSTALL_PACKAGES allow 2>/dev/null
adb shell settings put secure install_non_market_apps 1 # the same switch on Android 7
bash checks/serve-update.sh "$newer" "$version" http://10.0.2.2:8000 >/dev/null 2>&1 & server=$!
sleep 1
adb shell am start -W -f 0x10008000 -n $pkg/.MainActivity --ez update-now true >/dev/null
sleep 5; shot 8-update-offered
press "update|install" packageinstaller 9-android-asks || problem "Android's question didn't appear"
sleep 25
kill $server
adb shell dumpsys package $pkg | grep versionName | sort -u
adb shell dumpsys package $pkg | grep -q "versionName=$version" || problem "it was not updated"
open; sleep 12; running "after the update"; shot 10-updated
after=$(copy; query "SELECT coalesce(sum(rx),0) FROM hour_usage")
echo "history before $before, after $after"
(( after >= before && before > 0 )) || problem "history was lost"

timeout 60 adb logcat -d > "$work/log.txt"
if grep -qE "ANR in $pkg|Background check failed|Process: $pkg|>>> $pkg" "$work/log.txt"; then
  problem "it crashed, stopped responding or failed in the background:%0A$(grep -A12 -E "ANR in $pkg|FATAL EXCEPTION|Background check failed|>>> $pkg" "$work/log.txt" | head -14 | tr -d '\r' | awk '{printf "%s%%0A", $0}')"
  grep -A40 -E "ANR in $pkg|FATAL EXCEPTION|Background check failed|>>> $pkg" "$work/log.txt" | head -120
fi
grep -iE "$pkg|mono|dotnet|avalonia" "$work/log.txt" | tail -300 > "$out/$kind-log.txt"
[[ ! -e $work/problems ]] && echo PASSED || exit 1
