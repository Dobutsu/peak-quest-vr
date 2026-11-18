#!/usr/bin/env bash
# Records the eyes (adb screenrecord, 12 s) whenever a view run's bench starts ("[PeakViews] bench <x> start" in
# logcat) and pulls each clip to <dir>/<bench>.mp4; exits 15 s after the run's "done". Start it a few seconds after
# quest-report.sh (with the adb server already up: two adb starts at once fail), then count the clips with
# scripts/flicker_ab.py (still and A/B views) or scripts/flicker_spikes.py (moving views).
#   scripts/rec-benches.sh <dir> [--size WxH]   (--size 1376x736: small enough for the recorder to keep up with the
#   panels' 72 Hz, for SpaceWarp's frames: spacewarp_judder.py --crop 400 --scale 1)
out="$1"; mkdir -p "$out"
size=""; [ "${2:-}" = "--size" ] && size="--size $3"
adb=/Applications/Unity/Hub/Editor/6000.3.15f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb
"$adb" logcat -c
"$adb" logcat -s Unity | while IFS= read -r line; do
  if [[ "$line" =~ bench\ ([A-Za-z0-9_-]+)\ start ]]; then
    b="${BASH_REMATCH[1]}"; echo "$(date +%T) recording $b"
    ( "$adb" shell screenrecord $size --time-limit 12 /sdcard/fl-$b.mp4 && "$adb" pull /sdcard/fl-$b.mp4 "$out/$b.mp4" >/dev/null \
      && "$adb" shell rm /sdcard/fl-$b.mp4; echo "$(date +%T) pulled $b" ) &
  fi
  [[ "$line" =~ \ done$ ]] && { sleep 15; exit 0; }
done
