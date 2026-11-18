#!/usr/bin/env bash
# The port's own files (unity-tools) into an existing work/project, as make-project.sh's last steps copy them: the
# rewritten shaders over the export's dummies, the shared .hlsl, the editor and runtime scripts. For the quick loop
# "change a shader or a script -> build-apk.sh" without the 10 minutes of make-project.sh. Changes to the game's
# assemblies (tools/PeakVR.Standalone, patches/peakvr, the bake) still need make-project.sh.
#   scripts/sync-project.sh [--flat]
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
project="$root/work/project"
vr=1; [ "${1:-}" = "--flat" ] && vr=0
[ -d "$project/Assets/PeakQuest" ] || { echo "no project yet: scripts/make-project.sh" >&2; exit 1; }

# URP embedded with the port's hooks (patches/urp)
"$root/scripts/embed-urp.sh"

# The game's shaders ported by make-project.sh (work/ported-shaders); scripts/port_shader.py <name> --out
# work/ported-shaders after changing it
ported="$root/work/ported-shaders"
[ -d "$ported" ] || { echo "no $ported yet: scripts/make-project.sh" >&2; exit 1; }

n=0
for shader in "$root/unity-tools/Shaders/"*.shader "$ported/"*.shader; do
    dummy_dir="Assets/Shader"
    [ -f "$project/$dummy_dir/$(basename "$shader")" ] || dummy_dir="Assets/Resources/shaders"
    target="$project/$dummy_dir/$(basename "$shader")"
    [ -f "$target" ] || { echo "no $(basename "$shader") in the project (new shader: make-project.sh)" >&2; exit 1; }
    # only when changed: Unity reimports by modification time
    if ! sed 's|^\([[:space:]]*#include "\)PeakQuest|\1Assets/Shader/PeakQuest|' "$shader" | cmp -s - "$target"; then
        sed 's|^\([[:space:]]*#include "\)PeakQuest|\1Assets/Shader/PeakQuest|' "$shader" > "$target"
        n=$((n + 1))
    fi
done
copy() {  # <source file> <target directory>
    if ! cmp -s "$1" "$2/$(basename "$1")"; then
        cp "$1" "$2/"
        n=$((n + 1))
    fi
}
for f in "$root/unity-tools/Shaders/"*.hlsl; do copy "$f" "$project/Assets/Shader"; done
awk 'FNR == 1 { sub(/^Shader "/, ""); sub(/".*/, ""); print }' "$root/unity-tools/Shaders/"*.shader "$ported/"*.shader \
    > "$project/Assets/PeakQuest/Resources/PeakQuestRewritten.txt"
for f in "$root/unity-tools/Editor/"*.cs; do copy "$f" "$project/Assets/PeakQuest/Editor"; done
for f in "$root/unity-tools/Runtime/"*.cs; do copy "$f" "$project/Assets/PeakQuest/Runtime"; done
for f in "$root/unity-tools/Resources/"*.shader; do copy "$f" "$project/Assets/PeakQuest/Resources"; done
if [ "$vr" = 1 ]; then
    for f in "$root/unity-tools/EditorXR/"*.cs; do copy "$f" "$project/Assets/PeakQuest/Editor"; done
    for f in "$root/unity-tools/RuntimeXR/"*.cs; do copy "$f" "$project/Assets/PeakQuest/Runtime"; done
    cmp -s "$root/unity-tools/RuntimeXR/link.xml" "$project/Assets/PeakQuest/link.xml" || cp "$root/unity-tools/RuntimeXR/link.xml" "$project/Assets/PeakQuest/link.xml"
fi
echo "project synced: $n file(s) changed"
