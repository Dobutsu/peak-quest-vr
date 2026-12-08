#!/usr/bin/env bash
# The Quest builder's kit in work/kit: everything that turns a player's own copy of PEAK into the Quest project,
# except the game. builder/QuestBuilder.Core/Kit.cs reads it; scripts/release.sh embeds it into the builder.
#   scripts/make-kit.sh [version]      (default version: dev)
# Contents:
#   kit.json, python/requirements.lock      builder/ (pinned downloads, Unity version, Python packages)
#   scripts/, unity-tools/, patches/urp/    the pipeline's Python scripts, Unity tooling and URP's patches
#   prebuilt/peakvr/                        PeakVR (external/PeakVR + patches/peakvr, scripts/prepare-peakvr.sh)
#   prebuilt/standalone/                    tools/PeakVR.Standalone (the Android platform overrides the bake applies)
#   prebuilt/bootstrap/                     tools/PeakVR.Bootstrap (starts PeakVR, the Steam login menu)
#   prebuilt/steam/                         tools/SteamShim (com.rlabrecque.steamworks.net) with SteamKit2,
#                                           protobuf-net(.Core), System.Collections.Immutable
#   prebuilt/android/libopus_egpv.so        scripts/build-opus-android.sh
#   prebuilt/shadertools/<rid>/             smolv-decode and spirv-cross for scripts/port_shader.py (tools/ShaderTools)
#   licenses/, SOURCES.md                   licenses of what the kit carries and where its sources are
# The checks at the end refuse anything that looks like game files, shaders generated from the game's programs (the
# builder ports those from the player's copy: unity-tools/ported-shaders.txt) and paths of this Mac.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
kit="$root/work/kit"
version="${1:-dev}"
dotnet="${DOTNET:-$HOME/.dotnet/dotnet}"

[ -f "$root/external/PeakVR/src/PeakVR/PeakVR.csproj" ] || { echo "external/PeakVR is empty: git submodule update --init" >&2; exit 1; }
"$root/scripts/prepare-peakvr.sh" >/dev/null
for tool in SteamShim PeakVR.Standalone PeakVR.Bootstrap; do
    # No PDB path of this checkout in the DLLs (the debug directory names it)
    "$dotnet" build -c Release -v quiet -nologo -p:DebugType=none -p:PathMap="$root=." "$root/tools/$tool" >/dev/null
done
[ -f "$root/work/opus-android/libopus_egpv.so" ] || "$root/scripts/build-opus-android.sh"
for rid in osx-arm64 win-x64; do
    [ -d "$root/work/shadertools/$rid" ] || { "$root/tools/ShaderTools/build.sh"; break; }
done

rm -rf "$kit"
mkdir -p "$kit"/{scripts/lib,python,patches,prebuilt/{peakvr,standalone,bootstrap,steam,android,shadertools},licenses}
python3 - "$root/builder/kit.json" "$kit/kit.json" "$version" <<'EOF'
import json, sys
manifest = json.load(open(sys.argv[1]))
manifest["version"] = sys.argv[3]
open(sys.argv[2], "w").write(json.dumps(manifest, indent=2) + "\n")
EOF
cp "$root/builder/python/requirements.lock" "$kit/python/"
# The scripts the builder runs (ProjectStep, LevelsStep, UnityBuildStep) and what they import
for script in fix_texture_arrays package_swap rename_game_assemblies property_types far_meshes transcode_levels \
              apk_shaders embed_urp port_shader shader_spirv add_motion_pass; do
    cp "$root/scripts/$script.py" "$kit/scripts/"
done
cp "$root"/scripts/lib/*.py "$kit/scripts/lib/"
rsync -a --exclude __pycache__ --exclude .DS_Store "$root/unity-tools/" "$kit/unity-tools/"
cp -R "$root/patches/urp" "$kit/patches/"

cp "$root/work/peakvr-src/artifacts/bin/PeakVR/release/com.andrey04o.PeakVR.dll" "$kit/prebuilt/peakvr/"
cp "$root/tools/PeakVR.Standalone/bin/Release/netstandard2.1/PeakVR.Standalone.dll" "$kit/prebuilt/standalone/"
cp "$root/tools/PeakVR.Bootstrap/bin/Release/netstandard2.1/PeakVR.Bootstrap.dll" "$kit/prebuilt/bootstrap/"
shim="$root/tools/SteamShim/bin/Release/netstandard2.1"
for dll in com.rlabrecque.steamworks.net SteamKit2 protobuf-net protobuf-net.Core System.Collections.Immutable; do
    cp "$shim/$dll.dll" "$kit/prebuilt/steam/"
done
cp "$root/work/opus-android/libopus_egpv.so" "$kit/prebuilt/android/"
for rid in osx-arm64 win-x64; do
    cp -R "$root/work/shadertools/$rid" "$kit/prebuilt/shadertools/"
done

cp "$root/external/PeakVR/LICENSE" "$kit/licenses/GPL-3.0.txt"
cp "$root/work/downloads/opus-1.5.2/COPYING" "$kit/licenses/opus-BSD-3-Clause.txt"
cp "$root/work/downloads/SPIRV-Cross/LICENSE" "$kit/licenses/SPIRV-Cross-Apache-2.0.txt"
cp "$root/work/downloads/smol-v/license.txt" "$kit/licenses/smol-v-MIT.txt"
cp "$root/builder/licenses/"* "$kit/licenses/" 2>/dev/null || true
[ -f "$root/builder/SOURCES.md" ] && cp "$root/builder/SOURCES.md" "$kit/"

# Checks: text written with "\n" on every OS (Windows Python would write "\r\n"), and nothing from the game
bad_writes="$(grep -nE 'write_text\(|open\([^)]*"w' "$kit"/scripts/*.py | grep -v 'newline=' | grep -vE '"[wa]\+?b"' || true)"
[ -z "$bad_writes" ] || { echo "kit scripts write text without newline=\"\\n\":" >&2; echo "$bad_writes" >&2; exit 1; }
suspicious="$(find "$kit" \( -name '*.assets' -o -name '*.resS' -o -name '*.resource' -o -name 'Assembly-CSharp*' \
    -o -name 'PEAK_Data' -o -name 'globalgamemanagers*' -o -name 'level[0-9]*' -o -iname '*.assetbundle' \) -print)"
[ -z "$suspicious" ] || { echo "game files in the kit:" >&2; echo "$suspicious" >&2; exit 1; }
# Shaders generated from the game's programs are made on the player's computer, never shipped
generated="$(grep -rlF --include="*.shader" "by scripts/port_shader.py" "$kit/unity-tools" || true)"
[ -z "$generated" ] || { echo "shaders generated from the game in the kit:" >&2; echo "$generated" >&2; exit 1; }

# No paths of this Mac in what the kit ships (CallerFilePath strings, PDB paths)
personal="$(grep -rlaF "$HOME" "$kit" || true)"
[ -z "$personal" ] || { echo "local paths ($HOME) in the kit:" >&2; echo "$personal" >&2; exit 1; }

echo "kit $version: $kit ($(du -sh "$kit" | cut -f1))"
