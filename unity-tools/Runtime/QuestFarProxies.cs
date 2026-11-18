using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PeakQuest
{
    /// <summary>
    /// The mountain far away (11.11, the user: "parts of the mountain appear out of the air, and looking down from it
    /// everything is cut"). The Quest draws to 250 m (QuestPerformance.FarClipDistance; the PC 1500) at lodBias 0.4.
    /// The census of sp96-asw7 (work/views/quest-asw7-far, the .far.tsv files): what the far plane hides is mostly big
    /// and cheap, the rocks of W/Peak_Rock on the Terrain, Map and Default layers (radius 10 m and more, 30-200
    /// thousand triangles in all), some W/Peak_Standard and the sea's tiles (GD/Water-GD); the small things are the many.
    /// Two levels, as the user asked (both: "they complement each other"):
    /// 1. A stand-in per big renderer: a copy of its mesh (an LOD group's last LOD) on a layer of its own, no shadows,
    ///    drawn from <see cref="NearLimit"/> out to <see cref="Far"/>, while the original is drawn inside it; the
    ///    camera's far plane goes out to Far and every other layer keeps the old 250 m (Camera.layerCullDistances,
    ///    spherical). A big LOD group no longer culls itself whole (its last LOD stays to the near limit).
    /// 2. The stand-ins merged (a runtime HLOD): per segment and 250 m cell one mesh, a submesh per material, built
    ///    when the scan finds new ones (the level's meshes are readable; the mountain is generated each day, so
    ///    nothing can be merged offline). A cell whose bounds are all beyond the near limit draws its merged mesh
    ///    and none of its stand-ins: one draw per material instead of hundreds.
    /// Only what lies within Far of the player gets a stand-in (sp96-asw9 took every big renderer of the level, some
    /// 4000-6000 with the segments above, merged 400 cells in one frame of 1.4-2 s, and the Quest killed the game in
    /// the Tropics); the rest waits for the player to come near, and the cells are merged a few milliseconds a frame.
    /// Which one draws is decided before the camera culls (beginCameraRendering): the cells every frame, a quarter of
    /// the single stand-ins a frame, all of them when the camera jumped; by the same distance, so they never overlap
    /// or leave a gap.
    ///   call PeakQuest.QuestFarProxies.SetFar 1200      metres (0: off, the 250 m far plane as before)
    ///   call PeakQuest.QuestFarProxies.MinRadius 10     the smallest bounds radius that gets a stand-in
    ///   call PeakQuest.QuestFarProxies.Merge False      the single stand-ins only (level 1)
    ///   call PeakQuest.QuestFarProxies.Water False      the sea's tiles keep the 250 m
    ///   call PeakQuest.QuestFarProxies.Log
    /// </summary>
    public static class QuestFarProxies
    {
        public static float Far = 0f;
        public static float MinRadiusMetres = 10f;
        public static bool MergeCells = false;
        public static bool WithWater = true;
        public static bool KeepLastLod = true;
        public static float CellMetres = 250f;

        /// <summary>Inside this (the old far plane, less a margin) the original draws</summary>
        private static float NearLimit => QuestPerformance.FarClipDistance * 0.9f;

        private enum Mode { Near, Proxy, Merged }

        private class Unit
        {
            public Transform Anchor;
            public Renderer[] Originals;
            public Renderer[] Proxies;
            public Vector3 LocalCentre;
            public float Radius;
            public Mode Mode;
            public Cell Cell;
        }

        private class Cell
        {
            public Transform Owner;
            public readonly List<Unit> Units = new();
            public GameObject Object;
            public MeshRenderer Renderer;
            public Mesh Mesh;
            public Bounds Bounds;
            public bool Dirty = true;
            public bool Far;
        }

        private static readonly List<Unit> units = new();
        private static readonly Dictionary<(Transform owner, int x, int z), Cell> cells = new();
        private static readonly HashSet<Renderer> taken = new();
        private static readonly HashSet<Renderer> ignored = new();
        private static readonly HashSet<Transform> segmentParents = new();
        private static readonly HashSet<LODGroup> seenGroups = new();
        /// <summary>Big and wanted, but further than Far when last looked at: a stand-in when the player comes near</summary>
        private static readonly List<(Transform anchor, Renderer[] all, Renderer[] last, Bounds bounds, LODGroup group)> waiting = new();
        private static readonly Queue<Cell> toBuild = new();
        private static QuestPerformance.ScanSchedule scan;
        private static int cursor;
        private static Vector3 lastEye;
        private static int layer = -1;
        private static bool installed;
        private static readonly string[] Layers = { "Default", "Map", "Terrain", "Water" };
        private static readonly string[] Shaders = { "W/Peak_Rock", "W/Peak_Standard", "GD/Water-GD" };
        private static int layerMask;
        private static int lodsKept;

        public static void SetFar(float metres)
        {
            Far = metres;
            if (metres <= QuestPerformance.FarClipDistance)
                Reset();
            scan.Reset();
            Debug.Log($"[QuestFarProxies] far {(metres > QuestPerformance.FarClipDistance ? metres + " m" : "off")}");
        }

        public static void MinRadius(float metres)
        {
            MinRadiusMetres = metres;
            Reset();
            scan.Reset();
            Debug.Log($"[QuestFarProxies] stand-ins from a radius of {metres} m");
        }

        public static void Merge(bool on)
        {
            MergeCells = on;
            toBuild.Clear();
            foreach (var cell in cells.Values)
            {
                cell.Dirty = true;
                toBuild.Enqueue(cell);
                if (!on)
                    Drop(cell);
            }
            Debug.Log($"[QuestFarProxies] merged cells {(on ? "on" : "off")}");
        }

        public static void Water(bool on)
        {
            WithWater = on;
            Reset();
            scan.Reset();
            Debug.Log($"[QuestFarProxies] the sea's tiles {(on ? "drawn far" : "to the old far plane")}");
        }

        public static void Log()
        {
            var counts = new int[3];
            var triangles = 0L;
            foreach (var unit in units)
            {
                counts[(int)unit.Mode]++;
                if (unit.Mode == Mode.Proxy)
                    triangles += Triangles(unit.Proxies);
            }
            var merged = cells.Values.Where(c => c.Far && c.Mesh != null).ToList();
            var mergedTriangles = merged.Sum(c => Triangles(c.Mesh));
            Debug.Log($"[QuestFarProxies] far {Far} m, near limit {NearLimit:F0} m, layer {layer}: {units.Count} big renderers ({waiting.Count} further waiting), "
                + $"{counts[0]} near, {counts[1]} as stand-ins ({triangles / 1000}k triangles), {counts[2]} in "
                + $"{merged.Count} merged cells of {cells.Count} ({mergedTriangles / 1000}k triangles, "
                + $"{merged.Sum(c => c.Mesh.subMeshCount)} draws); {lodsKept} LOD groups keep their last LOD");
        }

        /// <summary>QuestPerformance's LateUpdate: the camera's far plane (returned) and the layers' distances, and
        /// the scan for new big renderers</summary>
        public static float Tick(Camera main)
        {
            var near = QuestPerformance.FarClipDistance;
            if (!installed)
            {
                installed = true;
                RenderPipelineManager.beginCameraRendering += (_, camera) => Choose(camera);
                UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => Forget();
                foreach (var name in Layers)
                    if (LayerMask.NameToLayer(name) is var n and >= 0)
                        layerMask |= 1 << n;
                for (var i = 31; i >= 8 && layer < 0; i--)
                    if (string.IsNullOrEmpty(LayerMask.LayerToName(i)))
                        layer = i;
                Debug.Log($"[QuestFarProxies] stand-ins on layer {layer}");
            }
            if (layer < 0 || Far <= near)
            {
                if (main.layerCullDistances[0] != 0f)
                    main.layerCullDistances = new float[32];
                return QuestPerformance.FarPlane;
            }
            var distances = main.layerCullDistances;
            if (distances[0] != near || distances[layer] != 0f || !main.layerCullSpherical)
            {
                for (var i = 0; i < 32; i++)
                    distances[i] = i == layer ? 0f : near;
                main.layerCullDistances = distances;
                main.layerCullSpherical = true;
            }
            main.cullingMask |= 1 << layer;
            if (scan.Due())
                Scan(main.transform.position);
            BuildSome();
            return Far;
        }

        private static void Reset()
        {
            foreach (var unit in units)
            {
                Show(unit, Mode.Near);
                foreach (var p in unit.Proxies)
                    if (p != null)
                        Object.Destroy(p.gameObject);
            }
            foreach (var cell in cells.Values)
                Drop(cell);
            Forget();
        }

        private static void Forget()
        {
            units.Clear();
            cells.Clear();
            taken.Clear();
            ignored.Clear();
            segmentParents.Clear();
            seenGroups.Clear();
            waiting.Clear();
            toBuild.Clear();
            cursor = 0;
        }

        private static void Scan(Vector3 eye)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            units.RemoveAll(u => u.Anchor == null);
            FindSegmentParents();
            var added = 0;
            // the ones that waited: near enough now?
            for (var i = waiting.Count - 1; i >= 0; i--)
            {
                var w = waiting[i];
                if (w.anchor == null)
                    waiting.RemoveAt(i);
                else if (Near(w.bounds, eye))
                {
                    waiting.RemoveAt(i);
                    if (Take(w.anchor, w.all, w.last, w.bounds, w.group))
                        added++;
                }
            }
            // LOD groups first, each looked at once: the group is the unit, its last LOD the stand-in
            foreach (var group in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                if (!seenGroups.Add(group))
                    continue;
                var lods = group.GetLODs();
                if (lods.Length == 0)
                    continue;
                var all = new List<Renderer>();
                foreach (var lod in lods)
                    foreach (var r in lod.renderers)
                        if (r != null && !all.Contains(r))
                            all.Add(r);
                if (all.Count == 0)
                    continue;
                foreach (var r in all)
                    taken.Add(r);
                if (Bounds(all, out var bounds) < MinRadiusMetres || !Wanted(all))
                    continue;
                if (!Near(bounds, eye))
                    waiting.Add((group.transform, all.ToArray(), lods[lods.Length - 1].renderers, bounds, group));
                else if (Take(group.transform, all.ToArray(), lods[lods.Length - 1].renderers, bounds, group))
                    added++;
            }
            QuestPerformance.ScanTook("far stand-ins: LOD groups", watch);
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!taken.Add(r) || r.gameObject.layer == layer)
                    continue;
                var one = new Renderer[] { r };
                var bounds = r.bounds;
                if (bounds.extents.magnitude < MinRadiusMetres || !Wanted(one))
                    continue;
                if (!Near(bounds, eye))
                    waiting.Add((r.transform, one, one, bounds, null));
                else if (Take(r.transform, one, one, bounds, null))
                    added++;
            }
            QuestPerformance.ScanTook("far stand-ins: renderers", watch);
            if (added > 0)
                Debug.Log($"[QuestFarProxies] {added} new stand-ins, {units.Count} in all, {waiting.Count} waiting, {cells.Count} cells");
        }

        private static bool Near(Bounds bounds, Vector3 eye) => bounds.SqrDistance(eye) < Far * Far;

        private static bool Take(Transform anchor, Renderer[] all, Renderer[] last, Bounds bounds, LODGroup group)
        {
            if (!Add(anchor, all, last, bounds))
                return false;
            if (group != null && KeepLastLod)
            {
                var lods = group.GetLODs();
                if (lods[lods.Length - 1].screenRelativeTransitionHeight > 0f)
                {
                    lods[lods.Length - 1].screenRelativeTransitionHeight = 0f;
                    group.SetLODs(lods);
                    lodsKept++;
                }
            }
            return true;
        }

        /// <summary>The dirty cells, merged in Tick a few milliseconds a frame</summary>
        private static void BuildSome()
        {
            if (!MergeCells || toBuild.Count == 0)
                return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var built = 0;
            while (toBuild.Count > 0 && watch.Elapsed.TotalMilliseconds < 3.0)
            {
                var cell = toBuild.Dequeue();
                if (cell.Dirty && Build(cell))
                    built++;
            }
            if (built > 0)
                QuestPerformance.ScanTook($"far stand-ins: {built} cells merged", watch);
        }

        /// <summary>The game switches the mountain's segments on and off (MapHandler.MapSegment.segmentParent): a
        /// merged cell is a child of its renderers' segment, so it goes with it</summary>
        private static void FindSegmentParents()
        {
            segmentParents.Clear();
            try
            {
                var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("MapHandler")).FirstOrDefault(t => t != null);
                var handler = type != null ? Object.FindFirstObjectByType(type) : null;
                if (handler == null)
                    return;
                foreach (var field in new[] { "segments", "variantSegments" })
                {
                    if (type.GetField(field)?.GetValue(handler) is not Array segments)
                        continue;
                    foreach (var segment in segments)
                    {
                        if (segment == null)
                            continue;
                        var parent = segment.GetType().GetField("_segmentParent", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(segment) as GameObject;
                        if (parent != null)
                            segmentParents.Add(parent.transform);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.Log($"[QuestFarProxies] no segments: {e.Message}");
            }
        }

        private static Transform OwnerOf(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
                if (segmentParents.Contains(p))
                    return p;
            return t.root;
        }

        private static float Bounds(List<Renderer> renderers, out Bounds bounds)
        {
            bounds = renderers[0].bounds;
            foreach (var r in renderers)
                bounds.Encapsulate(r.bounds);
            return bounds.extents.magnitude;
        }

        /// <summary>Level geometry on the level's layers, drawn by a mesh of its own (not a static batch) in the
        /// shaders the census found: the rocks, the cliffs, the sea's tiles</summary>
        private static bool Wanted(IList<Renderer> renderers)
        {
            foreach (var r in renderers)
            {
                if (r is not MeshRenderer || r.isPartOfStaticBatch || r.forceRenderingOff || (layerMask & (1 << r.gameObject.layer)) == 0
                    || !r.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null)
                    return false;
                foreach (var m in r.sharedMaterials)
                    if (m == null || m.shader == null || !Shaders.Contains(m.shader.name) || (!WithWater && m.shader.name.Contains("Water")))
                        return false;
            }
            return true;
        }

        private static bool Add(Transform anchor, Renderer[] originals, Renderer[] last, Bounds bounds)
        {
            var proxies = new List<Renderer>();
            foreach (var r in last)
            {
                if (r == null || !r.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null)
                    continue;
                var go = new GameObject("PeakQuest far stand-in") { layer = layer };
                go.transform.SetParent(r.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = r.sharedMaterials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = r.lightProbeUsage;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                renderer.forceRenderingOff = true;
                proxies.Add(renderer);
            }
            if (proxies.Count == 0)
                return false;
            var unit = new Unit
            {
                Anchor = anchor,
                Originals = originals,
                Proxies = proxies.ToArray(),
                LocalCentre = anchor.InverseTransformPoint(bounds.center),
                Radius = bounds.extents.magnitude,
            };
            units.Add(unit);
            if (proxies.All(p => p.GetComponent<MeshFilter>().sharedMesh.isReadable))
            {
                var owner = OwnerOf(anchor);
                var key = (owner, Mathf.FloorToInt(bounds.center.x / CellMetres), Mathf.FloorToInt(bounds.center.z / CellMetres));
                if (!cells.TryGetValue(key, out var cell))
                {
                    cells[key] = cell = new Cell { Owner = owner };
                    toBuild.Enqueue(cell);
                }
                cell.Units.Add(unit);
                if (!cell.Dirty)
                    toBuild.Enqueue(cell);
                cell.Dirty = true;
                unit.Cell = cell;
            }
            return true;
        }

        /// <summary>A cell's stand-ins in one mesh in its owner's space, a submesh per material</summary>
        private static bool Build(Cell cell)
        {
            cell.Dirty = false;
            Drop(cell);
            cell.Units.RemoveAll(u => u.Anchor == null);
            if (cell.Owner == null || cell.Units.Count < 2)
                return false;
            var toOwner = cell.Owner.worldToLocalMatrix;
            var parts = new Dictionary<Material, List<CombineInstance>>();
            foreach (var unit in cell.Units)
                foreach (var p in unit.Proxies)
                {
                    var mesh = p.GetComponent<MeshFilter>().sharedMesh;
                    var materials = p.sharedMaterials;
                    for (var i = 0; i < mesh.subMeshCount && materials.Length > 0; i++)
                    {
                        var material = materials[Mathf.Min(i, materials.Length - 1)];
                        if (!parts.TryGetValue(material, out var list))
                            parts[material] = list = new List<CombineInstance>();
                        list.Add(new CombineInstance { mesh = mesh, subMeshIndex = i, transform = toOwner * p.transform.localToWorldMatrix });
                    }
                }
            var vertices = parts.Values.Sum(l => l.Sum(c => (long)c.mesh.vertexCount));
            var format = vertices < 65000 ? IndexFormat.UInt16 : IndexFormat.UInt32;
            var pieces = new List<CombineInstance>();
            var order = new List<Material>();
            try
            {
                foreach (var pair in parts)
                {
                    var piece = new Mesh { indexFormat = format };
                    piece.CombineMeshes(pair.Value.ToArray(), true, true, false);
                    pieces.Add(new CombineInstance { mesh = piece, transform = Matrix4x4.identity });
                    order.Add(pair.Key);
                }
                cell.Mesh = new Mesh { name = "PeakQuest far cell", indexFormat = format };
                cell.Mesh.CombineMeshes(pieces.ToArray(), false, true, false);
                cell.Mesh.UploadMeshData(true);
            }
            catch (Exception e)
            {
                Debug.Log($"[QuestFarProxies] a cell of {cell.Units.Count} not merged: {e.Message}");
                Drop(cell);
                return false;
            }
            finally
            {
                foreach (var piece in pieces)
                    Object.Destroy(piece.mesh);
            }
            cell.Object = new GameObject("PeakQuest far cell") { layer = layer };
            cell.Object.transform.SetParent(cell.Owner, false);
            cell.Object.AddComponent<MeshFilter>().sharedMesh = cell.Mesh;
            cell.Renderer = cell.Object.AddComponent<MeshRenderer>();
            cell.Renderer.sharedMaterials = order.ToArray();
            cell.Renderer.shadowCastingMode = ShadowCastingMode.Off;
            cell.Renderer.receiveShadows = false;
            cell.Renderer.lightProbeUsage = LightProbeUsage.Off;
            cell.Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            cell.Renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            cell.Renderer.forceRenderingOff = true;
            cell.Bounds = cell.Renderer.bounds;
            cell.Far = false;
            return true;
        }

        private static void Drop(Cell cell)
        {
            foreach (var unit in cell.Units)
                if (unit.Mode == Mode.Merged)
                    Show(unit, Mode.Proxy);
            if (cell.Object != null)
                Object.Destroy(cell.Object);
            if (cell.Mesh != null)
                Object.Destroy(cell.Mesh);
            cell.Object = null;
            cell.Renderer = null;
            cell.Mesh = null;
            cell.Far = false;
        }

        /// <summary>Before the main camera (or PeakViews' shot camera) culls: the merged cells, then a quarter of the
        /// single stand-ins a frame, all of them when the camera jumped more than 20 m or is the shot camera</summary>
        private static void Choose(Camera camera)
        {
            if (units.Count == 0 || Far <= QuestPerformance.FarClipDistance || camera == null)
                return;
            var main = camera == Camera.main;
            if (!main && camera.name != "PeakViews Camera")
                return;
            var eye = camera.transform.position;
            var limit = NearLimit;
            var all = !main || (eye - lastEye).sqrMagnitude > 400f;
            if (main)
                lastEye = eye;
            foreach (var cell in cells.Values)
            {
                if (cell.Renderer == null)
                    continue;
                var far = cell.Bounds.SqrDistance(eye) > limit * limit;
                if (far == cell.Far)
                    continue;
                cell.Far = far;
                cell.Renderer.forceRenderingOff = !far;
                foreach (var unit in cell.Units)
                    Decide(unit, eye, limit);
            }
            var count = all ? units.Count : Mathf.Min(units.Count, units.Count / 4 + 1);
            for (var n = 0; n < count; n++)
            {
                if (cursor >= units.Count)
                    cursor = 0;
                Decide(units[cursor++], eye, limit);
            }
        }

        private static void Decide(Unit unit, Vector3 eye, float limit)
        {
            if (unit.Anchor == null)
                return;
            Mode mode;
            if (unit.Cell != null && unit.Cell.Far && unit.Cell.Renderer != null)
                mode = Mode.Merged;
            else
                mode = Vector3.Distance(eye, unit.Anchor.TransformPoint(unit.LocalCentre)) - unit.Radius > limit ? Mode.Proxy : Mode.Near;
            if (mode != unit.Mode)
                Show(unit, mode);
        }

        private static void Show(Unit unit, Mode mode)
        {
            unit.Mode = mode;
            foreach (var r in unit.Originals)
                if (r != null)
                    r.forceRenderingOff = mode != Mode.Near;
            foreach (var p in unit.Proxies)
                if (p != null)
                    p.forceRenderingOff = mode != Mode.Proxy;
        }

        private static long Triangles(Renderer[] renderers)
        {
            var n = 0L;
            foreach (var r in renderers)
                if (r != null && r.TryGetComponent<MeshFilter>(out var f))
                    n += Triangles(f.sharedMesh);
            return n;
        }

        private static long Triangles(Mesh mesh)
        {
            if (mesh == null)
                return 0;
            var n = 0L;
            for (var i = 0; i < mesh.subMeshCount; i++)
                n += mesh.GetIndexCount(i) / 3;
            return n;
        }
    }
}
