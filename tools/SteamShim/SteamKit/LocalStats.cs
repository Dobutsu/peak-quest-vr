using System;
using System.Collections.Generic;
using System.IO;

namespace PeakQuest.Steam
{
    /// <summary>
    /// The game's Steam stats and achievements, kept on the device until they are read from (and written to) the
    /// account: PEAK's achievement code needs its UserStatsReceived and stats to read, or it throws every frame.
    /// A tab-separated file: "stat name value" and "achievement name" lines.
    /// </summary>
    internal sealed class LocalStats
    {
        private readonly string path;
        private readonly object gate = new object();
        private readonly Dictionary<string, int> stats = new Dictionary<string, int>();
        private readonly HashSet<string> achievements = new HashSet<string>();

        public LocalStats(string path)
        {
            this.path = path;
            try
            {
                if (!File.Exists(path)) return;
                foreach (var line in File.ReadAllLines(path))
                {
                    var parts = line.Split('\t');
                    if (parts.Length == 3 && parts[0] == "stat" && int.TryParse(parts[2], out var value))
                        stats[parts[1]] = value;
                    else if (parts.Length == 2 && parts[0] == "achievement")
                        achievements.Add(parts[1]);
                }
            }
            catch (Exception e)
            {
                Steamworks.SteamBackend.Log($"[Steam] reading local stats failed: {e.Message}");
            }
        }

        public bool GetStat(string name, out int value)
        {
            lock (gate)
            {
                stats.TryGetValue(name, out value);
                return true;
            }
        }

        public bool SetStat(string name, int value)
        {
            lock (gate) stats[name] = value;
            return true;
        }

        public bool GetAchievement(string name, out bool achieved)
        {
            lock (gate) achieved = achievements.Contains(name);
            return true;
        }

        public bool SetAchievement(string name)
        {
            lock (gate) achievements.Add(name);
            return true;
        }

        public bool Store()
        {
            var lines = new List<string>();
            lock (gate)
            {
                foreach (var kv in stats) lines.Add($"stat\t{kv.Key}\t{kv.Value}");
                foreach (var a in achievements) lines.Add($"achievement\t{a}");
            }
            try
            {
                File.WriteAllLines(path + ".tmp", lines);
                if (File.Exists(path)) File.Delete(path);
                File.Move(path + ".tmp", path);
                return true;
            }
            catch (Exception e)
            {
                Steamworks.SteamBackend.Log($"[Steam] writing local stats failed: {e.Message}");
                return false;
            }
        }
    }
}
