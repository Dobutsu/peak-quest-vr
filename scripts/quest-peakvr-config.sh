#!/usr/bin/env bash
# PeakVR's settings file on the headset (its VR Settings menu writes it):
#   scripts/quest-peakvr-config.sh pull [<file>]        -> <file> (default work/diag/config/com.andrey04o.PeakVR.cfg)
#   scripts/quest-peakvr-config.sh set <key> <value>    one setting, e.g. set "Foliage Draw Distance" 0
#   scripts/quest-peakvr-config.sh push <file>          the whole file
# The file must stay the game's own: one adb push'd (owner shell, 644) cannot be saved by the game, BepInEx throws
# while binding the settings and PeakVR runs with no config at all (2026-11-01: Plugin.Config null, the in-game rig
# half built, NullReferenceExceptions every frame). So this writes into the game's file and never creates it: if it
# is missing or not the game's, start the game once (it writes its defaults), close it, run this again.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
adb="/Applications/Unity/Hub/Editor/6000.3.15f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
package="io.peakvr.quest"
remote="/sdcard/Android/data/$package/files/PeakVR/config/com.andrey04o.PeakVR.cfg"

owner() { "$adb" shell "stat -c %U '$remote'" 2>/dev/null | tr -d '\r'; }

check_owner() {
    local who
    who="$(owner)"
    if [ -z "$who" ]; then
        echo "no $remote: start the game once so PeakVR writes it" >&2; exit 1
    fi
    if [ "$who" = "shell" ] || [ "$who" = "root" ]; then
        echo "$remote belongs to $who, the game cannot save it: remove it ($adb shell rm '$remote')," \
             "start the game once, then write the settings again" >&2
        exit 1
    fi
}

case "${1:-}" in
    pull)
        out="${2:-$root/work/diag/config/com.andrey04o.PeakVR.cfg}"
        mkdir -p "$(dirname "$out")"
        "$adb" pull "$remote" "$out" >/dev/null
        echo "$out (owner $(owner))" ;;
    set)
        [ $# -eq 3 ] || { echo "usage: $0 set <key> <value>" >&2; exit 1; }
        check_owner
        "$adb" shell am force-stop "$package"
        tmp="$(mktemp)"
        "$adb" exec-out cat "$remote" > "$tmp"
        grep -q "^$2 = " "$tmp" || { echo "no setting '$2' in the file" >&2; rm -f "$tmp"; exit 1; }
        python3 - "$tmp" "$2" "$3" <<'EOF'
import re, sys
path, key, value = sys.argv[1:]
text = open(path, encoding="utf-8").read()
text = re.sub(rf"^{re.escape(key)} = .*$", lambda _: f"{key} = {value}", text, flags=re.M)
open(path, "w", encoding="utf-8").write(text)
EOF
        # cat into the existing file keeps its owner and mode
        "$adb" shell "cat > '$remote'" < "$tmp"
        rm -f "$tmp"
        "$adb" shell "grep '^$2 = ' '$remote'" ;;
    push)
        [ $# -eq 2 ] || { echo "usage: $0 push <file>" >&2; exit 1; }
        check_owner
        "$adb" shell am force-stop "$package"
        "$adb" shell "cat > '$remote'" < "$2"
        echo "pushed $2 (owner $(owner))" ;;
    *)
        sed -n '2,9p' "$0" | sed 's/^# \{0,1\}//'; exit 1 ;;
esac
