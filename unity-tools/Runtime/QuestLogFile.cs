using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakQuest
{
    /// <summary>
    /// The game's own log, kept in a file on the headset: logcat's ring buffer is overrun by the tracking services in a
    /// few minutes, so a long play loses its log. One file per launch in persistentDataPath/logs
    /// (/sdcard/Android/data/io.peakvr.quest/files/logs/game-&lt;time&gt;.log, scripts/quest-logs.sh pulls them); the last
    /// 10 launches are kept.
    ///   - every message, with the stack trace for errors, exceptions and asserts;
    ///   - a message repeated more than 20 times (the game has some that fire every frame) is then only counted, and
    ///     the counts are written once a minute and at the end;
    ///   - a "[stats]" line every 15 s: frame rate (average, worst frame, frames over 20 ms), where the local
    ///     character is (to find the spots where it drops), scene, memory, battery;
    ///   - lines for the scenes loaded, focus and pause, quitting;
    ///   - written from a background thread every second, at once on errors, and on pause and focus loss (the
    ///     process gets SIGKILL right after onDestroy); the file stops growing at 200 MB.
    /// </summary>
    public class QuestLogFile : MonoBehaviour
    {
        private const int KeepFiles = 10;
        private const int FullRepeats = 20;
        private const long MaxBytes = 200L * 1024 * 1024;
        private const float StatsEvery = 15f;
        private const float RepeatsEvery = 60f;

        private static readonly object Gate = new object();
        private static StreamWriter writer;
        private static Timer flushTimer;
        private static readonly Dictionary<string, int> Seen = new Dictionary<string, int>();
        private static readonly Dictionary<string, int> Suppressed = new Dictionary<string, int>();
        private static bool full;
        private static DateTime started;

        private float statsSince, repeatsSince, worstFrame;
        private int frames;

        public static string FilePath { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Open()
        {
            if (writer != null) return;
            try
            {
                var dir = Path.Combine(Application.persistentDataPath, "logs");
                Directory.CreateDirectory(dir);
                foreach (var old in Directory.GetFiles(dir, "game-*.log").OrderByDescending(f => f).Skip(KeepFiles - 1))
                    File.Delete(old);
                started = DateTime.Now;
                FilePath = Path.Combine(dir, $"game-{started:yyyyMMdd-HHmmss}.log");
                writer = new StreamWriter(new FileStream(FilePath, FileMode.Create, FileAccess.Write, FileShare.Read),
                    new UTF8Encoding(false), 64 * 1024);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PeakQuest] no log file: {e.Message}");
                writer = null;
                return;
            }

            Write("[start] " + string.Join(", ",
                $"version {Application.version}",
                $"build {Application.buildGUID}",
                Debug.isDebugBuild ? "development build" : "release build",
                $"{SystemInfo.deviceModel}",
                $"{SystemInfo.operatingSystem}",
                $"{SystemInfo.graphicsDeviceType}",
                $"apk stamp {ApkStamp()}"));
            Application.logMessageReceivedThreaded += OnLog;
            Application.quitting += () => { Write("[quit]"); WriteSuppressed(); Flush(); };
            Application.focusChanged += focus => { Write($"[focus] {(focus ? "gained" : "lost")}"); Flush(); };
            SceneManager.sceneLoaded += (scene, mode) => Write($"[scene] loaded {scene.name} ({mode})");
            SceneManager.sceneUnloaded += scene => Write($"[scene] unloaded {scene.name}");
            flushTimer = new Timer(_ => Flush(), null, 1000, 1000);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (writer == null) return;
            var go = new GameObject("PeakQuest Log File");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<QuestLogFile>();
        }

        private static string ApkStamp()
        {
            try
            {
                var path = Path.Combine(Application.persistentDataPath, "PeakVR", ".apk-stamp");
                return File.Exists(path) ? File.ReadAllText(path).Trim() : "none";
            }
            catch { return "?"; }
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            var key = type + "|" + condition;
            int count;
            lock (Gate)
            {
                // Messages with changing numbers in them are all distinct: do not let the table grow without end
                if (Seen.Count > 20000) Seen.Clear();
                Seen.TryGetValue(key, out count);
                Seen[key] = ++count;
                if (count > FullRepeats)
                {
                    Suppressed.TryGetValue(key, out var n);
                    Suppressed[key] = n + 1;
                    return;
                }
            }
            var sb = new StringBuilder();
            sb.Append(Tag(type)).Append(' ').Append(condition);
            if (count == FullRepeats) sb.Append("  (repeated ").Append(FullRepeats).Append(" times: from now on only counted)");
            var serious = type == LogType.Error || type == LogType.Exception || type == LogType.Assert;
            if (serious && !string.IsNullOrEmpty(stackTrace)) sb.Append('\n').Append(stackTrace.TrimEnd());
            Write(sb.ToString());
            if (serious) Flush();
        }

        private static string Tag(LogType type)
        {
            switch (type)
            {
                case LogType.Error: return "E";
                case LogType.Assert: return "A";
                case LogType.Warning: return "W";
                case LogType.Exception: return "X";
                default: return "I";
            }
        }

        private static void Write(string line)
        {
            lock (Gate)
            {
                if (writer == null || full) return;
                var elapsed = DateTime.Now - started;
                writer.Write($"{DateTime.Now:HH:mm:ss.fff} +{(int)elapsed.TotalSeconds,5} ");
                writer.Write(line);
                writer.Write('\n');
                if (writer.BaseStream.Position > MaxBytes)
                {
                    writer.Write("[log file full: nothing more is written]\n");
                    full = true;
                    writer.Flush();
                }
            }
        }

        private static void WriteSuppressed()
        {
            List<KeyValuePair<string, int>> counts;
            lock (Gate)
            {
                if (Suppressed.Count == 0) return;
                counts = Suppressed.OrderByDescending(p => p.Value).ToList();
                Suppressed.Clear();
            }
            foreach (var p in counts)
            {
                var condition = p.Key.Substring(p.Key.IndexOf('|') + 1);
                var firstLine = condition.Split('\n')[0];
                Write($"[repeats] +{p.Value} x {firstLine}");
            }
        }

        private static void Flush()
        {
            lock (Gate)
            {
                try { writer?.Flush(); } catch { }
            }
        }

        private int slowFrames;
        private int lastGc;
        // A frame this long gets a "[hitch]" line: the garbage collections and our scans in it (11.11)
        private const float HitchSeconds = 0.25f;

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            frames++;
            if (dt > worstFrame) worstFrame = dt;
            if (dt > 0.02f) slowFrames++;
            var gc = System.GC.CollectionCount(0);
            if (dt > HitchSeconds)
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "[hitch] {0:F0} ms, garbage collections {1}, scans: {2}; markers (ms): {3}", dt * 1000f, gc - lastGc,
                    QuestPerformance.RecentScans() is var scans && scans.Length > 0 ? scans : "none of ours",
                    QuestHitchProbe.Slowest()));
            QuestHitchProbe.Tick();
            lastGc = gc;
            var now = Time.realtimeSinceStartup;
            if (now - statsSince >= StatsEvery)
            {
                if (statsSince > 0f) WriteStats(now - statsSince);
                statsSince = now;
                frames = 0;
                slowFrames = 0;
                worstFrame = 0f;
            }
            if (now - repeatsSince >= RepeatsEvery)
            {
                repeatsSince = now;
                WriteSuppressed();
            }
        }

        private void WriteStats(float seconds)
        {
            var scenes = new List<string>();
            for (var i = 0; i < SceneManager.sceneCount; i++) scenes.Add(SceneManager.GetSceneAt(i).name);
            var mb = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
            var mono = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / (1024 * 1024);
            Write(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[stats] fps {0:F1}, worst frame {1:F0} ms, {2} frames over 20 ms, at {3}, scenes {4}, unity {5} MB, managed {6} MB, battery {7:P0} {8}",
                frames / seconds, worstFrame * 1000f, slowFrames, Where(), string.Join("+", scenes), mb, mono,
                SystemInfo.batteryLevel, SystemInfo.batteryStatus));
        }

        private static System.Reflection.FieldInfo localCharacter;
        private static System.Reflection.PropertyInfo characterCenter;

        /// <summary>Where the local character is (the game's Character.localCharacter.Center, its torso: the
        /// character's own transform stays where it spawned), or "-"</summary>
        private static string Where()
        {
            try
            {
                localCharacter ??= AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Character")).FirstOrDefault(t => t != null)
                    ?.GetField("localCharacter", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (localCharacter?.GetValue(null) is Component c && c != null)
                {
                    characterCenter ??= c.GetType().GetProperty("Center");
                    var p = characterCenter != null ? (Vector3)characterCenter.GetValue(c) : c.transform.position;
                    return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F0} {1:F0} {2:F0}", p.x, p.y, p.z);
                }
            }
            catch { }
            return "-";
        }

        private void OnApplicationPause(bool paused)
        {
            Write($"[pause] {(paused ? "paused" : "resumed")}");
            Flush();
        }
    }
}
