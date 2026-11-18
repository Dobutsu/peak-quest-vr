# Roadmap: what is left, in sessions

State on 2026-10-24 (commit 25b8fee). PEAK 3.0 runs in VR on the Quest 3 from the main menu to Level_79 (checked
23.10: PeakVR baked in, OpenXR multi-pass, controllers and walking work; menu 65/72 fps, Airport 17, Level_79 19,
development build). Since then, all without the headset: every shader the game ships has a version with stereo
support (23 hand-written, 123 ported by scripts/port_shader.py; only the unused Peak/Grass is left), level bundle
materials are moved to them at runtime, single pass instanced can be switched on with a file, all seven level
bundles are transcoded. Details of every check: `docs/headset-checks.md`.

Each block below is meant as one session. Open items in `docs/headset-checks.md` are part of them.

## Start here (next session, 25.10)

Checked on the headset 24.10 (details in docs/headset-checks.md): main menu, Airport, Level_80 and Level_5 draw with
the rewritten and ported shaders (sky and UI fixed today); foliage, W/Peak_Standard, W/Character A/B match; all seven
level bundles are on the headset; single pass instanced draws in the captured eye and saves ~12% GPU on the beach
(77 -> 68 ms), still ~19 fps; VR SETTINGS opens from the main menu. Order:

1. Colours: fixed 24.10 (AssetRipper's Vector instead of Color, scripts/property_types.py); the sand matches PC.
   Check the Airport floor and the other materials against PC; PeakVR's "Make Image Sharper = Disable" breaks the
   picture on the Quest (STP), force Enable on Android.
2. Photon: the main menu says "Failed to connect" (OperationResponse 230: Authentication type 'None' not supported).
   The app id wants an auth type (Steam on PC): joining PC players depends on this. PLAY OFFLINE works.
3. Someone in the headset: the right eye in single pass (create the file below), the pause menu (controller menu
   button), its VR SETTINGS button and Quit back to the main menu (the SteamLobbyHandler problem, block 3). If the
   right eye holds, make single pass the default (patch 0002).
4. Frame rate (block 2): the GPU is the limit on the beach (68-77 ms), not the stereo mode.

Multi-pass is the default again: single pass instanced (default 29.10, reverted the same day) shows menu lines doubled
in the right eye (some UI shader without stereo support, not found yet), and saves no GPU time (fragment bound). Trial:
`adb shell "touch /sdcard/Android/data/io.peakvr.quest/files/PeakVR/single-pass"`, restart the game (the first start of
a newly installed APK recreates that folder: create the file after it).
Another level: in the Airport `quest-diag.sh invoke "MapDebugUI.SetMapNumber <n>"`, then
`quest-diag.sh invoke "AirportCheckInKiosk.StartGame 0"`. Keep the game awake between steps
(`adb shell am broadcast -a com.oculus.vrpowermanager.prox_close`), or the commands wait. `quest-diag.sh click` takes
a button's path where the label is ambiguous (PEAKLib's own BACK button matches "BACK" first).

Tools added 23-24.10 (all in scripts/): `port_shader.py "<name>"` (port a shader from the game's programs into
unity-tools/Shaders), `check-shaders.sh <files>` (compile in ~20 s; it overwrites the files in
work/project/Assets/Shader, take the dummies back from work/export/ExportedProject/Assets/Shader), `clean_glsl.py`
(readable GLSL dumps), `dummy_shaders.py` (what is still a dummy), `shader_spirv.py` (dumps now list vertex input
semantics and texture bindings).

## How to work (read first)

- Pipeline: `scripts/make-project.sh` (VR; `--flat` for the plain game) -> `scripts/build-apk.sh <name> [-developmentBuild]
  [--build-only]` -> `work/build/<name>.apk`. A full run is ~15 min, `--build-only` 2-5 min. Development builds are
  needed for tests without wearing the headset (optional hand tracking passes the "controllers required" check) and
  for simpleperf.
- `--build-only` reuses the project: copy a changed `unity-tools/...` file into `work/project/Assets/PeakQuest/...`
  (or a shader into `work/project/Assets/Shader/`) first. Changes to the overrides (tools/PeakVR.Standalone), PeakVR
  patches or the game DLLs need `make-project.sh`.
- Level bundles: `scripts/transcode_levels.py <PC bundle> <out>` (~8 min per 32 levels), pushed to
  `/sdcard/Android/data/io.peakvr.quest/files/maps/Levels<A>-<B>.assetBundle`. Only `Levels64-95` (with Level_79) is
  on the headset.
