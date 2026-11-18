using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace PeakQuest
{
    /// <summary>
    /// Stage C2/D probe: the scene depth read on tile. On-tile post processing (and the frame C2 aims at) loses the frame
    /// with any camera depth copy, and 50 of the game's shaders read that copy (fog volumes, soft particles, water,
    /// lava). Unity 6.5+ reads depth as an input attachment of the camera's own depth buffer instead
    /// (_DEPTH_AS_INPUT_ATTACHMENT, FetchSceneDepth); 6000.3's engine reports SystemInfo.supportsDepthFetchInRenderPass,
    /// its render graph compiler maps an input on the depth attachment like any other, only its validity checks refuse a
    /// depth format as an input. Test(true) draws a tint growing with the fetched distance after the transparents, in the
    /// same native render pass: a right picture and no lost frame with OnTile and CameraTextures False False mean the
    /// game's depth readers can move to it.
    ///   call PeakQuest.QuestDepthFetch.Test True     (Range 200, the tint's full distance; Log the support flags)
    /// </summary>
    public static class QuestDepthFetch
    {
        public static float Range = 200f;
        public static Color Tint = new Color(1f, 0f, 1f, 0.7f);
        /// <summary>The pass's foveated rasterization: -1 as URP's own geometry passes (canFoveateIntermediatePasses or
        /// the back buffer), 0 off, 1 on. A pass whose foveation differs from the open native render pass cannot merge
        /// into it, and a pass of its own puts the depth in twice (sp20: "Depth formats are only supported for the
        /// depth attachment", nothing drawn)</summary>
        public static int Foveate = -1;
        /// <summary>RenderPassEvent of the pass (AfterRenderingTransparents 500, BeforeRenderingTransparents 450,
        /// AfterRenderingSkybox 400)</summary>
        public static int Event = (int)RenderPassEvent.AfterRenderingTransparents;
        /// <summary>1: a flat tint, the fetched depth unused (does the pass draw at all)</summary>
        public static int Flat;

        private static DepthFetchPass pass;
        private static bool hooked;

        public static void Test(bool on)
        {
            if (on && pass == null)
            {
                var shader = Shader.Find("Hidden/PeakQuest/DepthFetchTest");
                if (shader == null)
                {
                    Debug.LogWarning("[QuestDepthFetch] no Hidden/PeakQuest/DepthFetchTest shader in the build");
                    return;
                }
                pass = new DepthFetchPass(new Material(shader));
            }
            if (on)
                ValidityChecks(false);
            if (on != hooked)
            {
                if (on) RenderPipelineManager.beginCameraRendering += Enqueue;
                else RenderPipelineManager.beginCameraRendering -= Enqueue;
                hooked = on;
            }
            Log();
        }

        public static void Log()
        {
            Debug.Log($"[QuestDepthFetch] test {(hooked ? "on" : "off")}, depth fetch in render pass {SystemInfo.supportsDepthFetchInRenderPass}, " +
                      $"render graph validity checks {ValidityChecksOn()}, range {Range} m, foveate {Foveate}, event {(RenderPassEvent)Event}, " +
                      $"flat {Flat}, XR viewport scale {UnityEngine.Experimental.Rendering.XRSystem.GetRenderViewportScale()}");
        }

        private static void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType != CameraType.Game || pass == null)
                return;
            pass.material.SetColor(ColorId, Tint);
            pass.material.SetFloat(RangeId, Flat != 0 ? -1f : Range);
            pass.renderPassEvent = (RenderPassEvent)Event;
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        /// <summary>RenderGraph's validity checks (development builds; UrpSetup turns them off in the build's settings)
        /// refuse a depth texture as an input attachment</summary>
        public static void ValidityChecks(bool on)
        {
            var property = typeof(RenderGraph).GetProperty("enableValidityChecks", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            var setter = property?.GetSetMethod(true);
            if (setter == null)
            {
                Debug.LogWarning("[QuestDepthFetch] no RenderGraph.enableValidityChecks setter");
                return;
            }
            setter.Invoke(null, new object[] { on });
        }

        private static PropertyInfo validityProperty;

        /// <summary>The checks off if something switched them back on: URP sets them when the pipeline is created,
        /// which on a cold start comes after the first frames that already draw on tile (sp30: "SetRenderAttachment
        /// is called on a texture that is already used" every frame in Pretitle). Cheap enough for every camera</summary>
        internal static void KeepValidityChecksOff()
        {
            validityProperty ??= typeof(RenderGraph).GetProperty("enableValidityChecks", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (validityProperty != null && (bool)validityProperty.GetValue(null))
            {
                validityProperty.GetSetMethod(true)?.Invoke(null, new object[] { false });
                Debug.Log("[QuestDepthFetch] render graph validity checks were on again: off");
            }
        }

        private static string ValidityChecksOn()
        {
            var property = typeof(RenderGraph).GetProperty("enableValidityChecks", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            return property == null ? "unknown" : property.GetValue(null).ToString();
        }

        private static readonly int ColorId = Shader.PropertyToID("_PeakQuestFetchColor");
        private static readonly int RangeId = Shader.PropertyToID("_PeakQuestFetchRange");

        private static PropertyInfo canFoveateProperty;
        private static int nextLog;

        /// <summary>XRPassUniversal.canFoveateIntermediatePasses (internal): false on a mobile headset when the XR
        /// viewport scale is not 1</summary>
        internal static bool CanFoveateIntermediatePasses(object xr)
        {
            canFoveateProperty ??= xr.GetType().GetProperty("canFoveateIntermediatePasses", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return canFoveateProperty == null || (bool)canFoveateProperty.GetValue(xr);
        }

        private class DepthFetchPass : ScriptableRenderPass
        {
            public readonly Material material;

            public DepthFetchPass(Material material)
            {
                this.material = material;
                profilingSampler = new ProfilingSampler("PeakQuest depth fetch");
            }

            private class PassData
            {
                public Material material;
                public int shaderPass;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var cameraData = frameData.Get<UniversalCameraData>();
                var color = resources.activeColorTexture;
                var depth = resources.activeDepthTexture;
                if (!color.IsValid() || !depth.IsValid())
                    return;

                using var builder = renderGraph.AddRasterRenderPass<PassData>("PeakQuest depth fetch", out var data);
                data.material = material;
                data.shaderPass = renderGraph.GetTextureDesc(depth).msaaSamples != MSAASamples.None ? 1 : 0;
                builder.SetRenderAttachment(color, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(depth, AccessFlags.Read);
                builder.SetInputAttachment(depth, 0, AccessFlags.Read);
                // No ENABLE_XR_MODULE here: URP defines it for its own assemblies only (sp21: this block was compiled out,
                // so the pass never matched URP's foveation and never merged)
                if (cameraData.xr.enabled)
                {
                    // As URP's own geometry passes (DrawObjectsPass), so that the pass merges with them
                    var foveate = Foveate >= 0 ? Foveate == 1
                        : CanFoveateIntermediatePasses(cameraData.xr) || resources.isActiveTargetBackBuffer;
                    builder.EnableFoveatedRasterization(cameraData.xr.supportsFoveatedRendering && foveate);
                    builder.SetExtendedFeatureFlags(ExtendedFeatureFlags.MultiviewRenderRegionsCompatible);
                    if (Time.frameCount >= nextLog)
                    {
                        nextLog = Time.frameCount + 360;
                        Debug.Log($"[QuestDepthFetch] XR pass: supports foveation {cameraData.xr.supportsFoveatedRendering}, " +
                                  $"can foveate intermediate passes {CanFoveateIntermediatePasses(cameraData.xr)}, back buffer " +
                                  $"{resources.isActiveTargetBackBuffer}, foveated {cameraData.xr.supportsFoveatedRendering && foveate}, " +
                                  $"MSAA {renderGraph.GetTextureDesc(depth).msaaSamples}, event {renderPassEvent}");
                    }
                }
                builder.SetRenderFunc((PassData d, RasterGraphContext context) =>
                    context.cmd.DrawProcedural(Matrix4x4.identity, d.material, d.shaderPass, MeshTopology.Triangles, 3, 1));
            }
        }
    }
}
