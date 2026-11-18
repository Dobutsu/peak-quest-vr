#!/usr/bin/env bash
# PEAK VR for Pico: installs the APK next to this script and copies the levels from maps/ to the headset.
# Run it again at any time: the APK installs over the old one (the levels stay), only missing or changed level
# files are copied. Needs adb (Android platform-tools) and the headset connected by USB with USB debugging on.
#   ./install.sh              install the game and copy the levels
#   ./install.sh --levels     only copy the levels
#   ./install.sh <file.apk>   install that APK (when the folder holds several)
# With two APKs here, one "-noasw" (no SpaceWarp, for a Pico 4) and one without (SpaceWarp, for a Pico 4 Ultra), the
# headset's GPU picks: an Adreno 740 is a 4 Ultra.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
package=io.peakvr.quest
remote="/sdcard/Android/data/$package/files/maps"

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

if [ "${1:-}" != --levels ]; then
    if [ -n "${1:-}" ]; then
        apk="$1"; [ -f "$apk" ] || apk="$here/$1"
        [ -f "$apk" ] || { echo "No such APK: $1" >&2; exit 1; }
    else
        apks=("$here"/*.apk)
        [ -f "${apks[0]}" ] || { echo "No .apk next to this script." >&2; exit 1; }
        apk="${apks[0]}"
        if [ ${#apks[@]} -gt 1 ]; then
            gpu="$("$adb" shell dumpsys SurfaceFlinger 2>/dev/null | grep -m1 GLES | tr -d '\r' || true)"
            echo "GPU: ${gpu:-unknown}"
            want=""
            case "$gpu" in
                *Adreno*740*) want=ultra; echo "A Pico 4 Ultra: the SpaceWarp build." ;;
                *Adreno*) want=noasw; echo "A Pico 4: the build without SpaceWarp (-noasw)." ;;
            esac
            apk=""
            for a in "${apks[@]}"; do
                case "$(basename "$a")" in
                    *-noasw*) [ "$want" = noasw ] && apk="$a" ;;
                    *) [ "$want" = ultra ] && apk="$a" ;;
                esac
            done
            if [ -z "$apk" ]; then
                echo "Which one?"
                select a in "${apks[@]##*/}"; do [ -n "$a" ] && apk="$here/$a" && break; done
            fi
        fi
    fi
    echo "Installing $(basename "$apk") (a minute or two)..."
    # -g grants the microphone up front: the system's permission prompt at the first start crashes VR games on Pico
    if ! out="$("$adb" install -r -g "$apk" 2>&1)"; then
        echo "$out" >&2
        if echo "$out" | grep -q INSTALL_FAILED_UPDATE_INCOMPATIBLE; then
            echo "An older PEAK VR signed with another key is installed. Remove it (this deletes its levels too):" >&2
            echo "  $adb uninstall $package     then run this script again." >&2
        fi
        exit 1
    fi
    echo "Installed."
fi

shopt -s nullglob
bundles=("$here"/maps/*.assetBundle)
if [ ${#bundles[@]} -eq 0 ]; then
    echo "No levels in $here/maps: the game's main menu works, the levels do not." >&2
    exit 1
fi
"$adb" shell mkdir -p "$remote"
for f in "${bundles[@]}"; do
    name="$(basename "$f")"
    size="$(wc -c < "$f" | tr -d ' ')"
    have="$("$adb" shell "stat -c %s '$remote/$name' 2>/dev/null" | tr -d '\r' || true)"
    if [ "$have" = "$size" ]; then
        echo "$name: already there"
        continue
    fi
    echo "$name: copying $((size / 1048576)) MB..."
    "$adb" push "$f" "$remote/$name"
done
echo "Done. Start PEAK VR from the headset's library (Unknown sources)."
