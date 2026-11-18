#!/usr/bin/env bash
# Unity part of the Quest build on the Mac: Prepare (Android settings, URP, textures, audio), then BuildApk, in two
# editor runs (settings changes need a domain reload before BuildPlayer runs); then the game's own compiled shaders go
# into the APK in place of the export's dummies (scripts/apk_shaders.py; --no-shaders keeps the dummies).
#   scripts/build-apk.sh [<apk name>] [-developmentBuild] [--version-code N] [--prepare-only | --build-only] [--no-shaders]
# -> work/build/<apk name>.apk (default peak-quest-flat); logs in work/logs/unity-prepare.log, unity-build.log
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
unity="/Applications/Unity/Hub/Editor/6000.3.15f1/Unity.app/Contents/MacOS/Unity"
project="$root/work/project"
game_version="$(head -1 "$root/work/game/version.txt" | tr -d '\r')"
name="peak-quest-flat"
prepare=1; build=1; shaders=1; extra=()
while [ $# -gt 0 ]; do
    case "$1" in
        --prepare-only) build=0 ;;
        --build-only) prepare=0 ;;
        --no-shaders) shaders=0 ;;
        -developmentBuild) extra+=(-developmentBuild) ;;
        --version-code) shift; extra+=(-versionCode "$1") ;;
        *) name="$1" ;;
    esac
    shift
done
mkdir -p "$root/work/logs" "$root/work/build"

if [ "$prepare" = 1 ]; then
    echo "== Unity: prepare, game version $game_version (log: work/logs/unity-prepare.log)"
    "$unity" -batchmode -nographics -timestamps -projectPath "$project" -buildTarget Android \
        -executeMethod PeakQuest.Editor.QuestBuild.Prepare -gameVersion "$game_version" \
        -logFile "$root/work/logs/unity-prepare.log"
fi
if [ "$build" = 1 ]; then
    # A release build leaves out the game's originals of the rewritten shaders (Resources/Originals, PeakQuestOriginal/*:
    # only QuestPerformance.Original's A/B on the headset uses them, and none is kept by default). They are moved out of
    # Assets for the build and back after it, so development builds of the same project keep them
    originals="$project/Assets/PeakQuest/Resources/Originals"
    parked="$root/work/originals-parked"
    restore_originals() {
        if [ -d "$parked/Originals" ] && [ ! -e "$originals" ]; then
            mv "$parked/Originals" "$originals" && mv "$parked/Originals.meta" "$originals.meta"
        fi
    }
    restore_originals  # a release build killed half way left them parked
    if [[ " ${extra[*]-} " != *" -developmentBuild "* ]] && [ -d "$originals" ] && [ -z "${PEAKQUEST_ORIGINALS:-}" ]; then
        mkdir -p "$parked"
        mv "$originals" "$parked/Originals" && mv "$originals.meta" "$parked/Originals.meta"
        trap restore_originals EXIT
        echo "== release: the original shader copies left out (PEAKQUEST_ORIGINALS=1 keeps them)"
    fi
    echo "== Unity: build (log: work/logs/unity-build.log)"
    "$unity" -batchmode -nographics -timestamps -projectPath "$project" -buildTarget Android \
        -executeMethod PeakQuest.Editor.QuestBuild.BuildApk -apkPath "$root/work/build/$name.apk" ${extra[@]+"${extra[@]}"} \
        -logFile "$root/work/logs/unity-build.log"
    if [ "$shaders" = 1 ]; then
        echo "== the game's shaders into the APK"
        apk="$root/work/build/$name.apk"
        "$root/work/tools/venv/bin/python" -I "$root/scripts/apk_shaders.py" "$apk" "${apk%.apk}.shaders.apk"
        mv "${apk%.apk}.shaders.apk" "$apk"
    fi
    # Which shaders can draw in single pass (peak_views.py stereo checks a run's views against it)
    "$root/work/tools/venv/bin/python" -I "$root/scripts/apk_stereo.py" "$root/work/build/$name.apk" > "$root/work/build/$name.stereo.tsv"
    ls -la "$root/work/build/$name.apk"
fi
