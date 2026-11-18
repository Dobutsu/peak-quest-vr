using System.Collections;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace PeakQuest
{
    /// <summary>
    /// Waits for &lt;game&gt;/peak-views/request.txt (a PeakViews script), runs it into &lt;game&gt;/peak-views/out/, then
    /// waits for the next one.
    /// Installed only in the CrossOver test copy by scripts/peak_views.py pc; idle otherwise.
    /// </summary>
    [BepInPlugin("dobutsu.peakquest.views", "PeakQuest Views", "1.0.0")]
    public class PeakViewsPlugin : BaseUnityPlugin
    {
        private void Awake()
        {
            // Without focus the player loop stops: a run must go on while the Mac is used for something else
            Application.runInBackground = true;
            // BepInEx's manager object (and this plugin with it) can be destroyed with the first scenes: the waiting
            // runs on an object of our own
            var go = new GameObject("PeakQuest Views Runner") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<PeakViewsRunner>().Log = Logger;
        }
    }

    public class PeakViewsRunner : MonoBehaviour
    {
        public ManualLogSource Log;

        private IEnumerator Start()
        {
            var dir = Path.Combine(Paths.GameRootPath, "peak-views");
            var request = Path.Combine(dir, "request.txt");
            var wait = new WaitForSecondsRealtime(1f);
            // One request after another, for as long as the game runs
            while (true)
            {
                while (!File.Exists(request))
                    yield return wait;
                var script = File.ReadAllLines(request).ToList();
                File.Delete(request);
                var output = Path.Combine(dir, "out");
                if (Directory.Exists(output))
                    Directory.Delete(output, true);
                Log.LogInfo($"running {script.Count} lines into {output}");
                yield return PeakViews.Run(script, output, message => Log.LogInfo(message));
            }
        }
    }
}
