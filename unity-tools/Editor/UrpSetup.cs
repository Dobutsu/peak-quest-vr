using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PeakQuest.Editor
{
    /// <summary>
    /// The game's own URP asset (URPAsset, the only quality level's pipeline) with Quest-sized settings. Unlike the
    /// Lethal Company port (HDRP) nothing is created: the renderer and its features (edge detection, decals, the
    /// full-screen effect passes) stay the game's.
    /// Stage 5 experiments go through PEAKQUEST_URP (comma-separated): "nogrd" turns the GPU Resident Drawer off,
    /// "prepass" keeps the game's fog requirements and DBuffer decals (and so URP's depth prepass).
    /// </summary>
    internal static class UrpSetup
    {
        public static void Apply()
        {
            var asset = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null)
                throw new InvalidOperationException("the project's default render pipeline is not URP (export changed?)");

            var experiment = Environment.GetEnvironmentVariable("PEAKQUEST_URP") ?? "";

            asset.supportsHDR = false;
            asset.msaaSampleCount = 1;
            // The game renders at 0.8 and upscales with STP (filter 4), a compute pass too heavy for the Quest
            asset.renderScale = 1f;
            asset.upscalingFilter = UpscalingFilterSelection.Linear;
            asset.shadowDistance = 60f;
            asset.shadowCascadeCount = 2;
            SetPrivate(asset, "m_SoftShadowsSupported", false);
            SetPrivate(asset, "m_MainLightShadowmapResolution", 1024);
            SetPrivate(asset, "m_SupportDataDrivenLensFlare", false);

            // Each mountain level holds 75k-115k mesh renderers (one segment of it active at a time): on PC the game
            // draws them through the GPU Resident Drawer. It needs the BatchRendererGroup shader variants kept.
            var residentDrawer = !experiment.Contains("nogrd");
            asset.gpuResidentDrawerMode = residentDrawer ? GPUResidentDrawerMode.InstancedDrawing : GPUResidentDrawerMode.Disabled;
            if (residentDrawer)
                SetGraphicsSetting("m_BrgStripping", 2);  // BatchRendererGroupStrippingMode.KeepAll

            // No depth prepass (URP draws every opaque twice with it, ~10 ms on the beach): the fog's full-screen pass
            // asks for every texture (its normals start the prepass) but its material reads the colour and the depth
            // only; the decals render into a DBuffer, which needs the depth-normals prepass, while screen-space decals
            // project after the opaques from the depth texture (the technique for tiled GPUs)
            if (!experiment.Contains("prepass"))
                foreach (var data in AssetDatabase.FindAssets("t:UniversalRendererData")
                             .Select(g => AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(g))))
                foreach (var feature in data.rendererFeatures)
                {
                    if (feature is FullScreenPassRendererFeature pass && pass.passMaterial != null &&
                        pass.passMaterial.shader.name.Contains("FogFeature") && pass.requirements != ScriptableRenderPassInput.Depth)
                    {
                        Debug.Log($"[UrpSetup] {data.name}/{feature.name}: the fog needs {pass.requirements} -> Depth");
                        pass.requirements = ScriptableRenderPassInput.Depth;
                        EditorUtility.SetDirty(pass);
                    }
                    else if (feature is DecalRendererFeature)
                    {
                        var settings = new SerializedObject(feature);
                        var technique = settings.FindProperty("m_Settings.technique");
                        if (technique == null)
                        {
                            Debug.LogWarning($"[UrpSetup] {data.name}/{feature.name}: no decal technique (URP changed?)");
                            continue;
                        }
                        // DecalTechniqueOption: 0 Automatic, 1 DBuffer, 2 ScreenSpace
                        Debug.Log($"[UrpSetup] {data.name}/{feature.name}: decals {technique.intValue} -> 2 (screen space)");
                        technique.intValue = 2;
                        settings.ApplyModifiedPropertiesWithoutUndo();
                    }
                }

            // URP 17.3's on-tile post processing for untethered XR (colour grading through the LUT, tonemapping,
            // vignette, grain; framebuffer fetch on a memoryless intermediate texture). Added active, because URP's
            // stripper drops its shader from builds where it is off; QuestPerformance switches it off at start unless
            // OnTileByDefault, and QuestPerformance.OnTile puts it in place of the renderer's own post processing
            // (stage C2). PEAKQUEST_URP=noontile leaves it out
            if (!experiment.Contains("noontile"))
                foreach (var data in AssetDatabase.FindAssets("t:UniversalRendererData")
                             .Select(g => AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(g))))
                {
                    var existing = data.rendererFeatures.FirstOrDefault(f => f is OnTilePostProcessFeature);
                    if (existing != null)
                    {
                        existing.SetActive(true);
                        EditorUtility.SetDirty(existing);
                        continue;
                    }
                    var feature = ScriptableObject.CreateInstance<OnTilePostProcessFeature>();
                    feature.name = "OnTilePostProcess";
                    feature.SetActive(true);
                    AssetDatabase.AddObjectToAsset(feature, data);
                    var featureSettings = new SerializedObject(feature);
                    featureSettings.FindProperty("m_PostProcessData").objectReferenceValue = data.postProcessData;
                    featureSettings.ApplyModifiedPropertiesWithoutUndo();
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);
                    var dataSettings = new SerializedObject(data);
                    var list = dataSettings.FindProperty("m_RendererFeatures");
                    var map = dataSettings.FindProperty("m_RendererFeatureMap");
                    list.InsertArrayElementAtIndex(list.arraySize);
                    list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
                    map.InsertArrayElementAtIndex(map.arraySize);
                    map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
                    dataSettings.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(data);
                    Debug.Log($"[UrpSetup] {data.name}: on-tile post processing added, post process data " +
                              $"{(data.postProcessData != null ? data.postProcessData.name : "none")}");
                }

            // The VR build drew garbage (rows smeared, the frame repeated in tiles), as did the flat build with the camera's
            // post processing off: experiments through PEAKQUEST_URP ("intermediate": always an intermediate color
            // texture, native render passes off)
            if (experiment.Contains("intermediate"))
                foreach (var data in AssetDatabase.FindAssets("t:UniversalRendererData")
                             .Select(g => AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(g))))
                {
                    data.intermediateTextureMode = IntermediateTextureMode.Always;
                    data.useNativeRenderPass = false;
                    EditorUtility.SetDirty(data);
                    Debug.Log($"[UrpSetup] {data.name}: intermediate texture always, native render pass off");
                }

            EditorUtility.SetDirty(asset);
            Debug.Log($"[UrpSetup] {AssetDatabase.GetAssetPath(asset)}: HDR off, MSAA 1, scale 1, shadows 60 m, " +
                      $"resident drawer {(residentDrawer ? "on" : "off")}");
        }

        private static void SetPrivate(object target, string field, object value)
        {
            var info = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
            if (info == null)
                Debug.LogWarning($"[UrpSetup] no field {field} on {target.GetType().Name} (URP changed?)");
            else
                info.SetValue(target, value);
        }

        private static void SetGraphicsSetting(string property, int value)
        {
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            var prop = settings.FindProperty(property);
            if (prop == null)
            {
                Debug.LogWarning($"[UrpSetup] no {property} in GraphicsSettings");
                return;
            }

            prop.intValue = value;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
