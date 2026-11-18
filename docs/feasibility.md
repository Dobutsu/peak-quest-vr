# PEAK + PeakVR on a Meta Quest 3 without a PC: feasibility

Stage 0 of the port, 2026-10-22. Game: PEAK 2.6.b (Steam build 25739797). Mod: PeakVR 1.6.0 by Andrey04o
(GPL-3.0, a fork of DaXcess's LCVR), tested by its author on 2.6.b.

## In short

| Area | Finding | Verdict |
| --- | --- | --- |
| Engine | Unity **6000.3.15f1**, Mono, URP. The exact editor installs from Unity Hub. | ok |
| Mod into the game | All 35 Harmony patch classes bake into the game's IL; ILVerify reports 0 new errors | done |
| Assets | AssetRipper 2.0.0 exports the project (47,502 assets, 14 GB) with 153 unreadable URP components and no PlayerSettings | ok, small fixes |
| Shaders | Exported as dummies, but the game ships **Vulkan** (SMOL-V/SPIR-V) code for every shader next to DX11 | ok, work in stage 2 |
| Multiplayer | Photon with **no custom auth**; vanilla has **join by room code**; an anonymous client reaches the game's Photon app | very likely ok, live join not yet checked |
| Performance | Each level has 75k–115k mesh renderers and ~20k LOD groups, but only one mountain segment is active at a time | **main risk** |

Recommendation: go. The multiplayer side is easier than in the REPO port. The open question is GPU and CPU cost
on the Quest, which only a flat APK on the headset (stage 1) can answer.

## Engine and build

- `PEAK_Data/data.unity3d` (1.4 GB, UnityFS) holds all serialized files; `resources.resource`, `sharedassets*.resource`
  hold audio and textures. `ScriptingAssemblies.json` lists Mono assemblies (`Managed/`), so the game's code is IL
  that Unity can recompile for ARM64 (IL2CPP), as in the REPO and Lethal Company ports.
- Packages worth noting: URP 17 with the GPU Resident Drawer on (`m_GPUResidentDrawerMode: 1`), HBAO.Universal,
  sc.posteffects, LightVolume, VFX Graph, Addressables, Cinemachine, Localization, Odin serialization, Photon PUN 2 +
  Voice, Steamworks.NET, EOS (console crossplay), Unity GDK.
- Windows native plugins and what replaces them on Android:

  | Plugin | Used for | Android |
  | --- | --- | --- |
  | `steam_api64` | Steamworks.NET | not loaded: the game runs with Steam off (see below) |
  | `EOSSDK-Win64-Shipping` | Epic crossplay (consoles) | not loaded; crossplay stays off |
  | `opus_egpv`, `webrtc-audio`, `AudioIn` | Photon Voice codec, DSP, mic | `libopus_egpv.so` (REPO's `build-opus-android.sh`), DSP off, Unity Microphone |
  | `MemoryWrapper-x64-*` | PortningsbolagetMemory | to check in stage 1 (stub if Windows-only) |
  | `lib_burst_generated` | Burst | Burst compiles for ARM64 in the build |

- URP asset: Universal Renderer in Forward+ mode (`URP_Renderer`, `m_RenderingMode: 2`), HDR, render scale 0.8 with an upscaler,
  2048 shadow map, 2 cascades, 200 m shadow distance. All of this gets a Quest profile in stage 1.

## PeakVR baked into the game

`scripts/bake.sh all windows` + `scripts/verify-bake.sh`: 35 patch classes applied, 0 failed. Baked methods:
Assembly-CSharp 48, Unity.RenderPipelines.Core.Runtime 4, Zorro.ControllerSupport 2. ILVerify reports no error kinds that
the originals do not already have.

PeakVR has no `<Mod>Patch` attribute or `HarmonyPatcher` class like LCVR. It calls `Harmony.PatchAll` from
`Plugin.Awake`, so the baker applies every class Harmony would process, and drops that call from the baked mod.
There is no Universal/VR split: the patches check `Plugin.VrEnabled` themselves.

Dependencies that ship with the mod and go into the APK: PEAKLib.Core and PEAKLib.UI (MIT), Unity XR Management,
OpenXR, XR Interaction Toolkit, XR Core Utils, SpatialTracking (as packages in the Unity project), and the `peakvr`
asset bundle. On Android, the Windows parts (user32/kernel32/advapi32 P/Invokes, OpenVR backend, the preloader and
its runtime-deps loading) are replaced through platform overrides, as `LCVR.Standalone` does in the Lethal Company port.

## Assets

`scripts/export.sh` (AssetRipper 2.0.0, the newest release): 47,502 assets exported. Problems:

- `PlayerSettings` (type 129) is 4 bytes short for 6000.3 and is not exported. The build writes its own.
- 104 `DecalProjector`, 48 `UniversalAdditionalLightData`, 1 `UniversalRenderPipelineGlobalSettings`: script layout
  mismatch, so these components come out with defaults. Light data defaults are mostly fine; decals need their
  fields restored (from the original files with UnityPy) in stage 1–2.

`scripts/inventory.py`: 274 shaders, 10,416 materials, 102 of the shaders are the game's own. A few shaders cover most
materials: `W/Vine` 9,481 (likely per-instance copies), `W/Peak_Standard` 260, `W/Character` 135,
`GD/FoliageGD` 67, `W/Peak_Rock` 66; the rest are particles, water, post effects and one-offs (1–20 materials each).

## Shaders

AssetRipper's free build writes dummy shaders (white, `DummyShaderTextExporter`). Every shader in PEAK carries
compiled code for two platforms: 4 (D3D11, DXBC) and 18 (**Vulkan**). The Vulkan programs are SMOL-V compressed
SPIR-V (e.g. 220 modules in `W/Peak_Standard`). Decoding SMOL-V gives SPIR-V, and SPIRV-Cross turns it into
readable GLSL/HLSL. That is the shader's real logic, which beats rebuilding looks from screenshots as in the REPO
port. Two ways to use it in stage 2:

1. Use the logic as the reference for hand-written URP shaders for the top shaders, plus generated stand-ins for the
   one-offs.
2. Check whether the Vulkan programs can be carried over as they are (they target desktop Vulkan; Quest's Adreno
   740 supports Vulkan 1.1+ but not every desktop feature).

Option 2 is unlikely to be enough. PeakVR forces `OpenXRSettings.RenderMode.MultiPass` (`OpenXR.cs:658`) because
of URP XR bugs on PC, so the game's programs have no stereo instancing variants. On the Quest, multi-pass draws
the scene twice; single pass instanced (multiview) needs every custom shader rebuilt with stereo support. So the
plan is option 1, with the SPIR-V logic as the reference.

## PeakVR on Android

Details in `docs/peakvr-android.md`. Removed or replaced: the Win32 P/Invokes (window focus, registry runtime scan,
elevation check), the whole OpenVR backend and SteamVR lookups, the desktop mirror (`XRMirror`), command-line flags,
BepInEx paths for config and the `peakvr` bundle. Kept: OpenXR start through XR Management created at runtime
(as LCVR does), with the Oculus Touch / Meta Quest Touch Pro profiles plus a foveation feature. Quest defaults to
change: render mode multi-pass → single pass instanced, LOD bias 2.5 → ~1, foveation 0 → on (needs
XR_FB_foveation, which did not work through `XRDisplaySubsystem` in the Lethal Company port), HBAO off (already the
default).

## Multiplayer

Read in the decompiled code (`work/decompiled`):

- `NetworkingUtilities.ConnectToPhotonNetwork`: `AuthValues = { AuthType = None, UserId = GetBestUserID() }`,
  `GameVersion = Application.version`, `AppVersion = "2.6"` (major.minor). There is **no Steam ticket** in the Photon
  login, unlike REPO.
- `GetBestUserID` uses the SteamID when Steam runs, otherwise a random uint kept in PlayerPrefs. The non-Steam path
  is part of the game.
- Matchmaking is behind `IMatchmakingAPI`: `SteamLobbyAPI` or `NoMatchmaking`, chosen by the player tag `NoSteam`
  (`NetCode`). With that tag `GameHandler` also skips `SteamLobbyHandler`, `SteamAuthTicketService` and
  `SteamManager`. The only Steam call left on the startup path is `SteamFriends.GetPersonaName` (nickname), which
  gets a patch.
- Steam lobbies only carry the Photon room name, region and version. A friend's client asks for the room name over
  lobby chat and then joins the Photon room. `PlayerIsInLobby` has no callers, so a host does not drop players who
  are not in its Steam lobby.
- Vanilla has **join by room code**: main menu → `MainMenuJoinRoomPage`. The host's pause menu shows the code (the
  Photon room name) with a "Copy room code" button. The region is the code's first letter (`Utilities.CodeToRegion`).
- `tools/PhotonProbe`: an anonymous client (no Steam, AuthType None, the game's AppId and AppVersion 2.6)
  reaches `ConnectedToMaster` in the `eu` region.

Plan (outdated by PEAK 3.0, see roadmap B1: Photon now takes only a Steam ticket): first release joins by room
code; Steam is not needed on the headset at all. Steam lobby join and invites
(SteamKit2, as in REPO) are optional later. Still to check live: a vanilla PC host in CrossOver, the probe joins
by the code, and the host's game keeps running when a non-Steam client joins.

`CurrentPlayer.Tags` is an engine API (UnityEngine.MultiplayerModule, Multiplayer Play Mode). On the Quest its call
sites in the game get redirected to a list with `NoSteam`, with the same call-site hook the baker uses for native
engine methods.

## Performance

Scene files (`Level_0` … `Level_20` are pre-built daily mountains):

| Scene | Mesh renderers | LOD groups | Particle systems | Lights |
| --- | --- | --- | --- | --- |
| Airport (lobby) | 1,215 | 110 | 46 | 4 |
| a typical level | 75k–115k | 15k–28k | 460–2,200 | 8–17 |

There is no Unity Terrain; the whole mountain is meshes with LODs. `MapHandler` keeps one segment (biome) active
and turns the previous one off, so roughly a fifth of each level is live at a time. The game also has its own
`LightCuller`, `ParticleCuller`, `ParticleCountCuller` and `LodQuality`. On PC it relies on the GPU Resident
Drawer for this many objects; whether that path works and pays off on Quest Vulkan has to be measured.

Risks in order:

1. CPU: culling and LOD selection for ~20k renderers per segment, plus Photon and physics.
2. GPU: foliage (alpha-tested, as in Lethal Company's trees, ~6–8 ms there), long view distances on open slopes,
   transparent particles (storms, fog), HBAO and post effects (to drop).
3. Memory: 1.8 GB install with 200k GameObjects per level; Lethal Company was already at the LMK limit with ASTC.

## Next steps

1. Live join test by room code (needs the user to host PEAK on the Mac in CrossOver).
2. Stage 1: Unity 6 project from the export, Android build with Steam off, flat mode on the headset; first numbers
   from `quest-gpu.sh`.
3. Stage 2 can start in parallel: a SMOL-V → SPIR-V → SPIRV-Cross dump for the top shaders.

## How to reproduce

```
scripts/export.sh                                   # work/game -> work/export/ExportedProject
work/tools/venv/bin/python -I scripts/inventory.py work/game --json work/inventory/inventory.json
scripts/bake.sh all windows && scripts/verify-bake.sh all windows
dotnet build -c Release tools/PhotonProbe && dotnet tools/PhotonProbe/bin/Release/net8.0/PhotonProbe.dll [<room code>]
```

`work/game` is a copy of the PEAK install from CrossOver (`Bottles/Steam/.../steamapps/common/PEAK`); `work/tools`
links to the REPO port's tools (AssetRipper 2.0.0, ilspycmd, ILVerify, Python venv with UnityPy).
