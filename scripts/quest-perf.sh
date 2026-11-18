#!/usr/bin/env bash
# A/B timings on the running game (unity-tools/Runtime/QuestPerformance.cs): each argument is one step,
# "QuestPerformance.<Method> [args]" or "measure"; a measure is 60 frames after 3 s of settling.
#   scripts/quest-perf.sh measure "QuestPerformance.PostProcessing false" measure ...
# Prints the [QuestPerformance] log lines. Hold the headset lock (scripts/quest-lock.sh) around it.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
adb="/Applications/Unity/Hub/Editor/6000.3.15f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
"$adb" logcat -c
for step in "$@"; do
    if [ "$step" = measure ]; then
        sleep 3
        "$root/scripts/quest-diag.sh" invoke "QuestPerformance.Measure" >/dev/null
        sleep 4
    else
        "$root/scripts/quest-diag.sh" invoke "$step" >/dev/null
    fi
done
sleep 1
"$adb" logcat -d -s Unity:V | grep -E "\[QuestPerformance\]|cannot invoke" | sed -E 's/^.*Unity +: //'
