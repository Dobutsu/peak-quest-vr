#!/usr/bin/env bash
# Bake PeakVR's Harmony patches into the game assemblies.
#   scripts/bake.sh [all|none] [windows|android]   -> work/baked/<target>-<platform>/ + bake-report.json
#     none: no PeakVR patches, only the platform overrides (the flat Quest build of stage 1)
# Inputs:  work/game (copy of the PEAK install), work/downloads/BepInExPack_PEAK (Thunderstore BepInExPack_PEAK 5.4.75301: the BepInEx core the APK ships), external/PeakVR + patches/peakvr (scripts/prepare-peakvr.sh),
#          work/downloads/PeakVR-1.6.0 (release zip: RuntimeDeps), PEAKLib and BepInEx from the NuGet cache
# android: platform overrides from tools/PeakVR.Standalone ([Replaces], [RedirectsCalls]), e.g. Steam off
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
target="${1:-all}"
platform="${2:-windows}"
dotnet="${DOTNET:-$HOME/.dotnet/dotnet}"
release="$root/work/downloads/PeakVR-1.6.0"
nuget="$HOME/.nuget/packages"

"$root/scripts/prepare-peakvr.sh" >/dev/null
"$dotnet" build -c Release "$root/tools/HarmonyBaker" -v quiet -nologo >/dev/null

extra=()
if [ "$platform" = android ]; then
    "$dotnet" build -c Release "$root/tools/PeakVR.Standalone" -v quiet -nologo >/dev/null
    extra=(--overrides "$root/tools/PeakVR.Standalone/bin/Release/netstandard2.1/PeakVR.Standalone.dll")
fi

out="$root/work/baked/$target-$platform"
rm -rf "$out"
"$dotnet" "$root/tools/HarmonyBaker/bin/Release/net8.0/HarmonyBaker.dll" \
    --game "$root/work/game/PEAK_Data/Managed" \
    --mod "$root/work/peakvr-src/artifacts/bin/PeakVR/release/com.andrey04o.PeakVR.dll" \
    --deps "$release/plugins/RuntimeDeps" \
    --deps "$root/work/downloads/BepInExPack_PEAK/BepInEx/core" \
    --deps "$nuget/bepinex.baselib" \
    --deps "$nuget/bepinex.core" \
    --deps "$nuget/peakmodding.peaklib.core" \
    --deps "$nuget/peakmodding.peaklib.ui" \
    --deps "$nuget/monodetour/0.7.9/lib/netstandard2.0" \
    --platform "$platform" \
    --targets "$target" \
    --out "$out" ${extra[@]+"${extra[@]}"}
