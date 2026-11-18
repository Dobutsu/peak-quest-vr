# Views: the PC game as the reference for the port

Stage A of the [roadmap](roadmap.md). The same script of fixed views runs in the PC game and on the Quest. The two sets
of frames are then compared automatically, so "does the port look like the PC game" gets a number per view.

## Pieces

| Piece | Where | What it does |
|---|---|---|
| `unity-tools/Runtime/PeakViews.cs` | both platforms | Runs a view script: menu → Airport → level → segment, fixed time of day, shots at absolute poses, frame-time benches |
| `tools/PeakViews.Pc` | PC (BepInEx, CrossOver) | Plugin that compiles `PeakViews.cs` for the PC game. Waits for `<game>/peak-views/request.txt` and writes to `peak-views/out` |
| `QuestDiagnostics` | Quest | Polls `files/views-request`, writes `files/views/out` |
| `scripts/peak_views.py` | Mac | Sets up the PC copy, runs scripts on both sides, turns `around` into poses, compares runs |
| `scripts/views/*.txt` | repo | View scripts |

Everything the runs produce lands in `work/views/` (the pictures are the game's, they stay out of git).

## Script commands

```
solo                        main menu -> Play Solo, waits for the Airport and the local character
host                        main menu -> online play as the host (from sp34: Steam through the stand-in):
                            waits for Photon's master, creates the Steam lobby, the Airport in a Photon room
level <n>                   from the Airport: the level with that number (MapDebugUI.SetMapNumber + the kiosk)
segment <name>              MapHandler.JumpToSegment (Beach, Tropics, Alpine, Caldera, TheKiln, Peak)
time <hours>                time of day, held there from now on (DayNightManager)
call <Type.Method> [args]   a static method of the game (e.g. CharacterAfflictions.AddCold)
wait <seconds>
around <name> [n] [pitch]   n shots at eye height above the ground under the local character
pose <name> x y z yaw pitch one shot at an absolute pose
warp x y z                  moves the local character (Character.WarpPlayer, no RPC)
warpto <name> <Type> [i] [m]
                            next to the i-th active object of a game type, nearest first (e.g. Peak.ScoutStatue),
                            m metres in front of it (3) and 1 m up, then the shot <name> from the eyes looking at it
                            (bench ... @<name> pins the view there); run.txt lists all of them with positions
bench <name> [s] [@shot]    frame times -> <name>.bench.txt; with @shot the player's view is pinned to that shot's
                            pose for the bench (the rig is moved each frame before rendering), so the headset's own
                            pose does not change the number
set <Type.Member> <value>   a static field or property of the game
call PeakQuest.QuestPerformance.GlobalFloat _PeakQuestFoliageDebug 1
                            the foliage's leaves as a flat colour (the cut-out only, no layers, light or fog); bits:
                            2 the leaves' and vines' vertices without wind or squish, 4 the leaf UVs not swayed by
                            the wind (no light volume or noise per pixel); 0 back
call PeakQuest.QuestPerformance.ResidentDrawer off|on|occlusion
                            the GPU Resident Drawer (as the PC game draws), occlusion: plus GPU occlusion culling;
                            SmallMesh <percent> its small mesh culling (the game's 0.5)
call PeakQuest.QuestPerformance.DetailCull 0.04
                            foliage hidden by its size on screen (radius below 0.04 x distance); DetailCap 3 keeps
                            everything of 3 m radius or more (tree crowns), DetailShader W/Vine (or -W/Vine) adds a
                            shader to the foliage it handles; DetailCull 0 shows it all again; FoliageFar 250 hides
                            the foliage beyond 250 m (with FarClip 1500: the PC's distance for the rest)
call PeakQuest.QuestPerformance.Foveation 1
                            fixed foveation's level (PeakVR's "Foveated Rendering", 1 on the Quest; 0 off, 0.5 medium);
                            Scale 0.8 the render scale (1 by default: below it the coarse shading reaches the centre).
                            Shots render without XR, so only quest-eyes.sh shows foveation
call PeakQuest.QuestPerformance.GlowThinning 1
                            the big additive glows (FuckassAdditive particles of 3 m or more, the amulet statues')
                            as the game has them; 4 (the default) draws a quarter of them, each 4x brighter
call PeakQuest.QuestPerformance.Frame auto|ontile|built|manual
                            the frame (from sp30, default auto): on tile with MSAA 4 (no copies, decals or
                            full-screen passes, QuestTransparents), as built while the binoculars, Scary, edge
                            detection or the haze read the colour; manual leaves OnTile, CameraTextures and
                            QuestTransparents.On to the script, as every script before sp30 assumes
call PeakQuest.QuestPerformance.OnTile True
                            URP's on-tile post processing (grading, tonemapping, vignette) in place of the renderer's
                            own; not together with the game's full-screen passes (Features FullScreenPass False)
call PeakQuest.QuestPerformance.HazeOn True
                            the game's heat haze (FogFeature full-screen pass; off by default since sp19)
call PeakQuest.QuestPerformance.Msaa 4
                            MSAA samples on the pipeline asset (1 by default), allowed on every camera
call PeakQuest.QuestRefreshRate.Request 90
                            the display's refresh rate (72 by default, asked for at session start; 72/80/90/120);
                            QuestRefreshRate.Log writes the current one
call PeakQuest.QuestPerformance.FeatureInput Fog Depth
                            what the full-screen passes whose feature or material name holds "Fog" ask URP for
                            (None, Depth, Normal, Color, Motion joined by +, or -1 for all, the game's fog);
                            DecalTechnique DBuffer|ScreenSpace|Automatic the decals' technique (DBuffer and normals
                            make URP draw the depth prepass; the build has Depth and ScreenSpace, UrpSetup.cs)
occlusion on|off|main       occlusion culling of the shot camera (main: as the main camera has it)
render <name>               the frame's recipe -> render-<name>.txt: pipeline asset, main camera, every renderer's
                            features (on/off, pass material and inputs, decal technique), the Volume stack with every
                            parameter
probe <shader> [n]          the n nearest renderers drawing that shader -> probe-<shader>.txt: enabled, visible,
                            forceRenderingOff, layer, LOD, bounds, mesh, materials and queues
scene <name>                everything the frame draws at the last shot's pose -> scene-<name>.txt: the render
                            counters, the cameras that really render (10 frames), sky and fog, lights, scripted
                            drawing (SimpleDrawMesh pools, GrassRenderer, Terrain) and the renderers drawn last
                            frame by share of the view (isVisible is loose: it keeps far LODs too). The census
                            misses scripted draws such as Graphics.DrawMeshInstanced: compare its triangles with
                            the counters'
scan <name> x z dx dz y0 y1 step
                            horizontal rays from (x, z) along (dx, dz) at heights y0..y1: the object hit and its
                            material (all of them when the mesh is not readable) -> scan-<name>.txt
cpu <name> [s] [all]        the main thread (all: summed over every thread) by profiler marker over s seconds (4) -> cpu-<name>.txt: every time
                            marker on the main thread, mean ms and calls a frame (nested markers overlap; recording
                            them costs ~2 ms itself; the view is the headset's own)
call PeakQuest.QuestPerformance.LayerOff <n|name> true|false
                            the main camera stops drawing a layer (bisect: scripted draws go out on layer 0 too)
call PeakQuest.QuestPerformance.FlowersFar 25
                            the volcano's wildflowers (QuestFlowers) within that many metres; 0 none, -1 the
                            game's own SimpleDrawMesh (all ~5000 every frame)
call PeakQuest.QuestPhotobooth.Take
                            the local character into the Airport's photo booth and the booth started; ~17 s later
                            the strip shows as a card in the room and is saved to Pictures/PEAK and files/photos
set UnityEngine.QualitySettings.globalTextureMipmapLimit 0
                            texture quality (0 Native as the PC, 1 High, 2 Medium, 3 Low); benches write the memory
                            (unity, reserved, textures) with the limit
component <Type> on|off     every loaded Behaviour of that type enabled or disabled: what a script costs each
                            frame, by taking it away (e.g. component SteamMenu off)
churn <text|*> [max] [toggle|clone]
                            up to max mesh renderers behind the last shot's camera switched off and on in turns
                            every frame, or a copy of each made one frame and destroyed the next: the GPU Resident
                            Drawer's instance list changing every frame; "churn -" stops
call PeakQuest.QuestSpaceWarp.Set True
                            Application SpaceWarp (the game at 36 frames a second; VrApi then shows FPS=36/72 and
                            VSnc=2); Passes False takes every object out of the motion vector pass, Far 30 keeps
                            those within 30 m; Log writes its state and the tracking space
call PeakQuest.QuestPerformance.DrawerExclude *
                            mesh renderers (all, or those whose path holds the text) out of the GPU Resident
                            Drawer, the drawer itself left on; DrawerInclude puts them back
quit                        closes the game when the script is done
```

`cpu` also writes the slow frames: those whose main thread work (the player loop without its wait for the XR frame)
is above 1.5 times the median, and the markers that are longer in them than in the other frames; `cpu-<name>.frames.tsv`
has every frame's top 160 markers for a look at periods and lags (FrameTimingManager's counters such as "CPU Main
Thread Frame Time" tell of a frame several frames back: do not line them up with markers).

Each shot is `<name>.png` (1024², vertical FOV 90°) plus `<name>.txt` (pose, platform, scenes, time of day, the main
camera's settings, where the shot camera really was) and `<name>.census.txt`: the enabled renderers whose bounds
touch the shot's frustum out to 2000 m (the same on both platforms), counted by shader, with a few of their
materials. Renderers of an LODGroup count only in the LOD the view picks at the current lodBias; the header gives
those hidden by LOD, the groups culled whole and the renderers beyond the camera's own far plane. `run.txt` logs the
run. `<name>.foliage.tsv` lists every foliage renderer (leaves, grass, vines) in that frustum with its radius,
distance and vertices: `peak_views.py foliage <run>` works out from it how much a DetailCull rule keeps.

## Workflow

```sh
python3 scripts/peak_views.py setup-pc                             # once: C:\PEAK-mirror in the CrossOver bottle
python3 scripts/peak_views.py pc scripts/views/smoke.txt --launch --quit --name pc-smoke
python3 scripts/peak_views.py poses scripts/views/smoke.txt work/views/pc-smoke > work/views/smoke-poses.txt
# the game running on the headset, awake (quest-test.sh, prox_close):
python3 scripts/peak_views.py quest work/views/smoke-poses.txt --name quest-smoke
python3 scripts/peak_views.py compare pc-smoke quest-smoke         # -> work/views/report-pc-smoke-quest-smoke/index.html
python3 scripts/peak_views.py stereo quest-smoke                   # shaders each view draws without single pass variants
```

A/B of a setting in one headset run: `ab` repeats every block of shots and benches between two sets of commands
(usually `call PeakQuest.QuestPerformance.<knob>`), `split` takes the run apart into two folders with the same view
names:

```sh
python3 scripts/peak_views.py ab work/views/biomes-poses.txt --suffix pcset \
    --on "call PeakQuest.QuestPerformance.LodBias 0.85; call PeakQuest.QuestPerformance.FarClip 1500" \
    --off "call PeakQuest.QuestPerformance.LodBias 0.4; call PeakQuest.QuestPerformance.FarClip 250" > work/views/biomes-ab.txt
python3 scripts/peak_views.py quest work/views/biomes-ab.txt --name quest-ab
python3 scripts/peak_views.py split quest-ab pcset                # -> quest-ab-base, quest-ab-pcset
```

The PC side needs Steam logged in inside the bottle. The PC game is vanilla (no PeakVR): it is the look the port aims
for. On the Quest the run also keeps the game's logcat (`logcat.txt`, tags Unity and VrApi). VrApi's once-a-second
line is averaged over each `bench` window (FPS, `App=` GPU time, CPU&GPU, utilisation, the headset's temperature)
into `bench.tsv`.

## Metrics (`compare`)

Per view, both images at 1024²:

- **score**: mean absolute RGB difference after a 2×2 box filter (0 = identical, 255 = opposite).
- **bad%**: share of pixels whose difference is above 32.
- **worst cell**: the worst 4×4 grid cell, to catch one wrong object in an otherwise good view.
- **shift r/g/b**: mean signed colour difference (Quest − PC), for tint and exposure.
- **sharpness**: the Quest's mean luminance gradient over the PC's (below 1 = blurrier).

- **census**: shaders the PC view draws that the Quest view lacks (or has on less than half as many renderers), and
  shaders only the Quest draws. A missing shader means missing objects (export, QuestPerformance); a shader present
  on both with a different picture points at the shader itself. `compare` also tallies the missing shaders over all
  views: a shader missing everywhere is one cause, not many.

The report shows PC | Quest | difference heatmap per view, plus the census gaps.

## Pitfalls found

- **PeakVR's matrices.** `VRStereoCulling` gives the Quest main camera an explicit eye projection and a culling matrix
  built from the head. `Camera.CopyFrom` copies them. The shot camera resets all matrices after copying, otherwise the
  Quest shot uses the eye's projection and culls everything the player is not looking at.
- **Render scale.** URP applies the pipeline's render scale to a camera that renders into a texture too. On the
  Quest (renderScale 0.8, XR on) the shot came out as the lower left 80% of the view stretched over the whole image:
  everything 1.25× larger and shifted, more sand in every beach view (it made the Quest look brighter than it is).
  The shot renders at scale 1 into a texture renderScale × 1024 wide and stretches it to 1024, so the Quest frames
  have the eye's pixel count and the PC's framing. Runs before 2026-11-01 15:00 have the crop. The scale stays at 1
  over a series of shots and goes back to the game's before any other command (benches measure the game's scale):
  with XR on, every change of it reallocates the eye textures, and switching it around each shot render did that 844
  times in one run until the game died.
- **TAA.** A single render of a new view shows only TAA's ghosts: the shot uses SMAA where the game uses TAA.
- **Pitch.** Positive pitch looks down (Unity's x rotation).
- **Segments.** `MapHandler.JumpToSegment` back to the Beach throws, so a script does everything on the beach (all
  times of day) before it moves on.
- **Waking up.** The scouts start a level lying on the beach, with blur and vignette for a few seconds: wait 15 s
  after `level` before the first shot.
- **Full screen in CrossOver hangs.** At 5120×2880 the game froze at the first level once its window was covered:
  one core busy, no frames, nothing in the log (D3DMetal waiting for a drawable, it seems). `pc` starts it windowed
  at 1280×720; the shots are 1024² render textures either way.
- **BepInEx in CrossOver** needs the `winhttp=native,builtin` override for `PEAK.exe` (`setup-pc` adds it).
- **PeakVR's own settings.** Its VR Settings menu writes `com.andrey04o.PeakVR.cfg` on the headset, and the values
  change the picture: `Foliage Draw Distance` sets `forceRenderingOff` on every Foliage/Grass renderer beyond it.
  2026-11-01 the headset's file had 1.45 m (every leaf of Level_79 gone) and `Foveated Rendering = 1`; both went back
  to their defaults (0 and off, the old file in `work/diag/config/`). `quest` keeps the file of each run
  (`peakvr.cfg`). Change it with `scripts/quest-peakvr-config.sh`, never with `adb push`: a pushed file belongs to
  `shell`, the game cannot save it, BepInEx throws while PeakVR binds its settings and PeakVR runs without a config
  (the in-game rig half built, NullReferenceExceptions every frame: the runs of 2026-11-01 13:50-14:40 had that).
  Their benches are wrong too: the head rig no longer followed the player, the frames were culled for a stale view
  and came out at half the GPU time of a working rig.
- **Refresh rate.** One benchmark ran at 90 Hz (VrApi `FPS=x/90`). `quest-test.sh` sets
  `debug.oculus.refreshRate 72` before the launch, and `bench.tsv` has the rate (`hz`).
- **Single pass or multi-pass.** The port runs single pass ([roadmap](roadmap.md)). Builds from 2026-11-01 18:00 start
  in it unless `files/PeakVR/multi-pass` exists (older ones needed `files/PeakVR/single-pass`); the first start of a new
  APK clears that folder, and nothing in the game's log names the mode. The game's OpenXR swapchain does:
  `OpenXR_GPUMemTrace: Swapchain creation ... array size: 2` from the game's process in single pass, two swapchains of
  `array size: 1` in multi-pass. `quest-report.sh` sets the files, checks the swapchain, starts again if needed and adds
  the mode to `run.txt`. The benches before 2026-11-01 17:30 are multi-pass. VrApi's `App=` GPU time is the same in
  both; the draw calls (PeakVR's `VRFrameTiming`) halve in single pass. A shader without stereo variants draws the right
  eye with the left eye's matrices (its objects stand elsewhere in that eye): `build-apk.sh` writes `<apk>.stereo.tsv`
  (`scripts/apk_stereo.py`), `peak_views.py stereo <run>` lists per view the shaders drawn without them.
- **Small things at the camera.** The local character's hands, body and held item sit around the head. Renderers
  smaller than 2 m within 1.5 m of the camera are hidden for the shot, on both platforms.
