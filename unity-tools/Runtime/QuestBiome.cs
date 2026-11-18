using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace PeakQuest
{
    /// <summary>
    /// What the port sets by the biome the players are in. The Roots (the forest that takes the Tropics' slot) in
    /// its heavy levels has 46 thousand renderers against the light ones' 28 thousand, and the main thread there is
    /// at 32-35 ms (the level tests of 14.11.2026: 26.7-29.7 frames a second in Level_1, 12, 67, 103). With the small
    /// objects and the foliage hidden beyond 100 m instead of 250 m the same route's slow points took 26.3 and
    /// 25.5 ms against 33.4 and 34.4 (Level_1; either distance alone: 27-29 ms), 34.7 frames a second at the worst.
    /// Inside the forest nothing shows of it: the trees and the rocks close every view within tens of metres.
    /// The Tropics (the jungle of the same slot, 6 of 9 levels at 28-30 frames a second in the round of 16.11) are
    /// bound by the GPU instead: at the slot's slowest point of Level_102 the foliage alone took 7 ms of 23, and the
    /// same rule took the frame from 22.2 to 17.8 ms (150 m: 19.0; render scale 0.75: 20.4; A/B of 17.11,
    /// scripts/views/tropics-ab.txt). The jungle closes the views as the forest does.
    /// </summary>
    public static class QuestBiome
    {
        /// <summary>The far distance of small objects and foliage in the Roots, metres; 0: as everywhere</summary>
        public static float RootsFar = 100f;

        /// <summary>The same for the Tropics, metres; 0: as everywhere</summary>
        public static float TropicsFar = 100f;

        private static float smallBefore = -1f, foliageBefore = -1f, farApplied;
        private static Type mapHandler;
        private static MethodInfo currentBiome;
        private static UnityEngine.Object handler;

        public static void SetRootsFar(float metres)
        {
            Restore();
            RootsFar = metres;
            Debug.Log($"[QuestBiome] Roots: small objects and foliage to {metres} m");
        }

        public static void SetTropicsFar(float metres)
        {
            Restore();
            TropicsFar = metres;
            Debug.Log($"[QuestBiome] Tropics: small objects and foliage to {metres} m");
        }

        public static string Current()
        {
            try
            {
                if (mapHandler == null)
                {
                    foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                        if ((mapHandler = assembly.GetType("MapHandler")) != null)
                            break;
                    if (mapHandler == null)
                        return null;
                    currentBiome = mapHandler.GetMethod("GetCurrentBiome", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                }
                if (handler == null)
                    handler = UnityEngine.Object.FindAnyObjectByType(mapHandler);
                return handler == null || currentBiome == null ? null : currentBiome.Invoke(handler, null)?.ToString();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Started once by QuestPerformance</summary>
        public static IEnumerator Run()
        {
            var wait = new WaitForSeconds(2f);
            while (true)
            {
                yield return wait;
                var biome = Current();
                var far = biome == "Roots" ? RootsFar : biome == "Tropics" ? TropicsFar : 0f;
                if (far > 0f && farApplied > 0f && far != farApplied)
                    Restore();
                if (far > 0f && smallBefore < 0f)
                {
                    smallBefore = QuestPerformance.SmallFarDistance;
                    foliageBefore = QuestPerformance.DetailFarDistance;
                    // only nearer than what is set: a shorter setting of the user's stays
                    if (smallBefore <= 0f || smallBefore > far)
                        QuestPerformance.SmallFar(far);
                    if (foliageBefore <= 0f || foliageBefore > far)
                        QuestPerformance.FoliageFar(far);
                    farApplied = far;
                    Debug.Log($"[QuestBiome] {biome}: small objects and foliage to {far} m (were {smallBefore} and {foliageBefore})");
                }
                else if (far <= 0f && smallBefore >= 0f)
                    Restore();
            }
        }

        private static void Restore()
        {
            if (smallBefore < 0f)
                return;
            QuestPerformance.SmallFar(smallBefore);
            QuestPerformance.FoliageFar(foliageBefore);
            Debug.Log($"[QuestBiome] small objects and foliage back to {smallBefore} and {foliageBefore} m");
            smallBefore = foliageBefore = -1f;
            farApplied = 0f;
        }
    }
}
