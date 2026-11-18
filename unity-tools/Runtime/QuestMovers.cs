using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakQuest
{
    /// <summary>
    /// The level's creatures out of the level's root. A transform that changes makes the engine's transform change
    /// dispatch (TransformChangeSystem, then Physics.SyncTransforms) go through its whole root, and a level is one
    /// root, "Map", of 259 thousand transforms: the 9 spiders and 2 beetles that move each frame in the Roots of
    /// Level_1 cost 3.6 + 1.9 ms of the main thread there (14.11.2026, cpu at tropics-2), 0.4 + 0.4 ms once they are
    /// roots themselves (the bench: main thread 28.9 -> 27.4 ms, 33.8 -> 35.4 frames a second).
    /// So every Spider and Mob (Beetle, Scorpion, FrogTongue) of a level is moved, where it stands, under a small
    /// root of its own kind: one holder per former parent, switched on and off with that parent (a segment's
    /// parent is switched off when the players leave it) and destroyed with it.
    /// </summary>
    public static class QuestMovers
    {
        /// <summary>Off: the creatures stay where the level has them (call PeakQuest.QuestMovers.Set False puts
        /// them back)</summary>
        public static bool On = true;

        /// <summary>Roots smaller than this are left alone: the dispatch through them is cheap</summary>
        public static int MinRoot = 5000;

        private static readonly string[] Kinds = { "Spider", "Mob" };
        private static readonly Dictionary<Transform, Transform> holders = new Dictionary<Transform, Transform>();
        private static readonly List<(Transform mover, Transform parent)> moved = new List<(Transform, Transform)>();
        private static int scannedRevision = -1;
        private static float scanAt;

        public static void Set(bool on)
        {
            On = on;
            if (!on)
                PutBack();
            else
                scannedRevision = -1;
            Debug.Log($"[QuestMovers] {(on ? "on" : "off")}");
        }

        /// <summary>Started once by QuestPerformance</summary>
        public static IEnumerator Run()
        {
            var wait = new WaitForSeconds(0.5f);
            while (true)
            {
                yield return wait;
                try
                {
                    Follow();
                    if (!On)
                        continue;
                    // once the level stands (its objects are spawned over the first seconds), and once more later
                    // for what came after
                    if (scannedRevision != QuestPerformance.SceneRevision)
                    {
                        scannedRevision = QuestPerformance.SceneRevision;
                        scanAt = Time.realtimeSinceStartup + 5f;
                        scansLeft = 2;
                    }
                    if (scansLeft > 0 && Time.realtimeSinceStartup >= scanAt)
                    {
                        scansLeft--;
                        scanAt = Time.realtimeSinceStartup + 30f;
                        Scan();
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[QuestMovers] {e.Message}");
                }
            }
        }

        private static int scansLeft;

        private static Type GameType(string name)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(name);
                if (type != null && typeof(MonoBehaviour).IsAssignableFrom(type))
                    return type;
            }
            return null;
        }

        private static void Scan()
        {
            var n = 0;
            foreach (var kind in Kinds)
            {
                var type = GameType(kind);
                if (type == null)
                    continue;
                foreach (var found in UnityEngine.Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    var mover = ((Component)found).transform;
                    var parent = mover.parent;
                    if (parent == null || mover.root.hierarchyCount < MinRoot)
                        continue;
                    if (!holders.TryGetValue(parent, out var holder) || holder == null)
                    {
                        var go = new GameObject($"PeakQuest movers of {parent.name}");
                        SceneManager.MoveGameObjectToScene(go, parent.gameObject.scene);
                        go.SetActive(parent.gameObject.activeInHierarchy);
                        holder = go.transform;
                        holders[parent] = holder;
                    }
                    mover.SetParent(holder, true);
                    moved.Add((mover, parent));
                    n++;
                }
            }
            if (n > 0)
                Debug.Log($"[QuestMovers] {n} creatures out of the level's root, under {holders.Count} holders");
        }

        /// <summary>The holders follow their former parents: active with them, gone with them</summary>
        private static void Follow()
        {
            if (holders.Count == 0)
                return;
            List<Transform> gone = null;
            foreach (var pair in holders)
            {
                if (pair.Key == null || pair.Value == null)
                {
                    if (pair.Value != null)
                        UnityEngine.Object.Destroy(pair.Value.gameObject);
                    (gone ??= new List<Transform>()).Add(pair.Key);
                    continue;
                }
                var active = pair.Key.gameObject.activeInHierarchy;
                if (pair.Value.gameObject.activeSelf != active)
                    pair.Value.gameObject.SetActive(active);
            }
            if (gone == null)
                return;
            // a destroyed key is still the dictionary's key by reference
            foreach (var key in holders.Keys.Where(k => k == null).ToList())
                holders.Remove(key);
            moved.RemoveAll(m => m.mover == null || m.parent == null);
        }

        private static void PutBack()
        {
            foreach (var (mover, parent) in moved)
                if (mover != null && parent != null)
                    mover.SetParent(parent, true);
            foreach (var holder in holders.Values)
                if (holder != null)
                    UnityEngine.Object.Destroy(holder.gameObject);
            Debug.Log($"[QuestMovers] {moved.Count} creatures back");
            moved.Clear();
            holders.Clear();
        }
    }
}
