#!/usr/bin/env bash
# The Unity project for the Quest build, recreated from the AssetRipper export (scripts/export.sh) every time; its
# Library (Unity's import cache, the slow part) is kept.
#   scripts/make-project.sh [--flat] [--no-originals]   -> work/project
# --no-originals: leave out the game's originals of the rewritten shaders (PeakQuestOriginal/*, only for A/B checks
# on the headset; with all their variants they weigh on the APK and the load): for a release build
# Steps: game assemblies with the Android overrides baked in (Steam off), package DLLs -> packages (Unity 6 URP stack),
# game assemblies renamed, libopus for Photon Voice, our editor scripts. The VR build (default; --flat: the plain game)
# also gets PeakVR's patches baked in (scripts/bake.sh all android), PeakVR with its runtime (BepInEx core of
# BepInExPack_PEAK, PEAKLib, MonoDetour, our bootstrap), its asset bundle rebuilt for Android and the XR packages.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
work="$root/work"
export_dir="$work/export/ExportedProject"
project="$work/project"
python="${PYTHON:-$work/tools/venv/bin/python}"
unity_version="6000.3.15f1"
unity_changeset="c1aa84e375f6"
vr=1
originals=1
for arg in "$@"; do
    case "$arg" in
        --flat) vr=0 ;;
        --no-originals) originals=0 ;;
        *) echo "unknown option $arg" >&2; exit 1 ;;
    esac
done
target=all
[ "$vr" = 0 ] && target=none
baked="$work/baked/$target-android"

[ -d "$export_dir/Assets" ] || { echo "no export at $export_dir (scripts/export.sh)" >&2; exit 1; }
[ -f "$work/opus-android/libopus_egpv.so" ] || "$root/scripts/build-opus-android.sh"
"$root/scripts/bake.sh" "$target" android >/dev/null || { echo "bake failed: see $baked/bake-report.json" >&2; exit 1; }

step() { echo "== $*"; }

step "copy the export (keeping Library)"
if [ -d "$project/Library" ]; then
    rm -rf "$work/Library.keep"
    mv "$project/Library" "$work/Library.keep"
fi
rm -rf "$project"
cp -cR "$export_dir" "$project"
[ -d "$work/Library.keep" ] && mv "$work/Library.keep" "$project/Library"

printf 'm_EditorVersion: %s\nm_EditorVersionWithRevision: %s (%s)\n' "$unity_version" "$unity_version" "$unity_changeset" \
    > "$project/ProjectSettings/ProjectVersion.txt"
# Parallel import: textures and models import in worker processes
sed -i '' 's/^  m_RefreshImportMode: [0-9]*$/  m_RefreshImportMode: 1/' "$project/ProjectSettings/EditorSettings.asset"

step "texture arrays and 3D textures: their slices"
"$python" -I "$root/scripts/fix_texture_arrays.py" "$project"