- The headset is shared with the Lethal Company port: `scripts/quest-lock.sh acquire "<what>"` before any adb work,
  `scripts/quest-off.sh` + `quest-lock.sh release` after. `quest-test.sh [--install] [--worn]`, `quest-shot.sh`
  (compositor screenshot), `quest-diag.sh [click|invoke]`, `quest-perf.sh` (runtime knobs of
  `unity-tools/Runtime/QuestPerformance.cs`: Measure, Pose, Original, FarClip, LodBias, Scale...).
- Taking the game to a level without input: `quest-diag.sh click "PLAY OFFLINE"`, wait for "local character to
  spawn" in logcat, then `quest-diag.sh invoke "AirportCheckInKiosk.StartGame 0"`.
- PeakVR's config on the headset: `/sdcard/.../files/PeakVR/config/com.andrey04o.PeakVR.cfg`. Edit by overwriting the
  content of the existing file (`adb shell "cat > <file>" < local.cfg`); a file pushed with `adb push` belongs to
  shell and the game cannot open it. Its Quest defaults come from patches/peakvr/0003.
- Agent help: Antigravity (`agy`, model claude-opus-4-6-thinking when its quota allows, else Gemini Flash) for
  read-only reports that are easy to check; give it what is really active in the scene.

## 1. Shaders with stereo support (largest block, several sessions)

Goal: every shader the player sees supports single pass instanced, then PeakVR switches from multi-pass
(patches/peakvr/0002) to single pass instanced: about half the draw cost.

Method (proven on `W/Peak_Standard`):
1. `work/tools/venv/bin/python -I scripts/shader_spirv.py "<name>"` then `python3 scripts/annotate_glsl.py
   work/shaders/<name>/*.glsl`: the Forward pass as GLSL with constant buffer members named. `scripts/clean_glsl.py`
   folds SPIRV-Cross's partial writes for reading. The dump's header lists the vertex inputs by location (COLOR and
   the TEXCOORDs sit on different locations per shader: check, do not assume). annotate_glsl.py names the material
   block reliably, the globals and the vertex stage's blocks often wrongly: check by byte offset. Texture bindings:
   `layout(set = 0, binding = N)`; the property order of textures follows those numbers.
