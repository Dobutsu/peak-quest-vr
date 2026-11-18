using System.Collections.Generic;
using System.Linq;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace PeakQuest
{
    /// <summary>
    /// What a long frame spent its time in, from Unity's own profiler markers (development builds only: a release
    /// build has few of them). 11.11: a 0.5-0.9 s frame once a minute in the levels that was neither a garbage
    /// collection nor one of our scans, and simpleperf would not record on the headset. Every 20 s a recorder is
    /// added for each marker that has appeared since (the scripts' "X.Update()" markers come as the scripts run, up to
    /// <see cref="MaxRecorders"/>); a frame over 0.25 s gets a "[hitch] markers:" line with the slowest of them. The
    /// markers nest, so the line reads as a path: PlayerLoop, the player loop phase, the script.
    ///   call PeakQuest.QuestHitchProbe.On       start (off by default: the profiler slows the frame down)
    ///   call PeakQuest.QuestHitchProbe.Off      stop (the recorders cost a little every frame)
    /// It found the once-a-minute freeze (11.11): GameHandler.Update, i.e. SteamAuthTicketService asking the Steam shim
    /// for a new ticket every 60 s and waiting for it on the main thread (tools/SteamShim, now made ahead)
    /// </summary>
    public static class QuestHitchProbe
    {
        private const int MaxRecorders = 4000;
        private const long ReportNanoseconds = 50_000_000;

        private static readonly Dictionary<ProfilerRecorderHandle, (string name, ProfilerRecorder recorder)> Recorders = new();
        private static readonly List<ProfilerRecorderHandle> Available = new();
        private static float nextLook;
        // Off by default: with the profiler on, the Steam ticket's wait grew from 0.5 s to its 15 s timeout (11.11)
        private static bool off = true, profiling;

        /// <summary>Called by QuestLogFile every frame</summary>
        public static void Tick()
        {
            if (off || !Debug.isDebugBuild || Time.unscaledTime < nextLook)
                return;
            nextLook = Time.unscaledTime + 20f;
            if (!profiling)
            {
                // The scripts' own markers ("X.Update()" under BehaviourUpdate) come only while the profiler runs;
                // with no editor connected and no log file it keeps nothing
                profiling = true;
                UnityEngine.Profiling.Profiler.enabled = true;
                Debug.Log($"[QuestHitchProbe] profiler on: {UnityEngine.Profiling.Profiler.enabled} (supported {UnityEngine.Profiling.Profiler.supported})");
            }
            Available.Clear();
            ProfilerRecorderHandle.GetAvailable(Available);
            foreach (var handle in Available)
            {
                if (Recorders.Count >= MaxRecorders)
                    break;
                if (Recorders.ContainsKey(handle))
                    continue;
                var description = ProfilerRecorderHandle.GetDescription(handle);
                // the counters (memory, draw calls) are values, not times
                if (description.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds)
                {
                    Recorders[handle] = (null, default);
                    continue;
                }
                var recorder = new ProfilerRecorder(handle, 1, ProfilerRecorderOptions.Default);
                recorder.Start();
                Recorders[handle] = (description.Name, recorder);
            }
        }

        /// <summary>The markers of the last frame over 50 ms, slowest first</summary>
        public static string Slowest(int count = 14)
        {
            if (off || Recorders.Count == 0)
                return "";
            return string.Join(", ", Recorders.Values
                .Where(r => r.name != null && r.recorder.Valid && r.recorder.LastValue > ReportNanoseconds)
                .OrderByDescending(r => r.recorder.LastValue)
                .Take(count)
                .Select(r => $"{r.name} {r.recorder.LastValue / 1_000_000}"));
        }

        public static void On()
        {
            off = false;
            nextLook = 0f;
        }

        public static void Off()
        {
            off = true;
            foreach (var r in Recorders.Values)
                if (r.name != null)
                    r.recorder.Dispose();
            Recorders.Clear();
            profiling = false;
            UnityEngine.Profiling.Profiler.enabled = false;
            Debug.Log("[QuestHitchProbe] off");
        }
    }
}