step "baked game assemblies"
# Same file names, so the export's .meta (and every reference to the DLL) stays
for dll in "$baked"/*.dll; do
    name="$(basename "$dll")"
    # The game's own only; PeakVR and 0Harmony go with the mod's runtime below
    [ -f "$project/Assets/Plugins/$name" ] && cp "$dll" "$project/Assets/Plugins/$name"
done

android_meta() { sed "s/{GUID}/$(printf '%s' "$2" | md5 -q)/" "$root/unity-tools/Plugins/android-managed.meta.template" > "$1.meta"; }
mod="$project/Assets/Plugins/PeakVR"
if [ "$vr" = 1 ]; then
    step "PeakVR and its runtime"
    # Runtime only (Android): our bootstrap (starts the plugin without BepInEx's chainloader), BepInEx for the plugin
    # base class, logging and config, HarmonyX (with the IL2CPP-safe invoker baked in) for PeakVR's AccessTools calls,
    # and PEAKLib.UI with what it references (its menu hooks need MonoDetour at runtime, so PeakVR's menu pages stay
    # away; PeakVR catches that)
    bepinex="$work/downloads/BepInExPack_PEAK/BepInEx/core"
    nuget="$HOME/.nuget/packages"
    mkdir -p "$mod"
    "${DOTNET_ROOT:-$HOME/.dotnet}/dotnet" build "$root/tools/PeakVR.Bootstrap" -c Release -v quiet -nologo >/dev/null
    cp "$baked/com.andrey04o.PeakVR.dll" "$baked/0Harmony.dll" \
        "$root/tools/PeakVR.Bootstrap/bin/Release/netstandard2.1/PeakVR.Bootstrap.dll" \
        "$bepinex/BepInEx.dll" "$bepinex/MonoMod.Utils.dll" "$bepinex/MonoMod.RuntimeDetour.dll" "$bepinex/Mono.Cecil.dll" \
        "$nuget/peakmodding.peaklib.core/1.7.2/lib/netstandard2.1/com.github.PEAKModding.PEAKLib.Core.dll" \
        "$nuget/peakmodding.peaklib.ui/1.6.1/lib/netstandard2.1/com.github.PEAKModding.PEAKLib.UI.dll" \
        "$nuget/monodetour/0.7.9/lib/netstandard2.0/"com.github.MonoDetour.*.dll "$baked/com.github.MonoDetour.dll" "$mod/"
    for dll in "$mod"/*.dll; do
        android_meta "$dll" "peakquest-peakvr:$(basename "$dll")"
    done
    # The asset bundle (sprites, controller model, shaders), rebuilt for Android; the bootstrap extracts it from the APK
    mkdir -p "$project/Assets/StreamingAssets/PeakVR"
    "$python" -I "$root/scripts/transcode_levels.py" "$work/downloads/PeakVR-1.6.0/plugins/peakvr" \
        "$project/Assets/StreamingAssets/PeakVR/peakvr" --jobs 4 >/dev/null
fi

step "package DLLs -> packages"
swap_args=()
[ "$vr" = 1 ] && swap_args=(--vr)
"$python" -I "$root/scripts/package_swap.py" "$project" ${swap_args[@]+"${swap_args[@]}"}
step "rename game assemblies"
rename_extra=()
[ "$vr" = 1 ] && rename_extra=("$mod/com.andrey04o.PeakVR.dll" "$mod/PeakVR.Bootstrap.dll" "$mod/com.github.PEAKModding.PEAKLib.Core.dll" "$mod/com.github.PEAKModding.PEAKLib.UI.dll")
"$python" -I "$root/scripts/rename_game_assemblies.py" "$project" ${rename_extra[@]+"${rename_extra[@]}"}

# Not auto-referenced: PEAK.Game declares global types (Rotate...) that shadow Unity's in the packages' own code
# (Shader Graph's editor did not compile). DLLs still reach each other by assembly name, and the build takes them all.
sed -i '' 's/^  isExplicitlyReferenced: 0$/  isExplicitlyReferenced: 1/' "$project/Assets/Plugins/"*.dll.meta

step "Steam: the Steamworks.NET stand-in with SteamKit2"
# Roadmap B2: tools/SteamShim in place of Steamworks.NET (whose steam_api64 does not exist on Android), same file name
# and so the export's .meta; SteamKit2 and what it needs that the player lacks, as Android-only plugins, with the two
# IL fixes IL2CPP on Android needs (tools/Il2CppFixes). link.xml (unity-tools/RuntimeXR) keeps them whole.
"${DOTNET_ROOT:-$HOME/.dotnet}/dotnet" build "$root/tools/SteamShim" -c Release -v quiet -nologo >/dev/null
"${DOTNET_ROOT:-$HOME/.dotnet}/dotnet" build "$root/tools/Il2CppFixes" -c Release -v quiet -nologo >/dev/null
shim="$root/tools/SteamShim/bin/Release/netstandard2.1"
cp "$shim/com.rlabrecque.steamworks.net.dll" "$project/Assets/Plugins/com.rlabrecque.steamworks.net.dll"
steamkit="$project/Assets/Plugins/SteamKit"
mkdir -p "$steamkit"
for name in SteamKit2 protobuf-net protobuf-net.Core System.Collections.Immutable; do
    cp "$shim/$name.dll" "$steamkit/"
    android_meta "$steamkit/$name.dll" "peakquest-steamkit:$name"
done
"${DOTNET_ROOT:-$HOME/.dotnet}/dotnet" "$root/tools/Il2CppFixes/bin/Release/net8.0/Il2CppFixes.dll" \
    "$steamkit/SteamKit2.dll" "$steamkit/protobuf-net.dll"

step "libopus for Photon Voice"
native="$project/Assets/Plugins/Android/arm64-v8a"
mkdir -p "$native"
cp "$work/opus-android/libopus_egpv.so" "$native/"
sed "s/{GUID}/$(printf "peakquest-native:libopus_egpv" | md5 -q)/" "$root/unity-tools/Plugins/android-arm64.meta.template" \
    > "$native/libopus_egpv.so.meta"

step "the game's shaders ported (scripts/port_shader.py, unity-tools/ported-shaders.txt)"
# Made from this copy of the game, not kept in the repository: they are the game's programs cross-compiled
ported="$work/ported-shaders"
rm -rf "$ported"
mkdir -p "$ported"
grep -v '^#' "$root/unity-tools/ported-shaders.txt" | grep . | tr '\n' '\0' |
    xargs -0 -P "$(sysctl -n hw.ncpu 2>/dev/null || echo 4)" -I{} \
    "$python" -I "$root/scripts/port_shader.py" {} --out "$ported" --project "$project" > "$work/logs/port-shaders.txt"

step "shaders rewritten for the Quest (stereo)"
# Same file names (and so .meta GUIDs) and shader names as AssetRipper's dummies: the game's materials bind as they
# are; scripts/apk_shaders.py leaves these out
for shader in "$root/unity-tools/Shaders/"*.shader "$ported/"*.shader; do
    # The export's dummies are in Assets/Shader, a few in Assets/Resources/shaders (UI/Procedural UI Image...)
    dummy_dir="Assets/Shader"
    [ -f "$project/$dummy_dir/$(basename "$shader")" ] || dummy_dir="Assets/Resources/shaders"
    target="$project/$dummy_dir/$(basename "$shader")"
    [ -f "$target" ] || { echo "no dummy $(basename "$shader") in the export" >&2; exit 1; }
    # Includes resolve next to the shader: one outside Assets/Shader names the shared ones by their path
    sed 's|^\([[:space:]]*#include "\)PeakQuest|\1Assets/Shader/PeakQuest|' "$shader" > "$target"
    # The original (its dummy, which apk_shaders.py fills with the game's program) under PeakQuestOriginal/<name>, in
    # Resources so the build keeps it: QuestPerformance.Original swaps it in on the headset for A/B checks
    [ "$originals" = 1 ] || continue
    mkdir -p "$project/Assets/PeakQuest/Resources/Originals"
    name="$(sed -n '1s/^Shader "\(.*\)".*/\1/p' "$shader")"
    sed "1s|^Shader \"$name\"|Shader \"PeakQuestOriginal/$name\"|" "$export_dir/$dummy_dir/$(basename "$shader")" \
        > "$project/Assets/PeakQuest/Resources/Originals/$(basename "$shader")"
