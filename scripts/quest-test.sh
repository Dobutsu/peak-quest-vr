#!/usr/bin/env bash
# Run the build on the Quest without wearing it (stage 1: start it and collect the log; driving the menus comes with
# the diagnostics runtime).
#   scripts/quest-test.sh [--install] [--flat] [--worn] [<seconds to wait>]   (--install: work/build/peak-quest-vr.apk,
#                                                                              with --flat peak-quest-flat.apk)
#   scripts/quest-test.sh --restore                      headset back to normal (proximity sensor, Guardian)
# The log goes to work/logs/quest-<time>.log (Unity, crashes, VrApi frame rate).
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
adb="/Applications/Unity/Hub/Editor/6000.3.15f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
package="io.peakvr.quest"
apk="peak-quest-vr"
install=0
worn=0
wait=40

for arg in "$@"; do
    case "$arg" in
        --restore)
            "$adb" shell am force-stop "$package"
            "$adb" shell am broadcast -a com.oculus.vrpowermanager.automation_disable >/dev/null
            "$adb" shell setprop debug.oculus.guardian_pause 0
            echo "headset restored"; exit 0 ;;
        --install) install=1 ;;
        --worn) worn=1 ;;
        --flat) apk="peak-quest-flat" ;;
        *) wait="$arg" ;;
    esac
done

# Changes still waiting to be seen on the headset (docs/headset-checks.md)
open_checks() {
    local checks
    checks="$(grep -E '^## |^- \[ \]' "$root/docs/headset-checks.md" 2>/dev/null | grep -B1 '^- \[ \]' | grep -v '^--$' || true)"
    [ -n "$checks" ] && printf '\n== open headset checks (docs/headset-checks.md):\n%s\n' "$checks"
    return 0
}
trap open_checks EXIT

[ "$install" = 1 ] && "$adb" install -r -g "$root/work/build/$apk.apk" | tail -1

# Keep the headset awake and unpaused while nobody wears it; Guardian's dialog would block the launch. --worn: someone
# wears it, the headset stays as it is
if [ "$worn" = 0 ]; then
    "$adb" shell am broadcast -a com.oculus.vrpowermanager.prox_close >/dev/null
    "$adb" shell setprop debug.oculus.guardian_pause 1
fi
# The port aims at 72 Hz; the display ran at 90 Hz in one benchmark run of 2026-11-01 (cause unknown), and the frame
# budget is set by the rate
"$adb" shell setprop debug.oculus.refreshRate 72
"$adb" shell input keyevent KEYCODE_WAKEUP
# Straight out of sleep: wait for the wake, then a little more (a launch at 14:25 2026-11-01 got no focused XR session)
for _ in $(seq 1 20); do
    "$adb" shell dumpsys power | grep -q "mWakefulness=Awake" && break
    sleep 1
done
sleep 5
"$adb" shell am force-stop "$package"
# Panels that steal focus from the game (seen in the Lethal Company port)
"$adb" shell am force-stop com.oculus.igvr >/dev/null 2>&1 || true
"$adb" logcat -c
# A VR launch the system stopped for its "controllers required" check leaves that dialog up, and it blocks every later
# launch (method from the Lethal Company port's session): remove its task. The same for the system's power-off
# confirmation (a long press of the power button; 16.11: it stood over a whole sweep, every launch ran flat)
for task in $("$adb" shell dumpsys activity activities | sed -nE 's/.*(LaunchCheck[A-Za-z]*Dialog|ShutdownConfirm)Activity t([0-9]+).*/\2/p' | sort -u); do
    "$adb" shell cmd activity stack remove "$task"
done
"$adb" shell monkey -p "$package" -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1
mkdir -p "$root/work/logs"
log="$root/work/logs/quest-$(date +%Y%m%d-%H%M%S).log"
sleep "$wait"
"$adb" logcat -d > "$log"
echo "log: $log"
grep -E "Unity +: |CRASH|Fatal|SIGSEGV|DllNotFound|Exception" "$log" | grep -vE "^\s*$" | cut -c1-220 | tail -25 || true
grep -E 'VrApi.*FPS=' "$log" | tail -2 | sed -E 's/.*(FPS=[0-9]+).*(App=[0-9.]+ms).*/\1 \2/' || true
# A launch whose XR session never gets focus runs flat (2026-11-01 14:25: no VrApi frame lines, PeakVR saw no XR
# display). The OpenXR loader's "Could access neither ... runtime broker" error comes on good launches too
if [ "$worn" = 0 ] && ! grep -q "XR_SESSION_STATE_FOCUSED" "$log"; then
    echo "the game's XR session did not get focus: it runs flat" >&2
    exit 3
fi
