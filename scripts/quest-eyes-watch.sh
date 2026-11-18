#!/usr/bin/env bash
# Captures both eyes 8 s into each "bench eyes-<name>" of a PeakViews run (watches logcat), as
# work/diag/vr/<prefix>-<name>-eyes.jpg (scripts/quest-eyes.sh). Start it just before scripts/quest-report.sh:
#   ( timeout 3600 scripts/quest-eyes-watch.sh sp23 2 > work/logs/eyes-watch.log 2>&1 & ); scripts/quest-report.sh ...
# <count>: how many captures before it stops (default 3)
root="$(cd "$(dirname "$0")/.." && pwd)"
adb="/Applications/Unity/Hub/Editor/6000.3.15f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
prefix="$1"; n="${2:-3}"
"$adb" logcat -c
count=0
"$adb" logcat -v brief Unity:I '*:S' | while read -r line; do
  case "$line" in
    *"[PeakViews] bench eyes-"*" start"*)
      b="$(echo "$line" | sed 's/.*bench eyes-\([a-z0-9]*\) start.*/\1/')"
      sleep 8
      "$root/scripts/quest-eyes.sh" "$prefix-$b" && echo "captured $b"
      count=$((count+1)); [ "$count" -ge "$n" ] && { pkill -f "logcat -v brief Unity:I"; exit 0; } ;;
  esac
done
