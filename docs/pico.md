# Pico 4 / Pico 4 Ultra

The Pico build is the Quest build, converted, as in the REPO and Lethal Company ports (the REPO port's
`docs/pico.md` has the history). Nothing in the Unity project changes for Pico. **No Pico headset has run a PEAK
build yet**: everything below the conversion is expectation, the open checks are in `docs/headset-checks.md`.

## Converting (scripts/make-pico.sh)

    scripts/make-pico.sh <quest.apk> [output name]     -> work/pico/<output name>-ovrp3.3.0.apk
    PICO_SPACEWARP=0 scripts/make-pico.sh ...          -> ...-noasw-ovrp3.3.0.apk

It runs [ovrport](https://github.com/ovrport/app) 1.2.3's command-line jar (GPL-3.0) on a finished Quest APK, with a
Java 17 runtime (Unity brings 11); under a minute. ovrport:

- swaps `libopenxr_loader.so` for its own (instance 3.3.0), which picks Pico's OpenXR runtime by
  `ro.product.brand`, maps the Touch controller bindings to `bytedance/pico4(s)_controller` and tells the game it
  runs on a Quest 2;
- adds the manifest entries Pico needs (`pvr.app.type=vr`, the OpenXR immersive category) and leaves the game's own
  libraries alone;
- signs with a key it makes once in `work/pico/ovrport-ws/signatures`: keep that folder, so a later APK installs
  over the earlier one. The key differs from the Quest build's debug key.

The jar, the JRE and the instance's libraries are in `work/pico` (copied from the Lethal Company port's; the script
downloads the first two otherwise). The package stays `io.peakvr.quest`, so every path on the headset is the Quest's:
the level bundles go to `/sdcard/Android/data/io.peakvr.quest/files/maps/`.

First builds (12.11, from `work/build/peak-quest-v2-sp96-asw8-keep-before-far.apk`, a development build):
`work/pico/peak-pico-sp96-asw8-ovrp3.3.0.apk` and `peak-pico-sp96-asw8-noasw-ovrp3.3.0.apk`.

## The first Pico 4 run: development builds crash (12.11)

A tester's Pico 4 (A8110, Android 10, system 5.9.9, Adreno 650 Vulkan driver 0682.0 of 10/2022) ran
`peak-pico-sp96-asw8` three times: SIGSEGV (SEGV_ACCERR) on `UnityGfxDeviceW` 1-2.5 s after start, before the first
frame, every time the same:

    #00 /vendor/lib64/hw/vulkan.kona.so (+0x1f3a2c)
    #01 /vendor/lib64/hw/vulkan.kona.so  vkCmdEndDebugUtilsLabelEXT+56   (the nearest exported symbol)
    #02 libunity.so  vk::Image::CreateImageViews(...)+1128

