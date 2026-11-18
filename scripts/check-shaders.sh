#!/usr/bin/env bash
# Compile shaders in the project without a build: copies the given .shader files (and unity-tools/Shaders/*.hlsl)
# into work/project/Assets/Shader and prints their errors (PeakQuest.Editor.ShaderCheck; log work/logs/shader-check.log).
#   scripts/check-shaders.sh <file.shader> [...]
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
unity="/Applications/Unity/Hub/Editor/6000.3.15f1/Unity.app/Contents/MacOS/Unity"
project="$root/work/project"
cp "$root/unity-tools/Editor/ShaderCheck.cs" "$project/Assets/PeakQuest/Editor/"
cp "$root/unity-tools/Shaders/"*.hlsl "$project/Assets/Shader/"
list=""
for f in "$@"; do
    cp "$f" "$project/Assets/Shader/"
    list="$list;Assets/Shader/$(basename "$f")"
done
"$unity" -batchmode -nographics -projectPath "$project" -buildTarget Android -executeMethod PeakQuest.Editor.ShaderCheck.Run \
    -shaders "$list" -logFile "$root/work/logs/shader-check.log" || true
grep "\[ShaderCheck\]" "$root/work/logs/shader-check.log" | sed 's/^.*\[ShaderCheck\] //'
