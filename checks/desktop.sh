#!/usr/bin/env bash
# Runs the published app on a real system: does it count a known download, open, start at login and stay single?
# Usage: checks/desktop.sh <program> <folder for screenshots> [<newer download> <its version>]
set -euo pipefail
app=${1:?program} out=${2:?folder}
mkdir -p "$out"; out=$(cd "$out" && pwd)
fail() { echo "FAILED: $*"; [[ -n ${GITHUB_ACTIONS:-} ]] && echo "::error::$*"; exit 1; }
total() { "$app" --status | tee /dev/stderr | awk -F'\t' '{r+=$2} END{printf "%d", r}'; }
received() { # what the system itself says came in on the main connection since it started
  if [[ $(uname) == Darwin ]]; then netstat -ibn -I "$(route -n get default | awk '/interface:/{print $2}')" | awk '/<Link/{print $(NF-4); exit}'
  else cat "/sys/class/net/$(ip route show default | awk '{print $5; exit}')/statistics/rx_bytes"; fi
}

echo "== Counting"
"$app" --status >/dev/null # the first run only sets the starting point
arrived=$(received)
before=$(total)
size=$(curl -sSfL -o /dev/null -w '%{size_download}' https://github.com/dotnet/runtime/archive/refs/tags/v9.0.0.tar.gz)
size=${size%.*}
counted=$(( $(total) - before ))
arrived=$(( $(received) - arrived ))
echo "downloaded $size bytes, counted $counted, the system received $arrived"
(( size > 10000000 )) || fail "the download was too small to judge"
(( counted >= size )) || fail "counted less than was downloaded"
# Test machines also download things of their own, so more than the download is fine if the system saw it too.
(( counted <= arrived + arrived / 100 )) || fail "counted more than the system received"
(( counted >= arrived - arrived / 10 )) || fail "counted much less than the system received"

echo "== Window, demo data and this machine's own"
for theme in light dark; do "$app" --demo --theme $theme --capture "$out/demo-$theme.png"; done
"$app" --theme light --capture "$out/real.png"
for f in demo-light demo-dark real; do [[ -s $out/$f.png ]] || fail "no picture of $f"; done

echo "== Start at login"
if [[ $(uname) == Darwin ]]; then entry=$HOME/Library/LaunchAgents/io.github.n_teddy.netodometer.plist; plutil -lint "$entry"
else entry=${XDG_CONFIG_HOME:-$HOME/.config}/autostart/netodometer.desktop; desktop-file-validate "$entry"; fi
cat "$entry"

echo "== In the background, and a second launch"
"$app" --tray & first=$!
sleep 6
kill -0 $first || fail "it stopped by itself"
"$app" & second=$!
for _ in $(seq 20); do kill -0 $second 2>/dev/null || break; sleep 0.5; done
if kill -0 $second 2>/dev/null; then kill $first $second; fail "a second copy kept running"; fi
sleep 2
kill -0 $first || fail "the first copy stopped"
ps -o rss=,time= -p $first | awk '{print "memory " int($1/1024) " MB, processor time " $2}'
kill $first; wait $first || true

if [[ -n ${3:-} ]]; then
  echo "== Update to $4"
  "$app" --version
  history=$(total)
  bash checks/serve-update.sh "$3" "$4" http://localhost:8000 >/dev/null 2>&1 & server=$!
  sleep 2
  "$app" --tray --update-feed http://localhost:8000/latest.json --update-now & old=$!
  for _ in $(seq 60); do kill -0 $old 2>/dev/null || break; sleep 1; done
  kill -0 $old 2>/dev/null && fail "the old version is still running"
  sleep 5
  kill $server
  [[ $("$app" --version) == "$4" ]] || fail "it is still version $("$app" --version)"
  pgrep -x netodometer >/dev/null || fail "the new version didn't start"
  pkill -x netodometer; sleep 1
  (( $(total) >= history )) || fail "history was lost"
  echo "now version $4, history kept"
fi
echo "PASSED"
