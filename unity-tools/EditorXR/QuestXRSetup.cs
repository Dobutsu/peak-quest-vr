using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

namespace PeakQuest.Editor
{
    /// <summary>
    /// XR setup for the VR build (only copied into the project together with the XR packages):
    /// OpenXR as the Android loader, not started automatically (PeakVR's Plugin.Awake starts XR itself and adds its
    /// controller profiles to these features, patches/peakvr/0001), with Meta Quest support and the Quest controller
    /// profiles enabled. Ported from the Lethal Company port.
    /// </summary>
    public static class QuestXRSetup
    {
        private const string SettingsFolder = "Assets/XR";

        public static void Apply()
        {
            var perTarget = GetOrCreatePerTargetSettings();
            if (!perTarget.HasSettingsForBuildTarget(BuildTargetGroup.Android))
                perTarget.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
            if (!perTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);

            var general = perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            general.InitManagerOnStart = false;

            if (!XRPackageMetadataStore.AssignLoader(general.AssignedSettings, typeof(OpenXRLoader).FullName, BuildTargetGroup.Android))
                Debug.LogWarning("[QuestXRSetup] OpenXR loader was already assigned or could not be assigned");

            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
            var openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            Enable<MetaQuestFeature>(openXr);
            Enable<OculusTouchControllerProfile>(openXr);
            Enable<MetaQuestTouchPlusControllerProfile>(openXr);
            // 72 Hz asked for at session start (unity-tools/RuntimeXR/QuestRefreshRate.cs): otherwise the session keeps
            // the rate the shell runs at, often 90 Hz (docs/roadmap.md, C5)
            Enable<PeakQuest.QuestRefreshRate>(openXr);
            // Fixed foveated rendering (PEAKQUEST_XR=nofoveation: without). On 29.10 the Vulkan frame came out as garbage
            // with it (older frames and rows smeared through, menu and levels), even at level 0, back when the frame
            // had a depth prepass, DBuffer decals and multi-pass; since 01.11 it is clean (docs/roadmap.md, C3): URP
            // 17.3 foveates its intermediate passes on mobile XR too (at a render viewport scale of 1). The level is
            // PeakVR's "Foveated Rendering" (1 on the Quest, patches/peakvr/0009; QuestPerformance.Foveation);
            // patches/peakvr/0008 keeps PeakVR from adding a second instance of the feature
            var foveation = !(System.Environment.GetEnvironmentVariable("PEAKQUEST_XR") ?? "").Contains("nofoveation");
            var foveationFeature = openXr.GetFeature<UnityEngine.XR.OpenXR.Features.FoveatedRenderingFeature>();
            if (foveationFeature != null)
            {
                foveationFeature.enabled = foveation;
                EditorUtility.SetDirty(foveationFeature);
            }
            openXr.foveatedRenderingApi = OpenXRSettings.BackendFovationApi.SRPFoveation;
            Debug.Log($"[QuestXRSetup] foveated rendering feature {(foveation ? "on" : "off")}");

            // Application SpaceWarp (PEAKQUEST_XR=nospacewarp: without): the extension and the engine's motion vector
            // target are in the build, the game switches it on itself (unity-tools/RuntimeXR/QuestSpaceWarp.cs; off at
            // start). The build hook of OpenXR's feature writes the boot config entry it needs (xr-meta-enabled)
            var spaceWarp = !(System.Environment.GetEnvironmentVariable("PEAKQUEST_XR") ?? "").Contains("nospacewarp");
            var spaceWarpFeature = openXr.GetFeature<UnityEngine.XR.OpenXR.Features.SpaceWarpFeature>();
            if (spaceWarpFeature != null)
            {
                spaceWarpFeature.enabled = spaceWarp;
                EditorUtility.SetDirty(spaceWarpFeature);
            }
            Debug.Log($"[QuestXRSetup] SpaceWarp feature {(spaceWarpFeature == null ? "not found" : spaceWarp ? "on" : "off")}");

            // Multi-pass for now (patches/peakvr/0002: the game's shaders have no stereo instancing variants), so no
            // symmetric projection, which is for multiview

            // OpenXR's controller profiles (1.14.3 in the Lethal Company port) fetch their thumbsticks as StickControl in
            // FinishSetup, but declare them as Vector2Control unless this is defined: without it no Quest controller
            // device could be created. PeakVR's bindings (LCVR's) also use stick sub-controls
            const string stickDefine = "USE_STICK_CONTROL_THUMBSTICKS";
            var defines = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Android);
            if (!defines.Split(';').Contains(stickDefine))
                PlayerSettings.SetScriptingDefineSymbolsForGroup(BuildTargetGroup.Android,
                    string.IsNullOrEmpty(defines) ? stickDefine : defines + ";" + stickDefine);

            EditorUtility.SetDirty(perTarget);
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(openXr);
            AssetDatabase.SaveAssets();
            Debug.Log("[QuestXRSetup] OpenXR configured for Android (Meta Quest, Touch, Touch Plus)");
        }

        private static void Enable<T>(OpenXRSettings settings) where T : UnityEngine.XR.OpenXR.Features.OpenXRFeature
        {
            var feature = settings.GetFeature<T>();
            if (feature == null)
            {
                Debug.LogError($"[QuestXRSetup] feature {typeof(T).Name} not found");
                return;
            }

            feature.enabled = true;
            EditorUtility.SetDirty(feature);
        }

        private static XRGeneralSettingsPerBuildTarget GetOrCreatePerTargetSettings()
        {
            if (EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget existing) && existing != null)
                return existing;

            // Left by an earlier run that did not get to register it
            var path = $"{SettingsFolder}/XRGeneralSettingsPerBuildTarget.asset";
            var created = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(path);
            if (created == null)
            {
                Directory.CreateDirectory(SettingsFolder);
                created = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(created, path);
            }

            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, created, true);
            return created;
        }
    }
}
