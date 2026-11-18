using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace PeakQuest
{
    /// <summary>
    /// The Airport's sun shadows baked once (the user, 04.11: the Airport always has the same time of day). URP draws
    /// every shadow caster again each frame for the cascades around the camera. Here URP itself draws the shadow map
    /// once, a few seconds after the Airport loads, for a camera that sees the whole hall from above (orthographic,
    /// 240 m square, shadows to 150 m, one cascade, 4096): the map is copied and its matrix read back, URP's own main
    /// light shadows go off in the Airport (shadow distance 0), and each frame only the copy and its matrix are handed
    /// to the shaders. Drawing the casters by hand (sp67-sp73) got URP's choice of casters and faces wrong (the hall's
    /// two-sided shell: the roof's shadows missing, or the whole floor in shadow); URP's own map is the same as its
    /// realtime one by construction. Characters and anything that moves later cast no shadow here.
    ///   call PeakQuest.QuestStaticShadows.Use False    URP's realtime shadows (the setting's) instead, True back
    ///   call PeakQuest.QuestStaticShadows.Bake         again
    /// </summary>
    public static class QuestStaticShadows
    {
        public static bool Enabled = true;
        public static int Resolution = 4096;

        /// <summary>Half the side of the square seen from above (m) and how deep the shadows reach below the camera</summary>
        public static float Range = 120f, Depth = 150f;

        private static RenderTexture map;
        private static Matrix4x4[] matrices;
        private static Vector4 parameters, size;
        private static ApplyPass pass;
        private static bool active, wanted = true;
        private static float settingDistance = -1f;

        private static readonly int MainLightShadowmap = Shader.PropertyToID("_MainLightShadowmapTexture");
        private static readonly int WorldToShadow = Shader.PropertyToID("_MainLightWorldToShadow");
        private static readonly int ShadowParams = Shader.PropertyToID("_MainLightShadowParams");
        private static readonly int ShadowmapSize = Shader.PropertyToID("_MainLightShadowmapSize");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded += (scene, _) =>
            {
                if (scene.name != "Airport" || !Enabled || !UnityEngine.XR.XRSettings.enabled)
                    return;
                var go = new GameObject("PeakQuest static shadows");
                SceneManager.MoveGameObjectToScene(go, scene);
                go.AddComponent<Runner>();
            };
        }

        private sealed class Runner : MonoBehaviour
        {
            private IEnumerator Start()
            {
                // The hall's renderers settle in the first seconds
                yield return new WaitForSeconds(3f);
                // The bake camera copies the main camera's culling mask, and while the loading screen is opaque
                // PeakVR's VRLoadingScreen (patch 0015) leaves the main camera only the screen's layers: a bake then
                // sees no casters, and with URP's own shadows off the Airport has none at all (sp107r, 17.11)
                var waited = 0f;
                while (LoadingScreenUp() && waited < 60f)
                {
                    yield return new WaitForSeconds(0.25f);
                    waited += 0.25f;
                }
                if (waited > 0f)
                {
                    yield return new WaitForSeconds(0.5f);
                    Debug.Log($"[QuestStaticShadows] waited {waited:F1} s for the loading screen to go");
                }
                Bake();
            }

            private void OnDestroy() => Release();
        }

        /// <summary>The game's LoadingScreen (its canvas on, its group not faded out) still covers the view</summary>
        private static bool LoadingScreenUp()
        {
            loadingScreenType ??= FindType("LoadingScreen");
            if (loadingScreenType == null)
                return false;
            var canvasField = loadingScreenType.GetField("canvas");
            var groupField = loadingScreenType.GetField("group");
            foreach (var screen in Object.FindObjectsByType(loadingScreenType, FindObjectsSortMode.None))
            {
                if (canvasField?.GetValue(screen) is not Canvas canvas || canvas == null || !canvas.enabled)
                    continue;
                if (groupField?.GetValue(screen) is CanvasGroup group && group != null && group.alpha <= 0.01f)
                    continue;
                return true;
            }
            return false;
        }

        private static System.Type loadingScreenType;

        private static System.Type FindType(string name)
        {
            foreach (var assembly in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(name);
                if (type != null && typeof(MonoBehaviour).IsAssignableFrom(type))
                    return type;
            }
            return null;
        }

        /// <summary>For an A/B: the baked map (True) or URP's realtime shadows at the setting's distance (False)</summary>
        public static void Use(bool on)
        {
            wanted = on;
            if (on && map != null)
                Activate();
            else
                Deactivate();
            Debug.Log($"[QuestStaticShadows] {(on && map != null ? "baked map" : "URP's realtime shadows")}");
        }

        public static void Bake()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var main = Camera.main;
            if (asset == null || main == null)
            {
                Debug.Log("[QuestStaticShadows] no pipeline asset or main camera, nothing baked");
                return;
            }
            Deactivate();
            var distance = asset.shadowDistance;
            var cascades = asset.shadowCascadeCount;
            var resolution = asset.mainLightShadowmapResolution;
            var target = RenderTexture.GetTemporary(64, 64, 16);
            var go = new GameObject("PeakQuest shadow bake camera");
            SceneManager.MoveGameObjectToScene(go, SceneManager.GetSceneByName("Airport"));
            var cam = go.AddComponent<Camera>();
            try
            {
                asset.shadowDistance = Depth;
                asset.shadowCascadeCount = 1;
                asset.mainLightShadowmapResolution = Resolution;
                var centre = main.transform.position;
                cam.CopyFrom(main);
                cam.enabled = false;
                cam.stereoTargetEye = StereoTargetEyeMask.None;
                cam.orthographic = true;
                cam.orthographicSize = Range;
                cam.aspect = 1f;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = Depth;
                cam.transform.SetPositionAndRotation(centre + Vector3.up * 60f, Quaternion.Euler(90f, 0f, 0f));
                cam.targetTexture = target;
                bakeCamera = cam;
                captured = false;
                capture ??= new CapturePass { renderPassEvent = RenderPassEvent.AfterRenderingShadows };
                RenderPipelineManager.beginCameraRendering += EnqueueCapture;
                try
                {
                    cam.Render();
                }
                finally
                {
                    RenderPipelineManager.beginCameraRendering -= EnqueueCapture;
                    bakeCamera = null;
                }
                // The copy is made inside the camera's render graph (URP binds its map there, not as a global the CPU
                // can read); the matrix and parameters are globals set by command buffers, readable once it ran
                if (!captured || map == null)
                {
                    Debug.Log($"[QuestStaticShadows] URP drew no shadow map for the bake camera, nothing baked");
                    return;
                }
                var urpMap = map;
                matrices = Shader.GetGlobalMatrixArray(WorldToShadow);
                parameters = Shader.GetGlobalVector(ShadowParams);
                size = Shader.GetGlobalVector(ShadowmapSize);
                // No fading out with the distance from the camera (URP fades towards its shadow distance)
                parameters.z = 0f;
                parameters.w = 0f;
                Debug.Log($"[QuestStaticShadows] baked by URP: {urpMap.width}x{urpMap.height} {urpMap.depthStencilFormat}, " +
                          $"{2f * Range:F0} m square around {centre}, {Depth:F0} m deep, strength {parameters.x:F2}, {matrices?.Length} matrices");
            }
            finally
            {
                cam.targetTexture = null;
                Object.Destroy(go);
                RenderTexture.ReleaseTemporary(target);
                asset.shadowDistance = distance;
                asset.shadowCascadeCount = cascades;
                asset.mainLightShadowmapResolution = resolution;
            }
            if (wanted)
                Activate();
        }

        private static void Activate()
        {
            if (map == null || matrices == null)
                return;
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset != null && settingDistance < 0f)
            {
                settingDistance = asset.shadowDistance;
                asset.shadowDistance = 0f;
            }
            pass ??= new ApplyPass { renderPassEvent = RenderPassEvent.BeforeRenderingOpaques };
            if (!active)
                RenderPipelineManager.beginCameraRendering += Enqueue;
            active = true;
        }

        private static void Deactivate()
        {
            if (active)
                RenderPipelineManager.beginCameraRendering -= Enqueue;
            active = false;
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset != null && settingDistance >= 0f)
                asset.shadowDistance = settingDistance;
            settingDistance = -1f;
        }

        private static void Release()
        {
            Deactivate();
            wanted = true;
            matrices = null;
            mapHandle?.Release();
            mapHandle = null;
            if (map != null)
            {
                Object.Destroy(map);
                map = null;
            }
            Debug.Log("[QuestStaticShadows] released: URP's realtime shadows again");
        }

        private static Camera bakeCamera;
        private static bool captured;
        private static CapturePass capture;
        private static RTHandle mapHandle;

        private static void EnqueueCapture(ScriptableRenderContext context, Camera camera)
        {
            if (camera == bakeCamera)
                camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(capture);
        }

        /// <summary>Right after URP's main light shadow pass of the bake camera: its map copied into ours</summary>
        private sealed class CapturePass : ScriptableRenderPass
        {
            private sealed class PassData
            {
                public TextureHandle from, to;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var shadows = frameData.Get<UniversalResourceData>().mainShadowsTexture;
                if (!shadows.IsValid())
                    return;
                var desc = renderGraph.GetTextureDesc(shadows);
                if (map == null || map.width != desc.width || map.height != desc.height)
                {
                    if (map != null)
                        Object.Destroy(map);
                    mapHandle?.Release();
                    var depth = UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsDepthFormat(desc.format)
                        ? desc.format : UnityEngine.Experimental.Rendering.GraphicsFormat.D16_UNorm;
                    var rtDesc = new RenderTextureDescriptor(desc.width, desc.height, UnityEngine.Experimental.Rendering.GraphicsFormat.None, depth)
                    {
                        shadowSamplingMode = ShadowSamplingMode.CompareDepths,
                    };
                    map = new RenderTexture(rtDesc) { name = "PeakQuest Airport shadows", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                    map.Create();
                    mapHandle = RTHandles.Alloc(map);
                }
                var to = renderGraph.ImportTexture(mapHandle);
                using var builder = renderGraph.AddUnsafePass<PassData>("PeakQuest capture Airport shadows", out var data);
                data.from = shadows;
                data.to = to;
                builder.UseTexture(shadows);
                builder.UseTexture(to, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc((PassData d, UnsafeGraphContext context) =>
                {
                    context.cmd.CopyTexture(d.from, d.to);
                    captured = true;
                });
            }
        }

        private static void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (map != null && (camera.cameraType == CameraType.Game || camera.cameraType == CameraType.Reflection))
                camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        /// <summary>After URP's main light shadow pass (which, with no shadow distance, hands the shaders an empty
        /// map): the baked copy, its matrix, one cascade</summary>
        private sealed class ApplyPass : ScriptableRenderPass
        {
            private sealed class PassData
            {
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                using var builder = renderGraph.AddUnsafePass<PassData>("PeakQuest Airport shadows", out _);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((PassData _, UnsafeGraphContext context) =>
                {
                    if (map == null || matrices == null)
                        return;
                    var cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    cmd.SetGlobalTexture(MainLightShadowmap, map);
                    cmd.SetGlobalMatrixArray(WorldToShadow, matrices);
                    cmd.SetGlobalVector(ShadowParams, parameters);
                    cmd.SetGlobalVector(ShadowmapSize, size);
                    cmd.EnableShaderKeyword("_MAIN_LIGHT_SHADOWS");
                    cmd.DisableShaderKeyword("_MAIN_LIGHT_SHADOWS_CASCADE");
                    cmd.DisableShaderKeyword("_MAIN_LIGHT_SHADOWS_SCREEN");
                });
            }
        }
    }
}
