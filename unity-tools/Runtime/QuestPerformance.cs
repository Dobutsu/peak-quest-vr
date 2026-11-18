using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PeakQuest
{
    /// <summary>
    /// The Quest's rendering settings, kept over the game's own (its graphics settings set lodBias and render scale
    /// on every scene; shadows, textures and AO follow the game's settings, which default to their lowest on the
    /// Quest: tools/PeakVR.Standalone/PlatformOverrides.cs), and runtime knobs to measure them, called through scripts/quest-perf.sh
    /// ("QuestPerformance.&lt;Method&gt; [args]"; results logged with [QuestPerformance]).
    /// Measured on Level_79's beach, flat 1280x800, GPU 50 ms with the game's settings (2026-10-22):
    ///   - lodBias 0.4: -10 ms (the mountain's far LODs); shadows 40 m: -1 ms; render scale 0.8: -6 ms -> 31 ms
    ///   - the post effects together ~1 ms; HBAO and motion blur are off anyway (wrong in a headset). Turning the
    ///     camera's post processing off breaks the picture (garbage tiles), so it stays on
    ///   - antialiasing: TAA, FXAA or none the same within 0.5 ms; none (TAA smears in a headset)
    ///   - draw distance (with the game's settings at their lowest, 2026-10-23): the far plane at 250 m instead of the
    ///     game's: GPU 26.8 -> 17.7 ms, main thread 17 -> 13 ms; 150 m 12 ms. From the beach the mountain is then
    ///     out of sight (the user's call: players know the way); to check on the mountain itself
    /// </summary>
    public class QuestPerformance : MonoBehaviour
    {
        private static QuestPerformance instance;

        public static float LodBiasValue = 0.4f;
        /// <summary>0.85 from sp82 (the user, 04.11, on the beach with shadows at 75 m: 37-38 fps at 1, 48-49 at 0.85,
        /// GPU 22-24 -> 16.8 ms, "немыльно", shadows kept). Fixed foveation's density map is made for full-size eye
        /// textures, so below 1 its coarse shading moves towards the centre (2026-11-01, docs/roadmap.md C3): 0.85 did
        /// not show it to the user</summary>
        public static float RenderScale = 0.85f;
        /// <summary>Main camera far plane (the game's ~5 km). 250 m by default: 1000 m proved too heavy in live play on
        /// the map of the day; the distance is now the user's choice in the menu (VR Settings > VR Graphics > View Distance).
        /// Foliage and small things stay at 250 m by DetailFarDistance / SmallFarDistance (never further than this).
        /// The camera's far plane itself stands FarBuffer further out: see FarPlane.</summary>
        public static float FarClipDistance = 250f;
        /// <summary>How far beyond the view distance the camera's far plane stands (metres). The far plane is flat: it
        /// lies at the view distance straight ahead and further out to the sides, so with the plane at the view distance
        /// a turn of the head swept it over things near that distance and sliced them in front of the player's eyes
        /// (the user, 17.11). Small things and foliage go whole by their distance from the eye (SmallFarDistance,
        /// DetailFarDistance: a sphere, the same whichever way the head turns); one still drawn reaches at most
        /// 2 x SmallFarRadius (20 m) beyond the view distance, so the plane 30 m out never cuts it. Only the big
        /// things (rocks, the mountain's pieces) still meet the plane, 30 m further than before</summary>
        public static float FarBuffer = 30f;
        /// <summary>The main camera's far plane: the view distance and the buffer</summary>
        public static float FarPlane => FarClipDistance + Mathf.Max(0f, FarBuffer);
        /// <summary>Small things and foliage within the view distance only, however far their own rule allows</summary>
        private static float WithinView(float distance) =>
            FarClipDistance > 0f && (distance <= 0f || distance > FarClipDistance) ? FarClipDistance : distance;
        public static AntialiasingMode Antialiasing = AntialiasingMode.None;
        private static readonly string[] OffComponents = { "HBAO", "MotionBlur" };

        /// <summary>Level bundles carry their own copies of the game's shaders (no stereo): their materials are moved
        /// to the shaders rewritten for the Quest on every scene load</summary>
        public static bool UseRewritten = true;
        /// <summary>The rewritten shaders by name, found at startup (before any level bundle brings a same-named copy)</summary>
        private static readonly System.Collections.Generic.Dictionary<string, Shader> Rewritten = new();

        /// <summary>Rewritten shaders the build does not use yet: the game's own program draws instead (it has no
        /// stereo variants: in single pass it stands elsewhere in the right eye). Empty since 2026-11-01: the hand-
        /// written SmokeParticle (alpha 0 on the Quest) gave way to port_shader.py's port of the game's program</summary>
        public static readonly System.Collections.Generic.HashSet<string> KeepOriginal = new();

        /// <summary>Shaders the APK compiles from a package's or Unity's source (TextMeshPro, URP, built-in particles),
        /// with stereo variants (scripts/apk_stereo.py), while the level bundles' copies are the game's PC programs without
        /// them: in single pass such a copy draws the right eye with the left eye's matrices (2026-11-01: TMP text out of
        /// place in the right eye). Their bundle materials go to the APK's copy, like the rewritten shaders' (a name the
        /// APK lacks is skipped)</summary>
        private static readonly string[] PackageShaders =
        {
            "TextMeshPro/Distance Field", "TextMeshPro/Mobile/Distance Field", "TextMeshPro/Sprite",
            "Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit", "Universal Render Pipeline/Unlit",
            "Universal Render Pipeline/Particles/Lit", "Universal Render Pipeline/Particles/Simple Lit",
            "Universal Render Pipeline/Particles/Unlit", "Universal Render Pipeline/2D/Sprite-Unlit-Default",
            "Legacy Shaders/Particles/Alpha Blended", "Legacy Shaders/Particles/Additive", "Particles/Standard Unlit",
        };

        private void Awake()
        {
            FindRewritten();
            RenderPipelineManager.beginCameraRendering += DetailCullTick;
            RenderPipelineManager.beginCameraRendering += NoMsaaIntoTextures;
            RenderPipelineManager.beginCameraRendering += AirportNoOcclusion;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (scene, _) =>
            {
                SceneRevision++;
                VolumeComponentsOff();
                AirportTextureLimit(scene.name);
                if (scene.name == "Airport")
                    MirrorOff();
                if (scene.name == "Airport" && AirportOutOfDrawer)
                    DrawerAllow("*", false);
                // a level's renderers draw through the drawer: what the Airport took out and the level keeps (the
                // scouts, what is not destroyed on load) goes back in
                else if (AirportOutOfDrawer && scene.name.StartsWith("Level_"))
                    DrawerAllow("*", true, true);
                ExtraOpaqueMaterialsOff();
                StartCoroutine(UseRewrittenShaders());
                SmallMeshAsThePc();
            };
            VolumeComponentsOff();
            Debug.Log($"[QuestPerformance] {ResidentDrawerState()}");
            StartCoroutine(ThinGlowsEvery(5f));
            StartCoroutine(QuestMovers.Run());
            StartCoroutine(QuestBiome.Run());
        }

        /// <summary>Texture quality (mip limit) in the Airport, where no level is loaded: 0, the PC's, for the tile
        /// grout and the floor's pattern (+264 MB there, sp64); the levels keep the setting's own (High, 1: 0 costs
        /// them +550 MB). -1 leaves the Airport to the setting too</summary>
        public static int AirportTextures = 0;

        private static int settingTextureLimit = -1;

        private static void AirportTextureLimit(string scene)
        {
            if (scene == "Airport" && AirportTextures >= 0)
            {
                if (settingTextureLimit < 0 && QualitySettings.globalTextureMipmapLimit > AirportTextures)
                {
                    settingTextureLimit = QualitySettings.globalTextureMipmapLimit;
                    QualitySettings.globalTextureMipmapLimit = AirportTextures;
                    Debug.Log($"[QuestPerformance] Airport: textures at mip limit {AirportTextures} (the setting's {settingTextureLimit})");
                }
            }
            else if (settingTextureLimit >= 0 && scene != "Airport" && !scene.StartsWith("PeakQuest"))
            {
                QualitySettings.globalTextureMipmapLimit = settingTextureLimit;
                Debug.Log($"[QuestPerformance] {scene}: textures back to mip limit {settingTextureLimit}");
                settingTextureLimit = -1;
            }
        }

        /// <summary>Occlusion culling in the Airport (the only scene with baked occlusion data). Off by default from
        /// sp80: the hall is cut into Splitmesh pieces, and the culling drops single pieces for single frames (the
        /// grille panel, the palms, the chess pieces), differently in each eye (the user, 04.11: "a black and white mask
        /// of squares" flickering with a millimetre of head motion; sp79-cull: 5 dropouts in 30 shots with it, 0 in 45
        /// without). True: the game's own culling</summary>
        public static bool AirportOcclusion = false;

        private static void AirportNoOcclusion(ScriptableRenderContext context, Camera camera)
        {
            if (!AirportOcclusion && camera.useOcclusionCulling && camera.cameraType == CameraType.Game &&
                camera.gameObject.scene.name == "Airport" || !AirportOcclusion && camera.useOcclusionCulling &&
                camera.cameraType == CameraType.Game && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Airport")
                camera.useOcclusionCulling = false;
        }

        public static void Occlusion(bool on)
        {
            AirportOcclusion = on;
            foreach (var c in Camera.allCameras)
                if (c.cameraType == CameraType.Game && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Airport")
                    c.useOcclusionCulling = on;
            Debug.Log($"[QuestPerformance] Airport occlusion culling {(on ? "on (the game's)" : "off")}");
        }

        /// <summary>Big additive glows: particles of 3 m or more drawn with FuckassAdditive. The amulet statues keep up
        /// to 200 glows of 6 m around them; standing among them, each is a full-screen layer, and that was the user's
        /// worst frame rate and nausea on 02.11. 1/GlowThin as many of them (emission and cap), each GlowThin times
        /// brighter (_Color, HDR): the same light on average for a fraction of the overdraw. 1 leaves them as they are</summary>
        public static int GlowThin = 4;
        private const float GlowMinSize = 3f;
        private static readonly System.Collections.Generic.Dictionary<ParticleSystem, (int max, float rate, Material material)> Thinned = new();
        private static readonly System.Collections.Generic.HashSet<int> GlowChecked = new();

        /// <summary>Statues and their glows come with the level's generation and the segments switching on, after
        /// the scene loads: the active particle systems are looked at again every few seconds</summary>
        /// <summary>Once a second: the glows, the cloud rings and the wildflowers of what the scene holds now. Their
        /// walks over the scene's objects run by the scan schedule below, not every 5 s as until sp92</summary>
        private IEnumerator ThinGlowsEvery(float seconds)
        {
            var wait = new WaitForSecondsRealtime(1f);
            var glows = new ScanSchedule();
            var flowers = new ScanSchedule();
            while (true)
            {
                yield return wait;
                if (glows.Due())
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    if (GlowThin > 1)
                        ThinGlows(false);
                    ScanTook("glows", watch);
                    if (CloudRingsOff)
                        HideCloudRings();
                    ScanTook("cloud rings", watch);
                }
                else
                {
                    // never both walks in one frame
                    var scan = flowers.Due();
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    QuestFlowers.TakeOver(scan);
                    if (scan)
                        ScanTook("flowers", watch);
                }
            }
        }

        /// <summary>When a walk over every object of the scene is due. FindObjectsByType over a level's renderers
        /// (tens of thousands) or over its scripts for one script type takes about 20 ms on the Quest; on a timer of a
        /// few seconds each one is a dropped frame. sp91 (09.11) found five to six such frames a second in every level:
        /// the Steam menu's search for the main menu every 15 frames (20 ms), PeakVR's binoculars every second, the
        /// foliage cull's renderers every 3 s, the wildflowers' scripts every 5 s, PeakVR's hazard layer every 5 s. The
        /// scene's content changes when a scene loads and when the mountain moves on to its next segment
        /// (SceneRevision): a scan runs 1 s, 5 s and 15 s after either, and then once a minute for what was spawned
        /// since. patches/peakvr/0011 does the same in PeakVR (VRSceneScan)</summary>
        /// <summary>The scans of the last frames and what each took: QuestLogFile's "[hitch]" line names those of a
        /// long frame (11.11: a 0.5-0.9 s frame once a minute in the levels, the scans' minute the suspect)</summary>
        private static readonly System.Collections.Generic.List<(int frame, string scan)> recentScans = new();

        /// <summary>Note a scan's time (the watch restarts for the next one)</summary>
        public static void ScanTook(string name, System.Diagnostics.Stopwatch watch)
        {
            var frame = Time.frameCount;
            recentScans.RemoveAll(e => e.frame < frame - 3);
            recentScans.Add((frame, name + " " + watch.Elapsed.TotalMilliseconds.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " ms"));
            watch.Restart();
        }

        /// <summary>The scans of this frame and the one before ("" if none)</summary>
        public static string RecentScans()
        {
            var frame = Time.frameCount;
            return string.Join(", ", recentScans.Where(e => e.frame >= frame - 1).Select(e => e.scan));
        }

        public struct ScanSchedule
        {
            private int revision;
            private int step;
            private float next;

            public bool Due()
            {
                var now = Time.unscaledTime;
                if (revision != SceneRevision)
                {
                    revision = SceneRevision;
                    step = 0;
                    next = now + 1f;
                }
                if (now < next)
                    return false;
                step++;
                next = now + (step == 1 ? 4f : step == 2 ? 10f : 60f);
                return true;
            }

            /// <summary>The next Due runs the scan (a knob changed what it looks for)</summary>
            public void Reset()
            {
                revision = SceneRevision;
                step = 0;
                next = 0f;
            }
        }

        /// <summary>Goes up when a scene loads and when the game's MapHandler reports another segment</summary>
        public static int SceneRevision { get; private set; } = 1;

        private static float nextSegmentPoll;
        private static string lastSegment = "";
        private static System.Reflection.PropertyInfo mapExists, mapSegment;
        private static bool mapLooked;

        private static void WatchSegment()
        {
            if (Time.unscaledTime < nextSegmentPoll)
                return;
            nextSegmentPoll = Time.unscaledTime + 1f;
            if (!mapLooked)
            {
                mapLooked = true;
                var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("MapHandler")).FirstOrDefault(t => t != null);
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;
                mapExists = type?.GetProperty("Exists", flags);
                mapSegment = type?.GetProperty("CurrentSegmentNumber", flags);
            }
            if (mapExists == null || mapSegment == null)
                return;
            string segment;
            try { segment = (bool)mapExists.GetValue(null) ? mapSegment.GetValue(null)?.ToString() ?? "" : ""; }
            catch { segment = ""; }
            if (segment == lastSegment)
                return;
            lastSegment = segment;
            SceneRevision++;
            Debug.Log($"[QuestPerformance] segment '{segment}': scene revision {SceneRevision}");
        }

        /// <summary>The volcano's cloud rings are off (the user's call, 03.11). Cloud Ring: VolumeParticles, 200 a
        /// second for 10 s, up to 1000 alpha-blended particles of 30 m in 70-90 m rings that the climb to the Kiln
        /// passes through. Inside a ring the frame stacked hundreds of screen-sized layers: GPU 105 ms on the slope
        /// against 55 without them (sp46), the user's play at 10-20 fps there. Their renderers are switched off as
        /// they come (the segments switch on after the scene loads). CloudRings(true) brings them back for an A/B</summary>
        public static bool CloudRingsOff = true;
        private const string CloudRingName = "Cloud Ring";
        private static readonly System.Collections.Generic.HashSet<ParticleSystemRenderer> CloudRingsHidden = new();

        private static void HideCloudRings()
        {
            var n = 0;
            foreach (var r in FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || CloudRingsHidden.Contains(r) || !r.name.StartsWith(CloudRingName, StringComparison.Ordinal))
                    continue;
                var material = r.sharedMaterial;
                if (material == null || material.shader == null || material.shader.name != "VolumeParticles")
                    continue;
                r.enabled = false;
                CloudRingsHidden.Add(r);
                n++;
            }
            if (n > 0)
                Debug.Log($"[QuestPerformance] {n} cloud rings off ({CloudRingsHidden.Count} in all)");
        }

        /// <summary>The cloud rings on (true: as the game has them) or off again</summary>
        public static void CloudRings(bool on)
        {
            CloudRingsOff = !on;
            if (on)
            {
                foreach (var r in CloudRingsHidden.Where(r => r != null))
                    r.enabled = true;
                Debug.Log($"[QuestPerformance] {CloudRingsHidden.Count} cloud rings on");
                CloudRingsHidden.Clear();
            }
            else
                HideCloudRings();
        }

        private static void ThinGlows(bool restart)
        {
            var n = 0;
            foreach (var ps in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
            {
                if (!GlowChecked.Add(ps.GetInstanceID()) && !restart)
                    continue;
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                var material = renderer != null ? renderer.sharedMaterial : null;
                if (material == null || Thinned.ContainsKey(ps) || !material.shader.name.Contains("FuckassAdditive") || !material.HasProperty("_Color"))
                    continue;
                var main = ps.main;
                var size = MaxOf(main.startSize);
                // Only glows whose number comes from the emission rate: a cap never reached, bursts or a single
                // long-lived glow would come out GlowThin times brighter, not thinner
                var emission = ps.emission;
                var steady = Mathf.Min(main.maxParticles, emission.rateOverTimeMultiplier * MaxOf(main.startLifetime));
                if (size < GlowMinSize || steady < 4 * GlowThin || emission.burstCount > 0 || emission.rateOverDistanceMultiplier > 0f)
                    continue;
                Thinned[ps] = (main.maxParticles, emission.rateOverTimeMultiplier, material);
                main.maxParticles = Mathf.Max(1, Mathf.CeilToInt(Mathf.Min(main.maxParticles, steady * 1.25f) / GlowThin));
                emission.rateOverTimeMultiplier /= GlowThin;
                var thin = new Material(material) { name = material.name + " (thinned)" };
                thin.SetColor("_Color", material.GetColor("_Color") * GlowThin);
                renderer.sharedMaterial = thin;
                if (restart) Refill(ps);
                n++;
                Debug.Log(FormattableString.Invariant(
                    $"[QuestPerformance] glow '{ps.name}' ({material.name}, {size:F1} m): about {steady:F0} particles (cap {Thinned[ps].max}) -> cap {main.maxParticles}, x{GlowThin} brighter"));
            }
        }

        private static float MaxOf(ParticleSystem.MinMaxCurve curve) => curve.mode switch
        {
            ParticleSystemCurveMode.Constant => curve.constant,
            ParticleSystemCurveMode.TwoConstants => curve.constantMax,
            _ => curve.curveMultiplier,
        };

        /// <summary>The particles as they are after a whole lifetime, so an A/B does not wait for the glows to refill</summary>
        private static void Refill(ParticleSystem ps)
        {
            ps.Simulate(Mathf.Max(ps.main.startLifetime.constantMax, ps.main.startLifetime.constant), true, true);
            ps.Play(true);
        }

        /// <summary>GlowThin for this run: 1 puts the glows back as the game has them, more thins them again</summary>
        public static void GlowThinning(int thin)
        {
            foreach (var pair in Thinned.Where(p => p.Key != null).ToList())
            {
                var main = pair.Key.main;
                main.maxParticles = pair.Value.max;
                var emission = pair.Key.emission;
                emission.rateOverTimeMultiplier = pair.Value.rate;
                var renderer = pair.Key.GetComponent<ParticleSystemRenderer>();
                if (renderer.sharedMaterial != pair.Value.material) Destroy(renderer.sharedMaterial);
                renderer.sharedMaterial = pair.Value.material;
                Refill(pair.Key);
            }
            var restored = Thinned.Count;
            Thinned.Clear();
            GlowThin = Mathf.Max(1, thin);
            Debug.Log($"[QuestPerformance] glows: {restored} put back, thinning x{GlowThin}");
            if (GlowThin > 1)
                ThinGlows(true);
        }

        /// <summary>The GPU Resident Drawer (BatchRendererGroup): the PC game draws its levels through it, with its
        /// small mesh culling (a renderer without an LODGroup goes below smallMeshScreenPercentage of the screen
        /// height). It draws only renderers whose shaders have DOTS_INSTANCING_ON variants: the rewritten shaders have
        /// them from 2026-11-01 (before, the drawer was on and drew nothing on the Quest). "off", "on", "occlusion": on,
        /// plus GPU occlusion culling against this and the last frame's depth (URP: both eyes in single pass)</summary>
        public static void ResidentDrawer(string mode)
        {
            var asset = UniversalRenderPipeline.asset;
            asset.gpuResidentDrawerMode = mode == "off" ? GPUResidentDrawerMode.Disabled : GPUResidentDrawerMode.InstancedDrawing;
            asset.gpuResidentDrawerEnableOcclusionCullingInCameras = mode == "occlusion";
            Debug.Log($"[QuestPerformance] resident drawer {mode}: {ResidentDrawerState()}");
        }

        /// <summary>Mesh renderers taken out of the GPU Resident Drawer (Renderer.allowGPUDrivenRendering, what URP's
        /// DisallowGPUDrivenRendering component sets): they draw the ordinary way (SRP Batcher) while the drawer stays
        /// on for the rest. "*": every mesh renderer loaded now; otherwise those whose path holds the text. For the
        /// Airport's flicker (pieces drawn at other objects' places with the drawer, 05.11): which renderers have to
        /// leave the drawer for it to stop. DrawerInclude puts them back</summary>
        public static void DrawerExclude(string text) => DrawerAllow(text, false);

        public static void DrawerInclude(string text) => DrawerAllow(text, true);

        private static void DrawerAllow(string text, bool allow, bool quiet = false)
        {
            var property = typeof(MeshRenderer).GetProperty("allowGPUDrivenRendering",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (property == null)
            {
                Debug.Log("[QuestPerformance] no MeshRenderer.allowGPUDrivenRendering in this engine");
                return;
            }
            var n = 0;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (text != "*" && PathOf(r.transform).IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if ((bool)property.GetValue(r) == allow)
                    continue;
                property.SetValue(r, allow);
                n++;
            }
            if (!quiet || n > 0)
                Debug.Log($"[QuestPerformance] {n} mesh renderers '{text}' {(allow ? "back in" : "out of")} the resident drawer");
        }

        /// <summary>The Airport's renderers out of the drawer (DrawerExclude *) at its load and, for what spawns
        /// later, by the scan schedule: the drawer's flicker was only ever seen there (05.11), switching the drawer off
        /// live removed it, and the hall draws as fast without it (sp92, 09.11, at -4 1.7 92: 72 fps and 11.2 ms of
        /// GPU either way, the same picture; 1557 renderers). Six offline set-ups never showed the flicker, so that
        /// it is gone is for a live play to confirm (docs/headset-checks.md). False: the hall through the drawer</summary>
        public static bool AirportOutOfDrawer = true;
        private static ScanSchedule airportDrawerScan;

        private static void AirportDrawerTick()
        {
            if (AirportOutOfDrawer && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Airport" && airportDrawerScan.Due())
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                DrawerAllow("*", false, true);
                ScanTook("airport drawer", watch);
            }
        }

        private static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

        /// <summary>The resident drawer's small mesh culling, percent of the screen height (the game's asset: 0.5)</summary>
        public static void SmallMesh(float percent)
        {
            SmallMeshPercent = percent;
            UniversalRenderPipeline.asset.smallMeshScreenPercentage = percent;
            Debug.Log($"[QuestPerformance] small mesh culling {percent}%: {ResidentDrawerState()}");
        }

        public static float SmallMeshPercent = 0.5f;

        /// <summary>The asset says 0.5 (as the PC game's), yet the sp7 build read 0 at run time (2026-11-01, not
        /// understood): set at each scene load, logged when it had to be. The setter recreates the pipeline, so never
        /// every frame</summary>
        private static void SmallMeshAsThePc()
        {
            var asset = UniversalRenderPipeline.asset;
            if (asset == null || Mathf.Approximately(asset.smallMeshScreenPercentage, SmallMeshPercent))
                return;
            Debug.Log($"[QuestPerformance] small mesh culling was {asset.smallMeshScreenPercentage}%, now {SmallMeshPercent}%");
            asset.smallMeshScreenPercentage = SmallMeshPercent;
        }

        public static string ResidentDrawerState()
        {
            var asset = UniversalRenderPipeline.asset;
            if (asset == null)
                return "resident drawer: no URP asset";
            var enabled = typeof(GPUResidentDrawer).GetMethod("IsEnabled", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var running = enabled == null ? "?" : enabled.Invoke(null, null)?.ToString();
            return $"resident drawer mode {asset.gpuResidentDrawerMode}, running {running}, occlusion culling " +
                   $"{GPUResidentDrawer.IsInstanceOcclusionCullingEnabled()}, small meshes below {asset.smallMeshScreenPercentage}%";
        }

        /// <summary>The Airport's mirror wall: a camera renders the whole scene into a 3000x1500 texture for it every
        /// frame (VR, 2026-10-29: ~9 of 33 ms GPU). The camera goes; the wall becomes a plain one in the tiles of the
        /// mirror's own frame (M_Airport Tiles, triplanar, so it tiles on the plane too). With the wall's renderer off
        /// (until sp37) the hall looked through the opening into the room behind the mirror (the user, 02.11)</summary>
        private static void MirrorOff()
        {
            var cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(c => c.name == "Mirror Cam").ToList();
            foreach (var c in cameras)
                c.enabled = false;
            var renderers = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var walls = renderers.Where(r => r.sharedMaterial != null && r.sharedMaterial.name == "Mirror").ToList();
            var tiles = renderers.Select(r => r.sharedMaterial).FirstOrDefault(m => m != null && m.name == "M_Airport Tiles");
            foreach (var r in walls)
            {
                if (tiles != null)
                {
                    // Its own copy: the plane has no vertex colours (the hall's walls carry their shading in them) and
                    // came out much brighter than the walls around it (sp56); WallLight darkens it and its bands
                    var wall = new Material(tiles) { name = "M_Airport Tiles (mirror wall)" };
                    WallMaterials.Add((wall, tiles.GetColor("_Tint")));
                    r.sharedMaterial = wall;
                    // the mirror's frame (Mirror (1)/Details: cubes in the same tiles) is as bright
                    foreach (var frame in r.transform.parent.GetComponentsInChildren<MeshRenderer>(true))
                        if (frame != r && frame.sharedMaterial == tiles)
                            frame.sharedMaterial = wall;
                    WallBands(r, tiles);
                    WallTint(WallLight);
                }
                else
                    r.enabled = false;
            }
            Debug.Log($"[QuestPerformance] mirror off: {cameras.Count} cameras, {walls.Count} walls " +
                      (tiles != null ? "now tiles with the hall's grey and blue bands" : "hidden (no M_Airport Tiles found)"));
        }

        /// <summary>The hall's walls around the mirror carry a grey band and a blue band (the user, 03.11: the plain
        /// mirror wall should have them too). Heights in the world and colours against the white wall measured in a
        /// shot of the wall next to it (sp54, scripts/views/airport-wall.txt): grey 1.52-2.32 m, blue 2.98-3.64 m. The
        /// tints are what reproduces the hall's band colours on the headset at WallLight 0.4 (sp58,
        /// scripts/views/airport-wall-bands.txt): the plane is lit much brighter and the tone mapping is not linear</summary>
        private static readonly (float bottom, float top, Color tint, string name)[] Bands =
        {
            (1.52f, 2.32f, new Color(0.6f, 0.59f, 0.55f), "grey"),
            (2.98f, 3.64f, new Color(0.11f, 0.2f, 0.62f), "blue"),
        };

        /// <summary>The brightness of the former mirror wall and its bands against the hall's (1: the tiles as they are).
        /// 0.4 was fitted at texture mip 3 with no shadows (sp57); with mip 0 and the baked shadows the user matched it
        /// to the hall's white in the headset at 0.88 (04.11, sp78, live through QuestDiagnostics invoke)</summary>
        public static float WallLight = 0.88f;
        private static readonly System.Collections.Generic.List<(Material material, Color tint)> WallMaterials = new();

        public static void WallTint(float light)
        {
            WallLight = light;
            WallMaterials.RemoveAll(w => w.material == null);
            foreach (var (material, tint) in WallMaterials)
                material.SetColor("_Tint", new Color(tint.r * light, tint.g * light, tint.b * light, tint.a));
            Debug.Log(FormattableString.Invariant($"[QuestPerformance] mirror wall light {light:F2} on {WallMaterials.Count} materials"));
        }

        private static readonly System.Collections.Generic.Dictionary<string, (Material material, Color tiles)> BandMaterials = new();

        /// <summary>A band's colour (grey, blue) against the tiles, before WallLight: for trying colours on the headset</summary>
        public static void WallBand(string name, float r, float g, float b)
        {
            if (!BandMaterials.TryGetValue(name, out var band) || band.material == null)
                return;
            var tint = band.tiles * new Color(r, g, b, 1f);
            var i = WallMaterials.FindIndex(w => w.material == band.material);
            if (i >= 0)
                WallMaterials[i] = (band.material, tint);
            WallTint(WallLight);
        }

        private static void WallBands(MeshRenderer wall, Material tiles)
        {
            // The mirror is Unity's Plane (10 x 10 m, facing its up axis), scaled to the wall's opening
            var t = wall.transform;
            var normal = t.up;
            var along = t.right;
            var width = 10f * Mathf.Abs(t.lossyScale.x);
            var bottom = wall.bounds.min.y;
            var top = wall.bounds.max.y;
            foreach (var band in Bands)
            {
                if (band.bottom < bottom || band.top > top)
                    continue;
                var material = new Material(tiles) { name = $"M_Airport Tiles ({band.name} band)" };
                // _Tint multiplies the final albedo; _BaseColor is painted over by the material's own colour layers (sp55)
                WallMaterials.Add((material, material.GetColor("_Tint") * band.tint));
                BandMaterials[band.name] = (material, material.GetColor("_Tint"));
                // One quad on each side of the mirror's plane, a centimetre off it: the one facing the hall shows. On
                // the Default layer: the main camera does not draw the mirror's own layer (sp55)
                foreach (var side in new[] { 1f, -1f })
                {
                    var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    quad.name = $"PeakQuest wall band ({band.name})";
                    Destroy(quad.GetComponent<Collider>());
                    var centre = wall.bounds.center;
                    centre.y = (band.bottom + band.top) * 0.5f;
                    // The surface the hall shows stands in front of the mirror's plane (its collider, 0.75 m out,
                    // sp55): found by a ray back towards the plane from 3 m out
                    if (Physics.Raycast(centre + normal * (3f * side), -normal * side, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore))
                        centre = hit.point;
                    // A quad shows its face to a viewer looking along its forward
                    quad.transform.SetPositionAndRotation(centre + normal * (0.01f * side), Quaternion.LookRotation(-normal * side, Vector3.up));
                    quad.transform.localScale = new Vector3(width, band.top - band.bottom, 1f);
                    var renderer = quad.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    quad.layer = 0;
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(quad, wall.gameObject.scene);
                }
                Debug.Log(FormattableString.Invariant($"[QuestPerformance] wall band {band.name} {band.bottom:F2}-{band.top:F2} m, {width:F1} m wide, along {along:F2}, at {wall.bounds.center:F2} +- {normal:F2}"));
            }
        }

        /// <summary>A renderer with more materials than its mesh has submeshes draws the extra ones over the last
        /// submesh again. The Airport's climbing wall (2 submeshes; Climbing Holds, Climbing Wall, M_Metal) drew its
        /// panel beige and then near black at the same depth: which one ended on top was the draw order's luck, and
        /// with the rewritten W/Peak_Standard it was the black (VR, 2026-10-30; PC and the game's program: beige).
        /// Extra opaque materials go; transparent ones (overlays drawn on purpose) stay</summary>
        private static void ExtraOpaqueMaterialsOff()
        {
            var n = 0;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var mesh = r.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                var materials = r.sharedMaterials;
                if (mesh == null || materials.Length <= mesh.subMeshCount)
                    continue;
                var kept = materials.Where((m, i) => i < mesh.subMeshCount || (m != null && m.renderQueue > (int)RenderQueue.GeometryLast)).ToArray();
                if (kept.Length == materials.Length)
                    continue;
                r.sharedMaterials = kept;
                n++;
            }
            Debug.Log($"[QuestPerformance] extra opaque materials off on {n} renderers");
        }

        /// <summary>The names come from Resources/PeakQuestRewritten.txt (scripts/make-project.sh)</summary>
        private static void FindRewritten()
        {
            var list = Resources.Load<TextAsset>("PeakQuestRewritten");
            if (list == null)
                return;
            foreach (var name in list.text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
            {
                var shader = Shader.Find(name);
                if (shader != null && shader.FindPropertyIndex("_PeakQuest") >= 0 && !KeepOriginal.Contains(name))
                    Rewritten[name] = shader;
            }
            var packages = 0;
            foreach (var name in PackageShaders)
            {
                var shader = Shader.Find(name);
                if (shader == null || Rewritten.ContainsKey(name))
                    continue;
                Rewritten[name] = shader;
                packages++;
            }
            Debug.Log($"[QuestPerformance] {Rewritten.Count - packages} rewritten shaders, {packages} of {PackageShaders.Length} package shaders");
        }

        private static IEnumerator UseRewrittenShaders()
        {
            // now and once more when the level's late parts have loaded
            for (var pass = 0; pass < 2; pass++)
            {
                if (UseRewritten)
                {
                    var n = 0;
                    foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
                    {
                        var shader = material.shader;
                        if (shader == null || shader.FindPropertyIndex("_PeakQuest") >= 0 || !Rewritten.TryGetValue(shader.name, out var mine) || shader == mine)
                            continue;
                        material.shader = mine;
                        n++;
                    }
                    if (n > 0)
                        Debug.Log($"[QuestPerformance] {n} materials moved to the rewritten shaders");
                    // the APK's own materials were built with the rewritten shader
                    foreach (var name in KeepOriginal)
                        Original(name, true);
                }
                yield return new WaitForSecondsRealtime(3f);
            }
        }

        /// <summary>Moves the materials (again) now (after toggling UseRewritten off and on, or a late load)</summary>
        public static void Rewrite(bool on)
        {
            UseRewritten = on;
            if (on)
                instance.StartCoroutine(UseRewrittenShaders());
        }

        /// <summary>The flowers are queued in Update, as the game's SimpleDrawMesh did: PeakViews' shot camera renders
        /// from a coroutine, after Update and before LateUpdate, and missed what LateUpdate queued (sp50)</summary>
        private void Update() => QuestFlowers.Draw();

        private void LateUpdate()
        {
            PollViewDistance();
            QuietUnpairedInput();
            WatchSegment();
            AirportDrawerTick();
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset != null)
            {
                if (asset.renderScale != RenderScale) asset.renderScale = RenderScale;
            }
            if (QualitySettings.lodBias != LodBiasValue) QualitySettings.lodBias = LodBiasValue;
            var main = Camera.main;
            if (main != null)
            {
                var data = main.GetUniversalAdditionalCameraData();
                if (data.antialiasing != Antialiasing) data.antialiasing = Antialiasing;
                // the far plane: FarPlane (the view distance and its buffer), or further for the big things
                // (QuestFarProxies, the rest of the layers keep FarClipDistance)
                var far = QuestFarProxies.Tick(main);
                if (main.farClipPlane != far) main.farClipPlane = far;
                if (LayersOff != 0 && (main.cullingMask & LayersOff) != 0) main.cullingMask &= ~LayersOff;
            }
            Frame();
        }

        /// <summary>The frame: "auto" (on tile, as built while the game shows a full-screen pass that reads the
        /// frame's colour), "ontile" (always, whatever is lost), "built" (the frame as the game builds it, with the
        /// depth and opaque copies), "manual" (left to OnTile, CameraTextures, QuestTransparents.On and the like, as
        /// the view scripts before sp30 set them)</summary>
        public static string FrameMode = "auto";
        /// <summary>MSAA samples with the on-tile frame (stage C1; set once at start, kept in both frames: changing it
        /// reallocates the eye textures)</summary>
        public static int FrameMsaa = 4;
        private static bool? frameOnTile;
        private static float frameNeedUntil;
        private static bool frameMsaaSet;
        private static FullScreenPassRendererFeature binocularsPass, eyeBlinkPass;
        private static readonly System.Collections.Generic.List<ScriptableRendererFeature> DecalsOff = new();

        public static void Frame(string mode)
        {
            FrameMode = mode;
            Debug.Log($"[QuestPerformance] frame mode {mode}");
            if (mode != "manual" || frameOnTile != true)
                return;
            // manual starts from the frame as built, as the scripts before sp30 expect
            ApplyFrame(false, "frame mode manual");
            if (Camera.main != null)
            {
                var data = Camera.main.GetUniversalAdditionalCameraData();
                data.requiresDepthTexture = data.requiresColorTexture = true;
            }
        }

        /// <summary>Roadmap C2: the on-tile frame (URP's on-tile post processing, no depth or opaque copy, no decals
        /// and no full-screen passes, the transparents through QuestTransparents with the depth read on tile, MSAA).
        /// The game's own full-screen passes read the frame's colour, which the on-tile frame does not have: while one
        /// of them shows something (the binoculars, the Scoutmaster's Scary, the edge detection of the title and the
        /// Airport, the heat haze if Haze), the frame is the one as built, and on tile again a second after. The wake-up
        /// eye blink stays off: not wanted in VR (the user's call, 02.11)</summary>
        private static void Frame()
        {
            FullScreenOnlyWhenSeen();
            if (eyeBlinkPass != null && eyeBlinkPass.isActive)
                eyeBlinkPass.SetActive(false);
            // PeakVR's "Image sharpening" (on by default) sets the asset's MSAA to 1x whenever it builds a camera: the
            // title, the Airport, every level. Until sp41 the frame's MSAA was set once, in the main menu, so the levels
            // ran without it. The frame's MSAA is kept here, every frame (a property read)
            if (FrameMode != "built" && FrameMode != "manual" && UniversalRenderPipeline.asset != null
                && UniversalRenderPipeline.asset.msaaSampleCount != FrameMsaa)
            {
                if (frameMsaaSet)
                    Debug.Log($"[QuestPerformance] MSAA was set to {UniversalRenderPipeline.asset.msaaSampleCount}x (PeakVR), back to {FrameMsaa}x");
                frameMsaaSet = true;
                Msaa(FrameMsaa);
            }

            if (FrameMode == "manual")
            {
                frameOnTile = null;
                return;
            }
            var reason = FrameNeed();
            if (reason != null)
                frameNeedUntil = Time.unscaledTime + 1f;
            var onTile = FrameMode == "ontile" || (FrameMode == "auto" && Time.unscaledTime >= frameNeedUntil);
            if (frameOnTile != onTile)
            {
                frameOnTile = onTile;
                ApplyFrame(onTile, reason ?? (FrameMode == "built" ? "frame mode built" : "nothing reads the colour"));
            }
            if (onTile)
            {
                // nothing that needs a copy or a full-screen pass draws on tile
                if (scaryPass != null && scaryPass.isActive) scaryPass.SetActive(false);
                if (hazePass != null && hazePass.isActive) hazePass.SetActive(false);
                if (edgePass != null && edgePass.isActive) edgePass.SetActive(false);
            }
            ScaryOverlay(onTile);
            var main = Camera.main;
            if (main != null)
            {
                var data = main.GetUniversalAdditionalCameraData();
                if (data.requiresDepthTexture == onTile) data.requiresDepthTexture = !onTile;
                if (data.requiresColorTexture == onTile) data.requiresColorTexture = !onTile;
            }
        }

        /// <summary>The Scoutmaster's effect: "overlay" (the default) draws its darkening and grain as one blended
        /// triangle in the on-tile frame (Hidden/PeakQuest/ScaryOverlay, no posterization: that reads the colour);
        /// "full" is the game's own pass, for which the frame falls back to the one as built (+8 ms of GPU, 35 -> 31
        /// frames a second on Level_101, 14.11); "off" shows nothing</summary>
        public static string Scary = "overlay";

        public static void ScaryMode(string mode)
        {
            Scary = mode;
            Debug.Log($"[QuestPerformance] scary {mode}");
        }

        private static MeshRenderer scaryOverlay;
        private static bool scaryOverlayFailed, scaryOverlayLogged;

        private static void ScaryOverlay(bool onTile)
        {
            var strength = scaryPass != null ? scaryPass.passMaterial.GetFloat(StrengthId) : 0f;
            var show = Scary == "overlay" && onTile && strength > 0.001f;
            if (scaryOverlay == null)
            {
                if (!show || scaryOverlayFailed)
                    return;
                var shader = Shader.Find("Hidden/PeakQuest/ScaryOverlay");
                if (shader == null)
                {
                    scaryOverlayFailed = true;
                    Debug.LogWarning("[QuestPerformance] no Hidden/PeakQuest/ScaryOverlay in the build");
                    return;
                }
                // one triangle over the whole view, already in clip space; bounds that nothing culls
                var mesh = new Mesh { name = "PeakQuest Scary" };
                mesh.vertices = new[] { new Vector3(-1f, -1f, 0f), new Vector3(3f, -1f, 0f), new Vector3(-1f, 3f, 0f) };
                mesh.triangles = new[] { 0, 1, 2 };
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
                var holder = new GameObject("PeakQuest Scary") { hideFlags = HideFlags.HideAndDontSave };
                UnityEngine.Object.DontDestroyOnLoad(holder);
                holder.AddComponent<MeshFilter>().sharedMesh = mesh;
                scaryOverlay = holder.AddComponent<MeshRenderer>();
                scaryOverlay.sharedMaterial = new Material(shader) { name = "PeakQuest Scary" };
                scaryOverlay.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                scaryOverlay.receiveShadows = false;
                scaryOverlay.allowOcclusionWhenDynamic = false;
            }
            if (scaryOverlay.enabled != show)
            {
                scaryOverlay.enabled = show;
                if (!scaryOverlayLogged || !show)
                    Debug.Log($"[QuestPerformance] scary overlay {(show ? "on" : "off")}");
                scaryOverlayLogged = true;
            }
            if (!show)
                return;
            var material = scaryOverlay.sharedMaterial;
            var theirs = scaryPass.passMaterial;
            material.SetFloat(StrengthId, strength);
            if (theirs.HasProperty("_GrainMult")) material.SetFloat("_GrainMult", theirs.GetFloat("_GrainMult"));
            if (theirs.HasProperty("_Grain") && material.GetTexture("_Grain") != theirs.GetTexture("_Grain"))
                material.SetTexture("_Grain", theirs.GetTexture("_Grain"));
        }

        /// <summary>What the game shows now that reads the frame's colour, or null</summary>
        /// <summary>PeakViews holds the frame as built while it renders a shot: URP 17.3's on-tile post processing works
        /// only for XR cameras, and a shot camera with it drew black and stalled the GPU for a second a frame (sp43)</summary>
        public static bool ShotHold;

        private static string FrameNeed()
        {
            if (ShotHold)
                return "PeakViews shot";
            // until the game's passes are found, they may be on (sp32: Scary and the haze drew on tile in Pretitle)
            if (scaryPass == null && hazePass == null && edgePass == null && binocularsPass == null)
                return "full-screen passes not found yet";
            if (binocularsPass != null && binocularsPass.isActive) return "binoculars";
            if (scaryPass != null && Scary == "full" && scaryPass.passMaterial.GetFloat(StrengthId) > 0.001f) return "scary";
            if (Haze && hazePass != null) return "haze";
            if (edgePass != null && EdgeWhenSeen && edgeSeen) return "edge detection";
            return null;
        }

        private static void ApplyFrame(bool onTile, string reason)
        {
            OnTile(onTile);
            QuestTransparents.On(onTile);
            foreach (var data in RendererDataList().OfType<UniversalRendererData>())
            foreach (var feature in data.rendererFeatures.Where(f => f is DecalRendererFeature))
            {
                if (onTile && feature.isActive)
                {
                    feature.SetActive(false);
                    DecalsOff.Add(feature);
                }
                else if (!onTile && DecalsOff.Remove(feature))
                    feature.SetActive(true);
            }
            Debug.Log($"[QuestPerformance] frame {(onTile ? "on tile" : "as built")} ({reason})");
        }

        /// <summary>The game's heat haze (FullScreenPassRendererFeature with Shader Graphs/FogFeature: the frame re-read
        /// at an offset of noise, 1% of the screen from 20 m on, every frame). Off on the Quest: a copy of the frame
        /// moving across the view, which the roadmap's principles give up (docs/roadmap.md C2)</summary>
        public static bool Haze = false;
        /// <summary>Edge detection only while the blended volumes give it an opacity (the CityPost profile: title,
        /// Airport, WilIsland); everywhere else it draws nothing at full cost</summary>
        public static bool EdgeWhenSeen = true;
        /// <summary>The edge detection's opacity is read from the volume stack every that many frames (0: never)</summary>
        public static int EdgeCheckEvery = 15;

        public static void HazeOn(bool on)
        {
            Haze = on;
            Debug.Log($"[QuestPerformance] heat haze {(on ? "on" : "off")}");
        }

        /// <summary>The game's full-screen passes only while they show something: the Scoutmaster's effect
        /// (M_VFX_Scary) while its _Strength is above 0, i.e. while he is near (Scoutmaster.cs; VR, Level_79,
        /// 2026-10-29: with the haze ~3.5 ms of ~20 GPU), edge detection while its opacity is (EdgeWhenSeen), the heat
        /// haze as Haze says</summary>
        private static void FullScreenOnlyWhenSeen()
        {
            if (scaryPass == null && hazePass == null && edgePass == null && binocularsPass == null)
            {
                if (Time.frameCount % 10 != 0)
                    return;
                var features = RendererDataList().SelectMany(d => d.rendererFeatures).Where(f => f != null).ToList();
                var passes = features.OfType<FullScreenPassRendererFeature>().Where(f => f.passMaterial != null).ToList();
                scaryPass = passes.FirstOrDefault(f => f.passMaterial.name == "M_VFX_Scary");
                hazePass = passes.FirstOrDefault(f => f.passMaterial.shader != null && f.passMaterial.shader.name.Contains("FogFeature"));
                edgePass = features.FirstOrDefault(f => f.GetType().Name == "EdgeDetectionRenderer");
                binocularsPass = passes.FirstOrDefault(f => f.name == "Binoculars Overlay");
                eyeBlinkPass = passes.FirstOrDefault(f => f.name == "Eye Blink");
                Debug.Log($"[QuestPerformance] full-screen passes when seen: scary {scaryPass != null}, haze {hazePass != null}, edges {edgePass != null}, " +
                          $"binoculars {binocularsPass != null}, eye blink {eyeBlinkPass != null}");
            }
            if (edgePass != null && EdgeCheckEvery > 0 && Time.frameCount % EdgeCheckEvery == 0)
                edgeSeen = EdgeOpacity() > 0.001f;
            if (frameOnTile == true)
                return;
            if (scaryPass != null)
            {
                var seen = Scary == "full" && scaryPass.passMaterial.GetFloat(StrengthId) > 0.001f;
                if (scaryPass.isActive != seen)
                    scaryPass.SetActive(seen);
            }
            if (hazePass != null && hazePass.isActive != Haze)
                hazePass.SetActive(Haze);
            if (edgePass != null && EdgeWhenSeen && EdgeCheckEvery > 0 && Time.frameCount % EdgeCheckEvery == 0)
            {
                var seen = edgeSeen;
                if (edgePass.isActive != seen || !edgeLogged)
                {
                    edgeLogged = true;
                    edgePass.SetActive(seen);
                    Debug.Log($"[QuestPerformance] edge detection {(seen ? "on" : "off")} (opacity {EdgeOpacity():F2})");
                }
            }
        }

        private static FullScreenPassRendererFeature scaryPass, hazePass;
        private static ScriptableRendererFeature edgePass;
        private static bool edgeLogged, edgeSeen;
        private static readonly int StrengthId = Shader.PropertyToID("_Strength");
        private static Type edgeType;
        private static System.Reflection.FieldInfo edgeOpacityField;

        /// <summary>The blended volumes' edge detection opacity (SC Post Effects' EdgeDetection), 0 without one</summary>
        private static float EdgeOpacity()
        {
            if (edgeType == null)
            {
                edgeType = AppDomain.CurrentDomain.GetAssemblies()
                    .SelectMany(a => { try { return a.GetTypes(); } catch { return Type.EmptyTypes; } })
                    .FirstOrDefault(t => t.Name == "EdgeDetection" && typeof(VolumeComponent).IsAssignableFrom(t));
                edgeOpacityField = edgeType?.GetField("edgeOpacity");
                if (edgeType == null)
                    edgeType = typeof(void);
            }
            if (edgeOpacityField == null || VolumeManager.instance.stack == null)
                return 0f;
            var component = VolumeManager.instance.stack.GetComponent(edgeType);
            var parameter = component != null ? edgeOpacityField.GetValue(component) as VolumeParameter<float> : null;
            return parameter != null && component.active ? parameter.value : 0f;
        }

        private static void VolumeComponentsOff()
        {
            foreach (var profile in Resources.FindObjectsOfTypeAll<VolumeProfile>())
            foreach (var component in profile.components.Where(c => OffComponents.Contains(c.GetType().Name)))
                component.active = false;
        }

        /// <summary>Every Input System device change from startup on (the VR controllers did not show up as devices)</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void WatchDevices()
        {
            UnityEngine.InputSystem.InputSystem.onDeviceChange += (device, change) =>
            {
                var line = $"[QuestPerformance] device {change}: {device.name} ({device.layout}) {device.description.interfaceName}/{device.description.product}";
                if (change == UnityEngine.InputSystem.InputDeviceChange.Removed || change == UnityEngine.InputSystem.InputDeviceChange.Disconnected)
                    line += "\n" + Environment.StackTrace;
                Debug.Log(line);
            };
        }

        /// <summary>The build keeps the on-tile feature active (URP strips its shader from builds where it is off), so
        /// it is switched off here before the first frame; Frame() switches it on once the game runs</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void OnTileAtStart()
        {
            foreach (var data in RendererDataList().OfType<UniversalRendererData>())
            foreach (var feature in data.rendererFeatures.Where(f => f != null && f.GetType().Name == "OnTilePostProcessFeature"))
            {
                feature.SetActive(false);
                data.SetDirty();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var go = new GameObject("PeakQuest Performance");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            instance = go.AddComponent<QuestPerformance>();
        }

        public static void Measure() => instance.StartCoroutine(MeasureFrames(60));

        private static IEnumerator MeasureFrames(int frames)
        {
            for (var i = 0; i < frames; i++)
                yield return null;
            FrameTimingManager.CaptureFrameTimings();
            var timings = new FrameTiming[frames];
            var count = (int)FrameTimingManager.GetLatestTimings((uint)frames, timings);
            if (count == 0)
                yield break;
            double cpu = 0, main = 0, render = 0, gpu = 0;
            for (var i = 0; i < count; i++)
            {
                cpu += timings[i].cpuFrameTime; main += timings[i].cpuMainThreadFrameTime;
                render += timings[i].cpuRenderThreadFrameTime; gpu += timings[i].gpuFrameTime;
            }
            Debug.Log($"[QuestPerformance] {count} frames: gpu {gpu / count:F1} ms, cpu {cpu / count:F1} ms " +
                      $"(main {main / count:F1}, render {render / count:F1})");
        }

        public static void Volumes()
        {
            var stack = VolumeManager.instance.stack;
            var active = VolumeManager.instance.baseComponentTypeArray.Select(t => stack.GetComponent(t))
                .Where(c => c != null && c.active && c.parameters.Any(p => p.overrideState)).Select(c => c.GetType().Name);
            Debug.Log($"[QuestPerformance] volume components set: {string.Join(", ", active)}");
            foreach (var camera in Camera.allCameras)
            {
                var data = camera.GetUniversalAdditionalCameraData();
                Debug.Log($"[QuestPerformance] camera {camera.name}: post {data.renderPostProcessing}, AA {data.antialiasing}, " +
                          $"shadows {data.renderShadows}, depth {data.requiresDepthTexture}, opaque {data.requiresColorTexture}, " +
                          $"renderer {data.scriptableRenderer?.GetType().Name}");
            }
            var asset = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            Debug.Log($"[QuestPerformance] urp: scale {asset.renderScale}, shadows {asset.shadowDistance} m " +
                      $"{asset.shadowCascadeCount} cascades, depth {asset.supportsCameraDepthTexture}, opaque {asset.supportsCameraOpaqueTexture}, " +
                      $"lodBias {QualitySettings.lodBias}");
        }

        private static readonly System.Collections.Generic.HashSet<ScriptableRendererFeature> FeaturesOff = new();

        /// <summary>The render features of every renderer of the URP asset, or switches those whose name or type contains
        /// the text off (or on): which ones cost, and which one asks for the depth prepass</summary>
        public static void Features(string name, bool on)
        {
            var asset = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var renderers = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.GetValue(asset) as ScriptableRendererData[];
            foreach (var data in renderers ?? Array.Empty<ScriptableRendererData>())
            foreach (var feature in data != null ? data.rendererFeatures : new System.Collections.Generic.List<ScriptableRendererFeature>())
            {
                if (feature == null)
                    continue;
                var match = name != "-" && (feature.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                            feature.GetType().Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
                // only what this switched off goes back on (the game keeps several features off)
                if (match && !on && feature.isActive)
                {
                    feature.SetActive(false);
                    FeaturesOff.Add(feature);
                }
                else if (match && on && FeaturesOff.Remove(feature))
                    feature.SetActive(true);
                var material = feature.GetType().GetField("passMaterial")?.GetValue(feature) as Material;
                Debug.Log($"[QuestPerformance] feature {data.name}/{feature.name} ({feature.GetType().Name}): {(feature.isActive ? "on" : "off")}" +
                          $"{(material != null ? $" material {material.name} ({material.shader.name})" : "")}{(match ? " <-" : "")}");
            }
        }

        private static ScriptableRendererData[] RendererDataList()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var renderers = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.GetValue(asset) as ScriptableRendererData[];
            return (renderers ?? Array.Empty<ScriptableRendererData>()).Where(d => d != null).ToArray();
        }

        /// <summary>What the game's full-screen passes whose feature or material name contains the text ask URP for:
        /// ScriptableRenderPassInput names joined by '+' (None, Depth, Normal, Color, Motion) or a number. The fog's
        /// asks for everything (-1): its normals make URP draw the depth-normals prepass, although its material reads
        /// the colour and the depth only</summary>
        public static void FeatureInput(string name, string inputs)
        {
            var input = (ScriptableRenderPassInput)Enum.Parse(typeof(ScriptableRenderPassInput), inputs.Replace('+', ','), true);
            foreach (var data in RendererDataList())
            foreach (var feature in data.rendererFeatures.OfType<FullScreenPassRendererFeature>())
            {
                var match = feature.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            feature.passMaterial != null && feature.passMaterial.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0;
                if (match)
                    feature.requirements = input;
                Debug.Log($"[QuestPerformance] full screen pass {data.name}/{feature.name} ({(feature.passMaterial != null ? feature.passMaterial.name : "-")}): " +
                          $"needs {feature.requirements}{(match ? " <-" : "")}");
            }
        }

        /// <summary>The decal feature's technique: Automatic, DBuffer (the game's: decals into a G-buffer-like target
        /// before the opaques, which needs the depth-normals prepass) or ScreenSpace (projected after the opaques from
        /// the depth texture, the technique for tiled GPUs)</summary>
        public static void DecalTechnique(string technique)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            foreach (var data in RendererDataList())
            foreach (var feature in data.rendererFeatures.OfType<DecalRendererFeature>())
            {
                var settings = typeof(DecalRendererFeature).GetField("m_Settings", flags)?.GetValue(feature);
                var field = settings?.GetType().GetField("technique", flags);
                if (field == null)
                {
                    Debug.LogWarning($"[QuestPerformance] decals {data.name}/{feature.name}: no settings");
                    continue;
                }
                field.SetValue(settings, Enum.Parse(field.FieldType, technique, true));
                // Create() makes the feature build its systems again for the technique on the next frame
                feature.Create();
                Debug.Log($"[QuestPerformance] decals {data.name}/{feature.name}: {field.GetValue(settings)}");
            }
        }

        /// <summary>The URP renderers' rendering mode (0 Forward, 1 Deferred, 2 Forward+, the game's) and copy depth mode
        /// (0 after opaques, 1 after transparents, the game's, 2 force prepass); -1 keeps it. The rewritten shaders read
        /// the main light only, so Forward+'s light clusters are of no use to them</summary>
        public static void RendererMode(int rendering, int copyDepth)
        {
            var asset = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var renderers = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.GetValue(asset) as ScriptableRendererData[];
            foreach (var data in (renderers ?? Array.Empty<ScriptableRendererData>()).OfType<UniversalRendererData>())
            {
                if (rendering >= 0)
                    data.renderingMode = (RenderingMode)rendering;
                if (copyDepth >= 0)
                    data.copyDepthMode = (CopyDepthMode)copyDepth;
                Debug.Log($"[QuestPerformance] renderer {data.name}: {data.renderingMode}, copy depth {data.copyDepthMode}, depth priming {data.depthPrimingMode}");
            }
        }

        /// <summary>Whether the main camera asks URP for the depth and opaque (colour) textures (the game's: both)</summary>
        public static void CameraTextures(bool depth, bool opaque)
        {
            var data = Camera.main.GetUniversalAdditionalCameraData();
            data.requiresDepthTexture = depth;
            data.requiresColorTexture = opaque;
            Debug.Log($"[QuestPerformance] main camera: depth texture {depth}, opaque texture {opaque}");
        }

        public static void PostProcessing(bool on)
        {
            foreach (var camera in Camera.allCameras)
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = on;
            Debug.Log($"[QuestPerformance] post processing {(on ? "on" : "off")}");
        }

        /// <summary>Switches off (or on) every volume component of that type, e.g. Bloom, ColorAdjustments</summary>
        public static void Component(string type, bool on)
        {
            var n = 0;
            foreach (var profile in Resources.FindObjectsOfTypeAll<VolumeProfile>())
            foreach (var component in profile.components.Where(c => c.GetType().Name == type))
            {
                component.active = on;
                n++;
            }
            Debug.Log($"[QuestPerformance] {type} {(on ? "on" : "off")} in {n} profiles");
        }

        public static void Shadows(float distance)
        {
            ((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).shadowDistance = distance;
            Debug.Log($"[QuestPerformance] shadow distance {distance}");
        }

        public static void Scale(float scale)
        {
            RenderScale = scale;
            Debug.Log($"[QuestPerformance] render scale {scale}");
        }

        /// <summary>HDR rendering on or off (UrpSetup builds the Quest with it off): for A/B against the PC's look,
        /// where ACES compresses bright surfaces that LDR clips to white</summary>
        public static void Hdr(bool on)
        {
            ((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).supportsHDR = on;
            Debug.Log($"[QuestPerformance] HDR {on}");
        }

        /// <summary>The renderers' own post process data while OnTile has taken it away</summary>
        private static readonly System.Collections.Generic.Dictionary<UniversalRendererData, PostProcessData> OwnPost = new();

        /// <summary>URP's on-tile post processing (UrpSetup adds it switched off) in place of the renderer's own post
        /// processing, or back: colour grading, tonemapping and vignette by framebuffer fetch (stage C2; no bloom)</summary>
        public static void OnTile(bool on)
        {
            var n = 0;
            foreach (var data in RendererDataList().OfType<UniversalRendererData>())
            {
                var feature = data.rendererFeatures.FirstOrDefault(f => f != null && f.GetType().Name == "OnTilePostProcessFeature");
                if (feature == null)
                    continue;
                if (on && data.postProcessData != null)
                {
                    OwnPost[data] = data.postProcessData;
                    data.postProcessData = null;
                }
                else if (!on && OwnPost.Remove(data, out var own))
                    data.postProcessData = own;
                feature.SetActive(on);
                data.SetDirty();
                n++;
            }
            Debug.Log($"[QuestPerformance] on-tile post processing {(on ? "on" : "off")} in {n} renderers");
        }

        /// <summary>MSAA samples (1, 2, 4) on the pipeline asset (UrpSetup builds with 1): stage C1's 4x against the
        /// jaggies, for the cameras that draw into the eyes. A camera that draws into a texture (the photo booth's
        /// screen, PeakViews' shots) gets none: URP 17.3's on-tile post processing resolves MSAA in its shader only for
        /// an XR camera, and such a camera drew black ("Shader resolve not set up correctly", sp42). Switching MSAA
        /// from 4x to 1x while a level runs breaks the on-tile frame too ("cannot use MSAAx1 surface in other
        /// subpasses", sp42): compare MSAA settings by separate starts, not by calls in a run</summary>
        public static void Msaa(int samples)
        {
            // What the frame keeps from now on (see Frame)
            FrameMsaa = samples;
            ((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).msaaSampleCount = samples;
            var cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var c in cameras)
                c.allowMSAA = !IntoTexture(c);
            Debug.Log($"[QuestPerformance] MSAA {samples}x, allowed on {cameras.Count(c => c.allowMSAA)} of {cameras.Length} cameras " +
                      $"(not on {string.Join(", ", cameras.Where(c => !c.allowMSAA).Select(c => c.name).Distinct())})");
        }

        private static bool IntoTexture(Camera camera) => camera.targetTexture != null || camera.name == "PeakViews Camera";

        /// <summary>Cameras that draw into a texture, caught as they render (also those made after Msaa: PeakViews' shot
        /// camera, a prefab's camera): no MSAA, and no post processing. URP 17.3's on-tile post processing is meant for
        /// XR cameras only; on any other camera with post processing it drew black and stalled the GPU for about a
        /// second a frame: the Airport's photo booth screen, 1 fps inside the booth (sp43). Their pictures go through
        /// their own materials (the booth's Screen_Scanline). PeakViews' shots keep their post processing and hold the
        /// frame as built instead (ShotHold)</summary>
        private static void NoMsaaIntoTextures(ScriptableRenderContext context, Camera camera)
        {
            if (!IntoTexture(camera))
                return;
            if (camera.allowMSAA)
            {
                camera.allowMSAA = false;
                Debug.Log($"[QuestPerformance] MSAA off on '{camera.name}' (draws into a texture)");
            }
            if (camera.name != "PeakViews Camera" && camera.TryGetComponent<UniversalAdditionalCameraData>(out var data) && data.renderPostProcessing)
            {
                data.renderPostProcessing = false;
                Debug.Log($"[QuestPerformance] post processing off on '{camera.name}' (draws into a texture; on-tile post processing is for XR cameras)");
            }
        }

        public static void LodBias(float bias)
        {
            LodBiasValue = bias;
            Debug.Log($"[QuestPerformance] lodBias {bias}");
        }

        public static void FixedStep(float seconds)
        {
            Time.fixedDeltaTime = seconds;
            Debug.Log($"[QuestPerformance] fixed step {seconds}");
        }

        /// <summary>Most physics steps one frame may catch up on, as time (the game's 0.1667 s: 10 steps)</summary>
        public static void MaxStep(float seconds)
        {
            Time.maximumDeltaTime = seconds;
            Debug.Log($"[QuestPerformance] maximum delta time {seconds}");
        }

        /// <summary>Switches every MonoBehaviour of that class off (or on): for measuring what its Update costs only,
        /// it changes the game's behaviour</summary>
        public static void Scripts(string type, bool on)
        {
            var n = 0;
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                         .Where(b => b.GetType().Name == type))
            {
                behaviour.enabled = on;
                n++;
            }
            Debug.Log($"[QuestPerformance] {n} {type} {(on ? "on" : "off")}");
        }

        /// <summary>Physics steps and frames over the next 2 s</summary>
        public static void PhysicsRate() => instance.StartCoroutine(CountSteps());

        private static int steps;

        private void FixedUpdate() => steps++;

        private static IEnumerator CountSteps()
        {
            var (s0, f0, t0) = (steps, Time.frameCount, Time.realtimeSinceStartup);
            yield return new WaitForSecondsRealtime(2f);
            var frames = Time.frameCount - f0;
            Debug.Log($"[QuestPerformance] {(steps - s0) / (float)frames:F2} physics steps a frame, " +
                      $"{frames / (Time.realtimeSinceStartup - t0):F1} fps, fixed {Time.fixedDeltaTime}");
        }

        /// <summary>Head tracking and input check (VR): every 0.5 s for 10 s, the XR head pose, the main camera's
        /// local and world rotation and its parents, the components driving it, and the Input System's devices</summary>
        public static void Pose() => instance.StartCoroutine(LogPose());

        private static IEnumerator LogPose()
        {
            var devices = UnityEngine.InputSystem.InputSystem.devices;
            Debug.Log("[QuestPerformance] input devices: " + string.Join(", ", devices.Select(d => $"{d.name} ({d.layout}, {(d.enabled ? "on" : "off")}, updated {d.lastUpdateTime:F1})")));
            var unsupported = new System.Collections.Generic.List<UnityEngine.InputSystem.Layouts.InputDeviceDescription>();
            UnityEngine.InputSystem.InputSystem.GetUnsupportedDevices(unsupported);
            Debug.Log("[QuestPerformance] unsupported devices: " + string.Join(" | ", unsupported.Select(d => $"{d.interfaceName}/{d.product}/{d.manufacturer}")));
            Debug.Log("[QuestPerformance] disconnected: " + string.Join(", ", UnityEngine.InputSystem.InputSystem.disconnectedDevices.Select(d => d.name)) +
                      "; XR layouts: " + string.Join(", ", UnityEngine.InputSystem.InputSystem.ListLayouts().Where(l => l.IndexOf("Touch", StringComparison.OrdinalIgnoreCase) >= 0 || l.StartsWith("XR"))));
            var xr = new System.Collections.Generic.List<UnityEngine.XR.InputDevice>();
            UnityEngine.XR.InputDevices.GetDevices(xr);
            Debug.Log("[QuestPerformance] XR devices: " + string.Join(", ", xr.Select(d => $"{d.name} [{d.characteristics}]")));
            for (var i = 0; i < 20; i++)
            {
                var head = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
                head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyeRotation, out var headRot);
                var cam = Camera.main;
                if (cam != null)
                {
                    var t = cam.transform;
                    var chain = "";
                    for (var p = t.parent; p != null; p = p.parent)
                        chain += $" < {p.name} {p.localEulerAngles}";
                    var drivers = string.Join(",", t.GetComponents<MonoBehaviour>().Select(m => m.GetType().Name));
                    Debug.Log($"[QuestPerformance] head {headRot.eulerAngles} | cam {cam.name} local {t.localEulerAngles} world {t.eulerAngles} stereo {cam.stereoEnabled} [{drivers}]{chain}");
                }
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        /// <summary>Materials Original moved to a rewritten shader, with the shader each had before</summary>
        private static readonly System.Collections.Generic.Dictionary<Material, Shader> Swapped = new();

        /// <summary>Swaps every loaded material between a rewritten shader and the game's original of it: A/B checks
        /// of a port on the headset. The APK's materials go back to PeakQuestOriginal/&lt;name&gt;, a level bundle's to
        /// the bundle's own copy of the shader (the same name; the rewritten one is told apart by its _PeakQuest
        /// property). Spaces in the name as '+'</summary>
        public static void Original(string shader, bool original)
        {
            // '+' for a space (quest-diag.sh invoke splits its arguments at spaces): "GD/Lit+Clouds+Sky"
            shader = shader.Replace('+', ' ');
            var named = Resources.FindObjectsOfTypeAll<Shader>().Where(s => s.name == shader).ToList();
            var mine = named.FirstOrDefault(s => s.FindPropertyIndex("_PeakQuest") >= 0);
            var theirs = Shader.Find("PeakQuestOriginal/" + shader);
            if (mine == null || theirs == null)
            {
                Debug.Log($"[QuestPerformance] cannot swap {shader}: rewritten {(mine != null ? "found" : "missing")}, original {(theirs != null ? "found" : "missing")}");
                return;
            }
            var n = 0;
            foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (original && material.shader == mine)
                {
                    material.shader = Swapped.TryGetValue(material, out var before) ? before : theirs;
                    Swapped.Remove(material);
                    n++;
                }
                else if (!original && material.shader != mine && (material.shader == theirs || named.Contains(material.shader)))
                {
                    if (material.shader != theirs)
                        Swapped[material] = material.shader;
                    material.shader = mine;
                    n++;
                }
            }
            Debug.Log($"[QuestPerformance] {n} materials -> {(original ? "the original" : "rewritten")} {shader} ({named.Count - 1} bundle copies loaded)");
        }

        /// <summary>One of PeakVR's own settings by its Config property (FoliageDistance, LodBias, ViewDistance 400_m, ...):
        /// A/B runs of PeakVR's knobs. It is saved to PeakVR's settings file like a change in its menu, so a run sets it back</summary>
        public static void PeakVr(string property, string value)
        {
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                                                       System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
            var plugin = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("PeakVR.Plugin")).FirstOrDefault(t => t != null);
            var config = plugin?.GetProperty("Config", all)?.GetValue(null);
            var entry = config?.GetType().GetProperty(property, all)?.GetValue(config);
            var setting = entry?.GetType().GetProperty("Value", all);
            if (setting == null)
            {
                Debug.Log($"[QuestPerformance] no PeakVR setting {property} (plugin {plugin != null}, config {config != null}, entry {entry != null})");
                return;
            }
            var type = setting.PropertyType;
            if (type == typeof(string))
                value = value.Replace('_', ' '); // a script's words have no spaces: "400_m" for View Distance's "400 m"
            object converted = type.IsEnum ? Enum.Parse(type, value, true) : System.Convert.ChangeType(value, type, System.Globalization.CultureInfo.InvariantCulture);
            setting.SetValue(entry, converted);
            Debug.Log($"[QuestPerformance] PeakVR {property} = {setting.GetValue(entry)}");
        }

        /// <summary>Sets a global shader float (debug switches in the rewritten shaders)</summary>
        public static void GlobalFloat(string name, float value)
        {
            Shader.SetGlobalFloat(name, value);
            Debug.Log($"[QuestPerformance] global {name} = {value}");
        }

        /// <summary>None, FastApproximateAntialiasing, SubpixelMorphologicalAntiAliasing, TemporalAntiAliasing</summary>
        public static void AA(string mode)
        {
            Antialiasing = (AntialiasingMode)Enum.Parse(typeof(AntialiasingMode), mode);
            Debug.Log($"[QuestPerformance] antialiasing {Antialiasing}");
        }

        /// <summary>The volcano's wildflowers (QuestFlowers): drawn within this many metres of the camera (25 by
        /// default), 0 none, negative: the game's own drawing of all of them</summary>
        public static void FlowersFar(float far) => QuestFlowers.SetFar(far);

        /// <summary>Layers taken out of the main camera's culling mask (LayerOff): a bisect of what the frame draws,
        /// scripted draws (Graphics.DrawMesh*) included, since they too go out on a layer</summary>
        private static int LayersOff;

        /// <summary>The main camera stops (off) or starts again drawing a layer, by number or name</summary>
        public static void LayerOff(string layer, bool off)
        {
            var n = int.TryParse(layer, out var number) ? number : LayerMask.NameToLayer(layer.Replace('+', ' '));
            if (n < 0 || n > 31)
            {
                Debug.Log($"[QuestPerformance] no layer '{layer}'");
                return;
            }
            if (off)
                LayersOff |= 1 << n;
            else
            {
                LayersOff &= ~(1 << n);
                var main = Camera.main;
                if (main != null)
                    main.cullingMask |= 1 << n;
            }
            Debug.Log($"[QuestPerformance] layer {n} '{LayerMask.LayerToName(n)}' {(off ? "off" : "on")}, layers off {LayersOff:X8}");
        }

        /// <summary>The game's PlayerInput switches between keyboard and gamepad by itself, and for that the Input
        /// System looks at every event of a device not paired to the player: the headset's and the controllers' events,
        /// every frame (InputCheckForUnpairedDeviceActivity with InputActionMap.ResolveBindings: 2.4 ms of the main
        /// thread with a person playing, none in a bench without one; run quest-asw18-roots-live, 2.4-2.6 -> 0.25 ms of
        /// InputUpdate). PeakVR pairs keyboard and mouse itself at a level's start and no XR device belongs to a scheme,
        /// so the switching is off under XR. True: the game's own behaviour (A/B)</summary>
        public static bool InputAutoSwitch;
        private static float nextInputCheck;

        private static void QuietUnpairedInput()
        {
            if (Time.unscaledTime < nextInputCheck)
                return;
            nextInputCheck = Time.unscaledTime + 2f; // the game's InputHandler comes when it comes
            if (!UnityEngine.XR.XRSettings.enabled)
                return;
            var players = UnityEngine.InputSystem.PlayerInput.all;
            for (var i = 0; i < players.Count; i++)
                if (players[i].neverAutoSwitchControlSchemes == InputAutoSwitch)
                {
                    players[i].neverAutoSwitchControlSchemes = !InputAutoSwitch;
                    Debug.Log($"[QuestPerformance] '{players[i].name}': control scheme auto-switch {(InputAutoSwitch ? "on" : "off")}, " +
                              $"unpaired device listeners {UnityEngine.InputSystem.Users.InputUser.listenForUnpairedDeviceActivity}");
                }
        }

        /// <summary>A/B of QuietUnpairedInput: on gives the game's own auto-switching back</summary>
        public static void InputSwitching(bool on)
        {
            InputAutoSwitch = on;
            nextInputCheck = 0f;
        }

        // PeakVR's setting (VR Settings > VR Graphics > View Distance, patches/peakvr/0013), read by reflection
        // once a second: PeakVR is baked into the game's assemblies, which this one does not reference.
        // Applied when it changes and once at start; a script's FarClip stands until the setting changes
        private static object viewDistanceSetting;
        private static System.Reflection.PropertyInfo viewDistanceSettingValue;
        private static bool viewDistanceSettingLooked;
        private static string viewDistanceSettingSeen;
        private static float nextViewDistancePoll;

        private static void PollViewDistance()
        {
            if (Time.unscaledTime < nextViewDistancePoll)
                return;
            nextViewDistancePoll = Time.unscaledTime + 1f;
            if (!viewDistanceSettingLooked)
            {
                const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance |
                                                           System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                System.Type plugin = null;
                foreach (var assembly in System.AppDomain.CurrentDomain.GetAssemblies())
                    if ((plugin = assembly.GetType("PeakVR.Plugin")) != null)
                        break;
                var config = plugin?.GetProperty("Config", all)?.GetValue(null);
                if (config == null)
                    return; // PeakVR has not bound its settings yet
                viewDistanceSettingLooked = true;
                viewDistanceSetting = config.GetType().GetProperty("ViewDistance", all)?.GetValue(config);
                viewDistanceSettingValue = viewDistanceSetting?.GetType().GetProperty("Value");
                if (viewDistanceSettingValue == null)
                    Debug.Log("[QuestPerformance] PeakVR has no ViewDistance setting: scripts only");
            }
            if (viewDistanceSettingValue == null)
                return;
            var wanted = viewDistanceSettingValue.GetValue(viewDistanceSetting) as string;
            if (string.IsNullOrEmpty(wanted) || viewDistanceSettingSeen == wanted)
                return;
            viewDistanceSettingSeen = wanted;
            FarClip(ParseViewDistance(wanted));
        }

        private static float ParseViewDistance(string choice)
        {
            if (!string.IsNullOrEmpty(choice))
            {
                var s = choice.EndsWith(" m", StringComparison.OrdinalIgnoreCase)
                    ? choice.Substring(0, choice.Length - 2).Trim()
                    : choice.Trim();
                if (float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var m) && m > 0f)
                    return m;
            }
            return 250f;
        }

        public static void FarClip(float far)
        {
            FarClipDistance = far;
            ForceFarRecheck();
            Debug.Log($"[QuestPerformance] far clip {far}, far plane {FarPlane}");
        }

        /// <summary>The far plane's distance beyond the view distance (metres; 0: the plane at the view distance,
        /// as before 17.11)</summary>
        public static void SetFarBuffer(float metres)
        {
            FarBuffer = metres;
            Debug.Log($"[QuestPerformance] far buffer {metres}, far plane {FarPlane}");
        }

        /// <summary>Every small thing and every foliage renderer looked at again on the next frame</summary>
        private static void ForceFarRecheck()
        {
            smallEye = detailEye = new Vector3(float.MaxValue, 0f, 0f);
        }

        /// <summary>Foliage hidden by its size on screen: a renderer of a foliage shader goes when the radius of its
        /// bounds is below angle (radians) times its distance from the main camera. Small things (ivy on the rocks,
        /// bushes, weeds) go a few tens of metres out, a palm's crown (6 m) stays to the far plane: the trees keep their
        /// leaves, unlike PeakVR's Foliage Draw Distance, which cuts every leaf beyond one distance. The leaves cost
        /// geometry, not shading (2026-11-01: Tropics 130 ms of GPU, 30 with no leaves beyond 60 m). 0: off</summary>
        public static void DetailCull(float angle)
        {
            DetailAngle = angle;
            ForgetDetail();
            if (angle <= 0f && DetailFarDistance <= 0f)
            {
                foreach (var r in detail)
                    if (r != null)
                        r.forceRenderingOff = false;
                detail.Clear();
                detailBounds.Clear();
                detailTracked.Clear();
            }
            detailScan.Reset();
            Debug.Log($"[QuestPerformance] detail cull {angle:F3} rad");
        }

        /// <summary>Foliage at least this big (radius of its bounds, m) is never hidden by DetailCull: tree crowns,
        /// the clumps on Tropics' rock pillars. 0: no cap</summary>
        public static void DetailCap(float radius)
        {
            DetailMaxRadius = radius;
            Debug.Log($"[QuestPerformance] detail cap {radius:F1} m");
        }

        /// <summary>One more shader whose renderers DetailCull handles (e.g. W/Vine); -name takes it out again</summary>
        public static void DetailShader(string shader)
        {
            if (shader.StartsWith("-"))
            {
                shader = shader.Substring(1);
                DetailShaders.Remove(shader);
                foreach (var r in detail)
                    if (r != null && r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name == shader)
                    {
                        r.forceRenderingOff = false;
                        detailTracked.Remove(r);
                    }
                var dst = 0;
                for (var src = 0; src < detail.Count; src++)
                {
                    var r = detail[src];
                    if (r != null && detailTracked.Contains(r))
                    {
                        if (dst != src)
                        {
                            detail[dst] = detail[src];
                            detailBounds[dst] = detailBounds[src];
                        }
                        dst++;
                    }
                }
                if (dst < detail.Count)
                {
                    var count = detail.Count - dst;
                    detail.RemoveRange(dst, count);
                    detailBounds.RemoveRange(dst, count);
                }
            }
            else if (!DetailShaders.Contains(shader))
                DetailShaders.Add(shader);
            detailScan.Reset();
            Debug.Log($"[QuestPerformance] detail cull shaders: {string.Join(", ", DetailShaders)}");
        }

        /// <summary>Foliage (the DetailCull shaders) whose bounds lie wholly beyond this distance is hidden, while the
        /// rest of the level keeps the far plane: the PC's 1500 m for the rocks and the mountain, the leaves to a few
        /// hundred metres (Tropics' far jungle is 7 M triangles at 1500 m). Foliage and rocks share their layers
        /// (Default, Map: the climbing layer), so Camera.layerCullDistances cannot do it. 0: off</summary>
        public static void FoliageFar(float distance)
        {
            DetailFarDistance = distance;
            ForgetDetail();
            if (distance <= 0f && DetailAngle <= 0f)
                DetailCull(0f);
            detailScan.Reset();
            Debug.Log($"[QuestPerformance] foliage beyond {distance} m hidden");
        }

        /// <summary>foliage at least this big - far tree crowns - is not hidden by the far distance; 0: no limit</summary>
        public static void FoliageFarMaxRadius(float metres)
        {
            DetailFarMaxRadius = metres;
            Debug.Log($"[QuestPerformance] foliage far max radius {metres:F1} m");
        }

        /// <summary>W/Vine whose bounds lie wholly beyond this distance is hidden (E4: Tropics' hanging vines, 9k
        /// vertices each, most of them far behind the dunes and rocks; seen from afar they are thin lines). 0: off</summary>
        public static void VineFar(float distance)
        {
            VineFarDistance = distance;
            ForgetDetail();
            if (distance <= 0f)
                foreach (var r in vines)
                    if (r != null)
                        r.forceRenderingOff = false;
            detailScan.Reset();
            Debug.Log($"[QuestPerformance] vines beyond {distance} m hidden");
        }


        /// <summary>Small MeshRenderers (bounds radius below SmallFarRadius) whose bounds lie wholly beyond
        /// this distance are hidden. Sets the distance, shows everything this rule hid, clears its lists,
        /// and rescans. 0: off</summary>
        public static void SmallFar(float distance)
        {
            SmallFarDistance = distance;
            for (var i = 0; i < smallList.Count; i++)
            {
                var e = smallList[i];
                if (e.hidden && e.renderer != null)
                    e.renderer.forceRenderingOff = false;
            }
            var count = smallList.Count;
            var hiddenCount = 0;
            for (var i = 0; i < smallList.Count; i++)
                if (smallList[i].hidden)
                    hiddenCount++;
            smallList.Clear();
            smallSeen.Clear();
            smallCursor = 0;
            detailScan.Reset();
            Debug.Log($"[QuestPerformance] small things (radius < {SmallFarRadius} m) beyond {distance} m hidden ({count} tracked, {hiddenCount} were hidden)");
        }

        /// <summary>Sets the radius below which a MeshRenderer counts as small. Shows everything this rule
        /// hid, clears its lists, and rescans</summary>
        public static void SmallRadius(float metres)
        {
            SmallFarRadius = metres;
            for (var i = 0; i < smallList.Count; i++)
            {
                var e = smallList[i];
                if (e.hidden && e.renderer != null)
                    e.renderer.forceRenderingOff = false;
            }
            var count = smallList.Count;
            var hiddenCount = 0;
            for (var i = 0; i < smallList.Count; i++)
                if (smallList[i].hidden)
                    hiddenCount++;
            smallList.Clear();
            smallSeen.Clear();
            smallCursor = 0;
            detailScan.Reset();
            Debug.Log($"[QuestPerformance] small things (radius < {metres} m) beyond {SmallFarDistance} m hidden ({count} tracked, {hiddenCount} were hidden)");
        }

        /// <summary>Everything shown again and the lists dropped: the next scan picks the renderers the knobs now need</summary>
        /// <summary>The ivy clumps (FoliageGD, mesh Cube.006: 644 triangles) whose bounds lie wholly beyond this distance
        /// draw a far version of 148 triangles (scripts/far_meshes.py, Resources/PeakQuestFar). E4: Tropics has about
        /// 9,600 of them 175-450 m away, 6.2 million triangles in the frustum; hiding them lost the far pillars' purple
        /// clumps (sp41). 0: the game's mesh everywhere</summary>
        public static void IvyFar(float distance) => SetFar(0, distance);

        /// <summary>The ivy bushes (FoliageGD, mesh Plane.003: 1,992 triangles, 3 m across) beyond this distance draw one
        /// of the game's own LODs of that mesh (Plane.003_LOD2, 498 triangles, or _LOD3, 217: BushFarLod). The level
        /// generator places them as plain renderers, without the LOD group the mesh was made for: at Tropics' reference
        /// view 167 of them stand 120-250 m away, 333 thousand triangles of the view's ~700 thousand of foliage (sp94,
        /// 09.11). 0: the game's mesh everywhere</summary>
        public static void BushFar(float distance) => SetFar(1, distance);

        /// <summary>Which of the bush's LODs is its far mesh: 2 or 3</summary>
        public static void BushFarLod(int lod)
        {
            ForgetDetail();
            FarMeshes[1] = new FarMesh { Mesh = FarMeshes[1].Mesh, Vertices = FarMeshes[1].Vertices, Resource = $"PeakQuestFar/BushIvyLod{lod}", Distance = FarMeshes[1].Distance, Always = FarMeshes[1].Always };
            SetFar(1, FarMeshes[1].Distance);
        }

        /// <summary>The thorn bushes' spikes (W/Peak_Rock, mesh Spikes: 17,780 triangles, 4,445 separate spikes) everywhere
        /// draw a thinned mesh keeping every 4th or 8th spike. 0: the game's mesh; 4 or 8: PeakQuestFar/SpikesThin4 or
        /// SpikesThin8</summary>
        public static void SpikesThin(int every)
        {
            ForgetDetail();
            var resource = every > 0 ? $"PeakQuestFar/SpikesThin{every}" : FarMeshes[2].Resource;
            var distance = every > 0 ? 1f : 0f;
            FarMeshes[2] = new FarMesh { Mesh = FarMeshes[2].Mesh, Vertices = FarMeshes[2].Vertices, Resource = resource, Distance = distance, Always = true };
            SetFar(2, distance);
        }

        private static void SetFar(int index, float distance)
        {
            FarMeshes[index].Distance = distance;
            ForgetDetail();
            detailScan.Reset();
            var mesh = FarMeshes[index].Load();
            Debug.Log($"[QuestPerformance] {FarMeshes[index].Mesh} beyond {distance} m drawn with {(mesh != null ? mesh.name : "no far mesh")}");
        }

        /// <summary>A foliage mesh the level bundles place by the thousand, and the lighter mesh drawn in its place
        /// from a distance on (scripts/far_meshes.py writes it into Resources/PeakQuestFar)</summary>
        private sealed class FarMesh
        {
            public string Mesh;
            public int Vertices;
            public string Resource;
            public float Distance;
            public bool Always;
            private Mesh loaded;
            private string loadedResource;
            private bool looked;

            public Mesh Load()
            {
                if (!looked || loadedResource != Resource)
                {
                    looked = true;
                    loadedResource = Resource;
                    loaded = string.IsNullOrEmpty(Resource) ? null : Resources.Load<Mesh>(Resource);
                    Debug.Log($"[QuestPerformance] far mesh for {Mesh}: {(loaded != null ? $"{loaded.name}, {loaded.vertexCount} vertices" : "missing")}");
                }
                return loaded;
            }
        }

        private static readonly FarMesh[] FarMeshes =
        {
            new FarMesh { Mesh = "Cube.006", Vertices = 638, Resource = "PeakQuestFar/IvyClumpFar", Distance = 200f },
            new FarMesh { Mesh = "Plane.003", Vertices = 1428, Resource = "PeakQuestFar/BushIvyLod2", Distance = 80f },
            new FarMesh { Mesh = "Spikes", Vertices = 22225, Resource = "PeakQuestFar/SpikesThin4", Distance = 1f, Always = true },
        };

        private static bool AnyFarMesh => FarMeshes.Any(f => f.Distance > 0f);
        private static readonly System.Collections.Generic.Dictionary<Renderer, (MeshFilter filter, Mesh near, FarMesh far, Mesh current)> farSwaps = new();

        private static void ForgetDetail()
        {
            scanQueue = null;
            foreach (var pair in farSwaps)
                if (pair.Key != null && pair.Value.filter != null)
                    pair.Value.filter.sharedMesh = pair.Value.near;
            farSwaps.Clear();
            detailIgnored.Clear();
            foreach (var r in detail)
                if (r != null)
                    r.forceRenderingOff = false;
            detail.Clear();
            detailBounds.Clear();
            detailTracked.Clear();
            vines.Clear();
            foliage.Clear();
            detailCursor = 0;
            detailRefresh = 0;
            // SmallFar: destroyed renderers need no restore; only unhide what we hid
            for (var i = 0; i < smallList.Count; i++)
            {
                var e = smallList[i];
                if (e.hidden && e.renderer != null)
                    e.renderer.forceRenderingOff = false;
            }
            smallList.Clear();
            smallSeen.Clear();
            smallCursor = 0;
        }

        public static float DetailAngle;
        public static float DetailFarDistance = 250f;
        /// <summary>foliage at least this big - far tree crowns - is not hidden by the far distance; 0: no limit</summary>
        public static float DetailFarMaxRadius = 10f;
        /// <summary>Default 120 m (sp41, Tropics: -4 ms of GPU, nothing missing in the shots)</summary>
        public static float VineFarDistance = 120f;
        private static readonly System.Collections.Generic.HashSet<Renderer> vines = new();
        private static readonly System.Collections.Generic.HashSet<Renderer> foliage = new();
        public static float DetailMaxRadius;
        private static readonly System.Collections.Generic.List<string> DetailShaders = new() { "GD/FoliageGD", "GD/FoliageGD-Opaque", "GD/GDGrass" };

        private struct DetailBounds
        {
            public Vector3 centre;
            public float radius;
            public bool hidden;
            public bool vine, foliage, swap;
        }

        /// <summary>Entries of each list the rules look at in a frame: a forest has thousands of them, and a quarter
        /// of the list a frame cost the main thread about 2 ms there (level 100's Roots, sp96-asw16)</summary>
        public static int DetailPerFrame = 600;
        private static readonly Unity.Profiling.ProfilerMarker DetailMarker = new("PeakQuest detail cull");

        private static readonly System.Collections.Generic.List<Renderer> detail = new();
        private static readonly System.Collections.Generic.List<DetailBounds> detailBounds = new();
        private static readonly System.Collections.Generic.HashSet<Renderer> detailTracked = new();
        private static readonly System.Collections.Generic.HashSet<Renderer> detailIgnored = new();
        private static ScanSchedule detailScan;

        /// <summary>The foliage scan's walk in progress (null: none) and how much of it a frame may take (ms)</summary>
        private static Renderer[] scanQueue;
        private static int scanCursor, scanSmallCursor, scanFrames;
        private static readonly System.Diagnostics.Stopwatch scanWork = new();
        public static float ScanBudgetMs = 4f;

        private static System.Reflection.PropertyInfo loadingProperty;
        private static bool loadingLooked;

        /// <summary>The game's LoadingScreenHandler.loading: a scene load with its loading screen in progress</summary>
        private static bool GameLoading()
        {
            if (!loadingLooked)
            {
                loadingLooked = true;
                foreach (var assembly in System.AppDomain.CurrentDomain.GetAssemblies())
                {
                    var type = assembly.GetType("LoadingScreenHandler");
                    if (type == null)
                        continue;
                    loadingProperty = type.GetProperty("loading", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    break;
                }
            }
            return loadingProperty != null && loadingProperty.GetValue(null) is bool loading && loading;
        }
        private static int detailCursor;
        private static int detailRefresh;
        private static Vector3 detailEye;

        /// <summary>Every small MeshRenderer whose bounds lie wholly beyond SmallFarDistance is hidden, so that
        /// the camera's far plane can go out to 1000 m for the big rocks only. 0: off</summary>
        public static float SmallFarDistance = 250f;
        /// <summary>Bounds radius below which a renderer counts as small (metres)</summary>
        public static float SmallFarRadius = 10f;

        private struct SmallEntry
        {
            public Renderer renderer;
            public Vector3 centre;
            public float radius;
            public bool hidden;
        }

        private static readonly System.Collections.Generic.List<SmallEntry> smallList = new();
        private static readonly System.Collections.Generic.HashSet<Renderer> smallSeen = new();
        private static int smallCursor;
        private static int smallRefresh;
        private static Vector3 smallEye;

        /// <summary>Before the main camera (or PeakViews' shot camera) renders, from where it is then (after a bench's
        /// pin moved the rig): DetailPerFrame of the foliage renderers a frame, all of them when the camera jumped more than
        /// 20 m (a shot elsewhere and back); new renderers (a level's late parts, a segment) by the scan schedule</summary>
        private static void DetailCullTick(ScriptableRenderContext context, Camera camera)
        {
            if ((DetailAngle <= 0f && DetailFarDistance <= 0f && VineFarDistance <= 0f && !AnyFarMesh && SmallFarDistance <= 0f) || camera == null || (camera != Camera.main && camera.name != "PeakViews Camera"))
                return;
            using var detailMarker = DetailMarker.Auto();
            if (scanQueue == null && detailScan.Due())
            {
                var dst = 0;
                for (var src = 0; src < detail.Count; src++)
                {
                    if (detail[src] != null)
                    {
                        if (dst != src)
                        {
                            detail[dst] = detail[src];
                            detailBounds[dst] = detailBounds[src];
                        }
                        dst++;
                    }
                }
                if (dst < detail.Count)
                {
                    var count = detail.Count - dst;
                    detail.RemoveRange(dst, count);
                    detailBounds.RemoveRange(dst, count);
                }
                detailTracked.RemoveWhere(r => r == null);
                detailIgnored.RemoveWhere(r => r == null);
                vines.RemoveWhere(r => r == null);
                foliage.RemoveWhere(r => r == null);
                smallSeen.RemoveWhere(r => r == null);
                smallList.RemoveAll(e => e.renderer == null);
                scanQueue = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
                scanCursor = 0;
                scanSmallCursor = 0;
                scanFrames = 0;
                scanWork.Reset();
            }
            if (scanQueue != null)
            {
                // A slice of the walk a frame (ScanBudgetMs): the first walk of a level's renderers took 1.2 s in
                // one frame in the main menu, whose background is a level (17.11)
                scanFrames++;
                scanWork.Start();
                var sliceStart = scanWork.Elapsed.TotalMilliseconds;
                // behind a loading screen nobody sees a long frame: the whole walk at once, so a level starts with
                // its foliage rules applied
                var budget = GameLoading() ? float.MaxValue : ScanBudgetMs;
                var renderers = scanQueue;
                while (scanCursor < renderers.Length)
                {
                    if ((scanCursor & 63) == 0 && scanWork.Elapsed.TotalMilliseconds - sliceStart > budget)
                        break;
                    var r = renderers[scanCursor++];
                    if (r == null)
                        continue;
                    var material = r.sharedMaterial;
                    if (material == null || material.shader == null || detailTracked.Contains(r) || detailIgnored.Contains(r))
                        continue;
                    var shader = material.shader.name;
                    var vine = shader == "W/Vine";
                    // Only the vines while only VineFar is on: the leaves are thousands of renderers to walk
                    var isFoliage = DetailShaders.Contains(shader);
                    var leaves = (DetailAngle > 0f || DetailFarDistance > 0f) && isFoliage;
                    var swapped = false;
                    if ((shader == "GD/FoliageGD" || shader == "W/Peak_Rock") && r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null)
                    {
                        var mesh = filter.sharedMesh;
                        foreach (var far in FarMeshes)
                            if (far.Distance > 0f && mesh.vertexCount == far.Vertices && mesh.name == far.Mesh && far.Load() != null)
                            {
                                farSwaps[r] = (filter, mesh, far, mesh);
                                swapped = true;
                                break;
                            }
                    }
                    if (!leaves && !swapped && !(vine && VineFarDistance > 0f))
                    {
                        // not looked at again until the knobs change: the scan walks every renderer, and the
                        // names it reads are new strings
                        detailIgnored.Add(r);
                        continue;
                    }
                    if (vine)
                        vines.Add(r);
                    if (isFoliage)
                        foliage.Add(r);
                    detailTracked.Add(r);
                    detail.Add(r);
                    var b = r.bounds;
                    detailBounds.Add(new DetailBounds { centre = b.center, radius = b.extents.magnitude, hidden = r.forceRenderingOff, vine = vines.Contains(r), foliage = foliage.Contains(r), swap = farSwaps.ContainsKey(r) });
                }
                // SmallFar, after the foliage rule took its own (detailTracked is complete now: a renderer has one owner)
                if (SmallFarDistance > 0f && scanCursor >= renderers.Length)
                    while (scanSmallCursor < renderers.Length)
                    {
                        if ((scanSmallCursor & 63) == 0 && scanWork.Elapsed.TotalMilliseconds - sliceStart > budget)
                            break;
                        var r = renderers[scanSmallCursor++];
                        if (r != null && r is MeshRenderer && r.enabled && !r.forceRenderingOff && !detailTracked.Contains(r) && smallSeen.Add(r)
                            && r.bounds.extents.magnitude < SmallFarRadius && r.GetComponentInParent<Rigidbody>() == null)
                        {
                            var b = r.bounds;
                            smallList.Add(new SmallEntry { renderer = r, centre = b.center, radius = b.extents.magnitude, hidden = false });
                        }
                    }
                scanWork.Stop();
                if (scanCursor >= renderers.Length && (SmallFarDistance <= 0f || scanSmallCursor >= renderers.Length))
                {
                    ScanTook($"foliage renderers ({renderers.Length} over {scanFrames} frames)", scanWork);
                    scanWork.Reset();
                    scanQueue = null;
                }
            }
            var eye = camera.transform.position;
            // SmallFar per-frame: DetailPerFrame of the list, or all when the eye jumped more than 20 m
            if (smallList.Count > 0 && SmallFarDistance > 0f)
            {
                // the cached bounds, 64 a frame: a thing that moved (a platform, something kept over a scene load)
                for (var s = 0; s < 64; s++)
                {
                    if (smallRefresh >= smallList.Count)
                        smallRefresh = 0;
                    var e = smallList[smallRefresh];
                    if (e.renderer != null)
                    {
                        var b = e.renderer.bounds;
                        e.centre = b.center;
                        e.radius = b.extents.magnitude;
                        smallList[smallRefresh] = e;
                    }
                    smallRefresh++;
                }
                var smallFar = WithinView(SmallFarDistance);
                var smallAll = (smallEye - eye).sqrMagnitude > 400f;
                smallEye = eye;
                var smallPerFrame = smallAll ? smallList.Count : Mathf.Min(smallList.Count, DetailPerFrame);
                for (var s = 0; s < smallPerFrame; s++)
                {
                    if (smallCursor >= smallList.Count)
                        smallCursor = 0;
                    var e = smallList[smallCursor];
                    var hide = Vector3.Distance(e.centre, eye) - e.radius > smallFar;
                    if (hide != e.hidden)
                    {
                        e.hidden = hide;
                        if (e.renderer != null)
                            e.renderer.forceRenderingOff = hide;
                        smallList[smallCursor] = e;
                    }
                    smallCursor++;
                }
            }
            if (detail.Count == 0)
                return;
            for (var d = 0; d < 32; d++)
            {
                if (detailRefresh >= detail.Count)
                    detailRefresh = 0;
                var r = detail[detailRefresh];
                if (r != null)
                {
                    var b = r.bounds;
                    var entry = detailBounds[detailRefresh];
                    entry.centre = b.center;
                    entry.radius = b.extents.magnitude;
                    detailBounds[detailRefresh] = entry;
                }
                detailRefresh++;
            }
            var perFrame = (eye - detailEye).sqrMagnitude > 400f ? detail.Count : Mathf.Min(detail.Count, DetailPerFrame);
            detailEye = eye;
            for (var n = 0; n < perFrame; n++)
            {
                if (detailCursor >= detail.Count)
                    detailCursor = 0;
                var idx = detailCursor++;
                var entry = detailBounds[idx];
                var radius = entry.radius;
                var distance = Vector3.Distance(entry.centre, eye);
                var isVine = entry.vine;
                var isFoliage = entry.foliage;
                var isDetailCull = isFoliage || isVine;
                var far = WithinView(isVine && VineFarDistance > 0f ? VineFarDistance : DetailFarDistance);
                var farHide = far > 0f && distance - radius > far && (isVine || DetailFarMaxRadius <= 0f || radius < DetailFarMaxRadius);
                var hide = isDetailCull && ((DetailMaxRadius <= 0f || radius < DetailMaxRadius) && radius < DetailAngle * distance
                           || farHide);
                if (entry.hidden != hide)
                {
                    entry.hidden = hide;
                    if (detail[idx] != null)
                        detail[idx].forceRenderingOff = hide;
                    detailBounds[idx] = entry;
                }
                if (!entry.swap)
                    continue;
                var r = detail[idx];
                if (r != null && farSwaps.TryGetValue(r, out var swap) && swap.filter != null)
                {
                    var mesh = swap.far.Distance > 0f && (swap.far.Always || distance - radius > swap.far.Distance) ? swap.far.Load() : swap.near;
                    if (swap.current != mesh)
                    {
                        swap.filter.sharedMesh = mesh;
                        farSwaps[r] = (swap.filter, swap.near, swap.far, mesh);
                    }
                }
            }
        }

        /// <summary>What the frame draws: the renderers visible now (to any camera, the LOD each LODGroup picked) by
        /// shader, with their triangles, and by distance from the main camera; plus the render counters of the
        /// last frame (draw calls, set-pass calls, triangles; zero where the player does not record them)</summary>
        public static void Census() => instance.StartCoroutine(LogCensus());

        private static IEnumerator LogCensus()
        {
            var names = new[] { "Draw Calls Count", "SetPass Calls Count", "Batches Count", "Triangles Count", "Vertices Count", "Shadow Casters Count" };
            var recorders = names.Select(n => Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, n)).ToArray();
            yield return null;
            yield return null;
            Debug.Log("[QuestPerformance] counters: " + string.Join(", ", names.Select((n, i) => $"{n} {recorders[i].LastValue}")));
            foreach (var r in recorders)
                r.Dispose();

            var cam = Camera.main;
            var eye = cam != null ? cam.transform.position : Vector3.zero;
            var bands = new[] { 10f, 25f, 50f, 100f, 250f, float.MaxValue };
            var byBand = new (int renderers, long triangles)[bands.Length];
            var byShader = new System.Collections.Generic.Dictionary<string, (int renderers, long triangles)>();
            int total = 0;
            long totalTriangles = 0;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.isVisible)
                    continue;
                var mesh = r switch
                {
                    SkinnedMeshRenderer s => s.sharedMesh,
                    MeshRenderer when r.TryGetComponent<MeshFilter>(out var filter) => filter.sharedMesh,
                    _ => null
                };
                var materials = r.sharedMaterials;
                for (var i = 0; i < materials.Length; i++)
                {
                    long triangles = mesh != null && i < mesh.subMeshCount ? (long)mesh.GetIndexCount(i) / 3 : 0;
                    var key = materials[i] != null && materials[i].shader != null ? materials[i].shader.name : "(none)";
                    if (r is not MeshRenderer and not SkinnedMeshRenderer)
                        key += $" [{r.GetType().Name}]";
                    byShader.TryGetValue(key, out var s);
                    byShader[key] = (s.renderers + 1, s.triangles + triangles);
                    totalTriangles += triangles;
                    var d = Vector3.Distance(eye, r.bounds.ClosestPoint(eye));
                    var band = Array.FindIndex(bands, b => d < b);
                    byBand[band] = (byBand[band].renderers + 1, byBand[band].triangles + triangles);
                }
                total++;
            }
            Debug.Log($"[QuestPerformance] visible: {total} renderers, {byShader.Values.Sum(s => s.renderers)} material slots, {totalTriangles / 1000}k triangles (each eye)");
            foreach (var (shader, s) in byShader.OrderByDescending(p => p.Value.triangles).Take(25))
                Debug.Log($"[QuestPerformance]   {s.triangles / 1000,6}k tris {s.renderers,5} slots  {shader}");
            for (var i = 0; i < bands.Length; i++)
                Debug.Log($"[QuestPerformance]   < {(bands[i] == float.MaxValue ? "far" : bands[i] + " m"),6}: {byBand[i].renderers,5} slots {byBand[i].triangles / 1000,6}k tris");
        }

        /// <summary>Renderers ShaderOff switched off, by the text it was given: only these go back on (the game keeps
        /// many renderers off itself)</summary>
        private static readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<Renderer>> Off = new();

        /// <summary>Switches off (or back on) the renderers whose material uses a shader whose name contains the text</summary>
        public static void ShaderOff(string name, bool on)
        {
            var n = 0;
            if (on)
            {
                if (Off.Remove(name, out var renderers))
                    foreach (var r in renderers.Where(r => r != null))
                    {
                        r.enabled = true;
                        n++;
                    }
            }
            else
            {
                var renderers = Off.TryGetValue(name, out var list) ? list : Off[name] = new();
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                             .Where(r => r.enabled && r.sharedMaterials.Any(m => m != null && m.shader != null && m.shader.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)))
                {
                    r.enabled = false;
                    renderers.Add(r);
                    n++;
                }
            }
            Debug.Log($"[QuestPerformance] {n} renderers with shader '{name}' {(on ? "on" : "off")}");
        }

        /// <summary>Switches off (or back on) rock renderers (W/Peak_Rock) within a distance band from the main camera
        /// whose mesh, material or hierarchy name matches text (* all)</summary>
        public static void RockBand(string text, float from, float to, bool on)
        {
            var key = FormattableString.Invariant($"{text} {from} {to}");
            if (on)
            {
                var renderers = Off.Remove(key, out var list)
                    ? list.Where(r => r != null).ToList()
                    : new List<Renderer>();
                foreach (var r in renderers)
                    r.enabled = true;
                LogRockBand(text, from, to, "on", renderers);
            }
            else
            {
                var renderers = Off.TryGetValue(key, out var list) ? list : Off[key] = new();
                var cam = Camera.main;
                var eye = cam != null ? cam.transform.position : Vector3.zero;
                var matched = FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                    .Where(r => r.enabled &&
                                r.sharedMaterials != null &&
                                r.sharedMaterials.Any(m => m != null && m.shader != null && m.shader.name.IndexOf("W/Peak_Rock", StringComparison.OrdinalIgnoreCase) >= 0) &&
                                IsBetween(Vector3.Distance(eye, r.bounds.center), from, to) &&
                                MatchesRock(r, text))
                    .ToList();
                foreach (var r in matched)
                {
                    r.enabled = false;
                    renderers.Add(r);
                }
                LogRockBand(text, from, to, "off", matched);
            }
        }

        /// <summary>Logs rock renderers (W/Peak_Rock) within a distance band from the main camera without switching anything off</summary>
        public static void RockList(float from, float to)
        {
            var cam = Camera.main;
            var eye = cam != null ? cam.transform.position : Vector3.zero;
            var matched = FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                .Where(r => r.enabled &&
                            r.sharedMaterials != null &&
                            r.sharedMaterials.Any(m => m != null && m.shader != null && m.shader.name.IndexOf("W/Peak_Rock", StringComparison.OrdinalIgnoreCase) >= 0) &&
                            IsBetween(Vector3.Distance(eye, r.bounds.center), from, to) &&
                            MatchesRock(r, "*"))
                .ToList();
            LogRockBand("*", from, to, "list", matched);
        }

        private static bool IsBetween(float d, float from, float to) => d >= Mathf.Min(from, to) && d <= Mathf.Max(from, to);

        private static Mesh GetRendererMesh(Renderer r) => r switch
        {
            MeshRenderer when r.TryGetComponent<MeshFilter>(out var filter) => filter.sharedMesh,
            SkinnedMeshRenderer smr => smr.sharedMesh,
            _ => null
        };

        private static int MeshTriangles(Mesh mesh)
        {
            if (mesh == null)
                return 0;
            var triangles = 0;
            for (var i = 0; i < mesh.subMeshCount; i++)
                triangles += (int)(mesh.GetIndexCount(i) / 3);
            return triangles;
        }

        private static bool MatchesRock(Renderer r, string text)
        {
            if (string.IsNullOrEmpty(text) || text == "*")
                return true;
            var mesh = GetRendererMesh(r);
            if (mesh != null && mesh.name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            var materials = r.sharedMaterials;
            if (materials != null)
            {
                for (var i = 0; i < materials.Length; i++)
                {
                    var m = materials[i];
                    if (m != null && m.name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            if (r.gameObject.name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            var parent = r.transform.parent;
            if (parent != null)
            {
                if (parent.name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                var grandparent = parent.parent;
                if (grandparent != null && grandparent.name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static void LogRockBand(string text, float from, float to, string state, IReadOnlyList<Renderer> renderers)
        {
            var byMesh = new Dictionary<string, (int count, float maxRadius, int tris, long totalTris, string material)>();
            long totalTriangles = 0;
            for (var i = 0; i < renderers.Count; i++)
            {
                var r = renderers[i];
                if (r == null)
                    continue;
                var mesh = GetRendererMesh(r);
                var meshName = mesh != null ? mesh.name : "(none)";
                var tris = MeshTriangles(mesh);
                totalTriangles += tris;
                var radius = r.bounds.extents.magnitude;
                var mat = r.sharedMaterials?.FirstOrDefault(m => m != null)?.name ?? "(none)";

                if (byMesh.TryGetValue(meshName, out var g))
                {
                    byMesh[meshName] = (
                        g.count + 1,
                        Mathf.Max(g.maxRadius, radius),
                        g.tris > 0 ? g.tris : tris,
                        g.totalTris + tris,
                        g.material != "(none)" ? g.material : mat
                    );
                }
                else
                {
                    byMesh[meshName] = (1, radius, tris, tris, mat);
                }
            }

            var tag = state == "off" ? "off: " : (state == "on" ? "on: " : (state == "list" ? "list: " : ": "));
            Debug.Log(FormattableString.Invariant($"[QuestPerformance] RockBand {text} {from}-{to} m {tag}{renderers.Count} renderers, {totalTriangles / 1000} k triangles"));

            foreach (var (meshName, s) in byMesh.OrderByDescending(p => p.Value.totalTris).Take(25))
                Debug.Log(FormattableString.Invariant($"[QuestPerformance]   {meshName} x{s.count} r {s.maxRadius:F0} m {s.tris} tris, material {s.material}"));
        }

        /// <summary>LODGroup.ForceLOD(level) on every LOD group whose finest level draws a shader whose name holds the
        /// text (-1: Unity's own choice again): the Alpine's ice rocks are 50-100 m across, so they keep LOD0 (8.9k
        /// triangles) at any bias, and under MSAA 4x's small bins their geometry is what costs</summary>
        public static void ForceLod(string shader, int level)
        {
            shader = shader.Replace('+', ' ');
            var n = 0;
            foreach (var group in FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var lods = group.GetLODs();
                if (lods.Length == 0 || !lods[0].renderers.Any(r => r != null && r.sharedMaterials.Any(m =>
                        m != null && m.shader != null && m.shader.name.IndexOf(shader, StringComparison.OrdinalIgnoreCase) >= 0)))
                    continue;
                group.ForceLOD(level < 0 ? -1 : Mathf.Min(level, lods.Length - 1));
                n++;
            }
            Debug.Log($"[QuestPerformance] {n} LOD groups of '{shader}' forced to LOD {level}");
        }

        /// <summary>Materials ShaderSwap gave another shader, with the shader each had before</summary>
        private static readonly System.Collections.Generic.Dictionary<Material, Shader> SwappedTo = new();

        /// <summary>Every loaded material whose shader's name contains <paramref name="name"/> drawn with the shader
        /// <paramref name="to"/> instead ('+' for a space; "-" puts them all back): what a shader's own shading costs
        /// against its geometry (Universal+Render+Pipeline/Unlit), or against a cheaper port</summary>
        public static void ShaderSwap(string name, string to)
        {
            var n = 0;
            if (to == "-")
            {
                foreach (var (material, shader) in SwappedTo)
                    if (material != null)
                    {
                        material.shader = shader;
                        n++;
                    }
                SwappedTo.Clear();
                Debug.Log($"[QuestPerformance] {n} materials back to their own shaders");
                return;
            }
            var target = Shader.Find(to.Replace('+', ' '));
            if (target == null)
            {
                Debug.Log($"[QuestPerformance] no shader '{to}'");
                return;
            }
            foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
                if (material.shader != null && material.shader != target &&
                    material.shader.name.IndexOf(name.Replace('+', ' '), StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (!SwappedTo.ContainsKey(material))
                        SwappedTo[material] = material.shader;
                    material.shader = target;
                    n++;
                }
            Debug.Log($"[QuestPerformance] {n} materials with '{name}' -> {target.name}");
        }

        /// <summary>PeakVR's "Foveated Rendering" (0..1) for this run: it sets the XR display's level from its config
        /// every frame, so the config entry is what changes (by reflection, PeakVR is baked into the game's DLLs)</summary>
        public static void Foveation(float level)
        {
            var config = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("PeakVR.Plugin")).FirstOrDefault(t => t != null)
                ?.GetProperty("Config", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                ?.GetValue(null);
            var entry = config?.GetType().GetProperty("FoveationLevel")?.GetValue(config);
            entry?.GetType().GetProperty("Value")?.SetValue(entry, level);
            var displays = new System.Collections.Generic.List<UnityEngine.XR.XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            Debug.Log($"[QuestPerformance] foveation {level} ({(entry != null ? "PeakVR config" : "no PeakVR config")}), display level " +
                      string.Join(",", displays.Select(d => d.foveatedRenderingLevel)));
        }

        /// <summary>Switches off (or on) the cameras with that name ('+' for a space), e.g. the Airport's "Mirror+Cam"</summary>
        public static void CameraOff(string name, bool on)
        {
            name = name.Replace('+', ' ');
            var cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(c => c.name == name).ToList();
            foreach (var c in cameras)
                c.enabled = on;
            Debug.Log($"[QuestPerformance] {cameras.Count} cameras '{name}' {(on ? "on" : "off")}");
        }

        private static readonly System.Collections.Generic.Dictionary<ParticleSystem, (int max, float rate, Color color)> ThinnedByName = new();

        /// <summary>The particle systems whose name contains <paramref name="name"/> ('+' for a space): 1/factor as many
        /// particles (cap and emission), each factor times as opaque (start colour's alpha, capped at 1), so the cloud
        /// keeps about its density for a fraction of the overdraw. 1 restores them, 0 switches their renderers off.
        /// For the Kiln's campfire smoke: 470 billboards of 8 m around a player standing at the fire (sp52)</summary>
        public static void ParticlesThin(string name, int factor)
        {
            name = name.Replace('+', ' ');
            var n = 0;
            foreach (var ps in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Where(p => p.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var main = ps.main;
                var emission = ps.emission;
                if (!ThinnedByName.TryGetValue(ps, out var original))
                    ThinnedByName[ps] = original = (main.maxParticles, emission.rateOverTimeMultiplier, main.startColor.color);
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                if (renderer != null)
                    renderer.enabled = factor != 0;
                var f = Mathf.Max(1, factor);
                main.maxParticles = Mathf.Max(1, original.max / f);
                emission.rateOverTimeMultiplier = original.rate / f;
                if (main.startColor.mode == ParticleSystemGradientMode.Color)
                {
                    var c = original.color;
                    c.a = Mathf.Min(1f, c.a * f);
                    main.startColor = c;
                }
                n++;
                Debug.Log(FormattableString.Invariant($"[QuestPerformance] particles '{ps.name}': max {original.max} -> {main.maxParticles}, rate {original.rate:F1} -> {emission.rateOverTimeMultiplier:F1}, colour mode {main.startColor.mode}, alpha {original.color.a:F2}, renderer {(factor != 0 ? "on" : "off")}"));
            }
            Debug.Log($"[QuestPerformance] {n} particle systems '{name}' thinned by {factor}");
        }
    }
}
