# Roadmap v2: a Quest-native port

> **Starting a new session? Read `docs/handoff-2026-11-09.md`, then `docs/next-session.md`:** where the work stands, the next steps in order, how
> to build and test, and the traps.

Written 2026-11-01. The first roadmap (`docs/roadmap-v1.md`, 22.10–30.10) got PEAK 3.0 with PeakVR running in VR on
the Quest 3 from the main menu to the levels. The result is not good enough. The picture is blurry and aliased, it
does not look like the PC game, there are bugs, and there is no multiplayer. This roadmap starts over from what that
work showed.

Goal: on the headset, the game looks and plays as close as possible to the PC game with PeakVR. Code, models and
shaders may be rewritten, and things may be given up where that makes sense. Playing with friends on their vanilla PC
copies stays a hard requirement. Target 72 Hz; Application SpaceWarp (AppSW) is a reserve for the heaviest places.
The release is public, with a builder for players (as in the REPO port).

Everything in this roadmap is done in **single pass** (single pass instanced, multiview on the Quest's Vulkan): built,
measured and checked in it. See the principle below; added 2026-11-01.

## Why the quality is poor (diagnosis)

1. **The frame is built like a PC frame.** The game's post processing and render features (the fog's full-screen
   pass, edge detection, Scoutmaster) make URP render into an intermediate texture and copy it to the swapchain.
   On top of that: render scale 0.8 (`QuestPerformance.RenderScale`), MSAA 1, no antialiasing (`UrpSetup.cs`). Hence
   the blur, the jaggies and the shimmering foliage. Fixed foveated rendering garbled the frame on 29.10, which
   matches the documentation: Meta's foveation does not support intermediate render targets (the Lethal Company port
   found the same: FFR only applies to the swapchain image). Corrected 01.11 (C3 status): on today's frame (single
   pass, no depth prepass) FFR works, URP 17.3 foveates its intermediate passes on the Quest.
2. **Frame rate compromises remove what makes PEAK recognisable.** The far plane at 250 m (the mountain is out of
   sight from the beach), lodBias 0.4 (objects pop in), the game's graphics at their lowest (textures Low = mip limit
   3, shadows off).
3. **The shaders are a literal copy of the PC maths.** 23 rewritten by hand and 123 ported automatically; most of
   them were never checked on the headset. 92–139 instructions a fragment, and they read the main light only, so
   lanterns and campfires are lost at night. There is no objective measure of "looks like PC": every mismatch (the
   beach sand, Level_87's leaves, the Airport's climbing wall) is hunted down by eye from screenshots.
4. **AssetRipper's export loses data**: DecalProjector and light data come out with defaults, colours as vectors
   (fixed), extra materials. These are found one at a time.
5. **The game does not take its normal path on the Quest** (NoSteam tag, DebugPlatform). Hence the missing
   'SteamLobbyHandler' service, the broken pause menu and quit to menu, and Photon's "Authentication type 'None' not
   supported": there is no multiplayer at all.
6. **Process.** Dozens of changes marked "not checked on the headset", single measurements, guesses from
   screenshots, no regression check for the picture or the frame time.

## Principles

- **The game's code stays as it is**: the original DLLs through IL2CPP plus PeakVR baked in. That is what keeps the
  port compatible with vanilla PCs over the network. Only the service layer (Steam), the renderer and the PeakVR
  patches change.
- **Match the PC picture, not the PC pipeline.** The frame is built like a native Quest game: straight into the
  swapchain, multiview, MSAA 4x, FFR, no intermediate textures. Fog, colour grading and status effects move into the
  material shaders. This is how professional Quest ports work (Creed, Dead and Buried, Moss, Call of the Sea: mobile
  shaders, fewer draw calls, heavy assets remade), and what Unity 6.3's and Meta's guides for standalone XR ask for.
- **Single pass everywhere.** Single pass instanced is the only mode the port is built, measured and checked in,
  from stage A on. Every shader, render feature, effect and piece of UI must work in it, in both eyes, and work
  checked in multi-pass only does not count. Multi-pass stays as a switch for bisecting and A/B, not as a mode to
  ship. Measured 2026-11-01 on the beach (the same pinned benches): single pass halves the draw calls (10.3k → 5.1k a
  frame) and cuts the CPU&GPU time from 62.7 to 51.2 ms, but the GPU time stays where it was (32.4 → 32.6 ms):
  the Quest's GPU still does the vertex work once per eye. So single pass is the CPU's lever; the GPU's levers are
  geometry and pixels. Commit 756c35b went back to multi-pass because the menu text sits out of place in the right
  eye; that bug is now the first job of stage C, not a reason to stay in multi-pass.
- **Everything is measured.** Reference frames from the PC are compared automatically against the Quest at fixed
  poses, plus a frame time benchmark at the same poses. A change without a passing report is not done.
- **Frame budget**: 13.9 ms for the GPU and for the main thread (72 Hz). AppSW is the last lever, not the first.
- **What we give up** (not visible in VR, or harmful there): motion blur, depth of field, HBAO, TAA/STP, chromatic
  effects; grass and particle density in the distance; shadow distance and resolution; detail of far LODs; texture
  resolution of small items; effects that sample a copy of the frame (water and glass refraction get simpler).
- **What we keep**: the view of the mountain in the distance (the face of PEAK), readable rock for climbing, colours
  and light through the day, lanterns and campfires at night, weather, the scouts' faces, the UI, the Airport mirror
  (in VR the only way to see yourself: made cheap, not removed).

## What happens to the existing work

| Keep | Rework | Drop |
|---|---|---|
| export.sh / make-project.sh / build-apk.sh, HarmonyBaker, AssemblyRenamer, PeakVR.Bootstrap, PeakVR patches 0001–0006 | `QuestPerformance`: remove the compromises (0.8, 250 m, lodBias 0.4), keep it as the set of measuring knobs | STP/TAA, HBAO, motion blur |
| `transcode_levels.py` (level data without loss) | `UrpSetup`: our own Quest renderer instead of the game's | PeakQuestOriginal copies and the level bundles' shader copies in release builds |
| `shader_spirv.py`, `port_shader.py` as the reference generator for A/B | `PlatformOverrides` (NoSteam, DebugPlatform) → SteamShim and the game's normal path | The game's full-screen passes (moved into the shaders) |
| `QuestDiagnostics`, quest-*.sh, quest-lock, `property_types.py`, the extra-material rule | The game's graphics defaulting to "lowest" → a Quest profile | |

From the REPO port (`/Volumes/Time Machine/REPO VR`): SteamShim, SteamKitBackend and AuthTicketHandler, the QR
login, Il2CppFixes, SteamShimProbe, ShaderGallery.Pc and compare_images.py, the builder.

## Stages

Order: **0 → A → (B ∥ C) → D → E → F → G → H → I**. B and C are independent and can run in parallel sessions (each
in its own `git worktree`: the main tree is shared and stays on main). Every stage ends with a report from the
headset.

### 0. Preparation (half a session)

- Unity 6000.3.15f1 starts from the external disk (`/Volumes/Time Machine/Unity/Hub/Editor/6000.3.15f1`, linked
  from `/Applications/Unity/Hub/Editor/6000.3.15f1`). Check `build-apk.sh --build-only` on the current project.
