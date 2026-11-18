using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PeakQuest
{
    /// <summary>
    /// The sun's shadows drawn in a square around the player instead of URP's sphere ahead of the view. The user in
    /// the forest (17.11): the trees' shadows jump to the side with a small turn of the head, standing still they are
    /// fine. URP fits its cascade to a sphere around the view frustum's slice, so the sphere and with it the shadow
    /// map's area slide with every turn of the head; one cascade (2048) and the sun held still did not help, a shadow
    /// distance of 150 m moved the jumps away (at 30-32 fps against 34-35). Here, after the engine's fit (URP patched:
    /// patches/urp/0001, ShadowUtils.directionalSliceOverride), the main camera's one cascade is replaced: the light's
    /// own orientation, centred on the camera's position, a square of twice the shadow distance, its centre snapped to
    /// whole texels so that standing still and turning the head draw the very same map. The receivers' fade stays URP's
    /// (by the distance from the camera, the same whichever way the head turns).
    ///   call PeakQuest.QuestShadowAnchor.Use False      URP's own fit (the A/B), True back
    ///   call PeakQuest.QuestShadowAnchor.SetResolution 2048
    /// </summary>
    public static class QuestShadowAnchor
    {
        public static bool Enabled = true;

        /// <summary>The main light's shadow map with the anchor (one cascade, the whole map); UrpSetup builds 1024</summary>
        public static int Resolution = 2048;

        /// <summary>How far beyond the square towards the sun the light's near plane stands (m): taller casters up
        /// the slope still land in the map's depth</summary>
        public static float SunwardDepth = 150f;

        private static Camera rendering;
        private static readonly Plane[] Planes = new Plane[6];
        private static int logged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (Application.platform != RuntimePlatform.Android && !UnityEngine.XR.XRSettings.enabled)
                return;
            // By reflection: a project whose URP is not embedded and patched yet (embed-urp.sh) still compiles
            var hook = typeof(ShadowUtils).GetField("directionalSliceOverride", BindingFlags.Public | BindingFlags.Static);
            if (hook == null)
            {
                Debug.Log("[QuestShadowAnchor] URP has no directionalSliceOverride (scripts/embed-urp.sh): URP's own fit");
                return;
            }
            hook.SetValue(null, Delegate.CreateDelegate(hook.FieldType,
                typeof(QuestShadowAnchor).GetMethod(nameof(Override), BindingFlags.NonPublic | BindingFlags.Static)));
            RenderPipelineManager.beginCameraRendering += (_, camera) => Begin(camera);
            Debug.Log($"[QuestShadowAnchor] installed: one cascade of {Resolution} around the player");
        }

        public static void Use(bool on)
        {
            Enabled = on;
            logged = 0;
            Debug.Log($"[QuestShadowAnchor] {(on ? "on: the square around the player" : "off: URP's own fit")}");
        }

        public static void SetResolution(int size)
        {
            Resolution = size;
            Debug.Log($"[QuestShadowAnchor] map {size}");
        }

        private static void Begin(Camera camera)
        {
            rendering = camera;
            if (!Enabled || camera != Camera.main || UniversalRenderPipeline.asset is not { } asset)
                return;
            // Set before the camera's culling, which reads them; only when they differ (QuestStaticShadows sets its own
            // for the Airport's bake and puts them back)
            if (asset.shadowCascadeCount != 1)
                asset.shadowCascadeCount = 1;
            if (asset.mainLightShadowmapResolution < Resolution)
                asset.mainLightShadowmapResolution = Resolution;
        }

        [UnityEngine.Scripting.Preserve]
        private static void Override(int cascadeIndex, int cascadeCount, int resolution, ref ShadowSliceData slice)
        {
            var camera = rendering;
            if (!Enabled || cascadeCount != 1 || camera == null || camera != Camera.main)
                return;
            var asset = UniversalRenderPipeline.asset;
            var radius = asset != null ? asset.shadowDistance : 0f;
            if (radius <= 0f || resolution <= 0)
                return;

            // The engine's light view: rows 0-2 are the light's right, up and back (towards the sun) in world space
            var engineView = slice.viewMatrix;
            Vector3 right = engineView.GetRow(0), up = engineView.GetRow(1), back = engineView.GetRow(2);

            var centre = camera.transform.position;
            var texel = 2f * radius / resolution;
            var x = Mathf.Floor(Vector3.Dot(right, centre) / texel) * texel;
            var y = Mathf.Floor(Vector3.Dot(up, centre) / texel) * texel;
            var z = Vector3.Dot(back, centre) + radius + SunwardDepth;

            var view = Matrix4x4.identity;
            view.SetRow(0, new Vector4(right.x, right.y, right.z, -x));
            view.SetRow(1, new Vector4(up.x, up.y, up.z, -y));
            view.SetRow(2, new Vector4(back.x, back.y, back.z, -z));
            view.SetRow(3, new Vector4(0f, 0f, 0f, 1f));
            var projection = Matrix4x4.Ortho(-radius, radius, -radius, radius, 0f, 2f * radius + SunwardDepth);

            var engine = slice.splitData;
            var split = engine;
            var cull = projection * view;
            GeometryUtility.CalculateFrustumPlanes(cull, Planes);
            // left, right, bottom, top and far: not the near plane, casters towards the sun beyond it still shade
            split.cullingPlaneCount = 5;
            for (var i = 0; i < 4; i++)
                split.SetCullingPlane(i, Planes[i]);
            split.SetCullingPlane(4, Planes[5]);
            split.cullingSphere = new Vector4(centre.x, centre.y, centre.z, radius);
            split.cullingMatrix = cull;

            if (logged < 2)
            {
                logged++;
                var es = engine.cullingSphere;
                Debug.Log(Inv($"[QuestShadowAnchor] engine: sphere {es.x:F1} {es.y:F1} {es.z:F1} r {es.w:F1}, planes {engine.cullingPlaneCount}, ") +
                          Inv($"near plane {engine.cullingNearPlane:F1}, ortho {slice.projectionMatrix.m00:F5}; ") +
                          Inv($"ours: centre {centre.x:F1} {centre.y:F1} {centre.z:F1} r {radius:F0}, texel {texel * 100f:F1} cm, map {resolution}"));
            }

            slice.viewMatrix = view;
            slice.projectionMatrix = projection;
            slice.splitData = split;
        }

        private static string Inv(FormattableString text) => FormattableString.Invariant(text);
    }
}