2. Write `unity-tools/Shaders/<same file name as the export's dummy>.shader`: the dummy's Properties block copied as
   is, URP passes (Forward, ShadowCaster, DepthOnly, DepthNormals) with the stereo macros (see W_Peak_Standard.shader).
   No `_CameraDepthTexture` reads in the opaque pass (multi-pass: another eye's depth, flicker).
3. Build, then A/B on the headset in the same frame: `quest-perf.sh "QuestPerformance.Original <name> true"` /
   `false` with `quest-shot.sh` (the original ships as PeakQuestOriginal/<name>).

Order (by how much of the screen they cover): GD/FoliageGD (+ -Opaque), W/Vine, W/Character, W/Peak_Rock,
W/Peak_GroundTransition, GD/Water-GD, Peak/Grass and GD/GDGrass, W/Peak_Clip, W/Peak_Transparent, W/Peak_Glass, the
particles (SmokeParticle, Particle_*), sky and fog shaders, then the rest. Broken today in VR: DepartureBoard (flight
board), something rippling under the parked plane in the Airport.

Then:
- Level bundles carry their own copies of the game's shaders: done at runtime instead of in the transcoder
  (23.10): QuestPerformance moves every loaded material whose shader has a rewritten namesake to it, on each scene load
  and 3 s later (the names: Resources/PeakQuestRewritten.txt from make-project.sh; looked up at startup, before a bundle
  brings same-named copies). `QuestPerformance.Rewrite false` turns it off. The bundles' own shader copies still load
  (memory); stripping them in the transcoder stays an option.
- Switch PeakVR to single pass instanced on Android: patch 0002 now keeps multi-pass unless
  `/sdcard/Android/data/io.peakvr.quest/files/PeakVR/single-pass` exists (create it with `adb shell "mkdir -p ... &&
  touch ..."`, restart the game; delete it to go back). Check both eyes in every scene, then measure against
  multi-pass. Expected trouble spots: post effects (SC Post Effects read _MainTex and their own buffers: ported as
  TEXTURE2D_X), anything the port could not name (scripts/port_shader.py notes).

Done (not yet seen on the headset): `GD/FoliageGD`, `GD/FoliageGD-Opaque` and `W/Vine` (one include,
`unity-tools/Shaders/PeakQuestFoliage.hlsl`; W/Vine: vines, rope bridges, chains, 418 materials). Also `W/Character`
(players, items, most props): its `_INTERACTABLE_ON` highlight outlines with the depth texture in the original; here
the outline is a rim from the view angle (multi_compile_local, so level bundle materials get it too). `W/Peak_Rock`:
the original computes the game's height fog, gloom and wind fog but outputs them only with `_DebugTopSurface` (a debug
view, off in all materials), so they are left out. `W/Peak_GroundTransition` too. `GD/Water-GD`:
transparent, so its depth and opaque texture reads are the current eye's (URP copies them after the opaque pass, per
eye); it carries the game's whole fog (height fog, gloom, wind fog, deep fog, fog sphere), which here does reach the
output (the fog post effect does not cover transparent surfaces): ported as GameFog(). `GD/GDGrass` and
`W/Peak_Clip` too. `Peak/Grass` is skipped: its renderer (GrassRenderer, compute-built blades drawn with
DrawProceduralIndirect) has a Render() that nothing calls, so the game never draws it. `W/Peak_Transparent` and
`W/Peak_Glass` too; the fog shared by the transparent shaders is `unity-tools/Shaders/PeakQuestFog.hlsl`.
`SmokeParticle`, `Particle_Transparent`, `Particle_Cutout`, `NickParticle`, `BlowParticle`, `GD/Face Cards`, `W/Peak_Rope`, `W/Peak_Mirage`, `GD/FireParticle`, `SmokeParticleSimple`, `FuckassAdditive` too
(SmokeParticle's far fog starts at 50 m). Vulkan input locations equal the DX11 registers only when every input is
used; unused ones are dropped and the rest renumbered (BlowParticle: 3 of 6). Remaining dummies by how many exported materials use them:
`python3 scripts/dummy_shaders.py` (level bundles carry their own materials: 0 does not mean unused). Their keyword enums (_TRIPLANAR1..3_UV/TRIPLANAR/TOPDOWN,
_USESIMPLEMASK_ON) are branches on the material floats of the same name (all 67 exported materials keep them in step),
so no variants are needed, which matters for materials inside level bundles. Rewritten shaders carry a hidden
`_PeakQuest` property: `QuestPerformance.Original <name> false` also moves a level bundle's materials (which use the
bundle's own copy of the shader) to the rewritten one, so foliage can be A/B'd on Level_79 before the transcoder swaps
shaders. Large shaders keep their Vulkan code in further blob segments (shader_spirv.py reads them now).

Fixed on 23.10: the rewritten W/Peak_Standard (and W/Peak_Clip) lit with the sun's colour; the game's program uses its
colour squared over its brightest channel (as every other shader does): the same for a white sun (the Airport A/B), not
for a coloured one.

23.10 night: every other shader the game ships is ported automatically by `scripts/port_shader.py` (123 shaders,
all exported dummies but the unused Peak/Grass): the game's Vulkan programs cross-compiled to HLSL by SPIRV-Cross,
constant buffer members named by byte offset (groups by their Vulkan binding, from the parameter entry), Unity's
matrices through the UNITY_MATRIX_* macros (per eye, per instance), screen textures as TEXTURE2D_X, vertex input
semantics from the DX11 signature (Vulkan locations = the inputs it reads, in register order), the stereo/instancing
plumbing added, render state and tags from the serialized form, material keywords as multi_compile_local blocks.
Only the variant with the fewest non-material keywords is ported (so shadows sample URP's shadow map when the game
compiled only shadowed variants). `scripts/check-shaders.sh <files>` compiles shaders in the project in ~20 s (for the
editor's API; the build compiles them for Vulkan). Hand-written ones stay where they are better (fog dropped where
unused, depth-texture rims replaced, keyword enums as branches). Not checked on the headset at all yet: A/B each with
QuestPerformance.Original. The PeakQuestOriginal copies (146, with all their variants) now weigh on the APK and the
load: drop them for a release build.

The game's post effects (Hidden/SC Post Effects/*, HBAO, the Shader Graph blits) are ported too, but under single
pass instanced their source textures are arrays: only _BlitTexture and the camera textures are treated as such;
check each render feature before switching.

Open on the headset (build `work/build/peak-quest-vr.apk`, development, 23.10 23:16, not installed): the flicker fix
of `W/Peak_Standard` (distant Airport walls jumped in the left eye; the depth-based rim is removed), and foliage on
Level_79's beach A/B: `quest-perf.sh "QuestPerformance.Original GD/FoliageGD false"` / `true` with `quest-shot.sh`
(wind sway, leaf cut-outs, the light through leaves against the sun; the original's depth-based edge highlight is left
out as in W/Peak_Standard).
W/Character: the player's body and items, an item's orange highlight when looked at.
W/Vine: `QuestPerformance.Original W/Vine false` / `true` on the Airport or Level_79 (hanging vines sag in the
middle, sway; rope bridges and chains shake along _JitterDirection). The break-up (_BreakAmount > 0, set by the game
when a vine breaks) follows the game's program, which also pushes the halves and cuts the vine by the layers' colour.

## 2. Performance in VR

Target 72 Hz (13.9 ms for GPU and main thread). Measured in VR 29.10 (docs/headset-checks.md, "VR performance"):
the GPU is fragment bound (97% of shading time on fragments); the number of objects and triangles hardly matters to
it (all rocks off: no change), what covers the screen does. Done: the Airport's mirror camera off (-9 ms there),
Scoutmaster's full-screen pass only while it shows. Fixed foveated rendering garbles the frame on the Quest (even at
level 0) and is left off. Level_79 (desert spawn) ~54 fps, GPU ~18 ms, main thread ~15 ms; Airport 56 fps.

