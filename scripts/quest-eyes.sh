#!/usr/bin/env bash
# Both eyes as the headset's panels show them (system screencap: 4128x2208, lens-distorted, colours
# warmer than the game's): for checks of the right eye (single pass) without anyone in the headset. quest-shot.sh gives
# one eye, undistorted.
#   scripts/quest-eyes.sh [<name>]   -> work/diag/vr/<name or time>-eyes.jpg
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
adb="/Applications/Unity/Hub/Editor/6000.3.15f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
out="$root/work/diag/vr/${1:-$(date +%Y%m%d-%H%M%S)}-eyes.jpg"
mkdir -p "$root/work/diag/vr"
"$adb" exec-out screencap -p > "$out.png"
"$root/work/tools/venv/bin/python" -I -c '
import sys
from PIL import Image
Image.open(sys.argv[1]).convert("RGB").save(sys.argv[2], quality=90)
' "$out.png" "$out"
rm "$out.png"
echo "$out"
