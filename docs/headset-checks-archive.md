# Headset checks: archive

Sections of docs/headset-checks.md from before 09.11.2026 (stages 1-3, sp24-sp86), moved here on 17.11. Their builds
were followed by many played ones (sp94-sp102), so an item left open here was either seen in passing or overtaken by
later changes; one that still matters goes back into docs/headset-checks.md as a new item.

## Stage 1: flat APK (2026-10-22, PEAK 2.6.b)

- [x] 22.10: boots to the main menu (Pretitle -> Title) with Steam and EOS off, DebugPlatform; Photon starts, AppVersion 2.6
- [x] 22.10: Play Offline loads the Airport: HUD (stamina bar, item slots) drawn, world white (dummy shaders, stage 2);
      58 fps flat, cpu 16.6 ms / gpu 10.8 ms, 2.07 GB PSS
- [ ] Button labels on the first-time setup page are blank (CONTINUE box empty) — TMP material or font atlas?
- [x] 22.10: Version server rejects 2.6 since the 3.0 crossplay update — the game is on 3.0 now (version check OK)
- [ ] Startup still ~1 min before Pretitle ends (physics convex cooking of many meshes at load)

## PEAK 3.0 (2026-10-22)

- [x] 22.10: boots on 3.0 to the new main menu (Host / Join / Play Offline): "Windows Platform Initialised", Photon
      AppVersion 3.0, version check `VersionOkay: true`, server level index 495 (Level_79)
- [x] 22.10: MapBundleService finds and loads `Levels64-95.assetBundle` from the app's files folder; Level_79 scene
      loads, then the app is killed by lowmemorykiller (866 MB RSS + 3 GB swap) in LightVolume.LoadLightMapData: the
      game's Decompress builds a Color[] of the whole 132x276x572 grid -> slices merged in the transcoder, GPU copy
- [x] 22.10: Level_79 from the transcoded bundle loads and plays (spawn on the Beach, 26 s load). The bundle's own
      Vulkan shader programs draw on the Quest: palms, sand, grass, luggage, shadows and sky look as on PC; only
      items and HUD from the APK (dummy shaders) are white. Flat 18 fps (cpu 53.7 ms, gpu 48.3 ms), PSS 4.35 GB
      (+1.6 GB swap), GL memory 1.8 GB. Needed: SerializeReference assembly names renamed in object data and in the
      files' ref type layouts ("type without layout information: data stream is corrupt" otherwise); light volume
      sampled on the CPU from the rgb slices (gameplay reads it: voice obscurance, ambience, wind)
- [ ] One missing script on the level's 'Map' object (and one "(Unknown)"); 36k other "Assembly-CSharp" mentions
      left in level MonoBehaviours (Odin bytes? type name strings?)
- [ ] NetworkConnector.Start: KeyNotFoundException 'SteamLobbyHandler' (service not registered without Steam)
- [ ] WilIsland (in the APK, not a bundle) light volume: QuestTextures keeps rgb and alpha slices apart, the new
      Decompress reads only rgb (alpha 1)
- [ ] Level bundles from `/sdcard/Android/data/io.peakvr.quest/files/maps` (scripts/transcode_levels.py): MapBundleService
      finds them, Level_79 (offline index of 22.10) loads; textures ASTC, LightVolume slices RGBA32/R8; the game's own
      Vulkan shader programs in the bundle draw on the Quest or not
- [x] 22.10: the game's own shaders in the APK (scripts/apk_shaders.py, 167 dummies replaced by the game's Shader
      objects, Vulkan programs only): main menu, Airport and Level_79 look as on PC, UI included. Cost: the Airport
      went from 58 fps (dummies) to 19 fps flat (cpu 50 ms, gpu 46.6 ms); Level_79 17 fps, gpu 53 ms, PSS 4.6 GB
      (+2 GB swap). Post effects (HBAO, SC edge detection, fog...) now run: stage 5
- [ ] VR: none of these programs has stereo variants; single pass instanced needs them, multi-pass draws twice
- [x] 22.10: heavy effects measured on Level_79's beach (flat, GPU 50 ms with the game's settings): the post effects
      together ~1 ms, AA mode no difference; what costs is lodBias (0.85 -> 0.4: -10 ms), render scale (0.8: -6 ms),
      shadows (150 -> 40 m: -1 ms). Enforced by QuestPerformance (the game resets them every scene): GPU 33 ms,
      CPU 41 ms (main 21). Camera post processing off breaks the picture (garbage tiles): keep it on
