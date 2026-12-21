# Headset checks

Changes not yet seen on the headset. `scripts/quest-test.sh` lists the open ones; tick them (`- [x]`, date, what
was seen) or move a failure into an issue.

Older sections (before 09.11, stages 1-3 and sp24-sp86): docs/headset-checks-archive.md.

## sp120r-uni (27.11): one APK for Quest and Pico (foveation off on a Pico, SpaceWarp's frame cap)

Release, default XR settings (foveation and SpaceWarp features in the build), `work/build/peak-quest-v2-sp120r-uni.apk`,
then ovrport: `work/pico/peak-pico-sp120r-uni-ovrp3.3.0.apk`. Stereo table identical to sp118r (0.1.1). New:
patch 0019 (on a Pico, or with `<persistent>/PeakVR/no-foveation`, the OpenXR foveation feature is switched off before
XR starts and the level stays 0) and `QuestSpaceWarp`'s Pico cadence (half the display rate, vSyncCount 0, as REPO's
1.5.x). Pico detection: `SystemInfo.deviceModel` contains "pico".
- [ ] Quest 3, the ovrport APK: starts, stereo right, foveation on (`[PeakVR][Foveation]` level 0.5 after 5 s),
      SpaceWarp on, no `Pico` lines in the log
- [ ] Quest 3, the ovrport APK with `files/PeakVR/no-foveation`: `[PeakVR][Foveation] off: PeakVR/no-foveation` and
      `OpenXR feature FoveatedRenderingFeature off`, the game starts and looks right (the Pico's path)
- [ ] Pico 4: starts (the 12.11 crash was the foveation feature), `[PeakVR][Foveation] off: Pico (...)`,
      `[QuestSpaceWarp] Pico: display 72 Hz, frame rate capped to 36`, the light profile; PxrMetric FPS
- [ ] Pico 4 Ultra: the same, the cap at the display's rate / 2 (72 Hz asked by QuestRefreshRate: 36)

## sp119r-huddiag (25.11): the left hand's line to the right wrist's item slots

The user's report: pointing the left controller at the right wrist's slots shows no line and picks nothing (seen on
the 18.11 build, PeakVR 97d6f0a). The code is upstream's, unchanged by our patches; the temporary patch
`patches/peakvr/0018-hud-pointer-diag.patch` logs `[PeakVR HUD-DIAG]` lines (scripts/quest-logs.sh) while the left
hand is near the right wrist. sp119r-huddiag is also the first PeakVR 2.0.0 build on the headset (see sp118r below).
- [x] the user points the left hand at the slots and presses the left trigger. **26.11: works on PeakVR 2.0.0**:
      77 hits (`hit=PeakVR HudCollider ... onCell=True line=True`, slots 0-3), no exception; "всё отлично работает"
      (the user). The bug was in the 18.11 build (97d6f0a) only. The log also shows why the line is off most of the
      time: the right wrist's canvas is shown only while it faces the camera (`right=off(back-facing)`), and the
      first-launch setup and calibration screens hold the pointer (`pointerCanvas=Initial VR Setup`) while open.
- [x] patch 0018 removed (26.11), never committed

## sp118r (21.11): PeakVR 2.0.0 (upstream fbcac58, was 97d6f0a)

Release build of branch peakvr-2.0 (`work/build/peak-quest-v2-sp118r.apk`). Upstream's 13 new commits; our patches
rebased: 0005 (16:9 menus) and 0017 (trigger without the grip) dropped as upstream does the same now, 0014 and 0016
extended (new `attachVel` reads, the banana peel / cloud fungus / shelf shroom fields through plain reflection).
- [ ] the first-launch setup screen (new, `InitialSetupPrompt` in the main menu): shows, can be answered with the
      controllers, does not come back on the next start. **26.11 (sp119r-huddiag): shows and answered with the
      controllers** ("experienced comfort preset", then VR Calibration); the next start not seen yet
- [ ] the main menu, the settings and the pause menu at 16:9 (upstream's `VRCanvasSize` in place of our 0005): the
      settings' names not hidden behind their fields; the HUD and the loading screen the right size
- [ ] the rescue hook from a slot fires with the right trigger without holding the grip (upstream's `IsInHand` in
      place of our 0017)
- [ ] climbing by hand and on vines (0014 rewritten): the vine slide when holding a vine with both hands
- [ ] new: cooking by hand (the line to the fire), the helping hand to a friend, the backpack thrown, the glider and
      parasol in the left hand, rope climbing by hand; the banana peel / cloud fungus / shelf shroom carried in a hand
      do not go off (0016's new fields)
- [ ] with a PC friend on PeakVR 2.0.0: each sees the other's hands, fingers and climbing pose; an item in the
      Quest player's left hand cannot be taken by the friend
- [ ] the frame rate as in sp117r (the Airport, the beach): the new per-frame code (hands, IK stream, poses)

## The players' builder (18.11, PEAK-Quest-test.apk from a full builder run, installed by the builder)

Installed 18.11 17:05-17:19 by `QuestBuilder.Cli install` over the dev build (same signature, saves kept), the seven
level bundles pushed to `files/maps` with their `.stamp` files. Not started yet: the Quest asked for its controllers.
- [ ] the game starts, the main menu and the Airport as in sp117r
- [ ] an expedition loads its level from the pushed bundles (the day's map; Roots/Mesa)
- [ ] the room code, Steam login and a friend on PC (the APK's version is the game's, 3.1.0--logFile)

## sp94 (09.11): no hitches, SpaceWarp, the Airport out of the drawer

For a person in the headset. sp93's numbers without one are in `docs/next-session.md` (09.11).

- [x] **09.11, sp94r, the user: on the beach the FPS counter jumps between 43 and 60.** The hitches' fix is in, the
      frame rate still wanders with the view (the beach measured 45-47 at the pinned spot)
- [ ] (the feel) The levels without the hitches (five to six dropped frames a second until sp92): does walking and turning on
      the beach feel smoother than in sp82-sp87? The FPS counter's `max` should stay near the frame time
- [x] **09.11 23:42, sp94r, the user: "with it the whole world shakes and blinks, horribly".** Switched on in the
      main menu, then into the Airport (the log: `[QuestSpaceWarp] on: ok`, a steady 36 fps). Not just the hands
      or the edges: the whole world. The offline checks could not show it: `quest-eyes.sh` captures the game's own
      frames, never the ones the headset makes between them. Unusable as it is; stays off by default
- [ ] VR Settings > VR Graphics > **SpaceWarp** on (off by default): the game at 36 frames a second, the headset
      making the frames between. In the Airport, on the beach and in Alpine the counter should read a steady 36
      - [ ] turning the head and walking with the stick: is the world steady, or does it wobble or tear?
      - [ ] the hands, a held item, the rope while climbing (close and fast: where SpaceWarp shows first)
      - [ ] the menus and the FPS panel (drawn without motion vectors: they may judder against the world)
      - [ ] leaves, grass and smoke (cut-outs are solid cards in the motion pass, particles have none)
      - [ ] better or worse than the same place with it off (47-52 fps, 25-30 stale frames a second)?
- [x] **11.11 17:26-17:35, sp96-asw1 (branch `spacewarp`: the app space pose no longer handed over), the user,
      switched live with `quest-diag.sh invoke PeakQuest.QuestSpaceWarp.*`:**
      - main menu, SpaceWarp on: calm while turning and nodding
      - the Airport: **shakes** (the rig moving 4.5 mm a frame on average, a steady 36 fps)
      - `RightHandedNdc True` (motion vector y flipped): shakes **more**, so y up (left-handed NDC) is right; put back
      - **`Passes False` (the XRMotionVectors pass off on every material): "now everything is great"**. The
        headset then reprojects from the head's motion alone. The hands and a held item jitter a little: "a small
        price for smooth frames in the rest of the world"
      - the beach: a level load brings its materials with the pass on (1281 materials, not 560); off again, the
        beach "all great" at 32-34 fps of 36
      - So the shaking comes from what our motion vector pass writes for the static world, not from the pose or the
        y axis. Not yet tried: `AppSpace True` with the passes off
- [x] **11.11 19:43-19:50, sp96-asw2 (the objects' pass off by QuestSpaceWarp itself), the user, SpaceWarp on
      in VR Graphics, nothing switched from the Mac:** the Airport "all great" (560 materials off, a steady 36), the
      beach steady (888 materials off 9 s after the load, 32-36 fps). Freezes on the beach: a 0.86-0.9 s frame
      exactly once a minute (19:47:27, 19:48:27, 19:49:27). Not SpaceWarp: sp94-sp95's logs show the same
      once-a-minute frame at about 0.5 s without it (at 36 fps it costs more). Suspect: the once-a-minute scans
      (QuestPerformance.ScanSchedule, PeakVR's VRSceneScan, patches/peakvr/0011) falling in one frame
- [ ] The setting switches live, both ways, and survives a restart
- [x] **09.11, sp94r, the user: in the Airport all is fine, nothing flickers.** The Airport's renderers out of the
      GPU Resident Drawer (`AirportOutOfDrawer`) end the flicker
- [ ] The Airport's flicker (the black and white mask of squares on the grille panel, the palms, the chess pieces,
      the bins): gone with the Airport's renderers out of the GPU Resident Drawer? `call
      PeakQuest.QuestPerformance.DrawerInclude *` puts them back for a comparison (then `AirportOutOfDrawer False`,
      or it takes them out again within a minute)
- [ ] The photo booth's black squares over the windows (04.11): still there?
- [ ] The amulet statues' glows, the volcano's cloud rings (off) and the wildflowers on the slope before the Kiln:
      as before (their scans run after a scene load or a new segment now, not every 5 s). The flowers must not
      come back in thousands: the slope at 9 ms of GPU, not 100
- [ ] The STEAM button in the main menu after quitting a level to the menu (its search runs for 20 s after a scene
      load now)
- [ ] The arms the spiked balls swing on (PeakVR's hazard layer fix, scanned after a scene load or a new segment
      now): visible

## sp96-asw15 (12.11): the far plane at 1000 m, the thorns thinned

For a person in the headset. The numbers without one are in `docs/next-session.md` (12.11).

- [ ] The mountain from the beach, Alpine's rock tower, Caldera's tower, Tropics' wall: there from the start, nothing
      appears out of the air while walking towards them
- [ ] The 250 m line: small things (bushes, mushrooms, small rocks, cacti) and foliage appear at 250 m; does it catch
      the eye on a walk?
- [ ] Tropics' thorn bushes from close by: every fourth spike is left (`call PeakQuest.QuestPerformance.SpikesThin 0`
      for the game's own); bare, or fine?
- [ ] Tropics looking at the rock wall from the dune: no drop to 8-12 fps (it was 140 ms a frame with the far plane out)
- [ ] Nothing hangs in the air and nothing is missing where a level's parts move (platforms, bridges)
- [x] VR Graphics > View Distance (sp96-asw18): the user picked 400 m in play (13.11), the far plane followed.
- [x] View Distance: the choice survives a restart (13.11, by the log: the relaunch of asw18 and the install of
      asw19 over it both started with `far clip 400`)
- [ ] View Distance: the old slider Far Plane Culling Distance is gone from the page
- [ ] sp96-asw19, control scheme auto-switch off under XR: hands, buttons, menus and the HUD's button prompts as
      before (the log: "control scheme auto-switch off"); InputUpdate under 0.5 ms in a live `cpu` profile

## sp96-asw19-climb (13.11): PeakVR's own hand climbing (upstream d584198, branch upstream-climb)

Build: `work/build/peak-quest-v2-sp96-asw19-climb.apk` (release; sp96-asw19 + PeakVR upstream after v1.6.0, five
commits of 11.11 by Andrey04o: hand climbing on walls, ropes, vines, handles and pitons). Setting: Immersive > Hand
Climbing (on by default). The bake: 13 new patch classes, 9 more game methods, ILVerify no new errors.

First try (13.11, asw19-climb): the body lay on the ground, dragged, did not obey: VRHandClimb's static
constructor threw under IL2CPP (AccessTools.FieldRefAccess, 81k exceptions). Fixed by patch 0014,
build `work/build/peak-quest-v2-sp96-asw20-climb2.apk` (spacewarp asw20's project + the fix).

- [x] asw20-climb2: no NotSupportedException in the log; the body stands and walks as before (13.11, the user:
      "всё ок было"; Airport -> Level_100, the only errors one DebugUIHandler.RefreshConsole at start and one
      Bodypart.Drag at the spawn)

- [ ] A wall: squeeze a grip near the rock, the hand holds on and is drawn on the rock; pulling with the arms climbs;
      letting go of both grips releases
- [ ] The stick and the trigger still climb the game's way; a grip with no wall in reach still picks up / drops
      (right grip = interact, left grip = drop)
- [ ] A rope (the Rope Spool's, the level's ropes), a vine in Tropics, a piton / climbing handle: grab and climb
      hand over hand; a wall grab while holding a rope
- [ ] Out of stamina: the climb stops as with the stick
- [ ] Sounds: the grab, the climb, the rope and the vine as the game's
- [ ] No frame cost: a `cpu` profile while climbing, main thread as without (the hands cast spheres each frame)
- [ ] A PC friend (PeakVR 1.6.0 or vanilla) sees a normal climb, no rubber banding
- [ ] 14.11 sp96-lt5: the Scoutmaster's effect as an on-tile overlay (`QuestPerformance.Scary = "overlay"`, the
      default; `PeakQuestScaryOverlay.shader`): darkening with the distance and grain, no posterization. Measured
      (Level_102's beach, he 12 m away): 0.8 ms of GPU against the game's pass's 10.8 ms. To judge by eye in the
      headset: does it read as the game's effect (snapshots `work/diag/vr/lt5-scout-*-eyes.jpg`); "full" is the
      game's own pass, "off" none.
- [ ] 14.11 sp96-lt7: in the Roots small objects and foliage are hidden beyond 100 m, not 250 m (`QuestBiome.RootsFar`;
      `call PeakQuest.QuestBiome.SetRootsFar 0` for the level's own). No difference in shots inside the forest; to
      look at in the headset: open views (from a height, across a clearing) for things appearing at 100 m.
- [ ] 14.11 sp96-lt6: spiders and beetles are moved out of the level's root object (`QuestMovers`): they must still
      drop, grab, be hit and vanish with their segment as before (`call PeakQuest.QuestMovers.Set False` puts them back).

## SpaceWarp on by default (2026-11-16, patch 0012, build sp98r)

The user's call. `work/build/peak-quest-v2-sp98r.apk` (release, in `quest-kit/`); not installed anywhere yet, the
headset has sp97r with it off.

- [x] 18.11, the user (sp101r onwards, now sp117r): SpaceWarp works.

- [ ] A fresh install (no PeakVR settings file): the log has `[QuestSpaceWarp] on: ok` without touching the menu,
      the counter reads 36 in the Airport and on the beach
- [ ] An update over an older build keeps what the settings file holds (`SpaceWarp = false` written by the older
      build stays off: switch it in VR Graphics once)
- [ ] VR Graphics > SpaceWarp off: back to the game's own frame rate at once
- [ ] A Pico build (`PEAKQUEST_XR=nospacewarp`): the log has "no SpaceWarp feature in this build", nothing else changes

## Pico (2026-11-12, converted from sp96-asw8; no Pico headset has run it)

`docs/pico.md`. Builds: `work/pico/peak-pico-sp96-asw8-ovrp3.3.0.apk` and `...-noasw-ovrp3.3.0.apk` (SpaceWarp's
extension left out). Install with `adb install -g` (the microphone prompt at start crashed the other ports on Pico).
12.11: a tester's Pico 4 (system 5.9.9) crashed in the Vulkan driver at start with the sp96-asw8 builds: they are
development builds, whose debug-utils calls the driver does not survive (docs/pico.md). Use release builds only;
sp94r-noasw (release) then died on the first XR frame in VKGpuProgram::Prepare; 13.11 `peak-pico-sp96-asw19-nofov-noasw` (no foveation, no SpaceWarp) STARTS on the Pico 4 and shows the main menu; kit `/Volumes/Time Machine/PEAK VR/pico-kit`.

- [ ] Starts as a VR app (not a flat window) and reaches the main menu, on a Pico 4 and on a Pico 4 Ultra; if the
      Pico 4 dies at launch, the `-noasw` build
- [ ] Controllers: the menu's pointer, sticks, grip, trigger, both menu buttons (ovrport maps the Touch bindings)
- [ ] The Airport and a level load (the level bundles in `files/maps`), the picture in both eyes is whole (the on-tile
      frame, MSAA 4x, the depth read on tile, foveation)
- [ ] No GPU hang in the main menu on a Pico 4 (`kgsl-3d0: GPU hang detected`)
- [ ] VR Graphics > SpaceWarp on: logcat `PxrMetric` shows `FPS=36/72` (or 45/90) and `AppSW=on`; is the world
      steady while turning and walking?
- [ ] Frame rates in the Airport, on the beach and in Tropics (the FPS counter in VR Graphics)
- [ ] The Steam login page, a room with a PC friend, voice both ways

## Pico 4 Ultra build with SpaceWarp (16.11, peak-pico-sp98r-ultra, a tester's headset)

- Starts to the main menu on a Pico 4 Ultra (system 5.11+), no crash on the first VR frame.
- SpaceWarp on: `PxrMetric` FPS 36/72; no smeared or doubled edges on turning the head and on moving things
  (else the y convention of the motion vectors, `QuestSpaceWarp.RightHandedNdc`).
- `install.sh/.bat` with both APKs in the folder picks the Ultra one there and -noasw on a Pico 4.

## Non-Latin text (16.11, sp100r: TmpFontAtlasFix gives the dynamic fonts Alpha8 atlases)

- [x] 17.11, sp108r, the user: Russian works.
- Russian (game language) on the main menu's signs, the loading screen and the settings: letters, not black boxes.
- Chinese / Korean the same (Noto Sans SC/TC, Binggrae).
- The prepare log lists 8 fonts (`[TmpFontAtlasFix]`); Latin text unchanged.

## Text fields with PeakVR's keyboard (16.11, sp101r: QuestInputFields)

- [x] 18.11, the user (sp117r): the room code typed with PeakVR's keyboard joins the PC friend's room. Quest only;
      the Pico line below is still open.

- Main menu > join with a code: the field takes the typed letters, Enter closes the keyboard, Join joins.
- No "Oculus overlay keyboard is disabled" in the log; `[QuestInputFields] system keyboard off for N text fields`.
- The same on a Pico (the tester's Ultra), and the in-game chat if it has a field.

## Upstream PeakVR 1bc04ff (17.11, builds sp102r and sp102)
Thirteen upstream commits after d584198: items grabbed by hand (nearest point, either hand), thrown with the hand's
motion (the last 3 samples give the direction), finger poses, smoothed hands, separate poses for each hand and the legs
(legs on walls, dyno launches), an item turned with two hands. Patch 0014 regenerated (FieldInfo in place of
FieldRefAccess). A Level_102 run of sp102 showed no IL2CPP exceptions; none of it was tried by hand.
- [x] 17.11, sp108r, the user: the new hands are fine, except **the conch (Shell Big)**: not taken fully into the
  hand, it hangs in the air at a distance and the laser leads to it from the other hand. Upstream af4c4be fixes
  exactly this (the grip's nearest point took colliders of the item's hidden mesh variants): PeakVR at 97d6f0a in
  sp109r
- [x] 18.11, sp117r, the user: works — grab an item lying on the ground with the right hand, then with the left; it comes from the point you touched
- [x] 18.11, sp117r, the user: works — throw an item by swinging the hand: it flies the way the hand moved
- [x] 18.11, sp117r, the user: works — fingers curl around items and handholds
- [x] 18.11, sp117r, the user: works — climbing a wall: the legs follow the wall; a dyno launch works
- [x] 18.11, sp117r, the user: works — an item held in two hands turns with them
- [x] 18.11, sp117r, the user: works — vine climbing by hand still works (patch 0014)

## The user's small bugs and the Tropics (17.11, sp104r-ht..sp107r-ht; the user's build: sp107r, installed)
- [x] 17.11, both eyes captured during an Airport-to-Level_102 load (sp104r-ht): the loading screen on a plain
  cover, no terminal behind it, also in the 9.6 s frozen frame (patch 0015)
- [x] 17.11, sp108r, the user: the loading screen is fine (patch 0015)
- [ ] the loading screen comes back ahead when a new camera takes over (the level's)
- [ ] after the load, the world shows again (the camera's culling mask restored), also when loading back to the
  Airport and to the title
- [ ] the throw's charge bar: the fill stays inside the bar, grows from the bottom up (QuestThrowBar; applied in the
  Airport and every level of the night's runs: "[QuestThrowBar] the throw bar's fill is the bar's own shape")
- [x] 17.11, both eyes captured at the start of sp107r-ht: the first logo (Landfall and Aggro Crab, white on black),
  then the second (QuestPretitle: those images off GD/UIScreenMesh onto the default UI material, the panel at
  3.5 m, the logos rewound 1.5 s after the head's pose)
- [x] **17.11, sp108r, the user: the logos start, are cut short and start again**, then play through: the
  rewind 1.5 s after the head's pose was seen. sp109r: held at their first frame until a second after the pose
- [ ] sp111r: the logos play once from the start, without a restart; the first logo's size and look (without the game's pull effect it is small and plain); the
  logos' sound in step after the rewind; the second logo not cut short before the title
- [ ] the Tropics with small things and foliage to 100 m (QuestBiome.TropicsFar): no foliage popping in near the
  route, faster in Level_96, 102, 105, 106, 121
- [ ] a release build without the original shader copies (26 MB smaller): no pink or missing materials
- [x] **17.11 ~12:50, sp107r, the user: the Airport's baked shadows are gone.** The game's log: the Airport's
  loading ended at 12:47:20.452, the bake ran at 20.466 while the loading screen was still fading out; patch 0015
  leaves the main camera only the screen's layers while it is opaque, the bake camera copies that mask, so the map
  had no casters (and URP's own shadows are off in the Airport). sp108r: the bake waits for the game's LoadingScreen
  to fade out (`[QuestStaticShadows] waited N s for the loading screen to go` in the log)
- [x] 17.11 12:58, sp108r, the user: "everything is fine, the shadows are there" (the walls' white too). The log:
  `waited 3.0 s for the loading screen to go`, then the bake. Still to see: after a level and back, after the title
- [ ] sp108r: the Airport's shadows after coming back from a level and from the title

## Upstream PeakVR 97d6f0a (17.11, sp109r; the user's build: sp111r)
Six upstream commits after 1bc04ff: left-hand interaction and aim, a VR simulation (desktop only), the immersive
backpack (items taken from and put into the backpack by hand), hidden-mesh items held right, left-hand animations for
backpack items, no wall grab while taking an item. Patch 0016: five FieldRefAccess uses (Item.SetState's ground mass
fix, the rescue hook, the left hand's use animation) as plain reflection.
- [x] 18.11, sp117r, the user: works — the conch (Shell Big) held in the hand, with either hand
- [x] 18.11, sp117r, the user: works — the backpack: reach over the shoulder, take an item out, put one in
- [x] 18.11, sp117r, the user: works — items used from the left hand (eat, drink, the rescue hook), aim from the left hand
- [x] 18.11, sp117r, the user: works — nothing that worked in sp108r broken: climbing by hand, vines, throwing, two-hand rotation

## Loading (17.11, sp111r: collision meshes baked at build time, the foliage scan in slices)
- [ ] items behave as before when dropped, thrown and stacked (their convex colliders now cooked by the build)
- [ ] the main menu: no foliage popping in the background level over its first seconds

## The far plane's buffer (17.11, branch Dobutsu/Distance; not built yet)
The user: at 250 m the edge of the view sliced things right in front of the eyes and moved with every turn of the
head (the camera's far plane is flat). Now the plane stands `QuestPerformance.FarBuffer` (30 m) beyond the view
distance, and small things and foliage end at the view distance itself by their distance from the eye (whole,
whichever way the head turns). `call PeakQuest.QuestPerformance.SetFarBuffer 0` restores the old plane for an A/B.
- [ ] at View Distance 250 m: turning the head on the beach and on a ridge, no thing near the edge cut in half or
      popping in and out with the turn (small things may still appear and vanish whole as the player walks)
- [ ] the big rocks and the mountain's pieces: their cut is 30 m further out, still flat (expected)
- [ ] the frame rate on the beach and in the Tropics as before (the plane's extra 30 m draws big things only)
