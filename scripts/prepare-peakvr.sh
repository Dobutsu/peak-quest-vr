#!/usr/bin/env bash
# PeakVR as the Quest build uses it: external/PeakVR (upstream v2.0.0, fbcac58: hand climbing, items grabbed and
# thrown by hand, finger poses, the immersive backpack, cooking, the friend's helping hand, the first-launch setup
# screen, hands and poses sent to the other players; untouched) plus patches/peakvr/*.patch, built in
# work/peakvr-src against the game copy in work/game. The release zip in work/downloads/PeakVR-1.6.0 (RuntimeDeps,
# asset bundle) is still used: 2.0.0's zip has the same files apart from the two DLLs.
#   scripts/prepare-peakvr.sh   -> work/peakvr-src/artifacts/bin/PeakVR/release/com.andrey04o.PeakVR.dll
# Patches (in order):
#   0001-android-standalone  Quest build: no Win32/registry/OpenVR/desktop mirror, single pass instanced, OpenXR features
#                            added to the APK's (first draft by Antigravity on the model of the Lethal Company port's LCVR patch)
#   0002-multipass-switch-on-quest  single pass instanced on the Quest, multi-pass when <persistent data>/PeakVR/
#                            multi-pass exists (for bisecting and A/B)
#   0003-quest-graphics-defaults  Quest defaults: no Foreground UI (garbles the frame), no depth prepass, lodBias and
#                            far plane as the Quest build measured them
#   0004-peaklib-ui-hooks-baked  PEAKLib.UI's MonoDetour menu hooks (VR settings in the main and pause menus) as
#                            Harmony patches the bake can bake, each calling PEAKLib.UI's own hook method
#   (0005-menus-16x9-on-quest dropped with 2.0.0: upstream's VRCanvasSize gives every VR canvas a 16:9 size itself)
#   0006-head-bob-setting   Comfort > Head Bob (0 by default, as in the REPO port): on the ground the view's height
#                            above it is smoothed, so the head bone's bob with every step does not shake the view
#   0008-foveation-feature-once  no second instance of OpenXR's foveation feature when the build enabled it
#                            (QuestXRSetup.cs; PEAKQUEST_XR=nofoveation builds without): the two hooks call each
#                            other until the stack overflows
#   0009-quest-foveation    "Foveated Rendering" 0.5 (medium) by default on the Quest (fixed foveation, docs/roadmap.md C3),
#                            held at 0 for the display's first 5 s: on from the start of XR it garbles the frame
#   0010-fps-counter        VR Graphics > FPS Counter (off by default, as in the REPO port): FPS, frame time, slowest
#                            frame, main thread's time on a small panel at the head camera
#   0011-no-timed-scene-scans  no walk over every object of the scene on a timer (the remote binoculars' every second,
#                            the hazard layer fix's every 5 s, the foliage distance's every 3 s: ~20 ms each in a
#                            level on the Quest): after a scene load or a new segment, then once a minute
#                            (VRSceneScan); binoculars from the game's own lists of items and scouts
#   0012-spacewarp-setting  VR Graphics > SpaceWarp (on by default since 16.11): the port's QuestSpaceWarp reads
#                            it and switches Application SpaceWarp
#   0013-view-distance-setting  VR Graphics > View Distance (250 m by default, choices 250 m, 400 m, 600 m, 1000 m):
#                            the port's QuestPerformance reads it and sets the far plane. PeakVR's own slider
#                            Far Plane Culling Distance leaves the menu: the port sets the far plane every frame
#   0014-hand-climbing-il2cpp  upstream's hand climbing (VRHandClimb) read and set the vine's private attachVel through
#                            AccessTools.FieldRefAccess, which emits a DynamicMethod: IL2CPP throws in the static
#                            constructor and every climbing patch with it (the body lay dragged on the ground):
#                            plain FieldInfo reflection instead (AttachVel / ResetAttachVel)
#   0015-loading-screen-in-place  the loading screen stays where it was put (3 m ahead, held in the rig's space)
#                            instead of following the head, and while it is opaque the camera draws only it and its
#                            cover: the Airport terminal no longer shows through, and the frame the compositor holds
#                            through the scene activation's stall (9.6 s on Level_102) is the loading screen alone
#   0016-item-use-il2cpp    upstream's item use (VRItemUse: the rescue hook, the left hand's use animation), the
#                            ground mass fix (LiveItemPatch, on Item.SetState) and the carried banana peel, cloud
#                            fungus and shelf shroom (LiveItemPatch, 2.0.0) read private fields through
#                            AccessTools.FieldRefAccess: as in 0014, plain FieldInfo reflection instead
#   (0017-equipped-item-trigger dropped with 2.0.0: upstream's VRHandItems.IsInHand lets the trigger use an item
#                            equipped from a slot without the grip held, as the patch did; PeakVR#5)
#   0020-item-duplication   items the VR hands let go of stay in the world, owned by the VR player: the master's
#                            pickup could not destroy them, so they stayed as copies (PeakVR#7, peak-quest-vr#2), and a
#                            client's right-hand grab took ownership first and then fell back to that pickup. Ownership
#                            now goes back to the master before a vanilla pickup and once a released item settles, a
#                            client's grab no longer asks for it, an item still Held for players without PeakVR (left
#                            hand, loose right hand, live throw) is respawned as a dropped item once it settles, the
#                            right-to-left move unequips through the RPC, and [PeakVR][Dup] log lines show each step
#   0021-throw-sync         a right-hand throw is replaced by a new dropped item at once (it flew backwards for the PC
#                            players, Held with no holder, until the respawn where it landed); a settled item sends
#                            where it lies before it goes to the master, and the VR copy forgets the position it last
#                            received (it pulled a left-hand throw back to where it was picked up); log lines for
#                            the left hand letting go, a remote VR hand letting go and where the item ends up
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
# The real path (work/ may be a symlink in a worktree): PeakVR's PathMap maps it to ./, or the absolute path of this
# checkout would end up in the DLL (CallerFilePath)
src="$(cd "$root/work" && pwd -P)/peakvr-src"
dotnet="${DOTNET:-$HOME/.dotnet/dotnet}"

# Fresh sources on every run; artifacts/ stays for incremental builds
mkdir -p "$src"
rsync -a --delete --exclude .git --exclude artifacts "$root/external/PeakVR/" "$src/"
shopt -s nullglob
for patch in "$root"/patches/peakvr/*.patch; do
    patch -p1 -E --forward --silent -d "$src" < "$patch" || { echo "patch failed: $(basename "$patch")" >&2; exit 1; }
    echo "applied $(basename "$patch")"
done

"$dotnet" build -c Release "$src/src/PeakVR/PeakVR.csproj" -nologo -v quiet \
    -p:PeakGameRootDir="$root/work/game/" -p:PeakPluginsDir="$root/work/peakvr-plugins/"
echo "PeakVR built: $src/artifacts/bin/PeakVR/release/com.andrey04o.PeakVR.dll"
