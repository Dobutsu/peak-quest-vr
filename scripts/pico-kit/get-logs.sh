#!/usr/bin/env bash
# PEAK VR (Pico and Quest): saves what is needed to find a crash or a slow spot into logs-<date>.zip next to this
# script: the game's own logs (one file per launch, the last 10: every message, errors with stack traces, the frame
# rate and the player's position every 15 s), the system log (logcat, the crash buffer), the game's VR settings and
# the device's details. Run it right after a crash or a play, before starting the game again: the system log only
# holds the last few minutes.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
package=io.peakvr.quest
adb="$(command -v adb || true)"
[ -n "$adb" ] || [ ! -x "$here/platform-tools/adb" ] || adb="$here/platform-tools/adb"
[ -n "$adb" ] || { echo "adb not found (see install.sh)." >&2; exit 1; }
[ "$("$adb" get-state 2>&1 || true)" = device ] || { echo "The headset is not connected." >&2; exit 1; }

stamp="$(date +%Y%m%d-%H%M%S)"
out="$here/logs-$stamp"
files="/sdcard/Android/data/$package/files"
mkdir -p "$out"
"$adb" pull "$files/logs" "$out/game" >/dev/null 2>&1 || echo "(no game logs yet)"
"$adb" pull "$files/PeakVR/config/com.andrey04o.PeakVR.cfg" "$out/vr-settings.cfg" >/dev/null 2>&1 || true
"$adb" pull "$files/pico-profile.txt" "$out/pico-profile.txt" >/dev/null 2>&1 || true
"$adb" logcat -d -v threadtime > "$out/logcat.txt"
"$adb" logcat -d -b crash > "$out/crash.txt" 2>/dev/null || true
{
    for p in ro.product.model ro.product.brand ro.build.display.id ro.build.version.release; do
        echo "$p=$("$adb" shell getprop $p | tr -d '\r')"
    done
    "$adb" shell dumpsys package $package | grep -E 'versionName|lastUpdateTime' | tr -d '\r'
    "$adb" shell ls -l "$files/maps" 2>&1 | tr -d '\r'
    "$adb" shell df -h /sdcard 2>&1 | tr -d '\r'
} > "$out/device.txt"
"$adb" shell getprop > "$out/getprop.txt" 2>/dev/null || true
"$adb" shell dumpsys battery > "$out/battery.txt" 2>/dev/null || true
if (cd "$here" && zip -r -q "logs-$stamp.zip" "logs-$stamp"); then
    echo "Saved to $out.zip: send that file."
else
    echo "Saved to $out: send that folder."
fi
