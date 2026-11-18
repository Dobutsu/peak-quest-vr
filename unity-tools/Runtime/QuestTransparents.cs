using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace PeakQuest
{
    /// <summary>
    /// The transparents drawn with the scene depth on tile (roadmap C2/D). URP's transparent pass draws nothing (its
    /// renderer's transparent layer mask 0); this pass draws the same objects in the same order with the depth buffer as
    /// an input attachment and PEAKQUEST_DEPTH_FETCH (_MS with MSAA) on, so the shaders built on PeakQuestSceneDepth.hlsl
    /// read the depth of the pixel they draw instead of the camera's depth copy, which the on-tile frame does without.
    /// Depth writes are off for all of them: the depth buffer is read-only while it is an input.
    /// The UI layers stay with URP's own pass, after this one: PeakVR's world-space menus and HUD set ZTest Always on
    /// their materials to stay in front of the world, and this pass's depth state (LessEqual for all) hid them behind
    /// nearer objects, the end screen behind the scout sitting in the helicopter (the user, 03.11, sp53).
    ///   call PeakQuest.QuestTransparents.On True
    /// </summary>
    public static class QuestTransparents
    {
        private static TransparentsPass pass;
        private static readonly Dictionary<UniversalRendererData, LayerMask> OriginalMasks = new();

        /// <summary>Layers URP's transparent pass keeps: UI, and PeakVR's wrist HUD (3) and its layer 7</summary>
        private static int UiLayers => (LayerMask.NameToLayer("UI") is var ui and >= 0 ? 1 << ui : 0) | 1 << 3 | 1 << 7;

        public static bool IsOn => pass != null && pass.on;

        public static void On(bool on)
        {
            // Before URP's transparent pass, which draws the UI layers on top
            pass ??= new TransparentsPass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents - 1 };
            if (on == pass.on)
                return;
            if (on)
                QuestDepthFetch.ValidityChecks(false);
            foreach (var data in Resources.FindObjectsOfTypeAll<UniversalRendererData>())
            {
                if (on)
                {
                    OriginalMasks[data] = data.transparentLayerMask;
                    pass.layerMask = data.transparentLayerMask & ~UiLayers;
                    data.transparentLayerMask = data.transparentLayerMask & UiLayers;
                }
                else if (OriginalMasks.TryGetValue(data, out var mask))
                    data.transparentLayerMask = mask;
                data.SetDirty();
            }
            pass.on = on;
            if (on) RenderPipelineManager.beginCameraRendering += Enqueue;
            else RenderPipelineManager.beginCameraRendering -= Enqueue;
            Debug.Log($"[QuestTransparents] transparents with the depth on tile {(on ? "on" : "off")}, layers {pass.layerMask.value:X} (URP's own pass: {UiLayers:X})");
        }

        private static void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType == CameraType.Game || camera.cameraType == CameraType.Reflection)
            {
                QuestDepthFetch.KeepValidityChecksOff();
                camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
            }
        }

        private class TransparentsPass : ScriptableRenderPass
        {
            public bool on;
            public LayerMask layerMask = -1;

            private static readonly List<ShaderTagId> Tags = new()
            {
                new ShaderTagId("SRPDefaultUnlit"), new ShaderTagId("UniversalForward"), new ShaderTagId("UniversalForwardOnly")
            };
            private static readonly int DrawObjectPassDataId = Shader.PropertyToID("_DrawObjectPassData");
            private static readonly GlobalKeyword Fetch = GlobalKeyword.Create("PEAKQUEST_DEPTH_FETCH");
            private static readonly GlobalKeyword FetchMs = GlobalKeyword.Create("PEAKQUEST_DEPTH_FETCH_MS");
            private static readonly ShaderTagId[] TagValues = { ShaderTagId.none };
            private static readonly RenderStateBlock[] StateBlocks =
            {
                new RenderStateBlock(RenderStateMask.Depth) { depthState = new DepthState(false, CompareFunction.LessEqual) }
            };

            private class PassData
            {
                public RendererListHandle list;
                public bool msaa;
                public bool xrBackBuffer;
                public Rect viewport;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var cameraData = frameData.Get<UniversalCameraData>();
                var renderingData = frameData.Get<UniversalRenderingData>();
                var lightData = frameData.Get<UniversalLightData>();
                var color = resources.activeColorTexture;
                var depth = resources.activeDepthTexture;
                if (!color.IsValid() || !depth.IsValid())
                    return;

                using var builder = renderGraph.AddRasterRenderPass<PassData>("PeakQuest transparents", out var data);
                var drawing = RenderingUtils.CreateDrawingSettings(Tags, renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
                var filtering = new FilteringSettings(RenderQueueRange.transparent, layerMask);
                var tagValues = new NativeArray<ShaderTagId>(TagValues, Allocator.Temp);
                var stateBlocks = new NativeArray<RenderStateBlock>(StateBlocks, Allocator.Temp);
                data.list = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, filtering)
                {
                    tagValues = tagValues, stateBlocks = stateBlocks, isPassTagName = false
                });
                // The back buffer's handle has no descriptor (GetTextureDesc throws, sp31 in Pretitle): its samples
                // are the camera target's
                data.msaa = resources.isActiveTargetBackBuffer
                    ? cameraData.cameraTargetDescriptor.msaaSamples > 1
                    : renderGraph.GetTextureDesc(depth).msaaSamples != MSAASamples.None;
                data.xrBackBuffer = cameraData.xr.enabled && resources.isActiveTargetBackBuffer;
                data.viewport = cameraData.xr.enabled ? cameraData.xr.GetViewport() : default;
                builder.UseRendererList(data.list);
                builder.SetRenderAttachment(color, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(depth, AccessFlags.Read);
                builder.SetInputAttachment(depth, 0, AccessFlags.Read);
                builder.AllowGlobalStateModification(true);
                if (cameraData.xr.enabled)
                {
                    // As URP's DrawObjectsPass, so that the pass merges into the native render pass of the opaques
                    builder.EnableFoveatedRasterization(cameraData.xr.supportsFoveatedRendering &&
                                                       (QuestDepthFetch.CanFoveateIntermediatePasses(cameraData.xr) || resources.isActiveTargetBackBuffer));
                    builder.SetExtendedFeatureFlags(ExtendedFeatureFlags.MultiviewRenderRegionsCompatible);
                }
                builder.SetRenderFunc((PassData d, RasterGraphContext context) =>
                {
                    var cmd = context.cmd;
                    cmd.SetGlobalVector(DrawObjectPassDataId, Vector4.zero);
                    if (d.xrBackBuffer)
                        cmd.SetViewport(d.viewport);
                    cmd.SetKeyword(Fetch, !d.msaa);
                    cmd.SetKeyword(FetchMs, d.msaa);
                    cmd.DrawRendererList(d.list);
                    cmd.SetKeyword(Fetch, false);
                    cmd.SetKeyword(FetchMs, false);
                });
            }
        }
    }
}
