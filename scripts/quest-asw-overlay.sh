#!/usr/bin/env bash
# Meta's Application SpaceWarp debug overlay: the motion vectors (or the depth) the runtime gets from the game, drawn
# over the eyes by the compositor, so quest-eyes.sh captures them. The only offline view into SpaceWarp's inputs:
# adb screenrecord and screencap show the game's own frames only, never the ones the runtime makes between them
# (09.11: with SpaceWarp on, VrApi ASW=72, the recording holds 36 distinct frames a second).
#   scripts/quest-asw-overlay.sh on [mode] | off
# mode 4 (default): motion, zero motion grey (red = +x, green = +y up, blue = z); 1: the vectors as they are (negative
# values black); 2: the depth; 3: motion with more contrast. The overlay needs the headset's display restarted: two
# power key events, which pause the game for a few seconds (run under quest-lock, with the game running).
set -euo pipefail
adb="/Applications/Unity/Hub/Editor/6000.3.15f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
case "${1:-on}" in
    on)
        "$adb" shell setprop debug.oculus.spaceWarpDebug 1
        "$adb" shell setprop debug.oculus.MVOverlay "${2:-4}"
        "$adb" shell setprop debug.oculus.MVOverlay.Alpha 0.8
        ;;
    off)
        "$adb" shell setprop debug.oculus.spaceWarpDebug 0
        "$adb" shell setprop debug.oculus.MVOverlay 0
        ;;
    *) echo "usage: $0 on [mode] | off" >&2; exit 1 ;;
esac
"$adb" shell input keyevent 26; sleep 3; "$adb" shell input keyevent 26; sleep 5
echo "SpaceWarp overlay ${1:-on}"
