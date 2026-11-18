using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace PeakQuest
{
    /// <summary>
    /// The sun drawn in steps (the user on the beach, 04.11: "the shadows' edges wriggle all the time, it makes me
    /// sick; coarse is fine, but not twitching"). A day lasts 10 minutes (DayNightManager.dayLengthInMinutes), so the
    /// sun turns 0.6 degrees a second, and every frame each shadow edge falls on the shadow map's texels a little
    /// differently: the edges crawl and wriggle. Here the rendering sees the sun held still until the real one is
    /// <see cref="Step"/> degrees away, then it jumps to it: edges stand still between the jumps. The sun's transform
    /// is set only between beginContextRendering and endContextRendering, so the game's own sun is untouched.
    ///   call PeakQuest.QuestSunSteps.SetStep 1       degrees (0: the game's smooth sun)
    ///   call PeakQuest.QuestSunSteps.Soft 3          soft shadow quality 1-3 (0: hard), Resolution 4096 the map's
    /// </summary>
    public static class QuestSunSteps
    {
        public static float Step = 0f;

        private static Light sun;
        private static Quaternion held, real;
        private static bool holding, swapped, logged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (!UnityEngine.XR.XRSettings.enabled && Application.platform != RuntimePlatform.Android)
                return;
            RenderPipelineManager.beginContextRendering += (_, _) => Begin();
            RenderPipelineManager.endContextRendering += (_, _) => End();
            SceneManager.sceneLoaded += (_, _) =>
            {
                sun = null;
                holding = false;
            };
        }

        public static void SetStep(float degrees)
        {
            Step = degrees;
            holding = false;
            Debug.Log($"[QuestSunSteps] the sun in steps of {degrees} degrees{(degrees <= 0f ? " (off: the game's smooth sun)" : "")}");
        }

        public static void Soft(int quality)
        {
            // (the asset's supportsSoftShadows is read only: the sun's own shadows Soft or Hard, and its quality)
            if (FindSun() is not { } light)
                return;
            light.shadows = quality > 0 ? LightShadows.Soft : LightShadows.Hard;
            var data = light.GetUniversalAdditionalLightData();
            if (quality > 0)
                data.softShadowQuality = (SoftShadowQuality)Mathf.Clamp(quality, 1, 3);
            Debug.Log($"[QuestSunSteps] soft shadows {(quality > 0 ? data.softShadowQuality.ToString() : "off")}");
        }

        public static void Resolution(int size)
        {
            var asset = UniversalRenderPipeline.asset;
            if (asset == null)
                return;
            asset.mainLightShadowmapResolution = size;
            Debug.Log($"[QuestSunSteps] main light shadow map {asset.mainLightShadowmapResolution}");
        }

        /// <summary>The sun's cascades (1-4; UrpSetup builds 2) and, above 1, where the first ends (a fraction of the
        /// shadow distance; 0: the asset's split as it is). The user in the Roots, 17.11: the trees' shadows jump as
        /// the head turns. URP picks a pixel's cascade by spheres placed along the view, so turning the head moves the
        /// border and a tree near it goes from one map to the other (each a 512 tile of the 1024 atlas)</summary>
        public static void Cascades(int count, float split)
        {
            var asset = UniversalRenderPipeline.asset;
            if (asset == null)
                return;
            asset.shadowCascadeCount = Mathf.Clamp(count, 1, 4);
            if (split > 0f && asset.shadowCascadeCount == 2)
                asset.cascade2Split = Mathf.Clamp(split, 0.05f, 0.95f);
            Debug.Log($"[QuestSunSteps] {asset.shadowCascadeCount} cascades, split {asset.cascade2Split:F2}, " +
                      $"map {asset.mainLightShadowmapResolution}, distance {asset.shadowDistance} m");
        }

        private static Light FindSun()
        {
            if (sun != null && sun.isActiveAndEnabled)
                return sun;
            sun = RenderSettings.sun;
            if (sun == null || !sun.isActiveAndEnabled)
            {
                sun = null;
                foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (light.type == LightType.Directional && light.shadows != LightShadows.None && light.isActiveAndEnabled &&
                        (sun == null || light.intensity > sun.intensity))
                        sun = light;
            }
            return sun;
        }

        private static void Begin()
        {
            swapped = false;
            if (Step <= 0f || FindSun() is not { } light || light.shadows == LightShadows.None)
                return;
            if (!logged)
            {
                logged = true;
                var asset = UniversalRenderPipeline.asset;
                Debug.Log($"[QuestSunSteps] sun '{light.name}' {light.shadows}, map {asset?.mainLightShadowmapResolution}, " +
                          $"soft {asset?.supportsSoftShadows} {light.GetUniversalAdditionalLightData().softShadowQuality}, steps of {Step} degrees");
            }
            real = light.transform.rotation;
            if (!holding || Quaternion.Angle(held, real) > Step)
            {
                held = real;
                holding = true;
            }
            if (held != real)
            {
                light.transform.rotation = held;
                swapped = true;
            }
        }

        private static void End()
        {
            if (swapped && sun != null)
                sun.transform.rotation = real;
            swapped = false;
        }
    }
}
