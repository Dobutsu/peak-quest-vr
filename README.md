# PEAK VR on Quest 3 and Pico 4, standalone

Play [PEAK](https://store.steampowered.com/app/3527290/PEAK/) in VR on a Meta Quest 3 or a Pico 4 without a PC, and join your
friends' games on PC by room code. Their game stays vanilla, with no mods.

The game is built **from your own copy of PEAK** on Steam. This repository and its releases contain no game files.

Support me if you want: [ko-fi.com/dobutsu](https://ko-fi.com/dobutsu)

**Status: builder 0.1.5 (PeakVR 2.1.0), for PEAK 3.2.0; one APK for Quest 3 / 3S and Pico 4 / 4 Ultra (Pico not tested yet).** See [How to get it](#how-to-get-it); the plan
for the port is in [`docs/roadmap.md`](docs/roadmap.md).

## Built on PeakVR by Andrey04o

This port is built on **[PeakVR](https://github.com/Andrey04o/PeakVR)** by **Andrey04o**, itself forked from
[LCVR](https://github.com/DaXcess/LCVR) by DaXcess. PeakVR provides all of the VR: head and hand tracking, motion
controls, the VR interface and VR players in the same room as flatscreen ones.

This project does not add VR. It takes PeakVR and makes it run on the headset itself:

- bakes it into the game (no BepInEx or runtime patching under IL2CPP);
- builds the game for Android, with its 208 daily levels converted from the PC bundles;
- ports the game's shaders to the headset with stereo support, from your own copy of the game.

If you enjoy PEAK in VR, get [PeakVR on Thunderstore](https://thunderstore.io/c/peak/p/Andrey04o/PeakVR/) for PC VR.
**Please do not report problems with this port to PeakVR.** Open an issue here instead. It is an unofficial
project that PeakVR's author does not maintain or endorse. The port's changes to PeakVR live in [`patches/peakvr`](patches/peakvr).

## What works (November 2026)

- VR from the main menu through the Airport to the top of the mountain: controllers, walking, climbing, PeakVR's
  hands and interface (PeakVR 2.1.0: climbing by hand, items held and used in either hand, the backpack by hand,
  cooking, a hand to a friend; other VR players see your hands and poses). The user's own plays run 30 minutes and more without crashes.
- Playing with friends on vanilla PC copies: the headset logs into Steam (a STEAM page in the main menu), joins
  through Photon with a real Steam ticket, hosts or joins by invite, and voice works both ways.
- All 208 levels' bundles convert; the game's 146 shaders are rewritten with single-pass stereo support, and the
  frame is built for a mobile GPU (no depth prepass, post processing and scene depth read on tile, MSAA 4x, fixed
  foveation, the GPU Resident Drawer as on PC).
- Frame rate is the open problem: 50-70 fps in the Airport, about 50 on the beach and in Alpine, 27-32 in Tropics on
  a Quest 3 at 72 Hz (development builds). VR Graphics > SpaceWarp (Application SpaceWarp, on by default) holds
  31-36 frames a second shown as 72 in the levels tested, but for a hitch at the first look at the beach.
- PeakVR's hand climbing (walls, ropes, vines, pitons), still unreleased upstream, is in; VR Graphics > View
  Distance sets how far the game draws (250 m by default, up to 1000 m).
- Fixed: single pieces of the Airport flickered (the GPU Resident Drawer drew them at other objects' places for a
  frame); the hall is drawn without the drawer now.

## How to get it

Download **PeakQuestBuilder** from [Releases](../../releases/latest): the Windows zip, or the Apple Silicon Mac zip.
Follow the `README.txt` inside (`README-mac.txt` on a Mac). In short:

1. You need Windows 10/11 (64-bit) or an Apple Silicon Mac, 16 GB RAM, about 80 GB of free disk space, PEAK on Steam,
   a Quest 3 / 3S or a Pico 4 / 4 Ultra in developer mode with about 16 GB free and a USB cable, and a free Unity account.
2. The builder finds your game (on a Mac it downloads the Windows game with SteamCMD) and downloads everything else
   itself: Unity 6.3, AssetRipper, PeakVR and Python packages, each from its original source with a pinned SHA-256.
3. It builds the APK on your computer and converts the 208 daily levels for the headset. The first build takes 2-3
   hours on a fast computer and 5 or more on a slower one; later updates take 20 minutes to an hour.
4. It installs the game and the levels on the headset. The game appears in the Library under *Unknown Sources*.
5. To remove it all later, click **Uninstall...** in the builder.

**Do not share the APK or the levels.** They contain the game's files. Everyone builds their own from their own copy.
Playing with friends on PC needs a Steam login in the headset: it is an unofficial Steam client, which Steam's rules
do not allow; the risk for your account is small, but it is there.

## How it works

```
your PEAK (Steam)
  └─ AssetRipper ──────────► Unity project (the game's scenes, prefabs, scripts as DLLs)
  └─ HarmonyBaker ─────────► PeakVR's Harmony patches and the Android overrides baked into the assemblies
  └─ scripts/transcode_levels.py ─► the PC level bundles converted for Android (UnityPy, no Unity)
  └─ scripts/port_shader.py, unity-tools/Shaders ─► the game's shaders with stereo support (ported from your copy)
  └─ Unity 6 (IL2CPP, OpenXR, Vulkan) ─► Android APK ─► ovrport ─► Quest 3 / Pico 4
```

- `scripts/` runs the pipeline: `export.sh`, `make-project.sh`, `build-apk.sh` (`sync-project.sh` for the quick loop),
  and the `quest-*.sh` helpers for the headset. `docs/roadmap.md` has the plan and a "How to work" section on them.
- `tools/HarmonyBaker`, `tools/AssemblyRenamer` and `tools/PeakVR.Standalone` make the Mono mod work under IL2CPP and
  without Steam; `tools/PeakVR.Bootstrap` starts PeakVR without BepInEx.
- `unity-tools/` holds the Unity editor and runtime helpers and the shaders; `patches/peakvr` the changes to PeakVR.
- `docs/feasibility.md` tells how the port came together, `docs/headset-checks.md` lists what was checked on the
  headset.

## Legal

This is an unofficial fan project, not affiliated with or endorsed by Aggro Crab, Landfall (PEAK), Andrey04o
(PeakVR), DaXcess (LCVR), Valve or Meta. PEAK and its assets belong to their owners. The repository contains only the
port's own code; every player builds the game from a copy they own. **Do not share a built APK**: it contains the
game's files.

Licensed under the **GNU GPL v3.0** (see [LICENSE](LICENSE)), the same license as PeakVR, which the port includes and
modifies.

## Credits

- **Andrey04o**: [PeakVR](https://github.com/Andrey04o/PeakVR); **[DaXcess](https://github.com/DaXcess)**:
  [LCVR](https://github.com/DaXcess/LCVR), which PeakVR is forked from.
- **Aggro Crab** and **Landfall**: [PEAK](https://store.steampowered.com/app/3527290/PEAK/).
- [AssetRipper](https://github.com/AssetRipper/AssetRipper), [UnityPy](https://github.com/K0lb3/UnityPy),
  [SPIRV-Cross](https://github.com/KhronosGroup/SPIRV-Cross), [SMOL-V](https://github.com/aras-p/smol-v),
  [BepInEx](https://github.com/BepInEx/BepInEx) and [HarmonyX](https://github.com/BepInEx/HarmonyX),
  [Opus](https://opus-codec.org/).
- Port by **[Dobutsu](https://github.com/Dobutsu)**.