A **development** player's `libunity.so` (97 MB) names its Vulkan objects and labels its command buffers through
VK_EXT_debug_utils (`vkSetDebugUtilsObjectNameEXT`, `vkCmd*DebugUtilsLabelEXT`); a release player's (28 MB) has none
of those calls. This driver crashes inside one. So: **Pico builds from release APKs only**. The first one is
`work/pico/peak-pico-sp94r-noasw-ovrp3.3.0.apk` (sp94r, the release build of 09.11; not yet run on the Pico).
Also seen on that start, not fatal: `xrCreateInstance called with invalid API version 1.1. Max supported version is
1.0` (Unity's plugin retries with 1.0) and `Did not find runtime suggested GPU, fall back to GPU 0`. System 5.9.9 is
older than the 5.11 that PICO's SpaceWarp needs: `-noasw` builds for this tester.

### Second run: the release build (sp94r-noasw), 12.11 evening

Gets further: the OpenXR session reaches FOCUSED (the game's log: Steam offline, XR Idle -> Focused, 72 Hz), then
0.2 s later, on the first XR frame, SIGSEGV (SEGV_MAPERR, null pointer, fault addr 0x1c) on Unity's
`Vulkan Submission` thread, twice the same:

    #00/#01 /vendor/lib64/hw/vulkan.kona.so (hashed symbols)
    #02 libunity.so +0x121b0d0  = VKGpuProgram::Prepare(GpuProgramParameters&, int)

(symbolized with the editor's `Variations/il2cpp/Release/Symbols/arm64-v8a/libunity.sym.so`, same build id
8250bf43...). The driver dies while Unity prepares a shader program for a draw: one of the frame's shaders or render
set-ups this 2022 Adreno 650 driver cannot take. Not known which. Suspects, in order: fixed foveation (the
FoveatedRenderingFeature + XR_FB_foveation_vulkan: a fragment density map in the eye's render pass; Unity's report
says `Foveated Rendering API: SRPFoveation`), the on-tile depth read of the transparents, MSAA 4x on tile, one of
our ported shaders. The REPO and LC ports (no foveation, Unity 2022) run on Pico. Also in the report: ovrport
presents the runtime as "Oculus 67.522.0" and Unity enables XR_FB_space_warp even in the -noasw build.
Next: a build with `PEAKQUEST_XR=nofoveation,nospacewarp`; if it still dies, a probe that draws the shaders one by
one and logs each name before it, so the last name is the culprit.
13.11: that build, from spacewarp 0bad914 (sp96-asw19), release: `work/build/peak-quest-v2-sp96-asw19-pico-nofov.apk`
-> `work/pico/peak-pico-sp96-asw19-nofov-noasw-ovrp3.3.0.apk`, in the kit. Built in the shared `work/project`, whose
XR settings were then put back (`build-apk.sh --prepare-only` without PEAKQUEST_XR: foveation and SpaceWarp on).
**It starts** (13.11, the tester's photo from the headset): the main menu's beach in VR, the paper with the logo and
"Disconnected". So the crash of sp94r was fixed foveation (or the SpaceWarp feature, off too in this build; foveation
is the suspect): **Pico builds go without both** (`PEAKQUEST_XR=nofoveation,nospacewarp`, release).

### The tester's Pico 4 with the levels (13.11 evening)

The level bundles had gone (the game was uninstalled before the new APK went on: Android deletes `Android/data/<pkg>`
with it); without them the main menu stays empty ("Disconnected", no buttons). Pushed again: MapBundleService finds the
7 bundles, the day's level bundle loads, the menu opens with the "disconnected" modal (no Steam login: Photon refuses
the anonymous peer, as on the Quest). One crash on the first start after the install (17:01, UnityMain, in
`MeshLodInfo::Transfer<StreamedBinaryRead>` while reading a mesh; its log is lost); the four starts after it held.
**GPU-bound in the main menu**: `PxrMetric FPS=20-24/72, FrmCpu ~6.4 ms, FrmGpu 36-40 ms, GPU 99% at 587 MHz` (MSAA 4x,
render scale 0.85, release, no foveation). A Pico 4 needs its own lighter profile; the knobs exist at run time
(`files/invoke`: `QuestPerformance.Scale <f>`, `.Msaa <n>`, `.Shadows <m>`), and `PxrMetric` shows the result.

### The light profile and PLAY OFFLINE (13.11, sp96-asw19-light)

`unity-tools/Runtime/QuestPico.cs` (written in the spacewarp worktree): on a Pico other than the 4 Ultra (no
"740" in the GPU name), before the first frame: render scale 0.7, MSAA 1x, shadow distance 0 (the Airport keeps its
baked map); `files/pico-profile.txt` (scale=, msaa=, shadows=, force=1|0) changes it per start. With no Steam login
it presses PLAY OFFLINE on "Failed to connect" itself (the tester stayed on that modal: no menu buttons until
connected or offline), and it logs every UI selection (`[QuestPico] ui <path>`). Build:
`peak-quest-v2-sp96-asw19-pico-light.apk` -> `work/pico/peak-pico-sp96-asw19-light-noasw-ovrp3.3.0.apk`, in the kit.
Not run anywhere yet (neither Pico nor Quest).

## A kit for a tester (scripts/make-pico-kit.sh)

    scripts/make-pico-kit.sh <pico.apk> [kit dir]    default: "/Volumes/Time Machine/PEAK VR/pico-kit"

The folder holds the APK, `maps/` (the seven Android level bundles, 13 GB, hard links on the levels' disk) and
`scripts/pico-kit`'s `install.bat`/`install.sh` (adb install -r -g, then each bundle pushed unless the headset
already has it at the same size), `get-logs.bat`/`get-logs.sh` (the game's logs, logcat, the crash buffer and the
device's details into `logs-<date>/`) and `README.txt` (developer mode, adb, the steps). The .bat files and the
README get CRLF line ends.

## Application SpaceWarp on Pico

- PICO's own page (developer.picoxr.com, Unity OpenXR SDK > Application spacewarp, read 12.11): PICO 4 series and
  PICO 4 Ultra series, system 5.11.0 or later, Unity OpenXR Plugin 1.9.1 or later, Vulkan, multiview. The app draws
  at half the display's rate with a motion vector buffer and a depth buffer, the system makes the frames between.
  It is switched through the same `UnityOpenXR` entry points as on the Quest (`MetaSetSpaceWarp`,
  `MetaSetAppSpacePosition/Rotation`), i.e. XR_FB_space_warp, which is what `QuestSpaceWarp` already does. Their
  sample hands the camera's parent pose over every frame (what shook the world on the Quest, sp94-sp96: we do not).
  Whether it runs shows in logcat: `PxrMetric: FPS=36/72,...,AppSW=on`.
- Khronos' runtime inventory: XR_FB_space_warp on PICO 4 and 4 Ultra; XR_EXT_frame_synthesis on the 4 Ultra only.
  Unity OpenXR 1.16.1's `SpaceWarpFeature` asks for XR_FB_space_warp alone.
- A report on Unity's forum (thread "OpenXR SpaceWarp on Pico4", 2025-2026, two people, no answer): with the
  feature enabled an app runs on a Pico 4 Ultra and **dies at launch on a Pico 4**. Hence the second APK:
  `PICO_SPACEWARP=0` adds ovrport's `patch_disable_space_warp`, and its loader then leaves the extension out of what
  it asks of the runtime (the SpaceWarp setting does nothing in that build). The same switch without a rebuild:
  `adb shell setprop debug.sys.ovrport.disablespacewarp 1`.
- Not known: which motion vector y convention Pico's runtime wants (`QuestSpaceWarp.RightHandedNdc`), and how its
  frames look with the objects' pass off (our mode since sp96-asw2).

## Expected trouble (from the other two ports)

- **The microphone prompt.** Unity asks for the microphone as the game starts; on a Pico 4 the system's permission
  window then crashed Unity's OpenXR plugin, so the first start after every install died. The other ports have
  `SkipPermissionsManifest` and `MicPermission` for it; this one does not yet. Until then install with the
  permissions granted: `adb install -g <apk>`.
- **The GPU hang on a Pico 4** (Adreno 650; REPO's `ShaderWarmup` lets renderers in a few at a time). Port it if the
  kernel log shows `kgsl-3d0: GPU hang detected` and XR is lost in the menu.
- **`vkCmdCopyImage` on a Pico 4 Ultra** cost REPO 55 ms a copy of the eye texture. The on-tile frame makes no such
  copy; the frame as built (binoculars, Scary, edge detection) does.
- A Pico 4 (XR2 Gen 1) is well below the Quest 3; a Pico 4 Ultra (XR2 Gen 2) is in its class.
- The `quest-*.sh` helpers read Meta's `VrApi` log lines; Pico's are `PxrMetric`. The game's own log
  (`files/logs`, `scripts/quest-logs.sh`) works the same.

## 16.11: sp97r for Pico, the kit for the Quest too

`work/pico/peak-pico-sp97r-noasw-ovrp3.3.0.apk`: main (level tests, PeakVR's hand climbing, QuestPico's light
profile), release, `PEAKQUEST_XR=nofoveation,nospacewarp`, `PICO_SPACEWARP=0`. In `pico-kit/`. Not run on a Pico.
`make-pico-kit.sh` with a Quest APK makes `quest-kit/` (README-quest.txt). `get-logs` saves one zip (the game's
logs, logcat, the crash buffer, the VR settings, the device's details).

## 16.11: a Pico 4 Ultra build with SpaceWarp (sp98r-ultra)

`PEAKQUEST_XR=nofoveation scripts/build-apk.sh peak-quest-v2-sp98r-ultra` (release; SpaceWarp feature on, foveation
off: the Pico 4's crash was in its 2022 Adreno 650 driver, the 740's is not known), then `scripts/make-pico.sh
work/build/peak-quest-v2-sp98r-ultra.apk peak-pico-sp98r-ultra` (no `PICO_SPACEWARP=0`, so XR_FB_space_warp is asked
of the runtime) -> `work/pico/peak-pico-sp98r-ultra-ovrp3.3.0.apk`. SpaceWarp is on by default (patch 0012);
`QuestPico`'s light profile skips the Ultra. The kit holds it beside `peak-pico-sp97r-noasw`; the install scripts pick
by the GPU (Adreno 740: this one). If it dies at launch on an Ultra: the -noasw APK, or
`adb shell setprop debug.sys.ovrport.disablespacewarp 1` with this one. Not run anywhere yet.

## 16.11 night: the Ultra runs (with a VPN), Russian text black (sp100r)

The tester's Pico 4 Ultra has Chinese firmware 5.15.4. Before the game started, the system said "No internet info in
the local cache, make sure you are connected to the internet" (the string is not in the APK or the game: Pico's own
check, it seems for apps on that firmware); with a VPN on, sp98r-ultra started. Then Russian text was black boxes:
TMP's dynamic font atlases (Pangolin and the other fallbacks) were ASTC textures, see `TmpFontAtlasFix.cs`. Fixed in
sp100r (`peak-pico-sp100r-ultra`, `peak-pico-sp100r-pico-noasw`), which the kit now holds.

## 16.11 night: the room code (sp101r)

The room code could not be typed on the Quest or the Ultra: TMP asked for the system soft keyboard and dropped the
field when none showed. `QuestInputFields.cs` keeps the system keyboard out; sp101r in the kit.