- This roadmap in the repository; the pending changes (the Airport's climbing wall, `QuestPerformance.cs`) built and
  committed.

### A. Measuring: PC reference, Quest report, benchmark (1–2 sessions)

- **A1. Reference frames on PC.** A BepInEx plugin for PEAK in CrossOver (modelled on
  `REPO VR/tools/ShaderGallery.Pc`). It loads a level by number, fixes the time of day and the weather (find how in
  `work/decompiled`), hides the HUD, puts the camera at a list of poses with a fixed FOV and saves the frames. Poses:
  main menu; Airport (floor, mirror, climbing wall); 3–4 per biome (Beach, Tropics/Roots, Alpine/Mesa, Caldera,
  Kiln, Peak); night at a campfire; a storm. Plus a prefab gallery (items, characters) under fixed light. Output:
  `work/reference/pc/<view>.png`.
- **A2. The same poses on the Quest.** `QuestDiagnostics.Views <file>`: the main camera's frame into a RenderTexture
  with the same FOV, plus both eyes through `quest-eyes.sh`. At each pose: GPU time (VrApi `App=`) and main/render
  thread (FrameTimingManager), interleaved A/B.
- **A3. Comparison.** `scripts/compare_views.py` (from REPO's `compare_images.py`): ΔE in Lab by region, SSIM, edge
  sharpness; an HTML report "PC | Quest | difference" with thresholds per pose.
- **A4. Benchmark.** `work/bench/<build>.csv`; the report shows the difference to the previous build.
- **A5. Gameplay smoke test without a wearer.** Main menu → Airport → kiosk → level → walk and climb for a few
  seconds → pause → quit to the main menu → a level again. Through `quest-diag.sh invoke` with `prox_close`; logcat is
  checked for exceptions.
- Done when one command (`scripts/quest-report.sh <apk>`) gives "picture against PC + frame times + smoke test"
  without anyone in the headset.
- **Status 2026-11-01.** A1–A4 work end to end with one shared runner, see [views.md](views.md): `PeakViews.cs` in a
  BepInEx plugin on the PC and in `QuestDiagnostics` on the headset, `scripts/peak_views.py` for both runs, A/B runs
  and the comparison; 68 reference views (Airport, every biome of Level_79, the beach at dusk and at night) with a
  census of what each view draws; benches pinned to a shot's pose, with VrApi's GPU time. `quest-report.sh` is the
  one command; the A5 gameplay smoke test is not written yet. What the measurements found so far:
  - The Quest shots were cropped (URP's render scale on a camera rendering into a texture with XR on): the "Quest is
    brighter" result was mostly more sand in every view. Fixed in the runner.
  - Shadows (off on the Quest, 150 m on the PC) are the next part of the tone: with them the beach is within +3 of the
    PC's mean colour (+10 without). Indoors (the Airport by the lifts) the Quest is too dark with shadows: the
    rewritten shaders read the main light only (stage D).
  - Missing on the Quest: leaves (PeakVR's own Foliage Draw Distance was set to 1.45 m on the headset), rocks and far
    things (lodBias 0.4 and the 250 m far plane: back with 0.85/1500 m, +0.1 to +3.8 ms GPU), the plane's smoke column
    (the rewritten SmokeParticle's alpha comes out 0; the build uses the game's own program for it until stage D),
    the Caldera cactus (open).
  - Cost (72 Hz, the 2026-11-01 Quest settings): the beach with its leaves takes 34–36 ms of GPU (26 fps), without
    them (PeakVR's foliage distance at 1.45 m) 16 ms: the leaves are about half of the frame. Tropics runs at 2 fps,
    and with 150 m shadows on top the headset hung until the system killed the game. Shadows cost +15 ms on the
    beach. The afternoon's lower numbers (18 ms with leaves) came from runs where PeakVR had no settings and its head
    rig stopped following the player: the culling was a stale view's, those benches do not count.
  - Harness pitfalls fixed on the way: PeakVR's settings file pushed by adb could not be saved by the game (PeakVR then
    ran without settings, its rig half built), a launch straight out of sleep without a focused XR session, the
    display at 90 Hz in one run. All in views.md.
  - Foliage A/B (PeakVR's foliage distance, pinned benches, GPU ms): beach 32.4 → 30.2 at 60 m, 23.0 at 30 m, 21.0
    at 15 m; Tropics 130.5 (7 fps) → 29.8 at 60 m. A leaf fragment with no layers, light or fog (`cheapleaves`)
    saved nothing (33.3), half the render scale saved 7 ms on the beach and nothing in Tropics. The leaves cost
    geometry, not shading: 2.7 M triangles and 10k draw calls a frame on the beach in multi-pass (stage E4).
  - Single pass against multi-pass (above, under the principles): the same GPU time, half the draw calls, 11 ms
    less CPU&GPU. The runs before 2026-11-01 17:30 were multi-pass; `quest-report.sh` now runs single pass, checks
    the mode in the game's swapchain and writes it to the run's `run.txt`.

### B. Multiplayer and the game's normal path (2–3 sessions)

- **B1. Probe on the Mac (go/no-go).** SteamKit2 QR login → auth ticket for app 3527290 → Photon `AuthType Steam` with
  PEAK's AppId → `ConnectedToMaster` → joining a PC host's room by code. Tools: `tools/PhotonProbe` and REPO's
  SteamShimProbe.
  - **Status 02.11: the Steam half works.** PEAK 3.0 logs into Photon with a Steam session ticket
    (`Portningsbolaget.Photon.SteamPhotonAuthManager`: `AuthType Steam`, the ticket in hex as `ticket`, UserId the
    SteamID; AppVersion `BuildVersion.ToMatchmaking()`, "3.0"). `tools/PhotonProbe` now does the same with SteamKit2
    3.4 (QR login, the session in `work/steam-session.json`, taken over from the REPO port): `photon` reaches
    `ConnectedToMaster` in `eu`; `anon` (AuthType None) is refused with "Authentication type 'None' not supported".
    Still open: joining a PC host's room by its code. That needs a host on another Steam account: one account
    cannot play PEAK in two places, and the room would see the same UserId twice.
- **Status 02.11, B2/B3 working on the headset (sp35):** `tools/SteamShim` builds `com.rlabrecque.steamworks.net`
  (Steamworks.NET's types, the API PEAK uses rewritten over a backend; `tools/SteamRefScan --check` links all 171
  references), with the REPO port's SteamKit2 backend plus hosting: lobby create, lobby data, lobby chat.
  `make-project.sh` puts it in with SteamKit2/protobuf-net as Android plugins and `tools/Il2CppFixes`; the bootstrap's
  `SteamSetup` picks the SteamKit backend when `files/steam-session.json` exists (`scripts/quest-steam-login.sh`).
  PlatformOverrides no longer forces NoSteam, DebugPlatform, DebugPhotonAuthManager or the anonymous Photon login.
  On the headset: Steam logs on in 0.6 s, SteamRuntimeManager initialized, Photon with AuthType Steam, and
  `scripts/views/host.txt` hosts: a Steam lobby, Photon room in eu as master, the voice room. The AchievementManager
  NullReferenceException is gone. Open: a guest from a PC (by code, through the Steam friends list, by invite),
  stats and achievements from the account (LocalStats on the device now), rich presence, a login page in the
  headset, avatars.
- **B2. SteamShim for Steamworks.NET.** Our own `com.rlabrecque.steamworks.net` with the types and members PEAK
  actually calls (~45 calls, listed in `work/steamworks-hits.txt`): SteamAPI, SteamUser (ticket, SteamID),
  SteamFriends (persona, rich presence, invite, avatars), SteamMatchmaking (lobbies, lobby chat), SteamUserStats
  (achievements and stats → badges and cosmetics), SteamUtils, Callback/CallResult. Backend: REPO's SteamKitBackend.
- **B3. NoSteam and DebugPlatform out** of `tools/PeakVR.Standalone/PlatformOverrides.cs`: the game takes the PC path
  (SteamRuntimeManager, SteamLobbyHandler, SteamAuthTicketService). That removes the missing-service exception and
  fixes pause, quit and invites. PlatformFamily = Windows stays. It also stops a NullReferenceException in
  `AchievementManager.GetRunBasedInt` (from `CharacterStats.Update` → `RecordMaxHeight`) whenever the scout gets
  higher: with NoSteam the stats never arrive (`GotStats`), so `runBasedValueData` is never set (2600 of them in one
  report run, 2026-11-01, each one a stack trace in the log on the main thread).
- **B4. Voice**: `libopus_egpv.so`, microphone permission, Unity Microphone, WebRtcAudioDsp off.
  **Done 02.11 (sp35):** voice both ways with a PC friend (the user).
- **B5. Live test** with the user hosting on PC: join through friends, an invite and the room code; voice both ways;
  the Quest as host.
- Done: the Quest in a vanilla PC room, voice works, pause/quit/rejoin without exceptions.

### C. The new Quest frame (2 sessions)

- **C0. Single pass first.** The build defaults to single pass (patch 0002 turned around: multi-pass only with a
  `multi-pass` file, so a new APK no longer starts in multi-pass). The UI shader that puts menu lines out of place in
  the right eye is found and fixed. Both eyes of the main menu, the Airport and Level_79 are checked (`quest-eyes.sh`)
  before anything else in C; every later C step (MSAA, FFR, the fog in the shaders) is built and measured in single
  pass. Status 2026-11-01: done but for the long tail. Single pass is the build's default (patch 0002; a `multi-pass`
  file switches back). The right eye's misplaced text was not a shader of ours: `apk_shaders.py` put the game's PC
  programs (no stereo variants) in place of TMP's package shaders; now it leaves them, and the menu's text is in place
  in both eyes. The level bundles' TMP, URP and particle materials move to the APK's stereo copies at load
  (`QuestPerformance.PackageShaders`); UI/Procedural UI Image (the stamina bar), Peak/Grass and SmokeParticle are ported
  by `port_shader.py` (the hand-written SmokeParticle with its alpha 0 is gone, the plane's smoke is back in both eyes).
  `peak_views.py stereo` checks every view of a run.
- **C1. Our own UniversalRendererData, "QuestRenderer"** (`unity-tools/Editor/UrpSetup.cs`): HDR off, MSAA 4x, render
  scale 1.0 (resolution through `XRSettings.eyeTextureResolutionScale`, try 1.0–1.2), no depth prepass, no depth or
  opaque copies, no post processing, none of the game's render features. Forward or Forward+ chosen by measurement:
  at night additional lights matter (lanterns, campfires, the Kiln's torches).
  Status 2026-11-01: where the frame goes (sp9, single pass, the drawer on; GPU ms, run quest-frame-parts): as built
  against bare (post processing, the full-screen passes, edge detection, decals and the camera's texture copies all
  off): beach 28.3 → 17.3, Tropics 43.6 → 24.5, Alpine 23.4 → 16.2. Each piece alone saves 0–3 ms (post processing
  1–2, the fog's pass 1–3, edge detection, decals and the texture copies within the noise); together they save 7–19
  ms because of URP's **depth prepass**, which draws every opaque twice (the triangles halve without it). Two things
  start it (run quest-prepass): the fog's full-screen pass, which asks for every texture (`requirements` -1, so normals
  too) though its material reads the colour and the depth only, and the decals' DBuffer technique (the PC default),
  which needs the depth-normals prepass. The game draws no projector decals on the Quest anyway: the export left the
  104 DecalProjectors with defaults and the only decal shader is URP's default `Shader Graphs/Decal` (stage D4).
  The fix (sp10, run quest-noprepass, `QuestPerformance.FeatureInput Fog Depth` and `DecalTechnique ScreenSpace`):
  | GPU ms (main thread ms) | as built | fog needs depth | + screen-space decals | + decals off |
  |---|---|---|---|---|
  | Beach | 28.1 / 29.3 (32.0) | 27.4 | **21.1** (24.5) | 20.7 |
  | Tropics | 47.6 / 45.9 (49.4) | 48.8 | **27.1** (33.2) | 29.2 |
  | Alpine | 24.8 / 23.9 (28.5) | 27.7 | **18.7** (21.9) | 22.3 |
  The main thread gains as much as the GPU (the drawer culls and submits the opaques twice with the prepass). The
  picture is the same: each variant differs from the as-built shot no more than the as-built repeat does (clouds,
  wind, smoke). `UrpSetup` now builds it in (the fog needs Depth, decals in screen space; `PEAKQUEST_URP=prepass`
  keeps the game's). Every biome with it (sp11, run quest-sp11-ab; GPU ms, as built and its repeat, main thread):
  | | sp11 as built | the game's prepass back | main thread ms |
  |---|---|---|---|
  | Beach | 25.1 / 18.9 | 27.8 | 28.7 / 22.4 |
  | Tropics | 27.6 / 28.0 | 43.5 | 32.1 / 32.1 |
  | Alpine | 20.9 / 18.1 | 23.5 | 27.0 / 22.5 |
  | Caldera | 23.1 / 22.4 | 26.8 | 29.8 / 28.7 |
  | Kiln | 18.8 / 18.0 | 25.8 | 29.0 / 23.8 |
  | Peak | 5.4 / 6.1 | 6.5 | 17.4 / 22.4 |
  Next in the frame: the camera's opaque copy (~3 ms on the beach without the prepass) is read by the ocean
  (GD/Water-GD), waterfalls, glass, lava and heat haze, so it goes with their rewrite (stage D).
  MSAA on today's frame (sp16, render scale 1 with foveation 1, `QuestPerformance.Msaa`; run quest-msaa, GPU ms,
  1x / 2x / 4x / 1x again): beach 20.9 / 28.4 / 34.4 / 23.7, Tropics 30.2 / 41.5 / 49.5 / 30.7, Alpine 21.2 / 24.5 /
  30.7 / 23.0, Caldera 27.7 / 29.6 / 33.0 / 29.9, Kiln 19.1 / 25.3 / 34.8 / 19.5, Peak 7.1 / 12.3 / 15.1 / 7.7; the
  main thread +1–6 ms. 4x smooths the edges of solid things (the suitcase on the beach,
  work/diag/vr/sp16-beachm{1,4}-eyes.jpg), not alpha-tested leaves and grass (alpha to coverage, D2). On a tiler MSAA
  costs little while the samples stay on the tile; here the multisampled intermediate texture, its depth copy and the
  opaque copy store and resolve them in memory. So MSAA waits for the frame without intermediate texture (C2 and the
  opaque copy above) and is measured again then; the build keeps 1x.
  The frame C2 aims at, measured (sp17, run quest-baremsaa, `scripts/views/bare-msaa.txt`: post processing, the
  full-screen passes, edge detection, decals and the camera's texture copies off; GPU ms, main thread in brackets):
  | | as built 1x / 4x | bare 1x (twice) / 4x / 2x |
  |---|---|---|
  | Beach | 20.8, 23.2 (14.7) / 32.6 | 16.3, 15.9 (11.7) / **17.0** / 16.6 |
  | Tropics | 30.5, 31.2 (19.8) / 50.6 | 26.2, 25.8 (16.3) / 47.5 / 32.7 |
  | Alpine | 21.7, 24.8 (17.9) / 31.0 | 14.7, 20.3 (15.9) / **16.6** / 15.6 |
  | Caldera | 25.4, 27.2 (21.6) / 34.4 | 20.5, 20.9 (17.9) / **17.0** / 16.9 |
  Without the intermediate texture MSAA 4x costs about 1 ms, within the noise, except in Tropics, where 2.7 M
  triangles meet four times the tiles (+21 ms; 2x +7): there it waits for E4's geometry. The bare frame itself is
  4–7 ms lighter on the GPU and ~3 ms on the main thread. Its edges are clean (work/diag/vr/sp17-barem4-eyes.jpg)
  but its colours are not the game's: no grading, no fog, which C2 brings back inside the shaders.
- **C2 status 2026-11-02: the grading needs no shader work.** URP 17.3 has an on-tile post processing feature for
  untethered XR (`OnTilePostProcessFeature`: the colour grading LUT from the game's volumes, tonemapping, vignette,
  grain, read through framebuffer fetch from a memoryless intermediate texture; no bloom). `UrpSetup` adds it (active
  at build time, or URP's stripper drops its shader), `QuestPerformance` switches it off at start
  (`OnTileByDefault`), `QuestPerformance.OnTile` puts it in place of the renderer's own post processing. sp18, run
  quest-ontile (`scripts/views/on-tile.txt`), GPU ms, with the full-screen passes, edge detection, decals and the
  texture copies off: on-tile / the renderer's post processing / none / on-tile with MSAA 4x: beach 17.1 / 17.1 /
  15.7 / 19.5, Tropics 28.2 / 32.1 / 27.3 / 50.9, Alpine 14.5 / 16.9 / 16.8 / 16.9, Caldera 16.9 / 22.0 / 20.6 /
  18.1 (as built: 20.4, 37.0, 23.4, 25.2). Its picture matches the as-built grading in both eyes, vignette included
  (work/diag/vr/sp18-built-eyes.jpg against sp18-ontilem4-eyes.jpg). It cannot run with the game's full-screen passes:
  they read the colour as a texture, and URP throws ("TextureUVOrigin TopLeft is not compatible with existing input
  attachment ... BottomLeft"), the frame is lost.
  What the game's full-screen work really is (its renderer asset and materials): there is no screen fog. "Screen
  space fog" is off on the PC too; `Shader Graphs/FogFeature` is a **heat haze**, the frame re-read at an offset of
  noise along the view direction (`_Noise_Distort_Amount` 0.01 of the screen, from 1 to 20 m), always on;
  `M_VFX_Scary` is the Scoutmaster's screen effect, `_Strength` 0 unless he is near (`Scoutmaster.cs`); edge
  detection draws with opacity 0 except in the CityPost profile (title, Airport, WilIsland scenes). PEAK's fog is
  geometry (FogWall, GD/FogSurface, GD/SphereFog, FogPlanePeak, StormFog, VoidFogWall) that measures its thickness
  against the **depth texture**. And on-tile breaks with any camera texture copy, depth or opaque (run quest-ontex,
  `scripts/views/on-tile-textures.txt`: the frame is lost, "_CameraDepthAttachment with uv origin BottomLeft does
  not match"): a texture URP reads back gets the other UV origin, and the native pass cannot hold both. 15 shaders
  read the opaque copy (water, glass, waterfalls, lava haze, status post effects), 50 the depth (the fog volumes,
  soft particles, lava, W/Peak_Standard's edge highlight, decals). The game's full-screen passes, edge detection and
  decals off with the copies kept and the renderer's own post processing saves 0–3 ms (beach 23.3, 20.9 → 21.9,
  Tropics 34.8, 32.7 → 32.7, Alpine 21.9, 24.4 → 18.6, Caldera 27.2, 25.5 → 26.3). So the frame C2 aims at
  (on-tile, MSAA 4x, 4–7 ms lighter) needs every shader that reads the copies rewritten without them (stage D: fog
  volumes with their thickness from their own geometry, soft particles without the depth fade, water and glass
  without refraction), or a depth prepass in place of the copy (the cost C1 removed). Until then the haze can go
  (a frame copy moving across the view, the principles' sacrifice) and Scary and edge detection switch on only when
  the game raises them.
  Done in sp19 (`QuestPerformance.FullScreenOnlyWhenSeen`): the heat haze off by default (`HazeOn True` brings it
  back), Scary while its `_Strength` is above 0, edge detection while the blended volumes give it an opacity. Run
  quest-haze (`scripts/views/haze.txt`), GPU ms without / with the haze / without again: Airport 15.5 / 18.0, beach
  20.0 / 21.8 / 20.6, Tropics 30.8 / 33.3 / 32.1, Caldera 25.8 / 28.4 / 25.3, Kiln 17.8 / 21.4 / 18.4 (Alpine
  unreadable: the display went to 90 Hz). So the haze costs 1.4–3.3 ms of GPU and 0.6–1.6 ms of the main thread.
  The Airport's edges look as in sp4 (work/views/quest-haze/airport-000.png against quest-sp4-biomes); on the PC
  they are barely visible at that pose either.
  What the frame loses without the copies: run quest-copies (`scripts/views/copies.txt`, every reference pose
  twice, the second without the depth and opaque copies, decals and edge detection; sp19, no on-tile). Pictures: the
  sea's white foam goes (GD/Water-GD draws it from the water's depth over the ground, the depth copy), smoke and fire
  lose their soft edges, the Airport its outlines; the rest of the differences are fire, smoke and clouds moving
  between the shots. GPU ms with / without: beach 19.7 / 17.1, beach at night 19.3 / 15.9, Tropics 31.4 / 28.8,
  Alpine 17.4 / 16.1, Caldera 24.9 / 22.6, Kiln 18.7 / 16.3, Peak 5.7 / 4.1; main thread 0.5–1.3 ms less. So the
  copies cost 1.3–3.4 ms even without on-tile, and what reads them is mostly depth at the pixel being drawn: Unity
  6.5+ reads that on tile (depth as an input attachment, `FetchSceneDepth`); `QuestDepthFetch` probes whether
  6000.3 can (its engine reports `SystemInfo.supportsDepthFetchInRenderPass`).
  sp20, run quest-fetch (`scripts/views/depth-fetch.txt`): 6000.3 can, with a catch. The engine reports
  `supportsDepthFetchInRenderPass` True; RenderGraph's validity checks refuse a depth texture as an input attachment
  (off: `QuestDepthFetch.ValidityChecks`), its compiler does not. A pass that merges into the open native render pass
  finds the depth already attached and reads it as an input: the shots draw the tint right (sky full, the sand near
  the camera clear). A pass that opens a native render pass of its own lists the depth twice, the second time as a
  colour attachment, and the engine refuses it ("RenderPass: Format D24 UNorm S8 UInt is not supported for attachment
  2. Depth formats are only supported for the depth attachment", then "Shader requires 1 input attachments, but the
  subpass only has 0"): in the headset nothing was drawn, the frame cost 6 ms more, and without on-tile the eyes
  showed smeared rows. The headset's pass did not merge, the shot camera's did. The cause (sp21, sp22): its foveation.
  A pass merges only with the same foveated rasterization as the open native render pass, and the block that set it
  as URP's DrawObjectsPass does was under `#if ENABLE_XR_MODULE`, which URP defines for its own assemblies only: in
  ours it was compiled out. Set (and `Foveate 0` breaking it again on purpose), sp22, run quest-fetch3: the tint is
  right in both eyes, with MSAA 4x too (work/diag/vr/sp22-fovurp-eyes.jpg, sp22-m4-eyes.jpg), no errors, and the
  full-screen pass reading the depth on tile costs nothing measurable (on-tile frame 17.8 ms, with it 17.7) and
  2.3 ms with MSAA 4x (18.3 → 20.6, a per-sample input). MSAA 4x itself costs the on-tile frame 0.4 ms there.
  So the game's transparent depth readers can stay as they are, reading on tile: `QuestTransparents` draws URP's
  transparents itself (URP's own pass gets an empty layer mask) with the depth as an input attachment and
  PEAKQUEST_DEPTH_FETCH(_MS) on, depth writes off; the 36 transparent shaders that read the depth copy read it
  through `PeakQuestSceneDepth.hlsl` in their forward pass (the copy without the keyword).
  sp23, run quest-transp (`scripts/views/transparents.txt`), the on-tile frame with `QuestTransparents`: no render
  errors; the sea's foam is back (work/views/quest-transp/beach-180*.png: as built / on-tile / on-tile with it) and
  right in both eyes, with MSAA 4x too (work/diag/vr/sp23-fetch-eyes.jpg, sp23-fetchm4-eyes.jpg); smoke and the
  Caldera's fire look as built. GPU ms at beach-180 (the sea): as built 11.0, on-tile 7.0, with the pass 7.3; with
  MSAA 4x 9.0 / 9.2. Left before on-tile can be the default: the 14 shaders reading the opaque copy (refraction of
  water, glass and waterfalls, lava haze, status effects: without a copy they need a stand-in, e.g. blending for
  refraction and nothing for haze), the 6 opaque auto-ported shaders with a depth outline (Dither, Ice,
  Petrified_Rock, WavingFabric, glass_liquid, StarCloak: read last frame's depth during the opaques; drop it as in
  W_Peak_Standard), and the full-screen passes the game switches on itself (`EyeBlinkController` on waking on the
  beach, `ItemRenderFeatureManager` for items such as binoculars, Scary): the ones that do not read the colour can
  draw without fetching it, the others need the frame to fall back from on-tile while they are on. The wake-up eye
  blink is not wanted in VR at all (user, 02.11): it stays off and gets no stand-in.
- **C2. Full-screen effects into the shaders.** The FogFeature fog becomes a function in every material shader (a
  shared include built on `unity-tools/Shaders/PeakQuestFog.hlsl`). Colour grading and tonemapping from the game's
  volumes: their parameters as global uniforms, applied at the end of the fragment. Scoutmaster and the status
  effects' screen effects: a quad at the camera or in the shaders (first find in the code which statuses draw through
  render features). Edge detection: decided by the A3 reference, kept only if the picture is clearly different without
  it.
- **C3. Check that the frame goes straight to the swapchain** (Render Graph Viewer in the editor, logs on the
  headset), then turn FFR on through the SRP Foveation API. Check both eyes in the **main menu** too (lesson of 29.10).
  Status 2026-11-01: FFR works on today's frame, intermediate texture and all (sp12, built with
  `PEAKQUEST_XR=foveation`: OpenXR's foveation feature with SRP foveation, `patches/peakvr/0008` against PeakVR's
  second instance of it; the level is PeakVR's "Foveated Rendering", `QuestPerformance.Foveation`). Both eyes clean in
  the menu, on the beach, in Tropics and Alpine at levels 0 and 1 (work/diag/vr/sp12-*-eyes.jpg): the garbage of 29.10
  is gone. That frame had the depth prepass, DBuffer decals and multi-pass; URP 17.3 foveates the intermediate passes
  on mobile XR as long as the render viewport scale is 1 (`ScriptableRenderer.canFoveateIntermediatePasses`).
  GPU ms at render scale 0.8 (run quest-fov), levels 0 / 0.5 / 1: menu 14.6 / – / 10.5, beach 22.6 / 19.4 / 15.6,
  Tropics 31.8 / 30.2 / 27.3 (geometry bound), Alpine 17.5 / 16.6 / 16.1; 0.75 costs the same as 1. The density map is
  made for full-size eye textures: at render scale 0.8 the coarse 2x2–4x2 shading reaches the centre of the view, at
  1.0 it stays in the periphery (run quest-fov2, beach: 0.8 20.9 ms, 1.0 25.1, 1.0 with level 1 20.2, 0.8 with
  level 1 15.2). URP's render scale is the XR display's `scaleOfAllRenderTargets` (as `eyeTextureResolutionScale`),
  and the runtime keeps the density map of the full-size swapchain, so a smaller resolution cannot be had that way.
  Every biome (run quest-fov3, GPU ms):
  | | 0.8 (as before, twice) | 1.0, level 1 | 0.8, level 1 | 1.0 |
  |---|---|---|---|---|
  | Beach | 21.2 / 21.7 | 20.7 | 15.0 | 19.7 |
  | Tropics | 28.9 / 30.0 | 31.2 | 25.9 | 40.2 |
  | Alpine | 19.9 / 16.0 | 23.8 | 14.8 | 18.5 |
  | Caldera | 20.2 / 19.2 | 26.0 | 18.4 | 29.0 |
  | Kiln | 19.0 / 19.4 | 20.3 | 15.6 | 25.5 |
  | Peak | 5.7 / 6.2 | 7.5 | 5.3 | 9.1 |
  The default is now render scale 1.0 with foveation at level 1 (C1's full resolution, the user's first complaint
  being the blur): +1–6 ms over the old 0.8 frame instead of +5–11 without foveation. 0.8 with foveation stays the
  fallback (−3 to −6 ms, coarse in the centre).
  **What garbled the frame on 29.10**: foveation already on while XR starts. sp13 with level 1 in PeakVR's file from
  the start: the menu and the levels garbage again (the frame repeated in bands, work/diag/vr/sp13b-*-eyes.jpg), the
  same build started at 0 and raised to 1 in the menu: clean through the Airport, Level_79 and two segment jumps
  (run quest-fs). PeakVR applies the level when the session and each scene's rig start, so on the Quest it now holds
  0 until the display has run for 5 s (`patches/peakvr/0009`, `VRFoveation.Poll`), and again after XR stops. With it
  every start was clean: sp14 4 of 4, sp15 6 of 6 (work/diag/vr/rep*, r*), including the display switched 72 → 90 →
  72 Hz and the level 0 → 1 while running (f*). A refresh rate change is not a cause: 90 Hz was suspected because the
  GPU time drops by ~5 ms there (menu 14.5–15 ms against 19–21 at 72), which is the rate, not lost work.
- **C5.** CPU/GPU levels through XR_EXT_performance_settings (sustained high), 72 Hz. The game asks for no refresh
  rate: the headset's shell sets 90 Hz itself while a mirror display is up (`OpenXR: set refresh-rate: 90.000000Hz by
  Overlay Client` with a "MirrorRoot" display, e.g. a screen capture) and 72 again after it, so a run's benches mix 72
  and 90 Hz (column `hz`). The port asks for 72 Hz through XR_FB_display_refresh_rate. Status 2026-11-01: done for
  the start (`unity-tools/RuntimeXR/QuestRefreshRate.cs`, an OpenXR feature: 72 Hz at session create and begin; the
  display offers 72/80/90/120), a session that starts with the shell at 90 Hz comes up at 72. The shell's mirror
  display still switches to 90 Hz while running (about 15 s after a launch over adb, and for screen captures), so
  benches keep the `hz` column. `QuestRefreshRate.Request 90` / `Log` for A/B. Performance levels still to do.
- Done: main menu, Airport and Level_79 clean in both eyes in single pass, MSAA and FFR on, no intermediate texture.
  Report A shows the gain in sharpness against the previous build.

### D. Shaders: rewritten again, to the PC picture, single pass from the first line (3–5 sessions)

- **D0. Why again.** The shaders of roadmap v1 (23 by hand, 123 automatic) have the stereo macros (commits e7a5bc2 …
  a960c84, 23.10), but single pass was the default for 11 hours only (e8b74bf to 756c35b, 29.10), so they were checked
  mostly in multi-pass. Report A shows them off the PC in ways not seen by eye: they read the main light only (the
  Airport too dark with shadows), and the rewritten SmokeParticle's alpha comes out 0. The new set starts from the PC
  game's own program for each shader (its decompiled code through `shader_spirv.py` / `port_shader.py`), so the maths
  are the game's, and is written for single pass from the first line: the instance and eye index carried through the
  vertex stage (`UNITY_VERTEX_INPUT_INSTANCE_ID`, `UNITY_VERTEX_OUTPUT_STEREO`,
  `UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX`), screen-space textures as `TEXTURE2D_X`, nothing per eye set from C#. Then
  it is simplified only as far as report A allows: a cut that moves a view out of its thresholds against the PC goes
  back.
- **D1. Pixel coverage by shader** at all A poses (`QuestPerformance.Census` + `ovrgpuprofiler`). Expected top:
  W/Peak_Rock, GD/FoliageGD (+Opaque), W/Peak_Standard, W/Character, GD/GDGrass, W/Vine, GD/Water-GD, the sky,
  W/Peak_GroundTransition, particles.
  Status 2026-11-02: what each class costs, its renderers off one at a time (sp16 defaults: render scale 1, foveation
  1; run quest-d1, `QuestPerformance.ShaderOff`; GPU ms saved, the run's noise ±2 ms, more in Caldera; thousand
  triangles in brackets):
  | | GPU ms | FoliageGD | W/Vine | Water-GD | SmokeParticle | W/Peak_Rock | W/Peak_Standard |
  |---|---|---|---|---|---|---|---|
  | Beach | 22.3 | **4.4** (211) | 0 | **3.6** | 1.1 | −3.4 (the ocean behind) | 0 |
  | Tropics | 32.4 | **9.5** (565) | **3.2** (911) | 1 | 0.5 | 1 (1113) | 0 |
  | Alpine | 20.7 | **4.2** (201) | 0 | 0 | 2.3 | 1 (339) | 0 |
  | Caldera | 29.4 | 1.5 | 2 | **4.8** | **7** | 2.8 (555) | 2.5 |
  | Kiln | 18.8 | 0 | 2.2 (873) | 0 | 0 | **3.5** (663) | 2.1 (400) |
  | Peak | 7.1 | 0 | 0 | 0 | 0 | 0 | 0 |
  Foliage is fragment work, not geometry (Tropics: 565 of 2694 thousand triangles, 9.5 ms): alpha-tested leaves
  without early depth, layer over layer. W/Vine is geometry (900 thousand triangles in 120 renderers in Tropics and
  the Kiln). The ocean costs 3.6–4.8 ms with its opaque copy, the smoke 7 ms of overdraw in Caldera. W/Character,
  GroundTransition and the sky are within the noise; GDGrass draws nothing at these poses. The main thread (14–24 ms)
  barely moves with any of them: the CPU's cost is the game's own work (E3).
  The leaves taken apart (run quest-leaves, `QuestPerformance.GlobalFloat _PeakQuestFoliageDebug`, GPU ms): as built /
  flat cut-out fragment (1) / no vertex wind (2) / both (3) / FoliageGD off: beach 20.2 / 18.8 / 19.4 / 18.6 / 14.4,
  Tropics 33.2 / 29.1 / 34.8 / 29.8 / 22.4, Alpine 21.4 / 19.8 / 20.7 / 19.0 / 17.4. The shading is a third of the
  leaves' cost (1.4–4.1 ms: a cheaper leaf fragment, D2), the wind nothing; the rest (4–7 ms) is the cut-out layers
  themselves, alpha test without early depth (E4: fewer layers and less overdraw; alpha to coverage once MSAA is
  cheap). Before the prepass went the flat fragment saved nothing (C0 note), the prepass hid it.
  The leaf fragment's parts, one at a time (sp17, run quest-leafparts, `scripts/views/leaf-parts.txt`, debug bits
  8–128; GPU ms, as built twice / no layer textures / no light volume / no hue shift / no height bump / no GGX and
  light through / none of them / flat): beach 21.9, 20.5 / 21.2 / 20.1 / 19.8 / 20.6 / 20.9 / 19.3 / 18.5; Tropics
  30.4, 35.2 / 32.8 / 30.8 / 29.5 / 32.8 / 30.0 / 28.1 / 28.9; Alpine 21.3, 21.3 / 21.2 / 21.5 / 20.2 / 21.2 / 20.2
  / 20.9 / 20.6. No part dominates: each is within the run's noise (±2–3 ms in Tropics), the hue shift the most
  consistent (~1 ms); all of them together are worth the flat fragment, 2–5 ms. So a mobile leaf fragment (hue
  shift of the layer colours precomputed, light volume per vertex, one combined texture for the layers) gains a few
  ms at most; the cut-out layers (E4) and the frame (C2) are the larger levers.
- **D2. Hand-written versions of the top 10, from the PC program,** on a shared core, `PeakQuestCore.hlsl`: the sun
  (colour squared over its max, as in the game), LightVolume GI, shadows, **additional lights**, fog (per vertex where
  triangles are small), wind, half precision. Budget about 50 instructions a fragment for the world. Required: SRP
  Batcher compatible (CBUFFER UnityPerMaterial), DOTS instancing (for the GPU Resident Drawer), ShadowCaster/DepthOnly
  passes and **MotionVectors** (needed for AppSW), alpha to coverage for foliage under MSAA. The automatic port stays as
  the reference: A/B through `QuestPerformance.Original`.
- **D3. The long tail** stays on the automatic port, checked in single pass (both eyes) and against the reference. Fixed
  by class (a shared cause), not one by one.
- **D4. Material data audit**: a script compares the exported values with the originals (UnityPy) for every material.
  DecalProjector and UniversalAdditionalLightData fields restored from the originals. Level_87's leaves and the
  Airport's climbing wall are checked here.
- Done: every A pose within its thresholds against PC in single pass, the instruction budget held, no shader
  unchecked in single pass.

### E. The far view and geometry (2–4 sessions)

- **E1. Find out how the PC shows the mountain in the distance.** `MapHandler` keeps one segment active, with fog
  walls between segments (`wallNext/wallPrevious`). So what is seen from afar lies outside the segments (backdrop,
  far LODs). Find those objects in the scenes.
- **E2. The full view distance back, cheaply.** lodBias about 1 near the player. A cheap "far" variant of the shaders
  for the last LODs and the backdrop: no shadows, no normal maps, fog per vertex. Cull distances per layer for small
  things. If that is not enough: HLOD proxies of far objects made by the level pipeline. Chosen by measurement.
  Status 2026-11-01, with the GPU Resident Drawer on (sp8, GPU ms; run quest-e2-ab):

  | | 250 m, lodBias 0.4 | lodBias 0.85 | 600 m | 1500 m | 1500 m, 0.85 (PC) |
  |---|---|---|---|---|---|
  | Beach | 30.2 | 29.0 | 40.5 | 44.1 | 50.1 |
  | Tropics | 41.8 | 54.2 | 54.0 | 59.7 | 71.1 |
  | Alpine | 25.3 | 26.5 | 39.7 | 49.6 | 51.1 |
  | Caldera | 30.4 | 28.0 | 39.9 | 43.3 | 46.9 |
  | Kiln | 27.4 | 28.1 | 27.0 | 23.9 | 27.3 |
  | Peak | 6.4 | 6.5 | 14.9 | 15.6 | 22.0 |

  The cost is the far plane, not the lodBias (but in Tropics' jungle). What it gives: 600 m brings back the rock
  wall behind the beach and Alpine's far rocks, Caldera's tower needs 1500 m. Foliage and rocks share their layers
  (Default and Map, the climbing layer), so per-layer cull distances cannot keep the rocks and drop the far leaves:
  `QuestPerformance.FoliageFar <m>` hides the foliage beyond a distance by renderer (the drawer honours
  `forceRenderingOff`: DetailCull 0.08 on the beach took its triangles from 1.27 M to 0.96 M). With the PC's
  distance (sp9, GPU ms, full → foliage to 250 m → to 120 m): beach 47.9 → 41.5 → 41.0, Tropics 68.8 → 60.8 → 54.9,
  Alpine 40.3 → 44.4 → 38.1, Caldera 43.5 → 36.2 → 35.3, Peak 25.0 → 24.1 → 25.8; the pictures with foliage to
  250 m are the full ones, to 120 m nearly. The rest of the far view's cost is the far rocks themselves, most
  likely their pixels (rock shading where the sky was): the cheap far shader above. From the Peak the ocean below
  turns black beyond 250 m (GD/Water-GD's own fog: deep and height fog far below; light on the PC): stage D.
  Some benches of that run ran at 86–90 Hz (the system changed the rate mid-run); their GPU times still compare.
  Without the depth prepass (sp11, C1 status) the PC's view distance costs about half as much: beach 30.4, Tropics
  44.2 (40.2 with foliage to 250 m), Alpine 34.4 (31.7), Caldera 29.3, Kiln 21.1, Peak 15.3 GPU ms, against 50.1, 71.1,
  51.1, 46.9, 27.3, 22.0 with it: +8–14 ms over the 250 m frame, Tropics +16.
- **E3. CPU.** Check whether the GPU Resident Drawer works on the Quest's Vulkan (about 4000 draw calls today). If not:
  batching or HLOD of the rocks. Main thread: the character's FixedUpdate (PlayableGraph), animation culling of far
  players. Target: main thread under 11 ms. Occlusion: the levels have no baked occlusion data (no
  OcclusionCullingSettings in the PC game's level bundles either), culling is by frustum only. In Tropics the jungle
  behind the rocks is drawn: leaves to 60 m barely change the view and take the GPU from 130 to 30 ms (2026-11-01). Try
  URP's GPU occlusion culling (needs the GPU Resident Drawer) or occluders from the level pipeline.
  Status 2026-11-01: the GPU Resident Drawer was on in the asset (as in the PC game) but drew nothing on the Quest:
  it takes only renderers whose shaders have DOTS_INSTANCING_ON variants, and none of the rewritten ones had them (the
  PC programs do: GD/FoliageGD 300 of 896 vertex variants, W/Peak_Rock 30 of 60). Every pass of `unity-tools/Shaders`
  and of `port_shader.py`'s output now includes URP's `DOTS.hlsl` (sprites excepted: no `unity_SpriteColor` there);
  `apk_stereo.py` counts the DOTS variants. A/B in single pass (sp7, GPU ms, drawer off → on; draw calls):

  | | off | on | draw calls |
  |---|---|---|---|
  | Beach | 39.4 | 28.4 | 5158 → 619 |
  | Tropics | 132.8 | 51.8 | 11888 → 589 |
  | Alpine | 32.0 | 27.6 | 2297 → 527 |
  | Caldera | 36.5 | 31.3 | 5259 → 319 |
  | Kiln | 30.1 | 25.7 | 5471 → 1346 |
  | Peak | 8.7 | 6.5 | 242 → 179 |

  The pictures are the same, and both eyes on the headset's panels agree (Tropics, `work/diag/vr/sp8-grd-tropics-eyes.jpg`:
  the near palm moves against the far pillars between the eyes, as it should). Pitfalls: a material whose shader is
  not SRP Batcher compatible is refused with an error per draw and frame (W/Vine had five CBUFFER variables without
  properties: 190k log lines a run, the Kiln's main thread 8 ms slower and its frame rate lower than with the drawer
  off); the small mesh culling logged 0% in the sp7 run though the asset says 0.5 (QuestPerformance now sets it at
  each scene load). GPU occlusion culling on top (URP runs it for both eyes in single pass) cost more than it saved:
  beach +2.8, Tropics +11, Alpine +14 ms. The PC game turns it off on integrated graphics only
  (`IntegratedGraphicsHelper`), but its exported asset has it off; open. Knobs: `QuestPerformance.ResidentDrawer
  off|on|occlusion`, `SmallMesh <percent>`.
  sp8 (W/Vine fixed, small meshes at the PC's 0.5%), GPU ms with small mesh culling at 0 → 0.5%, and with the PC's
  view distance on top (lodBias 0.85, far plane 1500 m):

  | | 0% | 0.5% (default) | PC view distance |
  |---|---|---|---|
  | Beach | 27.1 | 27.8 | 48.0 |
  | Tropics | 57.6 | 43.6 | 73.5 |
  | Alpine | 26.2 | 23.5 | 51.4 |
  | Caldera | 30.5 | 28.6 | 47.4 |
  | Kiln | 28.4 | 27.6 | 28.2 |
  | Peak | 6.7 | 6.3 | 22.0 |

  The small mesh culling changes nothing visible at the A poses and takes Tropics from 9.6 M to 5.3 M triangles. The
  PC's view distance brings back what the Quest views lack against the PC (the rock wall behind the beach, the whole
  wall in Tropics, Alpine's far rocks) for 20–30 ms: stage E2's question, now with the drawer on.
- **E4. Foliage and grass.** The leaves looked geometry bound at first (stage A, 2026-11-01: a flat leaf colour
  saved nothing); the status below splits it: geometry in Tropics, the leaf's fragment on the beach. PeakVR's
  foliage distance turns whole renderers off beyond it (the palms become bare trunks), so it is a measuring knob,
  not the cut to ship. Instead: far LODs or impostors for the trees, density thinning with distance, LOD transitions
  by dither (fine under MSAA), foliage casting no shadows, less overdraw. Tropics is the worst case (130 ms of GPU at 7 fps with everything, 30 ms with leaves to 60 m).
  Status 2026-11-01, two different costs:
  - Tropics is geometry: 9.5 M triangles and 12k draw calls a frame (PeakVR's counters; the beach 1.4 M). Its
    foliage within the far plane is 1.4 M vertices of GD/FoliageGD and 0.7 M of W/Vine, most of it 1271 copies of one
    638-vertex clump (radius 1–2 m) at 180–250 m and 76 vines of 9k vertices, behind the rock wall: hiding them barely
    changes the frame. `QuestPerformance.DetailCull <angle>` hides foliage below an angular size (radius < angle ×
    distance): Tropics 127 → 66 / 48 / 36 ms at 0.02 / 0.04 / 0.08, but at 0.04 and up the far palms lose their
    crowns and the rock pillars their purple clumps; a radius cap (`DetailCap 3`: crowns stay) gives the cost back
    (68–81 ms). The PC game's own cut is the drawer's small mesh culling (E3), about radius < 0.005 × distance at
    its lodBias; `peak_views.py foliage <run>` works out what any rule keeps from the census.
  - The beach is pixels: only 36k foliage vertices within the far plane, the leaves near the camera cost through
    their alpha-tested fragments. With the drawer on (28.4 ms): no wind in the vertex 29.1, no wind in the leaf UVs
    32.2, a flat fragment with no wind at all 21.9. The leaf's fragment (three layers, light volume, per-pixel wind)
    is the target there (stage D2), not its geometry.
  Status 2026-11-02, in the on-tile frame (sp39: on tile, MSAA 4x, foveation 0.5; run quest-sp39-e4,
  `scripts/views/e4-foliage.txt`, app GPU ms; the D1 poses, facing 0):

  | | as is (twice) | flat leaf (1) | no UV wind (4) | FoliageGD off | W/Vine off | MSAA 1x |
  |---|---|---|---|---|---|---|
  | Beach | 19.4 / 20.6 | 17.5 | 17.5 | 11.3 | 19.3 | 18.2 |
  | Tropics | 52.4 / 48.9 | 42.2 | 47.5 | 24.2 | 34.3 | 29.5 |
  | Alpine | 18.4 / 18.7 | 17.2 | 19.6 | 14.5 | 19.8 | 15.6 |

  The leaves cost 8.7 ms on the beach, 26 ms in Tropics and 4 ms in Alpine; Tropics' vines 16 ms (120 renderers, 0.9 M
  triangles), and MSAA 4x 21 ms there against 2–3 ms elsewhere: with MSAA the bins are smaller, and every bin
  processes the geometry it touches again. Tropics is geometry the player does not see: at tropics-000 a dune hides
  the jungle, yet 53 vines (0.54 M triangles) and 1540 clumps (1.1 M) at 150–250 m are drawn (no occlusion data
  in the levels). The UV wind, computed per pixel before the clip, is 2.5–3 ms on the beach and in Tropics: from sp40
  it is computed per vertex. Next: what occlusion culling, vines and leaves hidden beyond 150 / 120 m and MSAA 2x
  give in Tropics, with shots (`scripts/views/e4-tropics-cull.txt`).
  **Correction (sp40–sp41): the levels ran with MSAA 1x.** PeakVR's image sharpening (on by default) sets the
  pipeline's MSAA to 1x whenever it builds a camera (the title, the Airport, each level); the frame set 4x once, in
  the main menu. The table above mixes the two: every column measured after a bench's `Msaa` call ran with 4x for
  real, so Tropics' "as is" (48–52 ms) is 4x and its "MSAA 1x" column the game as it was played. From sp42 the
  frame keeps its MSAA every frame. Without any MSAA switch (sp41, run quest-sp41-e4clean, 1x, alternated): beach
  18.5 / 17.2 ms with the UV wind per vertex against 17.4 / 17.5 with none (the wind costs nothing now); Tropics
  29.5 ms (four repeats 27.8–30.5), vines hidden beyond 120 m 25.4 (nothing missing in the shots), the leaves beyond
  150 m 22.6 (the purple clumps on the far rock pillars go: not taken), both 19.0. `VineFar` 120 m is the default
  from sp42. In sp40, GPU occlusion culling (the resident drawer's) gave nothing in Tropics (29.1 against 28.4–30.1)
  and MSAA 2x took 95 ms.
- Done: the mountain visible from the beach as on PC, nothing pops in at the A poses, the CPU within budget.

### F. Textures, memory, loading (1–2 sessions)

- ASTC by category: 6x6 for the world, 4x4 for UI, faces, small text and normal maps (to check). Texture quality
  Medium/High instead of Low, mip streaming, a memory budget (PSS without the low memory killer).
- Release builds without the PeakQuestOriginal copies; the transcoder drops the shader copies from the bundles.
- Start-up of about a minute (convex mesh cooking): cache it or do it ahead of time.

### G. Gameplay parity (2–3 sessions, partly in parallel with B)

- A checklist from the PC game: menus and settings; the Airport (kiosk, passport and customisation, **a cheap
  mirror**: half resolution, only while visible, like "Shop Mirror Single Pass" in REPO); every biome and its
  mechanics; weather; night; items (ropes, pitons, balloons, lantern, flares...); statuses and their screen effects;
  death, ghost, revival; campfire and cooking; the ending; badges.
- PeakVR on the Quest: comfort, calibration, VR UI, emotes; hand-over-hand climbing (branch hand-climbing, patch
  0007): decide whether it goes in.
- Done: the checklist passes, smoke test A5 without exceptions, the user has played a run solo and with friends.

### H. 72 Hz (throughout, the final gate)

- Gate: GPU and CPU at most 13.9 ms at every A pose, in single pass. Levers in this order: shader instructions →
  overdraw (foliage, particles) → shadows → the far view → eye resolution and dynamic resolution → **AppSW** (only where
  nothing else works, or as an option in VR Settings; check artefacts on hands, ropes and transparent things).

- Status 2026-11-09: AppSW was tried early, as a probe (sp88-sp93, `docs/next-session.md` 09.11). It works: a steady
  36/72 in the Airport, on the beach and in Alpine, with the motion vector pass costing 3-4 ms of GPU there (6-12 in
  Tropics, which does not hold 36). It is an option in VR Settings (off by default) until a person has judged the
  frames between. What kept it from holding 36 at first was the main thread: the port's and PeakVR's walks over the
  scene on timers, a 35 ms frame every 15th. Those are gone, and without AppSW the levels gained from it too (the
  Peak 41-43 -> 58 fps).

### I. Release (2 sessions)

- A builder as in REPO (`REPO VR/builder`, `docs/builder.md`): one command from a player's copy of PEAK to an APK.
- Versions pinned (PEAK ↔ PeakVR ↔ port), a release build (no development build, no originals), README "What
  works", GitHub, an issue tracker. Quest 3/3S; Quest 2 and Pico maybe later.

## How to work

- A change is done only after report A (picture, frame times, smoke test) on the headset. `docs/headset-checks.md`
  keeps only what needs someone wearing the headset: feel, comfort, voice.
- Measure only interleaved A/B (the frame drifts by 5–10 ms). Circuit breaker: after about three identical failures,
  stop, write down what is known and change approach (bisect by builds; go to the source: bytecode, decompiled code,
  logs).
- The headset is shared with the Lethal Company port: `scripts/quest-lock.sh acquire "<what>"` before any adb work,
  `scripts/quest-off.sh` + `quest-lock.sh release` after. Builds go on the headset only when the user says so: ask at
  the start of a session whether report A may install and run builds.
- Unity lives on the external disk: without it no builds; adb is also in `~/Library/Android/sdk`.
- Pipeline: `scripts/make-project.sh` (VR; `--flat` for the plain game) → `scripts/build-apk.sh <name>
  [-developmentBuild] [--build-only]` → `work/build/<name>.apk`. A full run is ~15 min, `--build-only` 2–5 min.
  `--build-only` reuses the project: copy a changed `unity-tools/...` file into `work/project/Assets/PeakQuest/...`
  (or a shader into `work/project/Assets/Shader/`) first. Changes to the overrides (tools/PeakVR.Standalone), PeakVR
  patches or the game DLLs need `make-project.sh`.
- Level bundles: `scripts/transcode_levels.py <PC bundle> <out>`, pushed to
  `/sdcard/Android/data/io.peakvr.quest/files/maps/Levels<A>-<B>.assetBundle` (all seven are on the headset).
- Headset helpers: `quest-test.sh [--install] [--worn]`, `quest-shot.sh` (compositor screenshot), `quest-eyes.sh`
  (both eyes), `quest-diag.sh [click|invoke]`, `quest-perf.sh` (the knobs of `unity-tools/Runtime/QuestPerformance.cs`).
  To a level without input: `quest-diag.sh click "PLAY OFFLINE"`, wait for "local character to spawn" in logcat, then
  `quest-diag.sh invoke "AirportCheckInKiosk.StartGame 0"` (another level first: `MapDebugUI.SetMapNumber <n>`). Keep
  the game awake: `adb shell am broadcast -a com.oculus.vrpowermanager.prox_close`.
- PeakVR's config on the headset: `/sdcard/.../files/PeakVR/config/com.andrey04o.PeakVR.cfg`, changed only with
  `scripts/quest-peakvr-config.sh` (a file from `adb push` belongs to shell and PeakVR then runs without settings).
  The first start of a newly installed APK recreates `files/PeakVR` (except the config).
- Single pass on the headset: builds from 2026-11-01 18:00 start in it; `files/PeakVR/multi-pass` switches to multi-pass
  (older builds: multi-pass unless `files/PeakVR/single-pass`). The first start of a new APK clears that folder.
  `quest-report.sh` sets the files and starts again when needed. The mode shows in logcat as the game's OpenXR swapchain
  (`OpenXR_GPUMemTrace: Swapchain creation`): one with `array size: 2` in single pass, one per eye with `array size: 1`
  in multi-pass. Shaders without stereo variants: `peak_views.py stereo <run>` (views.md).
- Profiling: `ovrgpuprofiler -r` (counters), `-t 0.1 -v` (render stage trace), VrApi `App=` in logcat as GPU time;
  for traces prefer release builds (the profiler layer crashes on a development build's debug labels, LC port).

## Risks

- The Steam login from the headset through SteamKit2 (works in REPO): if Valve changes something, multiplayer breaks.
- PEAK and PeakVR updates break the pipeline: the builder, pinned versions, smoke test A5 on every version.
- The GPU Resident Drawer may not work on the Quest: then HLOD or batching (E3).
- Mobile shaders drift from the PC look: measured by report A, with the automatic port and the PC frames as
  references.
- The far view approach is open until E1.
- AppSW shows artefacts on hands and transparent things: a reserve only.
- Memory with textures above Low (F).

## End-to-end check

1. `scripts/quest-report.sh <apk>`: every pose within its thresholds against PC, every pose at 72 fps or more (or
   AppSW where that is written down), smoke test without exceptions.
2. A live run by the user with friends on vanilla PCs from the Beach to the Peak: voice, invite, join by code.
3. The builder makes an APK from a copy of PEAK on a clean Mac; the APK installs and passes the report.

Research behind this plan: Unity 6.3 "Optimize for untethered XR devices" and "On-tile post-processing", Unity's URP
Application SpaceWarp, Meta's "Unity performance" and "device optimization comparison" pages, write-ups of Quest ports
(UploadVR on Dead and Buried, Survios on Creed at SIGGRAPH 2019, Exyte), and the REPO and Lethal Company ports
(`stage5-handoff.md` there: FFR does not help while the frame goes through an intermediate texture).