How to measure: `ovrgpuprofiler -r` (realtime counters: fragments vs vertices), `ovrgpuprofiler -t 0.1 -v` (render
stage trace: GPU time per render target; detailed mode `ovrgpuprofiler -e` before the game starts), VrApi's `App=`
in logcat as GPU time, always interleaved A/B (the frame drifts by several ms). Runtime knobs in QuestPerformance:
ShaderOff, Features, CameraOff, CameraTextures, RendererMode, Census, Scale, FarClip, LodBias.

Left:
- GPU: the fog's full-screen pass (Shader Graph FogFeature, ~2 ms), W/Character (~2 ms: hands and body at the eyes),
  decals (~1 ms), the ported shaders' ALU cost (92-139 instructions a fragment: fog and wind computed per pixel);
  render scale 0.8 vs 0.7 against picture quality; 90 Hz (current) vs 72 Hz once a full frame rate is in reach.
- CPU: ~4000 draw calls a frame (2051 visible renderers on Level_79's desert, 1471 of them rocks 100-250 m away):
  smaller far plane for small objects (per-layer cull distances), GPU instancing / static batching of the rocks;
  physics at 50 Hz gave nothing measurable.
## 3. All levels

- All seven bundles transcoded (24.10, ~4.5 min each, work/levels-android, 13.7 GB; the Mac has ~10 GB left).
  All seven are on the headset (24.10; Level_5 from Levels0-31 checked); the other bundles need a level each
  (`MapDebugUI.SetMapNumber`), then the Mac copies can go.
- 36k "Assembly-CSharp" strings left in level MonoBehaviours (Odin bytes or type names): check what they break.
- One missing script on the level's "Map" object.
- KeyNotFoundException 'SteamLobbyHandler' (24.10 read): with the NoSteam tag GameHandler.Awake does not register
  SteamLobbyHandler, but NetworkConnector.Start (as master: offline the Quest is the dummy room's master),
  DefaultConnectionState (LeaveLobby on the way back to the menu), PauseMenuMainPage and AirportInviteFriendsKiosk
  still ask for it. In Start it throws before IsInitialized = true. Check on the headset what breaks (back to the
  main menu, the pause menu), then either register a stub (its constructor creates Steam callbacks; replace
  SetLobbyData/LeaveLobby/InSteamLobby/Update with no-ops) or replace the call sites.
- The far plane on the mountain itself (views down a slope beyond 250 m end in sky).

## 4. Multiplayer with friends on PC

- Live test: the user hosts on PC (CrossOver), the Quest joins by room code (platform family Windows, AppVersion
  3.0). Blocked first by the login: 24.10 the name server answered "Authentication type 'None' not supported"
  (OperationResponse 230), so the anonymous login the port planned on is refused; the PC game logs in with Steam.
- Photon Voice: libopus_egpv.so is in the APK; microphone permission, WebRtcAudioDsp off, voice both ways.
- PeakVR's networking (VRNetworking: other players see the VR player's hands/head).

## 5. Polish and release

- Main menu / settings (24.10): PEAKLib.UI's five MonoDetour menu hooks are now Harmony patches in PeakVR
  (patches/peakvr/0004), baked like the others, each calling PEAKLib.UI's hook method by reflection (PEAKLib.UI kept
  whole by link.xml). Check on the headset: a "VR SETTINGS" button in Settings (main menu and pause menu), the pages
  work; logcat "[PeakVR] PEAKLib.UI hook" warnings if a hook throws.
- Release build: `scripts/make-project.sh --no-originals` (leaves out the PeakQuestOriginal A/B copies) then
  `scripts/build-apk.sh <name> --version-code N` (no -developmentBuild). Not built yet.
- README (24.10, draft: status "in development", no builder yet) and LICENSE (GPL-3.0, PeakVR's) are in the
  repository. Still to do: a builder for players (the REPO port's Windows builder as the model), GitHub repository,
  and fill in "What works" once the headset checks are done.