done
# The export declares every colour property as Vector (no sRGB to linear conversion: washed-out colours); the game's
# types back on the export's shaders and the originals (unity-tools/Shaders already have them)
typed=("$project/Assets/Shader/"*.shader)
[ "$originals" = 1 ] && typed+=("$project/Assets/PeakQuest/Resources/Originals/"*.shader)
"$python" -I "$root/scripts/property_types.py" "${typed[@]}" > "$work/logs/property-types.txt"
cp "$root/unity-tools/Shaders/"*.hlsl "$project/Assets/Shader/"
# The rewritten shaders' names, for QuestPerformance to move level bundle materials to them at runtime
awk 'FNR == 1 { sub(/^Shader "/, ""); sub(/".*/, ""); print }' "$root/unity-tools/Shaders/"*.shader "$ported/"*.shader \
    > "$project/Assets/PeakQuest/Resources/PeakQuestRewritten.txt"

step "editor and runtime scripts"
mkdir -p "$project/Assets/PeakQuest/Editor" "$project/Assets/PeakQuest/Runtime"
cp "$root/unity-tools/Editor/"*.cs "$project/Assets/PeakQuest/Editor/"
cp "$root/unity-tools/Runtime/"*.cs "$project/Assets/PeakQuest/Runtime/"
# Our own shaders (no dummy of the game's to replace), in Resources so the build keeps them for Shader.Find
mkdir -p "$project/Assets/PeakQuest/Resources"
cp "$root/unity-tools/Resources/"*.shader "$project/Assets/PeakQuest/Resources/"
# Far versions of foliage meshes (QuestPerformance.IvyFar), from the export's own meshes
"$python" -I "$root/scripts/far_meshes.py" "$project"
if [ "$vr" = 1 ]; then
    cp "$root/unity-tools/EditorXR/"*.cs "$project/Assets/PeakQuest/Editor/"
    cp "$root/unity-tools/RuntimeXR/"*.cs "$project/Assets/PeakQuest/Runtime/"
    cp "$root/unity-tools/RuntimeXR/link.xml" "$project/Assets/PeakQuest/link.xml"
fi
# URP embedded with the port's hooks (patches/urp): needs Library/PackageCache, so after the project's first opening
"$root/scripts/embed-urp.sh" || echo "URP not embedded yet: run scripts/sync-project.sh after the first build" >&2
echo "project ready: $project"
