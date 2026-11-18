#!/usr/bin/env bash
# PeakVR with today's patches (patches/peakvr) into the existing Unity project, without make-project.sh: bake, copy the
# mod's DLL, rename its game reference (Assembly-CSharp -> PEAK.Game, as make-project.sh does; without it IL2CPP fails
# with "Unresolved type reference ... in module com.andrey04o.PeakVR.dll"). Only PeakVR's own DLL is copied: the game
# assemblies change only when PeakVR's Harmony patches do (then run make-project.sh).
#   scripts/update-peakvr.sh   then scripts/build-apk.sh <name>
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
project="$root/work/project"
baked="$root/work/baked/all-android"
python="${PYTHON:-$root/work/tools/venv/bin/python}"

"$root/scripts/bake.sh" all android | tail -1
for dll in "$baked"/*.dll; do
    name="$(basename "$dll")"
    [ "$name" = com.andrey04o.PeakVR.dll ] && continue
    [ -f "$project/Assets/Plugins/$name" ] && ! cmp -s "$dll" "$project/Assets/Plugins/$name" &&
        echo "warning: $name differs from the project's (PeakVR's Harmony patches changed): run make-project.sh" >&2
done
cp "$baked/com.andrey04o.PeakVR.dll" "$project/Assets/Plugins/PeakVR/"
"$python" -I -c '
import importlib.util, sys
from pathlib import Path
spec = importlib.util.spec_from_file_location("rename", sys.argv[1])
rename = importlib.util.module_from_spec(spec)
spec.loader.exec_module(rename)
rename.rename_dlls([Path(sys.argv[2])])
' "$root/scripts/rename_game_assemblies.py" "$project/Assets/Plugins/PeakVR/com.andrey04o.PeakVR.dll"
echo "PeakVR updated in $project"