- [ ] Still far from 72 Hz: the CPU main thread (21 ms) and the GPU geometry load; VR doubles the view cost
- [x] 23.10: CPU main thread on Level_79 (dev build, simpleperf with DWARF call graphs on UnityMain): URP render loop
      ~40% of the player loop (draw dispatch on the main thread: no graphics jobs; culling ~15%), FixedUpdate ~40%
      (PhysX ~half, the character's scripts the rest, its PlayableGraph.Evaluate in FixedUpdate the largest), Update
      scripts ~17%, animators ~13%. 2.63 physics steps a frame at 24 fps (fixed step 60 Hz). The scene's own scripts
      with Update (StatusTrigger, ArrowShooter, RavenPerch, Looker...) are inactive outside the current segment:
      ~0 active instances, no measurable cost. Frame is GPU bound for now (33 ms)
- [ ] Graphics jobs (draw dispatch off the main thread); physics at 50 Hz vs gameplay feel; character animation
      evaluated per physics step
- [x] 23.10: graphics jobs on (PlayerSettings.graphicsJobs): render thread 10 -> 2.4-4.7 ms, GPU 33 -> 26-27 ms,
      main thread unchanged (~18-20 ms), Level_79 25 fps flat; picture unchanged
- [ ] Game graphics settings default to their lowest on Android (AO off, shadows Off, textures Low = mip limit 3,
      world quality Low); render scale stays 0.8 and lodBias 0.4 from QuestPerformance
- [x] 23.10: lowest game settings (shadows off, AO off, textures Low): GPU 26.8 ms (no GPU change, saves memory).
      Far plane 250 m: GPU 17.7 ms, main 13.3 ms; 150 m: 12.0 / 11.4 ms; picture checked (the mountain is out of
      sight from the beach, the rest unchanged). 250 m made the default
- [ ] Far plane 250 m on the mountain: views down a slope beyond 250 m end in sky

## Stage 3: VR build (2026-10-23)

- [x] 23.10: a VR launch over adb with the controllers asleep is stopped by the system ("Switch to Controllers"
      dialog, LaunchCheckControllerRequiredDialogActivity, which then blocks every launch): development builds declare
      optional hand tracking; quest-test.sh removes a leftover dialog task first (method from the LC session)
- [x] 23.10: IL2CPP aborted at startup in MonoDetour's module initializer (it installs IL hooks): emptied by an
      override
- [x] 23.10: PeakVR starts through our bootstrap, OpenXR session reaches FOCUSED, multi-pass; main menu in the
      headset at 38 of 72 fps
- [x] 23.10: the garbled VR picture (rows smeared, black bands, the frame repeated in tiles) was PeakVR's
      "Foreground UI" (the VR interface in its own pass after everything else); intermediate texture, native render
      pass and graphics jobs made no difference. "Make Image Sharper = Disable" picks the STP upscaler, whose pass
      throws every frame on the Quest (no picture at all). patches/peakvr/0003: Quest defaults without Foreground UI
      and the depth prepass (58 -> 43 fps in the menu), lodBias 0.4 and far plane 250 m
- [x] 23.10: VR from the main menu to Level_79: clean picture, PeakVR's hands, passport, Airport, beach.
      Main menu 65/72 fps, Airport 17, Level_79 19 (multi-pass, dev build)
- [ ] VR performance: Airport and level at 17-19 fps (multi-pass draws everything twice)
- [ ] PeakVR config pushed with adb belongs to shell and the game cannot open it: overwrite an existing file's
      content (adb shell "cat > file") instead
- [x] 23.10: input works in VR (user): menu buttons, walking, turning. Fixed by Input System "Both" and the game's
      project-wide input actions registered (InputHandler threw every frame before, GameHandler stopped half way)
- [x] 23.10: the rewritten W/Peak_Standard renders in VR in the Airport (walls, columns, rails, chess pieces) without
      artefacts
- [ ] Airport floor with the rewritten W/Peak_Standard: washed out, the blue/white tile pattern missing. 24.10:
      the colour-type fix (see W/Peak_Rock) should fix it, the original copy in the APK had the same export types;
      check against work/diag/pc (PC screenshots of the Airport)
- [ ] The Airport climbing wall's panel near black (seen 24.10, still 30.10), beige with the game's program. Not the
      shader: the renderer has 3 materials for 2 submeshes, so M_Metal (base 0.07) draws over the panel again after
      Climbing Wall (PQ_Debug 7 on 30.10: panel 0.07, holds beige). QuestPerformance drops extra opaque materials on
      scene load (built 01.11 into work/build/peak-quest-v2-base.apk, not yet on the headset): the panel beige
      with a dotted texture, the holds coloured; the log line "extra opaque materials off on N renderers"
- [ ] DepartureBoard shader (flight board) garbled in VR; rippling under the parked plane
- [x] 23.10: A/B on the headset (QuestPerformance.Original swaps 218 materials between the rewritten shader and the
      game's own, shipped as PeakQuestOriginal/W/Peak_Standard): the Airport from the elevator, same frame, matches
      the original (floor checker, blue path, walls, ceiling); the pale floor is the game's look. A black rectangle on
      the elevator floor appeared only in the rewritten frame: check
- [x] 24.10: GD/FoliageGD and GD/FoliageGD-Opaque rewritten: A/B on Level_80's beach, palms and dry grass match the
      original
- [ ] W/Vine rewritten (same include): A/B of hanging vines, rope bridges and chains; a vine breaking
- [ ] W/Character rewritten: players, items, props; the interactable highlight (rim instead of the depth outline).
      24.10: luggage and backpack on the beach match the original (A/B); players and the highlight not seen yet
- [ ] W/Peak_Rock rewritten: the mountain's rock, its top colour (grass/snow on top), sparkles, cavity glow, sun rim.
      24.10, A/B on Level_80's beach: the original draws the sand orange with dapples, the rewrite pale and flat
      (also with fog off, USEFOG 0). A fresh port by port_shader.py looks the same as the hand-written one, so the
      math is probably right and an input differs; the sand materials use _VertexColorAmount 1 and _UseUV2 1
      (vertex colour, uv2). PC (CrossOver, v3.0.1, same spawn, 24.10): orange with dapples, as the game's program on
      the Quest, so the rewrite is wrong (work/diag/pc/beach-spawn.jpg).
      Cause (debug views of the top colour): AssetRipper exports every Color property as Vector, so Unity passed
      the materials' sRGB colours to the GPU without linear conversion (washed out). scripts/property_types.py gives
      the shaders the game's types back: sand at spawn (225,196,140) against PC (225,178,129); before ~(238,223,192).
      The Airport floor (same cause, W/Peak_Standard) not seen yet: the headset faced the elevator wall
- [ ] W/Peak_GroundTransition rewritten (ground meeting rock, darker at the object's base)
- [ ] GD/Water-GD rewritten: the beach's sea (refraction, shore foam, sun glint, ripples around the player, fog over it)
- [ ] GD/GDGrass (grass cards) and W/Peak_Clip (cut-out props) rewritten
- [ ] W/Peak_Transparent and W/Peak_Glass rewritten (glass: refraction of the scene, rim glow, reflection, fog)
- [ ] SmokeParticle rewritten (smoke puffs: soft edges against the scene, sun side colour, fog)
- [ ] Particle_Transparent, Particle_Cutout, NickParticle, BlowParticle rewritten (simple particles; BlowParticle bends the scene behind)
- [ ] GD/Face Cards rewritten: the scouts' faces and eyes (pupils, blinking lid line, blush, talk sprites, spin)
- [ ] W/Peak_Rope (ropes: fraying, shaking, inverted) and W/Peak_Mirage (far things shimmering) rewritten; W/Peak_Standard's sun colour fixed (squared over max)
- [ ] GD/FireParticle (fires), SmokeParticleSimple, FuckassAdditive (additive glows) rewritten
- [x] 24.10: 123 shaders ported by scripts/port_shader.py. The sky was black (its pass, tagged SRPDefaultUnlit, was
      not drawn by URP's skybox draw): passes with a built-in light mode now get no tag, the sky draws as on PC.
      Scouts/UI drew masked UI as black rectangles and faint buttons: render state from material properties
      ([_ColorMask], [unity_GUIZTestMode]) and the stencil are now ported; menu buttons and modal panels as on PC.
      W/Peak_Standard A/B on the beach: matches. The black rectangle on the floor comes back after any
      QuestPerformance.Original swap (not after a fresh load): an A/B artefact
- [x] 24.10: level bundle materials moved to the rewritten shaders at runtime (955 on Level_80, 1035 on Level_5)
- [x] 24.10: PeakVR's VR SETTINGS button in the main menu's Settings opens PeakVR's VR Settings (VR, Comfort,
      VR Graphics, Controller, Calibration; Back returns). The pause menu's not seen: it needs the controller's menu
      button (calling PauseMenuMainPage.Quit on the closed menu throws a NullReferenceException, its Start never ran)
- [x] 24.10: single pass instanced (files/PeakVR/single-pass): logcat "Render Mode: Single Pass Instanced"; main
      menu, Airport and Level_80 draw correctly in the captured (left) eye; the right eye needs someone in the
      headset. Level_80's beach, same spot, multi-pass vs single pass: GPU 77 ms vs 68 ms, both ~19 fps (GPU bound);
      Airport 31 fps both
- [x] 24.10: all seven level bundles on the headset; Level_5 (Levels0-31, via MapDebugUI.SetMapNumber 5) loads and
      plays. KeyNotFoundException 'SteamLobbyHandler' as expected
- [ ] Main menu: "Failed to connect to Photon Network" (OperationResponse 230: Authentication type 'None' not
      supported, ns.photonengine.io); PLAY OFFLINE works. Joining PC players needs the auth type fixed
- [ ] PeakVR "Make Image Sharper = Disable" switches URP to STP upscaling and TAA: on the Quest STP throws a
      NullReferenceException every frame (Render Graph) and the picture is one flat colour or black. Seen 24.10 after
      the setting changed (likely through diagnostic clicks in VR Settings); back to Enable fixes it. Force Enable on
      Android (patch 0003) or hide the option

## VR performance (2026-10-29, development build, no one in the headset)

GPU time from VrApi (`App=`), interleaved A/B (the frame drifts by several ms over minutes, single measurements mislead);
GPU counters and render stage traces with `ovrgpuprofiler`; both eyes with `scripts/quest-eyes.sh` (system screencap).

- [x] 29.10: the GPU is fragment bound in VR: 97.5% of shading time on fragments (Airport and Level_79), 92-139 ALU
      instructions a fragment, average triangle 144 px. Turning off W/Peak_Rock (285k triangles, 1624 of 2051 visible
      renderers on Level_79's desert) or W/Peak_Standard: no GPU change; the full-screen passes (fog, Scoutmaster
      effect) ~3.5 ms, W/Character ~2 ms, decals ~1 ms; far plane, lodBias, Forward vs Forward+: within the noise.
      4071 draw calls a frame (2051 renderers drawn twice): a CPU cost, not a GPU one
- [x] 29.10: the Airport's mirror wall: a camera ("Mirror Cam") rendered the whole scene into a 3000x1500 texture
      every frame, ~9 of 33 ms GPU (traced). QuestPerformance switches it and the wall off in the Airport: 34 -> 44 fps
- [x] 29.10: fixed foveated rendering (OpenXR feature enabled at build time, PeakVR's second instance skipped):
      measured -10 ms GPU on Level_79, but it garbled the frame (next entries); removed again
- [x] 29.10: single pass instanced: both eyes correct in the Airport and on Level_79 (quest-eyes.sh). GPU about the
      same as multi-pass (fragment bound), the CPU saves the second eye's draw calls. Was the default from patch 0009 (reverted, see below)
- [x] 29.10: physics at 50 Hz instead of 60: main thread 16.0 -> 15.5 ms, not worth the change in feel
- [x] 29.10: Scoutmaster's full-screen pass off while its _Strength is 0 (QuestPerformance): logged off on Level_79,
      the fog's pass stays on
- [x] 29.10, in the headset: menu and levels garbled (older frames and rows smeared through, a haze over the menu
      items moving with the head, palm leaves gone), both eyes, multi-pass and single pass. Cause: fixed foveated
      rendering (the fragment density map), even at level 0. Found by builds: 25.10's code clean; 29.10's code
      without foveation clean (menu, Airport, Level_79); every build with it garbled. Not the Scoutmaster pass (clean
      with it switched off), not W/Peak_Standard (the original swapped in: still garbled). Without foveation:
      Airport 56 fps, Level_79's desert 54 fps (GPU 17.8 ms): the earlier "-10 ms" was measured on garbled frames
- [x] 29.10, in the headset: single pass shows menu text lines out of place in the right eye (right in the left eye):
      probably the foveation garbage above, maybe also a shader without stereo support. Multi-pass is the default
      again (patch 0009 removed); single pass to be checked again without foveation
- [x] 01.11: the right eye's menu text in single pass, without foveation: still out of place (the panel and the buttons
      right, every TMP text shifted right and down). Cause: scripts/apk_shaders.py put the game's PC programs in place
      of every shader in Assets, TMP's too (package_swap.py unpacks them from TMP Essential Resources), and the game's
      TMP programs have no stereo variants (APK: TextMeshPro/Distance Field 0 of 8 vertex variants with
      STEREO_MULTIVIEW_ON; Scouts/UI 64 of 128). Swapping Scouts/UI to the game's program on the headset moved the
      buttons and the logo to where the text was: that is what a shader without stereo looks like in the right eye.
      apk_shaders.py now leaves Assets/TextMesh Pro alone; build peak-quest-v2-sp: TMP with stereo variants, the menu's
      text in place in both eyes (work/diag/vr/sp-menu-zoom.png before, sp2-menu-zoom.png after)
- [ ] Single pass, the rest of the shaders without stereo: every shader in the level bundles is the game's program. The
      rewritten ones are swapped at load; TMP, URP Lit/Unlit/Particles in the bundles now go to the APK's copies
      (QuestPerformance.PackageShaders). Ported for it: UI/Procedural UI Image (the stamina bar), Peak/Grass,
      SmokeParticle (port_shader.py in place of the hand-written one; the plane's smoke in both eyes on the beach,
      build peak-quest-v2-sp4, work/diag/vr/sp4-beach-eyes.jpg). Particles (Legacy, Standard Unlit) also go to the
      APK's copies. Left: Standard, Shader Graphs/Decal, UI Extensions/* (if used). Check both eyes on every biome
- [x] 29.10: Scouts/UI sampled its paper texture and overlay at the screen position: in VR the texture swam over the
      menu items with the head. Now canvas units (a 1920x1080 canvas spans the 0-1 the screen did)
- [ ] In the headset: menu items' paper texture stays on them, text in place in both eyes, palm leaves on the levels
- [ ] Still above 13.9 ms for 72 Hz on Level_79: GPU ~18 ms (fog pass, W/Character, the shaders' ALU cost), main
      thread ~16 ms (4000 draw calls, FixedUpdate)
- [x] 01.11: the GPU Resident Drawer in single pass (build peak-quest-v2-sp8; every rewritten shader with DOTS
      variants, stage E3): both eyes on the panels in Tropics agree (work/diag/vr/sp8-grd-tropics-eyes.jpg, the near palm
      moves against the far pillars between the eyes). Shots with the drawer on and off are the same at the A poses
- [ ] In the headset: the drawer's LOD and small mesh transitions (popping of small things at a distance), both eyes on
      every biome, comfort while moving fast (the drawer culls on the GPU from the head's pose of the frame)
- [x] 01.11: no depth prepass (build peak-quest-v2-sp11: the fog reads the depth copied after the opaques, decals in
      screen space, stage C1): both eyes on the panels agree on the beach, in Tropics and in Alpine, the fog on the far
      rocks in both (work/diag/vr/sp11-{beach,tropics,alpine}-eyes.jpg)
- [x] 01.11: fixed foveated rendering again (sp12/sp13, stage C3): both eyes clean in the menu and five biomes at
      levels 0 to 1 (work/diag/vr/sp12-*-eyes.jpg), the garbage of 29.10 gone
- [x] 01.11: foveation on from the start (level 1 in PeakVR's file): garbage again in sp13 (sp13b-*-eyes.jpg); with
      the level held at 0 for the display's first 5 s (patches/peakvr/0009) 10 starts clean in sp14/sp15, also with
      72 → 90 → 72 Hz and level 0 → 1 while running (rep*, r*, f*-eyes.jpg)
- [ ] In the headset: render scale 1 with foveation level 1 (sp13's default): is the coarse shading in the periphery
      (2x2–4x2 blocks on palm leaves and edges) visible through the lenses, does it shimmer when turning the head?
      If so, VR Settings > Foveated Rendering 0.5 (medium) and say which

## The game's own log file (2026-11-02, sp24)

- [x] 02.11 sp25: `files/logs/game-<time>.log` appears at launch with a `[start]` line (version, build, apk stamp;
      the stamp is still the previous APK's on the first launch of a new one)
- [x] 02.11 sp25–sp28: `scripts/quest-logs.sh --summary` pulls it while the game runs: scenes, errors with stack
      traces, repeats, `[stats]`
- [ ] sp29: the `[stats]` position follows the character (sp28 gave the spawn point: the root does not move)
- [ ] The AchievementManager NullReferenceException (every frame) shows 20 times, then only as `[repeats]` lines
- [ ] Closing the game from the Quest menu leaves `[focus] lost` / `[pause]` and the last lines in the file
- [ ] No frame-time cost: Level_79 bench as before (the writes go out once a second)

## Glows thinned, foveation medium (2026-11-02, sp27–sp29)

- [x] 02.11 sp28: GlowThin 4 thins the amulet statue's glow (200 -> cap 50) and one FakeLight (about 20 -> 5);
      64 -> 69 fps at 1 m from the statue, no change from 4 m
- [ ] How the thinned glow looks next to the statue, in the headset (shots from warpto pointed at the sky: the
      statue stands in a niche of the cliff)
- [ ] Foveation 0.5: the sharp area reaches far enough above the horizon (the user's eyes)
- [ ] The 14 opaque-copy stand-ins in the on-tile frame (`scripts/views/transparents.txt`)
- [x] 02.11 sp30–sp32: no render graph errors in the on-tile frame (`scripts/views/transparents.txt` now starts
      with `Frame manual`)

## The on-tile frame by default (2026-11-02, sp30–sp33)

- [x] 02.11 sp31: both eyes in the main menu, on tile with MSAA 4x
- [x] 02.11 sp33: no render graph errors from start to the Peak (Pretitle drew Scary and the haze on tile before
      sp33: the frame now stays as built until the passes are found)
- [x] 02.11 sp33 `ontile-ab.txt`: beach view inland, app GPU 7.5 ms on tile vs 12.1 ms as built (foveation 1);
      foveation 0.5 costs +2.4 ms on tile, +1.5 ms as built. Tropics: 28–30 ms either way (foliage)
- [ ] The report's beach view (`ontile-sea.txt`): no clear result, the GPU at 87 °C and loaded 95 %, ±5 ms between
      repeats. Repeat it with a cool headset
- [ ] The binoculars: looking through them switches the frame to the one as built (log: `frame as built
      (binoculars)`), and back a second after. No hitch the eye notices?
- [ ] The Scoutmaster's Scary near him: the same switch, and the effect shows
- [ ] The Airport and the title: edge detection drawn (the frame as built while it shows)
- [ ] Waking up on the beach: no eye blink over the view
- [ ] Decals off on tile: anything missing (the URP DecalProjector is only in SpiderDropper prefabs in Assets; the
      level bundles not checked)

## Online with a friend (2026-11-02, sp35, the user and a PC friend, 31 minutes)

Log: `work/logs/play/friends-1102-1613.{unity,vrapi}.log` (logcat over Wi-Fi, `adb tcpip`).

- [x] The PC friend hosts; the Quest accepts a Steam invite (ClientChatInvite through SteamKit2 -> GameLobbyJoinRequested_t),
      joins the Steam lobby, gets the room name over lobby chat, joins Photon room DDKDSI and its voice room. Voice works
      both ways: the friend's voice reaches the Quest, and the friend hears the Quest's microphone (the user, 02.11).
- [x] A run together on the level and back to the Airport; the friend leaves, the Quest becomes the Troop Leader
      (host migration), then leaves the lobby and Photon cleanly back to the main menu.
- [ ] Guest-side `FormatException: Unrecognized Guid format` in `RunManager.GetRunId` at the level start: the lobby's
      `RunId` was not in our copy of the lobby data. Fix (untested): `SteamKitBackend.GetLobbyData` refetches a joined
      lobby when a key is missing. Check: the next guest run logs `[Steam] lobby ... refreshed for 'RunId'` and no
      FormatException.
- [x] The display ran at 90 Hz for 40% of the level (switching 72 <-> 90 about every 15 s, with Fov 2 -> 3 and PLS 1 -> 2
      in the VrApi line). Cause: Horizon OS's thermal mitigation, not the game. The system log of the sp35 host run
      shows it: `perfservice: GPU gpuss-3 89.886 ThrottlingStatus: LIGHT`, `XrPerformanceManager: New thermal state: 2`,
      `CRCS mitigation state changed: [ -dr1;+dr2;+fps2;+dvfs ]` (`PmfFeatureController: FrameRate level 2`, DynRes
      level 2): the display goes to 90 Hz with the app at half rate (VSnc=2, 45 fps) for about 15 s, and again while
      the GPU stays near 90 °C. Only less GPU work helps (E4 foliage). QuestRefreshRate also asks for its rate again
      when the session is focused again (harmless; the mitigation is not focus).
- [x] sp45, the user's solo play (02.11, 30 min, Beach -> Caldera -> the Kiln, run ended at about 1230 m): the same
      mitigation, this time from the CPU (`perfservice: CPU cpu-0-0-0 89.03 ThrottlingStatus: LIGHT`, then 86.9 NONE),
      the display policy flipping 72 <-> 90 Hz on a 15 s grid (`RefreshRateSelector` defaultModeId 136 <-> 0,
      `[DisplaySyncGate] active refresh rate changed`). Each switch costs one frame of 0.4-0.6 s: the "worst frame
      ~500 ms" in every minute's [stats]. In the 90 Hz windows the app fell to 10-12 fps (App 100-140 ms against
      ~50 at 72 Hz on the same spot). The Kiln's upper part (y 1150-1230, x 0-40, z 2040-2240) runs at 15-21 fps
      even at 72 Hz, against 35-50 at its campfire: the next place to measure (E4/E5)
- [ ] The badges on the friend's sash were broken: the export's texture arrays had lost their slices (Badge Atlas:
      64 x 128x128 in the game, one 128x8192 strip squeezed to 2048 in the project; and the
      Airport's departures board, 8 slices). scripts/fix_texture_arrays.py (make-project.sh) restores the layout;
      the prepare log lists them (`[QuestTextures] ...: N slices`). Check: a friend's sash shows its badges.
- [ ] Taking an item a friend holds out does not work (the user, 02.11): what the friend did exactly is still to find
      out (feeding, a dropped item, or the helping hand).
- Performance: Airport before the run 49 fps median (app GPU 16 ms); the level 37 fps median, p10 31 (app GPU 18.7 ms,
  GPU 79%, CPU 55%), max 48 °C; Airport after 43 fps.
- Harmless: `NullReferenceException` in `PhotonNetwork.RegisterPhotonView` (PUN formatting a duplicate-view message during
  the scene change), `Unable to renew auth` (EOS stub), the voice "not inited player" warning at the first frame.

## Steam login in the main menu (2026-11-02, sp36–sp37)

- [x] sp37: the STEAM page (title, note, LOG IN / BACK) and the account-name page: the keyboard sits under the header,
      nothing overlaps (sp36 drew it over the header). Shots: `work/diag/vr/kb-sp37-1.jpg`, `kb-sp37-eyes-eyes.jpg`.
      Two presses of 7 give `77_` in the typed line's text (diag report).
- [x] sp38: the typed line shows (`do77_` under the header, `work/diag/20261102-202454/flat-MainCamera.png`), but
      far smaller than the key labels (the field auto-sizes). sp39: fixed 40 pt, and the action keys swapped to BACK
      left, forward (NEXT / LOG IN / CONFIRM) right (the user). Check both in sp39.
- [x] sp37: the typed line shows nothing on screen. The keyboard's column sizes its children to their preferred
      size, and the subheader field asks for no width: the line and the warning were 0 wide. Fix (untested):
      `ModalKeyboard.Size` gives both 700. Check: typed letters and the `_` cursor show under the header.
- [x] sp39 (the user, 02.11 20:42): a full login from the headset: name, password, Steam Guard approved in the
      app (`[Steam] signed in`, `login for dobutsu saved`), the restart, Steam logged on with the saved login, Photon
      authenticated with the Steam ticket (no ReturnCode 32755; the menu's connection text empty). Log:
      `work/logs/play/steam-login-sp39.log`. Still to check: the button's label with the account, LOG OUT.
- [ ] The STEAM button sat under the Discord button (sp39, the user): from sp40 what was below Credits (Discord,
      Quit) moves down a row. Check: STEAM under Credits, Discord and Quit below it, nothing overlaps.

## The Airport's mirrors (the user, 2026-11-02)

- [x] sp38: a plain light wall from the hall (`work/views/quest-sp38-airport/mirror-hall.png`), log
      `walls now plain tiles`. The mirror wall: `QuestPerformance.MirrorOff` (since 29.10) switched its renderer off, and the hall looked
      through the opening into the room behind the mirror (white tiles, blue floor: `work/views/quest-mirror`). From
      sp38 the plane stays and draws in `M_Airport Tiles` (the mirror frame's own material, triplanar); the mirror
      camera stays off. Check: from the hall, a tiled wall where the mirror was; the log says `walls now plain tiles`.
- [x] sp38: the booth's screen shows the booth live, with scan lines
      (`work/views/quest-sp38-airport/booth-screen.png`). The photo booth's screen (its "mirror") stayed grey. The booth's DisplayCamera works (it renders the booth into
      PhotoboothRenderTexDisplay: `work/diag/20261102-185231/rt-0-DisplayCamera.png`), but the screen's shader,
      Screen_Scanline from port_shader.py, read every constant as 0 (`_MainTex_ST`, `_ScreenOn`...): its forward
      pass's parameter entry starts with URP's `AdditionalLights` constant buffer, which port_shader.py did not know,
      and that stopped every later member from being named. Fixed in port_shader.py (members are consumed outside
      known groups; constants URP declares only for keywords the Quest does not use, additional lights' shadows and
      Forward+'s `_FPParams`, stay 0: named, they did not compile); Screen_Scanline ported again (only the constants
      changed; it compiles clean in sp38). Check in sp38: inside the
      booth (`work/views/booth.txt`, then `pose booth-screen2 -26.4 3.4 98.6 180 0`) the screen shows the booth's
      camera, with scan lines.

## Foliage (E4, 2026-11-02, sp40)

- [ ] The leaves' UV wind per vertex (sp40) instead of per pixel: the leaves still sway as before (palms on the beach,
      the jungle in Tropics), no stretched or swimming leaf textures; GPU 2.5-3 ms lighter on the beach and in Tropics
      (`scripts/views/e4-foliage.txt` against `work/views/quest-sp39-e4`)
- [x] sp41: the wind moved to the vertex costs nothing measurable (beach 18.5 / 17.2 ms with it, 17.4 / 17.5 without;
      Tropics the same within the noise). The look in the headset is still to check.
- [x] sp41: Tropics' vines hidden beyond 120 m (VineFar, default from sp42): -4 ms, nothing missing in the shots
      (`work/views/quest-sp41-e4clean`, t0 / t90)
- [x] sp42: the levels ran with MSAA 1x until sp41 (PeakVR's sharpening at each camera build); from sp42 the frame
      keeps 4x. Both eyes in Tropics with 4x clean (`work/diag/vr/sp43-m4-tropics-eyes.jpg`). Cost, 4x against 1x
      (sp43 against sp41): beach +2 ms, Tropics +7 ms (33 against 25.4, vines cut)
- [x] sp43: every PeakViews shot black with the on-tile frame (URP 17.3's on-tile post processing is for XR cameras
      only): sp44 holds the frame as built for a shot (QuestPerformance.ShotHold) and takes post processing off
      cameras that draw into a texture. Shots fine again
- [x] sp43-sp44: 1 fps inside the photo booth (GPU 1.2 s a frame), screen black: not MSAA, the booth's own
      Screen_Scanline. Its sp38 port filled URP's Forward+ buffers (zbins, lights) from unrelated globals and the
      cluster loop ran for about a second a pixel batch. port_shader.py leaves a buffer that no group fits at zero;
      sp45: the screen shows the booth in both eyes, 15.5 ms (`work/diag/vr/sp45-booth-eyes.jpg`)
- [x] sp44: the Kiln with VineFar 120 against all vines: 20.3 / 21.9 ms, the four shots the same but the fire
- [ ] sp45: take a photo in the booth (the four shots through ActualCamera) and look at the printed strip
- [x] sp46: Tropics' ivy clumps (Cube.006, 644 triangles) beyond 200 m drawn with a 148-triangle version
      (QuestPerformance.IvyFar, scripts/far_meshes.py): FoliageGD in the 120-250 m band 591k triangles against 1212k,
      GPU 31.1 / 33.1 ms against 35.9 / 34.3 / 36.2 (interleaved, 72 Hz, `work/views/quest-sp46-ivyab`): about -3 ms.
      The shots show no difference (the far pillars keep their purple clumps). Beyond the far plane (250 m) the rest
      of the 9,600 clumps are not drawn at all. Check by eye in Tropics that the far clumps do not pop at 200 m
- [x] sp46-sp48: the volcano's slope before the Kiln (31 1192 2103, facing north), where the user's sp45 play ran
      at 10-20 fps: GPU 65-120 ms. The cloud rings (Cloud Ring, VolumeParticles: up to 1000 alpha-blended 30 m
      particles in 70-90 m rings) are off from sp48 (the user's call, 03.11; QuestPerformance.CloudRingsOff,
      CloudRings(true) for an A/B). Without them the slope is still 65-75 ms: render scale 0.5 gives 14 ms and a
      far clip of 80 m 19 ms (120 m: 43, 180 m: 66), so it is fill of something 80-250 m away; turning off
      W/Peak_Rock, W/Peak_Standard, FoliageGD, "Particles" or shadows one at a time each changes little. The first
      bench after arriving reads ~118 ms every time, then 65-75: compare later benches only. sp47's run was killed
      by the system's OOM reaper (Level_90, unity ~1.76 GB) after particle refills (Simulate)
- [ ] sp48: the cloud rings are gone on the climb to the Kiln: check by eye that the slope still looks right

## sp49-sp52 (03.11): the volcano's wildflowers

- [x] sp49: the slope's 65-75 ms were the wildflowers of SimpleDrawMesh ('Wildflowers', 7 pools, ~6700 instances:
      flowers of 180-610 triangles and 2001 grass planes), drawn by the game every frame with
      Graphics.DrawMeshInstanced and no culling while the player is within 100 m of the field
      ((-45, 1155, 2134) to (53, 1228, 2256)). Not in the census (no Renderer): LayerOff 0 found it (1.8M of the
      frame's triangles), Scripts SimpleDrawMesh False confirmed it: 70-83 ms -> 7.5 ms (`work/views/quest-sp49-flowers`)
- [x] sp50-sp52: QuestFlowers takes the pools over and draws only the flowers within 25 m of the camera. Slope
      105 -> 9.3 ms, inside the field 40 (game) -> 8.6 ms (sp52; Far 40 was 17-18 ms). Both eyes in the field show
      the flowers and grass in place (`work/diag/vr/sp51-flowers-eyes.jpg`). Shots: only the specks on the rocks
      25-120 m away go (`work/views/quest-sp51-look`)
- [ ] sp52: walk the flower field on the climb to the Kiln: no flowers popping in at 25 m that bother the eye
      (FlowersFar 40 for a softer edge, at +6-9 ms inside the field)

## sp54-sp55 (03.11): the user's play of sp53

- [x] sp54: the logo canvas converted in Awake - still stuck to the face (the user, sp61): the Pretitle's camera had
      no head tracking at all (no MainCamera component, so PeakVR built no rig there)
- [ ] sp63: the studio logos at the start stand in the room, in front of where you look at start (QuestPretitle's own
      tracked rig, recentred on the head; in a still headset the LANDCRAB panel shows tilted with the room:
      work/diag/vr/sp63-pretitle-grid.jpg)
- [ ] sp62: "PEAK Quest spNN by Dobutsu" in grey under the game's version, top left of the main menu (QuestCredits)
- [ ] sp54: the end screen in the helicopter over the scout sitting opposite (UI layers back in URP's own transparent
      pass with their ZTest Always; QuestTransparents forced LessEqual on them since sp30)
- [ ] sp59: the Airport's former mirror wall (x -22.4, z 78-93) with the hall's grey and blue bands, its white as
      the hall's (QuestPerformance.WallBands, WallLight 0.4; shots: work/views/quest-sp59-wall)
- [ ] sp55: one native crash at start (17:04, SIGSEGV in vulkan.adreno.so on the "Vulkan Submission" thread, GWP-ASan
      use after free, 2 s after the frame went on tile); not seen in ~10 other starts of sp54-sp59. Watch for it

## sp62-sp75 (04.11): the Airport's tiles, shadows and photo booth

- [x] sp75: the photo booth: the strip shows in front of you for its 5 s, readable, over the booth's walls; the PNG
      appears in the headset's gallery (the user, 04.11: "отлично работает", in the gallery)
- [x] sp75: the Airport's baked shadows while walking the hall: the same as before, nothing that pops or swims; the
      scouts themselves cast no shadow there (expected) (the user, 04.11: "не дергаются, всё отлично")
- [x] sp75: the former mirror wall's bands (WallLight 0.4) now that the hall has shadows: still the hall's white? No:
      darker; the user matched it live at WallLight 0.88 (sp79's default)
- [ ] sp66: the new defaults in a real climb: shadows Low (75 m) and textures High (mip 1) - no hitches, no running
      out of memory on the later biomes (texture memory 533 MB on the beach)
- [ ] **The Airport's flicker is the GPU Resident Drawer** (sp82, 05.11, live): the grille panel, the palms' trunks,
      the chess pieces, the bush showed squares and bits of grille floating in the air, frame by frame and per eye
      (video work/diag/vr/flicker5.mp4: pieces of geometry drawn at another object's place, a lattice over a bush, a
      checker by a window). `ResidentDrawer off` live: gone at once ("мерцания больше нет"). Not occlusion culling
      (off from sp80, still there), not centroid/MSAA (sp81), not LOD (lodBias 20), not the baked shadows (Use False),
      not textures (mip 2). Still to find: what in the drawer's data goes wrong (instance data of the rewritten
      shaders' DOTS path in single pass? the Airport's Splitmesh pieces?); the drawer cannot just go off: on Level_92
      without it 9-10 fps against 25 and the world judders ("ужасно"). Toggling it live broke it: after off-on-off-on
      it reported running but the level stayed at the drawer-off fps until a restart, so no per-scene switching either
- [ ] sp80: black squares sliding over the windows while turning the head inside the photo booth, gone outside it:
      probably the drawer too (not looked at again with it off)
- [ ] sp78: the beach's realtime shadow edges wriggle all the time ("вызывает тошноту"): the sun turns 0.6 deg/s
      (10-minute day). sp80's QuestSunSteps (the sun moved in 1-degree steps) was stranger still (the user): off from
      sp81 (Step 0); the players choose in the game's Shadow Distance setting (Off/Low/Medium/High; Low by default)
- [ ] sp78: a 400-550 ms frame exactly every 60 s, in the Airport and on the beach (also in sp61's log): the
      micro-freezes the user felt? Source not found yet
- [x] sp82: centroid on W/Peak_Standard and W/Peak_Clip (sp81) did not stop the blocks (the drawer did, above); kept,
      harmless
- [ ] sp82: render scale 0.85 by default (the user on the beach, live: 37-38 -> 48-49 fps, "немыльно"): the rest of
      the climb, and the foveation's coarse edge not reaching the centre
- [ ] 05.11, late: Level_92 after ~1.5 h of tests ran 14-30 fps; the headset at 47 C had dropped its memory clock
      3196 -> 2736 MHz (GPU 92-94% busy). Shadows on/off made no difference there. Measure again cool, before
      blaming a build (VrApi's Mem= and Temp= fields)

## sp86 (07.11): the FPS counter

`scripts/views/fps-counter.txt` with `scripts/quest-eyes-watch.sh sp86 2` captures the first three without a person.

- [ ] VR Settings > VR Graphics > FPS Counter switches it on and off at once, in the main menu and the pause menu
      (07.11, sp86: on and off through the config property work; the menu's row not clicked yet)
- [x] 07.11, sp86, eyes without a person: the panel shows in the main menu (the REPO port's counted but stayed hidden
      there: Camera.main was null) and comes back after the scene change to the Airport
- [ ] The panel after a change to a level
- [ ] Fuses at one depth in a worn headset (07.11: it is in both eyes, the capture alone cannot tell), drawn over the
      menus (over the world: seen)
- [ ] Readable in a worn headset at render scale 0.85 and foveation 0.5, in the game's font: size and place are
      `FontSize` and `Place` in VRFpsCounter.cs (patch 0010)
- [x] 07.11, sp86: the numbers agree with the bench (frame 13.9 against 13.92 ms, main 8.6 against 8.58)
- [ ] The setting survives a restart
