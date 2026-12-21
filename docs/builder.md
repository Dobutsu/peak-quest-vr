# PEAK Quest Builder: the players' builder

_Started 2026-11-18, forked from the REPO port's builder (its working tree of that day, with the Mac version)._ A
Windows program (and an Apple Silicon .app) that builds the Quest version of PEAK from the player's own copy of the
game: it finds the game, downloads what it needs, builds the APK and the level files, and installs both on the
headset. New versions are installed through it as well. The players' instructions are in `builder/release/README.txt`
and `README-mac.txt` (shipped in the zips). How builders are made and released across the ports:
`~/orca/projects/DOBUTSU-VR-BUILDERS.md` (private).

Our own builds still run the bash pipeline (`scripts/make-project.sh`, `scripts/build-apk.sh`); the builder runs the
same scripts and tools from its kit and must keep producing the same project.

## What differs from the REPO builder

- **One APK for Quest 3 / 3S and Pico 4 / 4 Ultra**, as REPO's builder since 1.5.0. The **universal** step runs after
  Unity every time: ovrport (CLI 1.2.3, OpenXR loader release 3.3.0, Java 17) swaps the OpenXR loader for one that picks
  the headset maker's runtime and adds Pico's manifest entries. Its patches are those of `scripts/make-pico.sh` without
  `patch_replace_icon_label` (a Meta store lookup) and `patch_mark_as_debuggable` (slower on both headsets). On a Mac it
  works on a case-sensitive disk image (Unity's APK has `res/` names differing only in case). The game does the
  Pico-specific rest at runtime: patch 0019 switches the OpenXR foveation feature off on a Pico before XR starts (the Pico
  4's driver crashed with it), `QuestSpaceWarp` caps the frame rate to half the display rate under SpaceWarp there.
  `universal-setup` checks Java, ovrport and the loaders before Unity starts, so a blocked download fails in seconds,
  not after the Unity build (REPO 91f19d5). The CLI's `--quest-only` skips both for quick tests.
- **Signing.** ovrport signs with a key it makes once in `<workspace>/ovrport`, so later APKs install over earlier
  ones. The first universal APK cannot replace a Quest-only one (Unity's key): the installer says so, backs up the
  saves, moves `maps/` aside on the headset (`/sdcard/PeakVR-levels-keep`, a rename, not a 14 GB push), reinstalls and
  moves the levels back.
- **Levels.** Since 3.0 the 208 daily levels are seven asset bundles of ~2 GB in `PEAK_Data/StreamingAssets/maps`.
  The export leaves them out (AssetRipper reads a copy of the game without them, 1.8 GB of 16), and the **levels**
  step converts each with `scripts/transcode_levels.py` into `<workspace>/levels/Levels<A>-<B>.assetBundle` (capital
  L and B: MapBundleService lists `*Levels*.assetBundle`, case sensitive on Android). Each bundle has a
  `.stamp` (its size and time, the converter's and the Python lock's hashes): a stopped build resumes with the next
  bundle, a builder update that leaves the converter alone converts nothing again. Workers: half the cores, at most 8,
  fewer if the free memory (Windows: also the commit limit) cannot hold the main process (~3 GB, one serialized file
  at a time) and 0.5 GB per worker. Out of memory the script exits with 3, the window explains `levels-memory`.
- **Installing** pushes the APK, then the level bundles the headset lacks to
  `/sdcard/Android/data/io.peakvr.quest/files/maps` (a bundle counts as there when its size and the `.<name>.stamp`
  next to it match; each goes to a `.part` name first). The backup made before a reinstall (another signature) leaves
  `maps/` out; the bundles wait in `/sdcard/PeakVR-levels-keep` meanwhile, with their stamps, so nothing is pushed
  again. Levels left there by an interrupted install are moved back by the next one.
- **URP** is embedded from Unity's own built-in packages (`scripts/embed_urp.py`, patches/urp), so the project needs
  no first opening; `scripts/embed-urp.sh` does it from Library/PackageCache for our builds. Same files.
- **The game's shaders** go into the APK after Unity's build (`scripts/apk_shaders.py`, Android SDK paths from the
  editor's install: `paths.android_player`).
- **The game's shaders are ported on the player's computer.** 126 of them are made by `scripts/port_shader.py` from
  the game's compiled Vulkan programs (SPIRV-Cross): they are the game's code, so neither the repository nor the kit
  carries them, only their names (`unity-tools/ported-shaders.txt`), the generator with the port's own changes
  (`scene_reads`, `SHADER_FIXES`) and smolv-decode/spirv-cross for Windows and the Mac (`tools/ShaderTools/build.sh`,
  `prebuilt/shadertools/<rid>`). The project step runs them in parallel (~1-2 minutes); `make-kit.sh` refuses
  generated shaders. `unity-tools/Shaders` keeps the 22 written by hand. Our builds port into `work/ported-shaders`
  (make-project.sh; sync-project.sh reads it).
- **Release builds only**: no original shader copies (the bash pipeline's `--no-originals`).
- The APK's version is the game's (`version.txt`'s first line, "3.1.0--logFile" for 3.1): Photon's AppVersion comes
  from it, and it must match the PC game's to play with friends.

## Pipeline

| Step | What it does | Bash equivalent | Rebuilt when these change |
|---|---|---|---|
| export | AssetRipper 2.0.0 headless on the game without its level bundles | `export.sh` | the game's files but the levels (sizes, times), AssetRipper, settings |
| bake | HarmonyBaker: PeakVR's patches and the Android overrides (PeakVR.Standalone) into the game's assemblies | `bake.sh all android` | the game's DLLs, PeakVR and Standalone from the kit, the pinned deps, the baker |
| levels | Android copies of the level bundles | `transcode_levels.py` per bundle | per bundle: its size and time, the converter, the Python lock |
| project | the export + baked DLLs, PeakVR with its runtime, packages, renames, SteamShim, libopus, rewritten shaders, our scripts, URP | `make-project.sh --no-originals` | the export, the bake output, the kit, the pins |
| unity | `QuestBuild.Prepare` (`-gameVersion`), `QuestBuild.BuildApk`, then `apk_shaders.py` | `build-apk.sh` | the project, version, flags |

Export, bake and levels run while Unity installs (`until: "levels"`).

## The kit

`scripts/make-kit.sh` → `work/kit` (16 MB): kit.json, the Python lock, the scripts the steps run, `unity-tools/`,
`patches/urp/`, and prebuilt: PeakVR (external/PeakVR + patches/peakvr), PeakVR.Standalone, PeakVR.Bootstrap,
SteamShim with SteamKit2, libopus. It refuses game files and any path of this Mac (`$HOME`): PeakVR is built under
its real path (its PathMap breaks through the `work` symlink of a worktree and left the absolute path in a
CallerFilePath string), our tools without PDB paths.

Downloaded by the player (SHA-256 in `builder/kit.json`): AssetRipper, uv + Python 3.13 and `requirements.lock`
(UnityPy, astc-encoder-py, dnfile, certifi), PeakVR 1.6.0 from Thunderstore (RuntimeDeps, asset bundle),
BepInExPack_PEAK 5.4.75301, the NuGet packages BepInEx.BaseLib 5.4.20, BepInEx.Core 5.4.21, PEAKLib.Core 1.7.2,
PEAKLib.UI 1.6.1, MonoDetour 0.7.9, Unity packages from packages.unity.com, Unity 6000.3.15f1 (c1aa84e375f6) through
the Hub; on a Mac SteamCMD for the game.

Tested game versions: `testedGames` in kit.json (3.2.0, a65c90816).

## Testing on the Mac

```sh
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
scripts/make-kit.sh
dotnet build -c Release builder/QuestBuilder.Cli
builder/QuestBuilder.Cli/bin/Release/net8.0/QuestBuilder.Cli build --workspace "/Volumes/Time Machine/peak-builder-test" \
    --kit work/kit --game work/game --apk-name PEAK-Quest-test --version-code 1
dotnet test builder/QuestBuilder.Tests
```

The system disk has too little room for a workspace (~60 GB): use the Time Machine disk.

## Releasing

`scripts/release.sh X.Y.Z --notes-en … --notes-ru … --update-source
https://github.com/Dobutsu/peak-quest-vr/releases/latest/download` (the public repository: Dobutsu/peak-quest-vr). The first release makes `~/.config/peakquest/release-signing-key.pem` and `builder/release-public-key.txt`; back
the key up. Then the installer's catalog gets PEAK's card (`available`, `macApp`). Publish only on the user's command.
