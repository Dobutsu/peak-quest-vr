#!/usr/bin/env bash
# Stage A report in one command, with no one in the headset: the build on the Quest, the reference views against the
# PC game's, the frame-time benches (docs/views.md).
#   scripts/quest-report.sh [<apk>] [--name <run>] [--script <views script>] [--pc <PC run>] [--multi-pass]
# <apk>: installed first (otherwise the build already on the headset runs). The script's poses come from the PC run
# (default: scripts/views/biomes.txt and work/views/pc-biomes). The run lands in work/views/<run>, the report in
# work/views/report-<PC run>-<run>/index.html. The headset is taken under quest-lock and put to sleep at the end.
# The game runs in single pass, the port's only mode (docs/roadmap.md); --multi-pass for a bisect or an A/B.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
adb="/Applications/Unity/Hub/Editor/6000.3.15f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
apk=""
name="quest-$(date +%m%d-%H%M)"
script="$root/scripts/views/biomes.txt"
pc="pc-biomes"
stereo="single"
files="/sdcard/Android/data/io.peakvr.quest/files"

while [ $# -gt 0 ]; do
    case "$1" in
        --name) name="$2"; shift ;;
        --script) script="$2"; shift ;;
        --pc) pc="$2"; shift ;;
        --multi-pass) stereo="multi" ;;
        *) apk="$1" ;;
    esac
    shift
done

[ -d "$root/work/views/$pc" ] || { echo "no PC run work/views/$pc (peak_views.py pc $script --launch --quit --name $pc)" >&2; exit 1; }
poses="$root/work/views/$name.poses.txt"
python3 "$root/scripts/peak_views.py" poses "$script" "$root/work/views/$pc" > "$poses"

"$root/scripts/quest-lock.sh" acquire "quest-report $name"
done_with_headset() {
    "$root/scripts/quest-off.sh" || true
    "$root/scripts/quest-lock.sh" release || true
}
trap done_with_headset EXIT

if [ -n "$apk" ]; then
    "$adb" shell input keyevent KEYCODE_WAKEUP
    "$adb" install -r -g "$apk" | tail -1
fi
launch() {
    # XR sometimes does not come up on a launch (quest-test.sh exits 3): once more
    if ! "$root/scripts/quest-test.sh" 45 >/dev/null; then
        echo "launch without XR, again"
        "$root/scripts/quest-test.sh" 45 >/dev/null
    fi
}
# Single pass or multi-pass, from the launch's log: the game's OpenXR swapchain is one texture array of two layers in
# single pass, one swapchain of one layer per eye in multi-pass
stereo_mode() {
    local log pid
    log="$(ls -t "$root"/work/logs/quest-*.log | head -1)"
    pid="$("$adb" shell pidof io.peakvr.quest | tr -d '\r')"
    # grep -c reads it all: grep -q would stop at the first match and fail the pipe (pipefail) on SIGPIPE
    n="$(grep " $pid " "$log" | grep -c "GPUMemTrace: Swapchain creation.*array size: 2" || true)"
    if [ "${n:-0}" -gt 0 ]; then echo single; else echo multi; fi
}
# A request left by a run that was killed would start at once on launch, and this run's own request would then
# delete its output mid-way (03.11)
"$adb" shell "rm -f $files/views-request $files/views-request.tmp"
# PeakVR picks the mode at start from a file in files/PeakVR (patch 0002): builds from 2026-11-01 18:00 on run single
# pass unless multi-pass exists, older ones multi-pass unless single-pass exists. The first start of a newly
# installed APK clears files/PeakVR: set both switches, start again if the mode was the other one
launch
if [ "$stereo" = single ]; then
    "$adb" shell "touch $files/PeakVR/single-pass; rm -f $files/PeakVR/multi-pass"
else
    "$adb" shell "rm -f $files/PeakVR/single-pass; touch $files/PeakVR/multi-pass"
fi
if [ "$(stereo_mode)" != "$stereo" ]; then
    echo "started $(stereo_mode)-pass, again in $stereo-pass"
    launch
    [ "$(stereo_mode)" = "$stereo" ] || { echo "the game still runs $(stereo_mode)-pass" >&2; exit 1; }
fi
# PeakVR must own its settings file, or it runs without settings (quest-peakvr-config.sh)
cfg_owner="$("$adb" shell stat -c %U /sdcard/Android/data/io.peakvr.quest/files/PeakVR/config/com.andrey04o.PeakVR.cfg | tr -d '\r')"
[ "$cfg_owner" = "shell" ] && { echo "PeakVR's settings file belongs to shell: see scripts/quest-peakvr-config.sh" >&2; exit 1; }
python3 "$root/scripts/peak_views.py" quest "$poses" --name "$name" --timeout 2400
echo "stereo: $stereo pass (quest-report.sh, from the game's swapchain)" >> "$root/work/views/$name/run.txt"
done_with_headset
trap - EXIT

# The comparison needs numpy and Pillow: the pipeline's venv has them (Homebrew's python3 does not, since 3.15)
views_python="$root/work/tools/venv/bin/python"
[ -x "$views_python" ] || views_python=python3
"$views_python" "$root/scripts/peak_views.py" compare "$pc" "$name"
echo "report: $root/work/views/report-$pc-$name/index.html"
