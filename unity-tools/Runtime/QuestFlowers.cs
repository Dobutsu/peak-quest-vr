using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace PeakQuest
{
    /// <summary>
    /// The game's SimpleDrawMesh (the volcano's wildflowers: five pools of 500-1000 flowers of 180-610 triangles)
    /// draws every flower of every pool each frame with Graphics.DrawMeshInstanced, with no culling of its own, while
    /// the player is within 100 m of the field: about 1.7 million triangles, most of them specks 60-250 m away. On the
    /// slope before the Kiln that was 65-75 ms of the Quest's GPU against 7.5 ms without them (sp49), the user's play at
    /// 10-20 fps there. The components are switched off, and the same pools are drawn from here, only the flowers
    /// within Far metres of the main camera. Far 0 hides them all, a negative Far gives the game back its own drawing.
    /// Inside the field (7 1189 2136, sp51): the game's drawing 40 ms of GPU, Far 40 17-18 ms, Far 25 11.6 ms; what
    /// goes is the specks on the rocks 25-120 m away, the grass tufts and flowers around the player stay.
    /// </summary>
    public static class QuestFlowers
    {
        /// <summary>Metres from the main camera within which a flower is drawn</summary>
        public static float Far = 25f;

        private const int Batch = 1023;

        private sealed class Pool
        {
            public Mesh Mesh;
            public Material Material;
            public Matrix4x4[] All;
            public readonly Matrix4x4[] Near = new Matrix4x4[Batch];
        }

        private static readonly Dictionary<Behaviour, Pool[]> Taken = new();
        private static Behaviour[] known = Array.Empty<Behaviour>();
        private static Type type;
        private static FieldInfo poolsField, gatheredField;
        private static MethodInfo gather;
        private static bool noType;
        private static int lastLogged = -1;

        /// <summary>Takes over the SimpleDrawMesh components that came since the last look (the segments switch on
        /// after the scene loads: called every few seconds)</summary>
        public static void TakeOver(bool scan = true)
        {
            if (Far < 0f || !FindType())
                return;
            // The walk over the scene's scripts (~20 ms in a level) only when asked for (QuestPerformance's scan
            // schedule: after a scene load or a new segment), and it takes the inactive ones too: a segment's field
            // switches on later, and the cheap look at the known ones once a second catches it
            if (scan)
                known = UnityEngine.Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None).Cast<Behaviour>().ToArray();
            if (known.Length == 0)
                return;
            foreach (var gone in Taken.Keys.Where(b => b == null).ToList())
                Taken.Remove(gone);
            var n = 0;
            foreach (var behaviour in known)
            {
                if (behaviour == null || !behaviour.isActiveAndEnabled || Taken.ContainsKey(behaviour))
                    continue;
                if (!(bool)gatheredField.GetValue(behaviour))
                    gather.Invoke(behaviour, null);
                var pools = ((Array)poolsField.GetValue(behaviour)).Cast<object>().Select(p => new Pool
                {
                    Mesh = Field<Mesh>(p, "mesh"),
                    Material = Field<Material>(p, "material"),
                    All = Field<Matrix4x4[]>(p, "matricies") ?? Array.Empty<Matrix4x4>(),
                }).Where(p => p.Mesh != null && p.Material != null).ToArray();
                behaviour.enabled = false;
                Taken[behaviour] = pools;
                n++;
                var field = new Bounds();
                var first = true;
                foreach (var m in pools.SelectMany(p => p.All).Where(m => m.m33 != 0f))
                {
                    var at = new Vector3(m.m03, m.m13, m.m23);
                    if (first) field = new Bounds(at, Vector3.zero);
                    else field.Encapsulate(at);
                    first = false;
                }
                Debug.Log(FormattableString.Invariant($"[QuestFlowers] '{behaviour.name}' taken over: {string.Join(", ", pools.Select(p => $"{p.All.Length} x {p.Mesh.name}"))}; field {field.min:F0} to {field.max:F0}"));
            }
            if (n > 0)
                Debug.Log($"[QuestFlowers] {n} SimpleDrawMesh taken over, flowers within {Far} m");
        }

        /// <summary>Each frame: the flowers within Far of the main camera</summary>
        public static void Draw()
        {
            if (Taken.Count == 0 || Far <= 0f)
                return;
            var camera = Camera.main;
            if (camera == null)
                return;
            var eye = camera.transform.position;
            var far2 = Far * Far;
            var drawn = 0;
            foreach (var pair in Taken)
            {
                // The game's object went with its scene, or was switched off by the game itself
                if (pair.Key == null || !pair.Key.gameObject.activeInHierarchy)
                    continue;
                foreach (var pool in pair.Value)
                {
                    var count = 0;
                    var all = pool.All;
                    for (var i = 0; i < all.Length; i++)
                    {
                        var m = all[i];
                        var dx = m.m03 - eye.x;
                        var dy = m.m13 - eye.y;
                        var dz = m.m23 - eye.z;
                        // GatherPools leaves the first matrix zero (its loop starts at 1)
                        if (dx * dx + dy * dy + dz * dz > far2 || m.m33 == 0f)
                            continue;
                        pool.Near[count++] = m;
                        if (count == Batch)
                        {
                            Graphics.DrawMeshInstanced(pool.Mesh, 0, pool.Material, pool.Near, count, null, ShadowCastingMode.Off);
                            drawn += count;
                            count = 0;
                        }
                    }
                    if (count > 0)
                        Graphics.DrawMeshInstanced(pool.Mesh, 0, pool.Material, pool.Near, count, null, ShadowCastingMode.Off);
                    drawn += count;
                }
            }
            // A line when the number drawn changes by a lot, for the view runs
            if (lastLogged < 0 || Mathf.Abs(drawn - lastLogged) > Mathf.Max(50, lastLogged / 2))
            {
                lastLogged = drawn;
                Debug.Log($"[QuestFlowers] {drawn} flowers within {Far} m");
            }
        }

        /// <summary>The knob: Far metres (0 none, negative: the game draws them all again)</summary>
        public static void SetFar(float far)
        {
            Far = far;
            lastLogged = -1;
            if (far < 0f)
            {
                foreach (var behaviour in Taken.Keys.Where(b => b != null))
                    behaviour.enabled = true;
                Taken.Clear();
            }
            else
                TakeOver();
            Debug.Log($"[QuestFlowers] far {far} ({(far < 0f ? "the game's own drawing" : $"{Taken.Count} taken over")})");
        }

        private static bool FindType()
        {
            if (type != null)
                return true;
            if (noType)
                return false;
            type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("SimpleDrawMesh")).FirstOrDefault(t => t != null);
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            poolsField = type?.GetField("drawPools", all);
            gatheredField = type?.GetField("poolsGathered", all);
            gather = type?.GetMethod("GatherPools", all);
            if (type == null || poolsField == null || gatheredField == null || gather == null)
            {
                Debug.Log("[QuestFlowers] no SimpleDrawMesh in this game");
                noType = true;
                type = null;
                return false;
            }
            return true;
        }

        private static T Field<T>(object target, string name) where T : class =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(target) as T;
    }
}
