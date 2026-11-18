#!/usr/bin/env bash
# PEAK VR for Pico: runs the performance benchmark on the headset and collects
# the results into a zip next to this script to send back.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
package=io.peakvr.quest
files="/sdcard/Android/data/$package/files"

adb="$(command -v adb || true)"
[ -n "$adb" ] || [ ! -x "$here/platform-tools/adb" ] || adb="$here/platform-tools/adb"
if [ -z "$adb" ]; then
    echo "adb not found. Install Android platform-tools (brew install android-platform-tools, or" >&2
    echo "https://developer.android.com/tools/releases/platform-tools, unpacked next to this script)." >&2
    exit 1
fi

state="$("$adb" get-state 2>&1 || true)"
if [ "$state" != device ]; then
    echo "The headset is not ready ($state)." >&2
    echo "Connect it by USB, turn on USB debugging (Settings > Developer) and accept the prompt in the headset." >&2
    exit 1
fi
echo "Headset: $("$adb" shell getprop ro.product.model | tr -d '\r'), system $("$adb" shell getprop ro.build.display.id | tr -d '\r')"

echo "Stopping any running instance and preparing files..."
"$adb" shell am force-stop "$package"
"$adb" shell "rm -rf $files/views-request $files/views-request.tmp $files/views/out"

echo "Starting PEAK VR..."
"$adb" shell monkey -p "$package" -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1

echo "Put the headset on (or keep the proximity sensor covered) and wait 60 s..."
sleep 60

echo "Pushing benchmark script..."
"$adb" shell "cat > $files/views-request.tmp" < "$here/bench-script.txt"
"$adb" shell mv "$files/views-request.tmp" "$files/views-request"

printf "Bench running (up to 20 minutes)"
finished=0
for ((i = 0; i < 120; i++)); do
    sleep 10
    printf "."
    if "$adb" shell "grep -q ' done$' '$files/views/out/run.txt'" 2>/dev/null; then
        finished=1
        break
    fi
    pid="$("$adb" shell pidof "$package" 2>/dev/null | tr -d '\r\n ' || true)"
    if [ -z "$pid" ]; then
        echo "" >&2
        echo "The game process stopped before finishing the benchmark: collecting what there is." >&2
        finished=2
        break
    fi
done
echo ""

# a crash or a timeout is a result too: the logs are collected either way
[ "$finished" -ne 0 ] || echo "Timed out waiting for the benchmark (20 minutes): collecting what there is." >&2

stamp="$(date +%Y%m%d-%H%M%S)"
out="$here/bench-$stamp"
mkdir -p "$out"
echo "Pulling results to $(basename "$out")..."
(
    cd "$out"
    "$adb" pull "$files/views/out" || true
    "$adb" pull "$files/logs" >/dev/null 2>&1 || true
    "$adb" logcat -d -v threadtime > logcat.txt
    "$adb" shell getprop > getprop.txt
    "$adb" shell dumpsys battery > battery.txt
)

echo "Compressing results..."
(cd "$here" && zip -r "bench-$stamp.zip" "bench-$stamp" >/dev/null)
"$adb" shell am force-stop "$package"
echo "Saved to $out.zip: please send it back."
