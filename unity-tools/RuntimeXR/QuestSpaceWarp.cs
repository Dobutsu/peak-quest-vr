using System;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace PeakQuest
{
    /// <summary>
    /// Application SpaceWarp (XR_FB_space_warp, OpenXR's SpaceWarpFeature, enabled at build time by QuestXRSetup): the
    /// game renders every other frame (36 a second at 72 Hz) and the runtime makes the frames between from the
    /// motion vectors and depth URP's XRDepthMotionPass draws (the XRMotionVectors pass of the shaders,
    /// unity-tools/Shaders/PeakQuestMotion.hlsl). Off at start: a probe (docs/roadmap.md, stage H).
    ///   QuestSpaceWarp.Set True|False    QuestSpaceWarp.Log    (quest-diag.sh invoke, or a PeakViews script)
    /// The app space pose (SpaceWarpFeature.SetAppSpacePosition/Rotation) is not handed over by default: PeakVR's rig
    /// (the head camera's parent) moves every frame with the character (its idle sway, the room-scale pull, the
    /// stick), and the delta Unity's plugin makes of it is in the world's axes (XR_FB_space_warp wants
    /// Inv(previous) * current) and read on the render thread while the main thread may be a frame on: the suspect
    /// for the whole world shaking in the synthesized frames (09.11, sp94r; Unity's forum: handing the pose over
    /// every frame makes Quest's frames jitter). The motion vectors hold all the camera's motion already; Meta's own
    /// uses of the delta are background pixels no draw touched (URP's camera motion fill leaves none) and cuts.
    ///   QuestSpaceWarp.AppSpace True|False   hand the rig's pose over every frame again (the old way), or not
    /// The objects' motion vectors stay off while SpaceWarp is on (11.11, sp96-asw1, the user: the whole world shook
    /// with them and stood still without, the hands and a held item jitter a little): every material's XRMotionVectors
    /// pass is switched off, again after each scene load (a level brings its own materials with the pass on), and the
    /// runtime reprojects from the head's motion and the depth alone. Until the pass writes the right vectors:
    ///   QuestSpaceWarp.ObjectMotion True|False   the objects' motion vectors with SpaceWarp on, or not (default)
    /// </summary>
    public static class QuestSpaceWarp
    {
        public static bool On { get; private set; }

        /// <summary>Hand the head camera's parent's pose to the runtime every frame (off: the pose stays identity)</summary>
        public static bool AppSpacePose { get; private set; }

        /// <summary>Let the objects draw their motion vectors while SpaceWarp is on (off: the world shakes, 11.11)</summary>
        public static bool ObjectMotionVectors { get; private set; }

        private static bool hooked;
        // Re-apply the passes this long after a scene load: a level's segments and props stream in after it
        private static readonly float[] reapplyDelays = { 0.5f, 3f, 10f, 30f };
        private static float sceneLoadedAt = -1f;
        private static int reapplyNext = reapplyDelays.Length;
        private static Camera head;

        // PeakVR's setting (VR Graphics > SpaceWarp, patches/peakvr/0012), read by reflection once a second: PeakVR is
        // baked into the game's assemblies, which this one does not reference. Applied when it changes, and at start
        // once the head camera is there; a script's Set stands until the setting changes
        private static object setting;
        private static System.Reflection.PropertyInfo settingValue;
        private static bool settingLooked;
        private static bool? settingSeen;
        private static float nextSettingPoll;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Watch()
        {
            Application.onBeforeRender += PollSetting;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) =>
            {
                sceneLoadedAt = Time.unscaledTime;
                reapplyNext = 0;
            };
        }

        private static void ReapplyPasses()
        {
            if (reapplyNext >= reapplyDelays.Length || Time.unscaledTime < sceneLoadedAt + reapplyDelays[reapplyNext])
                return;
            reapplyNext++;
            if (On && !ObjectMotionVectors)
                Passes(false, quiet: true);
        }

        private static void PollSetting()
        {
            ReapplyPasses();
            if (Time.unscaledTime < nextSettingPoll)
                return;
            nextSettingPoll = Time.unscaledTime + 1f;
            KeepCadence();
            if (!settingLooked)
            {
                const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance |
                                                           System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                System.Type plugin = null;
                foreach (var assembly in System.AppDomain.CurrentDomain.GetAssemblies())
                    if ((plugin = assembly.GetType("PeakVR.Plugin")) != null)
                        break;
                var config = plugin?.GetProperty("Config", all)?.GetValue(null);
                if (config == null)
                    return;  // PeakVR has not bound its settings yet
                settingLooked = true;
                setting = config.GetType().GetProperty("SpaceWarp", all)?.GetValue(config);
                settingValue = setting?.GetType().GetProperty("Value");
                if (settingValue == null)
                    Debug.Log("[QuestSpaceWarp] PeakVR has no SpaceWarp setting: scripts only");
            }
            if (settingValue == null || Head() == null)
                return;
            var wanted = (bool)settingValue.GetValue(setting);
            if (settingSeen == wanted)
                return;
            var first = settingSeen == null;
            settingSeen = wanted;
            if (wanted || !first)
                Set(wanted);
        }

        public static void Set(bool on)
        {
            var feature = OpenXRSettings.Instance != null ? OpenXRSettings.Instance.GetFeature<SpaceWarpFeature>() : null;
            if (feature == null || !feature.enabled)
            {
                Debug.Log($"[QuestSpaceWarp] no SpaceWarp feature in this build ({(feature == null ? "missing" : "disabled")})");
                return;
            }
            if (!OpenXRRuntime.IsExtensionEnabled(SpaceWarpFeature.k_OpenXRRequestedExtensions))
            {
                Debug.Log("[QuestSpaceWarp] the runtime did not enable XR_FB_space_warp");
                return;
            }
            if (!AppSpacePose)
            {
                // the plugin's pose starts all zeros (not even a unit quaternion): identity, once
                SpaceWarpFeature.SetAppSpacePosition(Vector3.zero);
                SpaceWarpFeature.SetAppSpaceRotation(Quaternion.identity);
            }
            var ok = SpaceWarpFeature.SetSpaceWarp(on);
            On = on && ok;
            ConfigureCadence(On);
            // Off: the passes back as they were (they draw only while motion vectors are asked for anyway)
            Passes(!On || ObjectMotionVectors);
            if (!hooked)
            {
                hooked = true;
                Application.onBeforeRender += PushAppSpace;
                UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += (_, camera) => RebaseHistory(camera);
                UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += (_, camera) => MeasureHistory(camera);
            }
            Debug.Log($"[QuestSpaceWarp] {(on ? "on" : "off")}: {(ok ? "ok" : "refused")}");
        }

        // ---- The frame rate under SpaceWarp on a Pico ----
        // The Quest's runtime halves the game's frame rate by itself while SpaceWarp is on (xrWaitFrame paces to two
        // display frames). Pico's does not: with XR_FB_space_warp on (the REPO port's Pico 4, OS 5.9.9, 25.11, REPO VR
        // docs/pico.md) Unity went on rendering at the display rate, the synthesized frames wasted. On a Pico the frame
        // rate is capped to half the display rate (72 Hz: 36, 90 Hz: 45; QuestRefreshRate asks for 72) with the vSync
        // count 0; SpaceWarp off puts back the vSync count and frame rate cap from before. Checked once a second: the
        // display rate may change (the system menu), and the game's settings may set the cap again
        private static (int vSync, int targetFrameRate)? beforeCadence;
        private static int cadenceCap;

        private static void ConfigureCadence(bool spaceWarpOn)
        {
            if (!QuestPico.IsPico)
                return;
            if (spaceWarpOn)
            {
                beforeCadence ??= (QualitySettings.vSyncCount, Application.targetFrameRate);
                var hz = QuestRefreshRate.Current;
                var known = hz >= 50f;
                cadenceCap = Mathf.RoundToInt((known ? hz : 72f) / 2f);
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = cadenceCap;
                Debug.Log($"[QuestSpaceWarp] Pico{(QuestPico.IsUltra ? " 4 Ultra" : "")}: display " +
                          $"{(known ? hz.ToString("0.#") + " Hz" : "rate unknown, 72 Hz taken")}, frame rate capped to {cadenceCap}, vSyncCount 0");
            }
            else if (beforeCadence is { } before)
            {
                beforeCadence = null;
                cadenceCap = 0;
                QualitySettings.vSyncCount = before.vSync;
                Application.targetFrameRate = before.targetFrameRate;
                Debug.Log($"[QuestSpaceWarp] Pico: vSyncCount {before.vSync}, frame rate cap {before.targetFrameRate} as before SpaceWarp");
            }
        }

        private static void KeepCadence()
        {
            if (!On || cadenceCap == 0)
                return;
            var hz = QuestRefreshRate.Current;
            if (hz >= 50f && Mathf.RoundToInt(hz / 2f) != cadenceCap)
                ConfigureCadence(true);
            else if (Application.targetFrameRate != cadenceCap || QualitySettings.vSyncCount != 0)
            {
                Debug.Log($"[QuestSpaceWarp] Pico: the frame rate cap was set to {Application.targetFrameRate} " +
                          $"(vSyncCount {QualitySettings.vSyncCount}), back to {cadenceCap}");
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = cadenceCap;
            }
        }

        /// <summary>The XRMotionVectors pass of every loaded material on or off (Material.SetShaderPassEnabled): off,
        /// URP's motion pass draws no object and every pixel gets the camera's motion at the far plane. A measuring
        /// knob: what the pass costs for its objects, and how the frames between look without them</summary>
        public static void Passes(bool on) => Passes(on, false);

        private static void Passes(bool on, bool quiet)
        {
            var n = 0;
            foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (material.shader == null || material.FindPass("XRMotionVectors") < 0)
                    continue;
                if (material.GetShaderPassEnabled("XRMotionVectors") == on)
                    continue;
                material.SetShaderPassEnabled("XRMotionVectors", on);
                n++;
            }
            if (!quiet || n > 0)
                Debug.Log($"[QuestSpaceWarp] XRMotionVectors pass {(on ? "on" : "off")} on {n} materials");
        }

        /// <summary>The motion pass draws the rewritten shaders' objects only within that many metres of the eyes
        /// (PeakQuestMotion.hlsl, _PeakQuestMotionFar); 0: all of them</summary>
        public static void Far(float metres)
        {
            Shader.SetGlobalFloat("_PeakQuestMotionFar", metres);
            Debug.Log($"[QuestSpaceWarp] motion pass objects within {(metres > 0f ? metres + " m" : "any distance")}");
        }

        public static void ObjectMotion(bool on)
        {
            ObjectMotionVectors = on;
            if (On)
                Passes(on);
            Debug.Log($"[QuestSpaceWarp] the objects' motion vectors {(on ? "on" : "off")} with SpaceWarp");
        }

        public static void AppSpace(bool on)
        {
            AppSpacePose = on;
            if (!on)
            {
                SpaceWarpFeature.SetAppSpacePosition(Vector3.zero);
                SpaceWarpFeature.SetAppSpaceRotation(Quaternion.identity);
            }
            Debug.Log($"[QuestSpaceWarp] app space pose {(on ? "handed over every frame" : "identity")}");
        }

        public static void Log()
        {
            LogHistory();
            if (motionFrames > 0)
                Debug.Log(FormattableString.Invariant(
                    $"[QuestSpaceWarp] the rig over {motionFrames} frames: {motionMetres / motionFrames * 1000f:F1} mm and {motionDegrees / motionFrames:F2} degrees a frame on average, at most {motionMaxMetres * 1000f:F0} mm"));
            motionFrames = 0;
            motionMetres = motionDegrees = motionMaxMetres = 0f;
            var feature = OpenXRSettings.Instance != null ? OpenXRSettings.Instance.GetFeature<SpaceWarpFeature>() : null;
            if (feature != null)
                Debug.Log($"[QuestSpaceWarp] motion vector NDC {(feature.useRightHandedNDC ? "right" : "left")}-handed");
            var space = Head() != null ? Head().transform.parent : null;
            if (cadenceCap > 0)
                Debug.Log($"[QuestSpaceWarp] Pico frame rate cap {cadenceCap} (target {Application.targetFrameRate}, vSyncCount {QualitySettings.vSyncCount}, display {QuestRefreshRate.Current:0.#} Hz)");
            Debug.Log($"[QuestSpaceWarp] {(On ? "on" : "off")}, object motion vectors {(ObjectMotionVectors ? "on" : "off")}, app space pose {(AppSpacePose ? "handed over" : "identity")}, extension " +
                      $"{OpenXRRuntime.IsExtensionEnabled(SpaceWarpFeature.k_OpenXRRequestedExtensions)}, app space " +
                      $"{(space != null ? space.name + " at " + space.position.ToString("F2") : "none (identity)")}");
        }

        private static Camera Head()
        {
            if (head != null && head.isActiveAndEnabled)
                return head;
            head = Camera.main;
            if (head == null || head.stereoTargetEye == StereoTargetEyeMask.None)
                foreach (var camera in Camera.allCameras)
                    if (camera.stereoTargetEye != StereoTargetEyeMask.None && camera.targetTexture == null)
                    {
                        head = camera;
                        break;
                    }
            return head;
        }

        // The rig's motion frame to frame, whether handed over or not (Log prints it): what the delta pose would carry
        private static Vector3 lastSpacePosition;
        private static Quaternion lastSpaceRotation = Quaternion.identity;
        private static Transform lastSpace;
        private static int motionFrames;
        private static float motionMetres, motionDegrees, motionMaxMetres;

        private static void PushAppSpace()
        {
            if (!On)
                return;
            var camera = Head();
            var space = camera != null ? camera.transform.parent : null;
            if (space != null)
            {
                if (space == lastSpace)
                {
                    var metres = Vector3.Distance(space.position, lastSpacePosition);
                    motionMetres += metres;
                    motionMaxMetres = Mathf.Max(motionMaxMetres, metres);
                    motionDegrees += Quaternion.Angle(space.rotation, lastSpaceRotation);
                    motionFrames++;
                }
                lastSpace = space;
                lastSpacePosition = space.position;
                lastSpaceRotation = space.rotation;
            }
            if (!AppSpacePose)
                return;
            SpaceWarpFeature.SetAppSpacePosition(space != null ? space.position : Vector3.zero);
            SpaceWarpFeature.SetAppSpaceRotation(space != null ? space.rotation : Quaternion.identity);
        }

        // ---- The camera's own translation out of the motion vectors (11.11) ----
        // Offline (headset still on a table, Meta's overlay, work/diag/vr/asw-rig*): with the objects' pass on the
        // static world's vectors swing up and down every ~3 s, the same with the view pinned and with PeakVR's rig
        // frozen, and they vanish when the rewritten shaders' objects leave the pass (Far 0.01); the camera fill alone
        // (pass off) stays grey. The fill reconstructs at the far plane, where translation makes no motion: what the
        // objects add is exactly the camera's translation (parallax), which the user's test says is what shakes.
        // URP's XRDepthMotionPass keeps last frame's view-projections (m_ViewProjection) and moves them to "previous"
        // in its Update, called while the frame is recorded, after beginCameraRendering. Here, just before, last
        // frame's matrices are moved by the translation (or the whole rig motion) between the two frames, so every
        // pass (objects and the fill) measures motion as if the camera had not translated:
        //   QuestSpaceWarp.CameraMotion translation   the eyes' translation out (rotation kept: the static world gets
        //                                             what the fill gave it with the pass off, the objects their own
        //                                             motion; default)
        //   QuestSpaceWarp.CameraMotion rig           PeakVR's rig motion out (the character's physics, the stick, the
        //                                             turns), the head's own motion kept (its parallax too)
        //   QuestSpaceWarp.CameraMotion urp           URP's matrices untouched (sp96-asw1/asw2)
        public static string CameraMotionMode { get; private set; } = "translation";

        private static System.Reflection.FieldInfo rendererPassField, viewProjField, prevViewProjField, lastFrameField;
        private static bool historyLooked;
        private static Vector3 historyCamera;
        private static Matrix4x4 historyRig;
        private static bool haveHistory;
        // the matrices URP used, measured at the end of each frame: how far a point 2 m ahead moved (NDC), and how
        // much the rebase took out
        private static int historyFrames, historyRebased;
        private static float historyNdcSum, historyNdcMax, historyMetresSum;

        public static void CameraMotion(string mode)
        {
            mode = (mode ?? "").Trim().ToLowerInvariant();
            if (mode != "translation" && mode != "rig" && mode != "urp")
            {
                Debug.Log($"[QuestSpaceWarp] CameraMotion translation|rig|urp, not '{mode}'");
                return;
            }
            CameraMotionMode = mode;
            haveHistory = false;
            Debug.Log($"[QuestSpaceWarp] camera motion in the vectors: {mode}");
        }

        private static object DepthMotionPass(Camera camera)
        {
            const System.Reflection.BindingFlags inst = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic |
                                                        System.Reflection.BindingFlags.Public;
            var data = camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            var renderer = data != null ? data.scriptableRenderer : null;
            if (renderer == null)
                return null;
            if (!historyLooked)
            {
                historyLooked = true;
                rendererPassField = typeof(UnityEngine.Rendering.Universal.UniversalRenderer).GetField("m_XRDepthMotionPass", inst);
                var pass = typeof(UnityEngine.Rendering.Universal.XRDepthMotionPass);
                viewProjField = pass.GetField("m_ViewProjection", inst);
                prevViewProjField = pass.GetField("m_PreviousViewProjection", inst);
                lastFrameField = pass.GetField("m_LastFrameIndex", inst);
                if (rendererPassField == null || viewProjField == null || prevViewProjField == null || lastFrameField == null)
                    Debug.Log("[QuestSpaceWarp] URP's XRDepthMotionPass fields not found: CameraMotion has no effect");
            }
            if (rendererPassField == null || viewProjField == null || prevViewProjField == null || lastFrameField == null)
                return null;
            return renderer is UnityEngine.Rendering.Universal.UniversalRenderer ? rendererPassField.GetValue(renderer) : null;
        }

        private static void RebaseHistory(Camera camera)
        {
            if (!On || camera == null || camera != Head())
                return;
            var pass = DepthMotionPass(camera);
            if (pass == null)
                return;
            // URP's Update moves the history once a frame (frame index); nothing to do if it has already run
            if ((int)lastFrameField.GetValue(pass) == Time.frameCount)
                return;
            var rig = camera.transform.parent;
            var cameraNow = camera.transform.position;
            var rigNow = rig != null ? rig.localToWorldMatrix : Matrix4x4.identity;
            if (haveHistory && CameraMotionMode != "urp")
            {
                // last frame's VP applied to this frame's points as if the camera (rig) stood where it stands now:
                //   translation: VP' = VP * T(c_prev - c_now)      rig: VP' = VP * Rig_prev * Rig_now^-1
                var shift = CameraMotionMode == "rig"
                    ? historyRig * rigNow.inverse
                    : Matrix4x4.Translate(historyCamera - cameraNow);
                var vp = (Matrix4x4[])viewProjField.GetValue(pass);
                // single pass: views 0 and 1 (XRDepthMotionPass keeps 4 for two multipass passes)
                for (var i = 0; i < 2 && i < vp.Length; i++)
                    vp[i] = vp[i] * shift;
                historyRebased++;
                historyMetresSum += CameraMotionMode == "rig" ? ((Vector3)(historyRig.GetColumn(3) - rigNow.GetColumn(3))).magnitude
                                                              : (historyCamera - cameraNow).magnitude;
            }
            historyCamera = cameraNow;
            historyRig = rigNow;
            haveHistory = true;
        }

        private static void MeasureHistory(Camera camera)
        {
            if (!On || camera == null || camera != Head())
                return;
            var pass = DepthMotionPass(camera);
            if (pass == null)
                return;
            var vp = (Matrix4x4[])viewProjField.GetValue(pass);
            var prev = (Matrix4x4[])prevViewProjField.GetValue(pass);
            var point = camera.transform.position + camera.transform.forward * 2f;
            Vector4 p = new Vector4(point.x, point.y, point.z, 1f);
            var a = vp[0] * p;
            var b = prev[0] * p;
            if (Mathf.Abs(a.w) < 1e-6f || Mathf.Abs(b.w) < 1e-6f)
                return;
            var d = new Vector2(a.x / a.w - b.x / b.w, a.y / a.w - b.y / b.w).magnitude;
            historyFrames++;
            historyNdcSum += d;
            historyNdcMax = Mathf.Max(historyNdcMax, d);
        }

        private static void LogHistory()
        {
            if (historyFrames > 0)
                Debug.Log(FormattableString.Invariant(
                    $"[QuestSpaceWarp] camera motion {CameraMotionMode}: a point 2 m ahead moved {historyNdcSum / historyFrames:F5} NDC a frame on average (at most {historyNdcMax:F5}) over {historyFrames} frames; rebased {historyRebased} frames, {(historyRebased > 0 ? historyMetresSum / historyRebased * 1000f : 0f):F1} mm a frame taken out"));
            else
                Debug.Log($"[QuestSpaceWarp] camera motion {CameraMotionMode}: no frames measured");
            historyFrames = historyRebased = 0;
            historyNdcSum = historyNdcMax = historyMetresSum = 0f;
        }

        /// <summary>The motion vectors' NDC handedness the runtime is told (SpaceWarpFeature.useRightHandedNDC, the
        /// build's setting: left-handed). Right-handed flips the vectors' y (URP's _SpaceWarpNDCModifier); Unity's
        /// docs leave it to the device. A probe: which one the Quest wants decides whether vertical motion is
        /// extrapolated the right way or twice the wrong way</summary>
        public static void RightHandedNdc(bool on)
        {
            var feature = OpenXRSettings.Instance != null ? OpenXRSettings.Instance.GetFeature<SpaceWarpFeature>() : null;
            if (feature == null)
                return;
            feature.useRightHandedNDC = on;
            Debug.Log($"[QuestSpaceWarp] motion vector NDC {(feature.useRightHandedNDC ? "right" : "left")}-handed (asked {(on ? "right" : "left")})");
        }
    }
}
