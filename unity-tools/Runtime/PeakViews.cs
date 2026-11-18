using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace PeakQuest
{
    /// <summary>
    /// Fixed views of the game, the same on the PC and on the Quest: the PC game with its own shaders is the reference
    /// for the port's look (docs/roadmap.md, stage A). One file, two hosts: the BepInEx plugin tools/PeakViews.Pc
    /// (the PC game in CrossOver) and QuestDiagnostics on the headset ("views-request"). scripts/peak_views.py writes
    /// the requests and compares the results.
    ///
    /// A request is a script, one command a line ('#' starts a comment):
    ///   solo                      main menu -> Play Solo (offline), waits for the Airport and the local character
    ///   level &lt;n&gt;                 from the Airport: the level with that number (MapDebugUI.SetMapNumber + the kiosk)
    ///   segment &lt;name&gt;            MapHandler.JumpToSegment (Beach, Tropics, Alpine, Caldera, TheKiln, Peak)
    ///   time &lt;hours&gt;              time of day, held there from now on (DayNightManager)
    ///   call &lt;Type.Method&gt; [args] a static method of the game (e.g. CharacterAfflictions.AddCold)
    ///   wait &lt;seconds&gt;
    ///   around &lt;name&gt; [n] [pitch] n shots (default 8) at eye height (1.65 m above the ground under the local
    ///                             character's head), yaw 0, 360/n, ...; each
    ///                             shot's .txt has its absolute pose, so the other platform can repeat it with 'pose'
    ///   pose &lt;name&gt; x y z yaw pitch   one shot at an absolute pose
    ///   warp x y z                moves the local character there (Character.WarpPlayer, no RPC)
    ///   set &lt;Type.Member&gt; &lt;value&gt; a static field or property (e.g. PeakVR.VRStereoCulling.DisableOcclusion true)
    ///   occlusion on|off|main     occlusion culling of the shots (default main: as the main camera has it)
    ///   render &lt;name&gt;             the frame's recipe -&gt; render-&lt;name&gt;.txt: the pipeline asset, the main camera's
    ///                             renderer and its features, the blended Volume stack with every parameter
    ///   probe &lt;shader&gt; [n]        up to n renderers of that shader in the last shot's frustum, with all that can
    ///                             hide them -&gt; probe-&lt;shader&gt;.txt
    ///   bench &lt;name&gt; [seconds] [@shot]  frame times for that long (default 10) -&gt; &lt;name&gt;.bench.txt; with
    ///                             @shot the player's view is pinned to that earlier shot's pose (the headset's own
    ///                             pose would make every run look elsewhere); @a/b alternates between shots a and b
    ///                             every frame; @a~b sweeps smoothly from a to b and back every 4 s (a head
    ///                             turning); on the Quest peak_views.py adds VrApi's GPU time
    ///   wiggle &lt;text|*&gt; [m] [max]  up to max mesh renderers (path holds the text) moved by +-m every frame;
    ///                             "wiggle -" stops (the drawer's transform uploads, the Airport's flicker)
    ///   component &lt;Type&gt; on|off   every loaded Behaviour of that type (name or full name) enabled or disabled:
    ///                             what a script costs each frame, by taking it away
    ///   bodies &lt;name&gt; [seconds]   the physics' work here -&gt; bodies-&lt;name&gt;.txt: the profiler's physics counters, the
    ///                             rigidbodies by kind (awake, kinematic, moved), the colliders without one that moved,
    ///                             the triggers and the solid colliders by kind, what lies within 3 m of the camera
    ///                             (the counters need a development build; the rest does not)
    ///   colliders &lt;text|triggers|items&gt; on|off  the colliders whose kind (as bodies-*.txt names it) holds the
    ///                             text switched off, and those back on: the physics' cost of a kind, with cpu
    ///   transforms &lt;name&gt; [frames]  which transforms change every frame and under how big a root -&gt;
    ///                             transforms-&lt;name&gt;.txt (a mover inside a huge hierarchy makes every transform
    ///                             change query walk it: TransformChangeSystem, Physics.SyncTransforms)
    ///   detach &lt;text|*&gt; [min root]  the last census' movers of that kind made roots where they stand (roots of
    ///                             at least min transforms, 1000); "detach -" puts them back. For a bench only
    ///   churn &lt;text|*&gt; [max] [toggle|clone]  up to max mesh renderers behind the last shot's camera switched
    ///                             off and on in turns every frame (toggle), or a copy of each made one frame and
    ///                             destroyed the next (clone); "churn -" stops (the drawer's instance list changing
    ///                             every frame, as tracked hands and held items change it in a real play)
    ///   route &lt;name&gt; [n] [s]       the current segment's route without fixed poses (every level's ground differs):
    ///                             n points (5) on the ground between where the character stands and the segment's
    ///                             campfire, the character warped to each, a bench of s seconds (8) there with the
    ///                             view sweeping from up the route to down it (&lt;name&gt;-1 .. -n), then `cpu` and
    ///                             `scene` at the slowest point (&lt;name&gt;-worst); route-&lt;name&gt;.txt lists the points
    ///   summon scoutmaster [m]    the Scoutmaster given the local character as his target for 30 s and put
    ///                             m metres (12) in front of the character: his full-screen effect (M_VFX_Scary,
    ///                             _Strength by his distance, 50 m to 5 m) and the chase; `summon off` sends him away
    ///   quit                      closes the game when the script is done
    /// Each shot: &lt;name&gt;.png (Size x Size, vertical FOV Fov, the main camera's settings) and &lt;name&gt;.txt (pose,
    /// scene, time, frame timings). run.txt logs the whole run.
    /// The game's types are reached by reflection: in the Quest project the game's assembly is not referenced by ours.
    /// </summary>
    public static class PeakViews
    {
        public const int Size = 1024;
        public const float Fov = 90f;

        private static float? heldTime;
        private static bool? shotOcclusion;
        private static Matrix4x4 lastShotView;
        private static Vector3 lastShotPosition;
        private static bool haveShot;
        private static readonly Dictionary<string, (Vector3 position, Quaternion rotation)> shotPoses =
            new Dictionary<string, (Vector3, Quaternion)>();
        private static StringBuilder runLog;
        private static Action<string> log;

        public static IEnumerator Run(IList<string> script, string outDir, Action<string> logger)
        {
            log = logger;
            runLog = new StringBuilder();
            // A new run starts empty: a previous run's run.txt ends with "done"
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, true);
            Directory.CreateDirectory(outDir);
            var holder = new GameObject("PeakViews Holder") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(holder);
            holder.AddComponent<TimeHolder>();
            var quit = false;
            foreach (var raw in script)
            {
                var line = raw.Split('#')[0].Trim();
                if (line.Length == 0)
                    continue;
                var args = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                Note($"> {line}");
                // Shots hold the render scale at 1 (see Shot); everything else sees the game's own
                if (args[0] != "pose" && args[0] != "around" && args[0] != "wait" && args[0] != "probe" && args[0] != "occlusion")
                    ReleaseRenderScale();
                IEnumerator step = null;
                try
                {
                    switch (args[0])
                    {
                        case "solo": step = Solo(); break;
                        case "host": step = Host(); break;
                        case "level": step = Level(int.Parse(args[1])); break;
                        case "segment": step = Segment(args[1]); break;
                        case "time":
                            heldTime = F(args[1]);
                            SetTime(heldTime.Value);
                            break;
                        case "call": CallStatic(args[1], args.Skip(2).ToArray()); break;
                        case "wait": step = Wait(F(args[1])); break;
                        case "around":
                            step = Around(outDir, args[1], args.Length > 2 ? int.Parse(args[2]) : 8, args.Length > 3 ? F(args[3]) : 0f);
                            break;
                        case "pose":
                            step = Shot(outDir, args[1], new Vector3(F(args[2]), F(args[3]), F(args[4])), F(args[5]), F(args[6]));
                            break;
                        case "set": SetStatic(args[1], args[2]); break;
                        case "occlusion": shotOcclusion = args[1] == "main" ? (bool?)null : args[1] == "on"; break;
                        case "render": RenderRecipe(outDir, args[1]); break;
                        case "probe": Probe(outDir, args[1], args.Length > 2 ? int.Parse(args[2]) : 20); break;
                        case "scene": step = Scene(outDir, args[1]); break;
                        case "scan":
                            Scan(outDir, args[1], new Vector3(F(args[2]), 0f, F(args[3])), new Vector2(F(args[4]), F(args[5])),
                                F(args[6]), F(args[7]), F(args[8]));
                            break;
                        case "cpu": step = Cpu(outDir, args[1], args.Length > 2 ? F(args[2]) : 4f, args.Length > 3 && args[3] == "all"); break;
                        case "bodies": step = Bodies(outDir, args[1], args.Length > 2 ? F(args[2]) : 3f); break;
                        case "colliders": SetColliders(args[1], args[2] == "on"); break;
                        case "transforms": step = Transforms(outDir, args[1], args.Length > 2 ? int.Parse(args[2]) : 30); break;
                        case "detach": Detach(args[1], args.Length > 2 ? int.Parse(args[2]) : 1000); break;
                        case "wiggle":
                            Wiggle.Set(holder, args[1], args.Length > 2 ? F(args[2]) : 0.0005f, args.Length > 3 ? int.Parse(args[3]) : 1000);
                            break;
                        case "component":
                            SetComponents(args[1], args[2] == "on");
                            break;
                        case "churn":
                            Churn.Set(holder, args[1], args.Length > 2 ? int.Parse(args[2]) : 200, args.Length > 3 && args[3] == "clone");
                            break;
                        case "warp":
                            Warp(new Vector3(F(args[1]), F(args[2]), F(args[3])));
                            step = Wait(3f);
                            break;
                        case "warpto":
                            step = WarpTo(outDir, args[1], args[2], args.Length > 3 ? int.Parse(args[3]) : 0, args.Length > 4 ? F(args[4]) : 3f);
                            break;
                        case "bench":
                            step = Bench(outDir, args[1], args.Length > 2 ? F(args[2]) : 10f,
                                args.Length > 3 && args[3].StartsWith("@") ? args[3].Substring(1) : null);
                            break;
                        case "summon":
                            step = Summon(args[1], args.Length > 2 ? F(args[2]) : 12f);
                            break;
                        case "route":
                            step = Route(outDir, args[1], args.Length > 2 ? int.Parse(args[2]) : 5, args.Length > 3 ? F(args[3]) : 8f);
                            break;
                        case "quit": quit = true; break;
                        default: Note($"unknown command '{args[0]}'"); break;
                    }
                }
                catch (Exception e)
                {
                    Note($"failed: {e.GetType().Name}: {e.Message}");
                }
                if (step != null)
                    yield return Guarded(step);
                File.WriteAllText(Path.Combine(outDir, "run.txt"), runLog.ToString());
            }
            heldTime = null;
            ReleaseRenderScale();
            UnityEngine.Object.Destroy(holder);
            Note("done");
            File.WriteAllText(Path.Combine(outDir, "run.txt"), runLog.ToString());
            if (quit)
                Application.Quit();
        }

        private static void Note(string message)
        {
            var text = $"{Time.realtimeSinceStartup,8:F1} {message}";
            runLog.AppendLine(text);
            log?.Invoke(message);
        }

        private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        /// <summary>Runs a step; an exception inside it ends that step only</summary>
        private static IEnumerator Guarded(IEnumerator step)
        {
            while (true)
            {
                object current;
                try
                {
                    if (!step.MoveNext())
                        yield break;
                    current = step.Current;
                }
                catch (Exception e)
                {
                    Note($"failed: {e.GetType().Name}: {e.Message}");
                    yield break;
                }
                yield return current is IEnumerator nested ? Guarded(nested) : current;
            }
        }

        private static IEnumerator Wait(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
        }

        // --- the game, by reflection ---

        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        private static readonly Dictionary<string, Type> types = new Dictionary<string, Type>();

        private static Type GameType(string name)
        {
            if (types.TryGetValue(name, out var cached))
                return cached;
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).FirstOrDefault(t => t != null)
                       ?? throw new InvalidOperationException($"no type {name}");
            types[name] = type;
            return type;
        }

        private static object Static(string type, string member)
        {
            var t = GameType(type);
            var field = t.GetField(member, All);
            if (field != null)
                return field.GetValue(null);
            var property = t.GetProperty(member, All) ?? throw new InvalidOperationException($"no {type}.{member}");
            return property.GetValue(null);
        }

        private static object Member(object target, string member)
        {
            var t = target.GetType();
            var field = t.GetField(member, All);
            if (field != null)
                return field.GetValue(target);
            var property = t.GetProperty(member, All) ?? throw new InvalidOperationException($"no {t.Name}.{member}");
            return property.GetValue(target);
        }

        private static object CallMethod(Type type, object target, string name, params object[] args)
        {
            var method = type.GetMethods(All).FirstOrDefault(m => m.Name == name && m.GetParameters().Length == args.Length)
                         ?? throw new InvalidOperationException($"no {type.Name}.{name}/{args.Length}");
            var parameters = method.GetParameters();
            var converted = args.Select((a, i) => Convert(a, parameters[i].ParameterType)).ToArray();
            return method.Invoke(target, converted);
        }

        private static object Convert(object value, Type to)
        {
            if (value == null || to.IsInstanceOfType(value))
                return value;
            var s = value.ToString();
            if (to.IsEnum)
                return Enum.Parse(to, s, true);
            if (to == typeof(int)) return int.Parse(s, CultureInfo.InvariantCulture);
            if (to == typeof(float)) return F(s);
            if (to == typeof(bool)) return bool.Parse(s);
            if (to == typeof(byte)) return byte.Parse(s, CultureInfo.InvariantCulture);
            return s;
        }

        private static void CallStatic(string what, string[] args)
        {
            var dot = what.LastIndexOf('.');
            CallMethod(GameType(what.Substring(0, dot)), null, what.Substring(dot + 1), args.Cast<object>().ToArray());
        }

        private static UnityEngine.Object FindLive(string type)
        {
            var t = GameType(type);
            return UnityEngine.Object.FindObjectsByType(t, FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault()
                   ?? UnityEngine.Object.FindObjectsByType(t, FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
        }

        private static UnityEngine.Object FindActive(string type) =>
            UnityEngine.Object.FindObjectsByType(GameType(type), FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault();

        private static Component LocalCharacter()
        {
            var c = Static("Character", "localCharacter") as Component;
            return c != null ? c : null;
        }

        private static bool SceneLoaded(Func<string, bool> name)
        {
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && name(scene.name))
                    return true;
            }
            return false;
        }

        private static IEnumerator Until(Func<bool> condition, float timeout, string what)
        {
            var start = Time.realtimeSinceStartup;
            while (!condition())
            {
                if (Time.realtimeSinceStartup - start > timeout)
                    throw new TimeoutException($"{what} after {timeout:F0} s");
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        private static IEnumerator Solo()
        {
            // The script may start with the game: wait for the main menu (title and loading screens come first)
            UnityEngine.Object menu = null;
            yield return Until(() => (menu = FindActive("MainMenu")) != null, 600f, "the main menu");
            yield return Wait(5f);
            CallMethod(menu.GetType(), menu, "PlaySoloClicked");
            yield return Until(() => SceneLoaded(n => n == "Airport") && LocalCharacter() != null, 180f, "the Airport");
            yield return Wait(5f);
            Note("in the Airport");
        }

        /// <summary>The main menu's online play as the host (roadmap B2/B3): Photon logged in with the Steam ticket,
        /// then MainMenuMainPage.CheckRegion -> NetCode.Matchmaking.CreateLobby (a Steam lobby), HostState, the
        /// Airport in a Photon room. Past the menu's checks: multiplayer allowed, and the modded-game question</summary>
        private static IEnumerator Host()
        {
            UnityEngine.Object page = null;
            yield return Until(() => (page = FindActive("MainMenuMainPage")) != null, 600f, "the main menu");
            yield return Until(() => (bool)Static("Photon.Pun.PhotonNetwork", "IsConnectedAndReady"), 60f, "Photon's master server");
            Note($"Photon: {Safe(() => Static("Photon.Pun.PhotonNetwork", "NetworkClientState"))}, region {Safe(() => Static("Photon.Pun.PhotonNetwork", "CloudRegion"))}, " +
                 $"auth {Safe(() => { var a = Static("Photon.Pun.PhotonNetwork", "AuthValues"); return a?.GetType().GetProperty("AuthType")?.GetValue(a); })}");
            yield return Wait(3f);
            SetStatic("Peak.Network.NetworkingUtilities.EnteringRoom", "True");
            CallMethod(page.GetType(), page, "CheckRegion");
            yield return Until(() => SceneLoaded(n => n == "Airport") && (bool)Static("Photon.Pun.PhotonNetwork", "InRoom") && LocalCharacter() != null,
                180f, "the Airport in a Photon room");
            yield return Wait(5f);
            Note($"hosting: room {Safe(() => Static("Photon.Pun.PhotonNetwork", "CurrentRoom"))}, region {Safe(() => Static("Photon.Pun.PhotonNetwork", "CloudRegion"))}, " +
                 $"master {Safe(() => Static("Photon.Pun.PhotonNetwork", "IsMasterClient"))}, offline {Safe(() => Static("Photon.Pun.PhotonNetwork", "OfflineMode"))}");
        }

        private static IEnumerator Level(int number)
        {
            if (!SceneLoaded(n => n == "Airport"))
                throw new InvalidOperationException("'level' starts from the Airport");
            CallStatic("MapDebugUI.SetMapNumber", new[] { number.ToString(CultureInfo.InvariantCulture) });
            var kiosk = FindLive("AirportCheckInKiosk") ?? throw new InvalidOperationException("no AirportCheckInKiosk");
            CallMethod(kiosk.GetType(), kiosk, "StartGame", 0);
            yield return Until(() => SceneLoaded(n => n.StartsWith("Level_") || n.StartsWith("WilIsland")), 300f, "the level scene");
            yield return Until(() => LocalCharacter() != null && (bool)Static("MapHandler", "ExistsAndInitialized"), 300f, "the level's start");
            yield return Wait(8f);
            Note($"level scene loaded: {string.Join(", ", Enumerable.Range(0, SceneManager.sceneCount).Select(i => SceneManager.GetSceneAt(i).name))}");
        }

        /// <summary>A dead or passed out local character back on its feet where it died (the game's console command
        /// Character.Revive): a fall on a route or the Scoutmaster's throw would end the script's later segments</summary>
        private static IEnumerator Alive()
        {
            var character = LocalCharacter();
            if (character == null)
                yield break;
            Unhurt(character);
            var data = Member(character, "data");
            if (!(bool)Member(data, "dead") && !(bool)Member(data, "fullyPassedOut"))
                yield break;
            Note("the local character is dead or passed out: Character.Revive");
            CallStatic("Character.Revive", new string[0]);
            yield return Wait(2f);
            Unhurt(character);
        }

        /// <summary>A test's character takes no statuses (the game's LockStatuses) and has none: on the routes it
        /// falls, freezes and starves, then passes out and dies in the middle of a later segment (14.11: three
        /// segments of sixteen levels without data)</summary>
        private static void Unhurt(object character)
        {
            try
            {
                var locked = character.GetType().GetProperty("statusesLocked", All);
                if (!(bool)locked.GetValue(character))
                {
                    locked.SetValue(character, true);
                    Note("the local character's statuses locked");
                }
                var afflictions = Member(Member(character, "refs"), "afflictions");
                // unlocked for the call: with the lock on the statuses cannot be changed either way
                locked.SetValue(character, false);
                CallMethod(afflictions.GetType(), afflictions, "ClearAllStatus", false, false);
                locked.SetValue(character, true);
            }
            catch (Exception e) { Note($"unhurt: {(e.InnerException ?? e).Message}"); }
        }

        private static IEnumerator Segment(string name)
        {
            yield return Alive();
            CallStatic("MapHandler.JumpToSegment", new[] { name });
            yield return Wait(10f);
            var character = LocalCharacter();
            Note($"segment {name}: now {Safe(() => Static("MapHandler", "CurrentSegmentNumber"))}, " +
                 $"master client {Safe(() => Static("Photon.Pun.PhotonNetwork", "IsMasterClient"))}, " +
                 $"offline {Safe(() => Static("Photon.Pun.PhotonNetwork", "OfflineMode"))}, " +
                 $"character at {(character != null ? ((Vector3)Member(character, "Center")).ToString("F1") : "-")}");
        }

        private static object Safe(Func<object> get)
        {
            try { return get(); }
            catch (Exception e) { return $"? ({(e.InnerException ?? e).Message})"; }
        }

        private static void SetTime(float hours)
        {
            var manager = Static("DayNightManager", "instance");
            if (manager is UnityEngine.Object o && o != null)
                manager.GetType().GetField("timeOfDay", All)?.SetValue(manager, hours);
        }

        /// <summary>Holds the time of day ('time') against the game's clock, every frame before rendering</summary>
        private class TimeHolder : MonoBehaviour
        {
            private void LateUpdate()
            {
                if (heldTime.HasValue)
                    SetTime(heldTime.Value);
            }
        }

        /// <summary>
        /// wiggle &lt;text|*&gt; [metres] [max]: up to max mesh renderers whose path holds the text (* any) moved by
        /// +-metres every frame, too little to see; "wiggle -" puts them back. Every frame the GPU Resident Drawer then
        /// uploads their new transforms, as it does for the scout's hat and face when the player's head moves: the
        /// Airport's flicker needs that, a still or a moving view alone shows none (05.11)
        /// </summary>
        private class Wiggle : MonoBehaviour
        {
            private readonly List<(Transform transform, Vector3 position)> moved = new();
            private float metres;

            public static void Set(GameObject holder, string text, float metres, int max)
            {
                var wiggle = holder.GetComponent<Wiggle>();
                if (wiggle == null)
                    wiggle = holder.AddComponent<Wiggle>();
                wiggle.Restore();
                if (text == "-")
                {
                    Note("wiggle off");
                    return;
                }
                wiggle.metres = metres;
                foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.InstanceID))
                {
                    if (wiggle.moved.Count >= max)
                        break;
                    if (!r.enabled || r.gameObject.isStatic || wiggle.moved.Any(m => m.transform == r.transform))
                        continue;
                    if (text != "*" && Path(r.transform).IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    wiggle.moved.Add((r.transform, r.transform.localPosition));
                }
                Note(FormattableString.Invariant($"wiggle {wiggle.moved.Count} renderers '{text}' by {metres * 1000:F2} mm"));
            }

            private static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

            private void Restore()
            {
                foreach (var (t, position) in moved)
                    if (t != null)
                        t.localPosition = position;
                moved.Clear();
            }

            private void LateUpdate()
            {
                var offset = new Vector3(Time.frameCount % 2 == 0 ? metres : -metres, 0f, 0f);
                foreach (var (t, position) in moved)
                    if (t != null)
                        t.localPosition = position + offset;
            }

            private void OnDestroy() => Restore();
        }

        /// <summary>
        /// churn &lt;text|*&gt; [max] [toggle|clone]: the set of renderers the GPU Resident Drawer holds changes every
        /// frame. toggle: up to max enabled mesh renderers (path holds the text, * any) behind the last shot's camera
        /// (so the pinned view itself does not change) are disabled on even frames and enabled on odd ones, half of
        /// them the other way round. clone: a copy of each is instantiated on one frame and destroyed on the next
        /// (instances added and removed, the drawer's buffers growing and their slots reused). "churn -" restores.
        /// What a real play has and the still, alternating, wiggled and sweeping views lacked (05.11-06.11): tracked
        /// hands and controllers coming and going, held items, the booth's cards
        /// </summary>
        private class Churn : MonoBehaviour
        {
            private readonly List<MeshRenderer> picked = new();
            private readonly List<GameObject> clones = new();
            private bool clone;

            public static void Set(GameObject holder, string text, int max, bool clone)
            {
                var churn = holder.GetComponent<Churn>();
                if (churn == null)
                    churn = holder.AddComponent<Churn>();
                churn.Restore();
                if (text == "-")
                {
                    Note("churn off");
                    return;
                }
                churn.clone = clone;
                var forward = lastShotView.inverse.MultiplyVector(Vector3.back);
                foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.InstanceID))
                {
                    if (churn.picked.Count >= max)
                        break;
                    if (!r.enabled || !r.gameObject.activeInHierarchy || r.GetComponent<MeshFilter>() == null)
                        continue;
                    if (text != "*" && Path(r.transform).IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    // behind the camera of the last shot, with a margin of the renderer's own size
                    var b = r.bounds;
                    if (Vector3.Dot(forward, b.center - lastShotPosition) > -b.extents.magnitude - 0.5f)
                        continue;
                    churn.picked.Add(r);
                }
                Note($"churn {churn.picked.Count} renderers '{text}' ({(clone ? "clone" : "toggle")})");
            }

            private static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

            private void Restore()
            {
                foreach (var r in picked)
                    if (r != null)
                        r.enabled = true;
                picked.Clear();
                foreach (var c in clones)
                    if (c != null)
                        Destroy(c);
                clones.Clear();
            }

            private void LateUpdate()
            {
                var even = Time.frameCount % 2 == 0;
                if (!clone)
                {
                    for (var i = 0; i < picked.Count; i++)
                        if (picked[i] != null)
                            picked[i].enabled = (i % 2 == 0) == even;
                    return;
                }
                foreach (var c in clones)
                    if (c != null)
                        Destroy(c);
                clones.Clear();
                if (!even)
                    return;
                foreach (var r in picked)
                {
                    if (r == null)
                        continue;
                    // the renderer alone: a bare object with the same mesh and materials at the same place
                    var copy = new GameObject("PeakViews churn");
                    copy.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                    copy.transform.localScale = r.transform.lossyScale;
                    copy.layer = r.gameObject.layer;
                    copy.AddComponent<MeshFilter>().sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
                    copy.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
                    clones.Add(copy);
                }
            }

            private void OnDestroy() => Restore();
        }

        private static void SetComponents(string typeName, bool on)
        {
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return Type.EmptyTypes; } })
                .FirstOrDefault(t => (t.Name == typeName || t.FullName == typeName) && typeof(Behaviour).IsAssignableFrom(t));
            if (type == null)
            {
                Note($"component: no Behaviour type '{typeName}'");
                return;
            }
            var n = 0;
            foreach (var o in Resources.FindObjectsOfTypeAll(type))
                if (o is Behaviour b && b.gameObject.scene.IsValid() | b.gameObject.hideFlags != HideFlags.None)
                {
                    b.enabled = on;
                    n++;
                }
            Note($"component {type.FullName}: {n} {(on ? "enabled" : "disabled")}");
        }

        private static void SetStatic(string what, string value)
        {
            var dot = what.LastIndexOf('.');
            var type = GameType(what.Substring(0, dot));
            var name = what.Substring(dot + 1);
            var field = type.GetField(name, All);
            if (field != null)
                field.SetValue(null, Convert(value, field.FieldType));
            else
            {
                var property = type.GetProperty(name, All) ?? throw new InvalidOperationException($"no {what}");
                property.SetValue(null, Convert(value, property.PropertyType));
            }
            Note($"{what} = {Safe(() => Static(what.Substring(0, dot), name))}");
        }

        /// <summary>Renderers of one shader (name contains the text) in the last shot's frustum, nearest first, with
        /// everything that can keep one from drawing</summary>
        private static void Probe(string outDir, string shader, int count)
        {
            if (!haveShot)
                throw new InvalidOperationException("'probe' needs a shot first");
            var camera = MainCamera();
            var planes = GeometryUtility.CalculateFrustumPlanes(
                Matrix4x4.Perspective(Fov, 1f, 0.05f, CensusFar) * lastShotView);
            var probeCamera = new GameObject("PeakViews Probe").AddComponent<Camera>();
            probeCamera.enabled = false;
            probeCamera.fieldOfView = Fov;
            probeCamera.aspect = 1f;
            probeCamera.transform.SetPositionAndRotation(lastShotPosition, Quaternion.LookRotation(
                lastShotView.inverse.MultiplyVector(Vector3.back), lastShotView.inverse.MultiplyVector(Vector3.up)));
            var lodHidden = LodHidden(probeCamera, out _, out _);
            UnityEngine.Object.Destroy(probeCamera.gameObject);
            var found = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                .Where(r => r.sharedMaterials.Any(m => m != null && m.shader != null && m.shader.name.Contains(shader))
                            && GeometryUtility.TestPlanesAABB(planes, r.bounds))
                .OrderBy(r => Vector3.Distance(r.bounds.ClosestPoint(lastShotPosition), lastShotPosition))
                .Take(count).ToList();
            var text = new StringBuilder();
            text.AppendLine($"# '{shader}' near the last shot ({lastShotPosition}); main camera occlusion {camera?.useOcclusionCulling}, " +
                            $"layer cull {LayerCull(camera)}");
            foreach (var r in found)
            {
                var t = r.transform;
                var path = t.name;
                for (var p = t.parent; p != null && path.Length < 120; p = p.parent)
                    path = p.name + "/" + path;
                var mesh = r is SkinnedMeshRenderer skinned ? skinned.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                var group = r.GetComponentInParent<LODGroup>();
                text.AppendLine(path);
                text.AppendLine("    " + string.Join(" ",
                    I($"{r.GetType().Name} enabled {r.enabled} active {r.gameObject.activeInHierarchy} visible {r.isVisible}"),
                    I($"forceOff {r.forceRenderingOff} layer {LayerMask.LayerToName(r.gameObject.layer)}({r.gameObject.layer})"),
                    I($"shadows {r.shadowCastingMode} renderingLayers {r.renderingLayerMask:X} lodHidden {lodHidden.Contains(r)}"),
                    I($"lodGroup {(group != null ? group.name + (group.enabled ? "" : " (off)") : "-")}"),
                    I($"distance {Vector3.Distance(r.bounds.ClosestPoint(lastShotPosition), lastShotPosition):F1}"),
                    I($"bounds {r.bounds.center:F1} {r.bounds.extents:F1}"),
                    mesh != null ? I($"mesh {mesh.name} v{mesh.vertexCount} sub{mesh.subMeshCount} readable {mesh.isReadable}") : "mesh none",
                    "materials " + string.Join(", ", r.sharedMaterials.Select(m => m == null ? "null" : I($"{m.name} [{m.shader?.name} q{m.renderQueue}]")))));
            }
            File.WriteAllText(Path.Combine(outDir, "probe-" + string.Concat(shader.Select(c => char.IsLetterOrDigit(c) ? c : '_')) + ".txt"), text.ToString());
            Note($"probe {shader}: {found.Count} renderers");
        }

        /// <summary>
        /// Everything the frame draws at the last shot's pose, not only scene renderers in the census' sense: the
        /// cameras that really render (over 10 frames), the render counters, the sky and fog, the lights, scripted
        /// drawing (SimpleDrawMesh's DrawMeshInstanced pools, GrassRenderer, Terrain), and every renderer some camera
        /// drew last frame (isVisible, which includes shadow casters), by its share of the shot's view.
        /// -> scene-&lt;name&gt;.txt
        /// </summary>
        private static IEnumerator Scene(string outDir, string name)
        {
            var rendered = new Dictionary<Camera, int>();
            void Count(ScriptableRenderContext _, Camera c) => rendered[c] = rendered.TryGetValue(c, out var n) ? n + 1 : 1;
            var counterNames = new[] { "Draw Calls Count", "Batches Count", "SetPass Calls Count", "Triangles Count", "Vertices Count", "Shadow Casters Count" };
            var recorders = counterNames.Select(n => Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, n)).ToArray();
            RenderPipelineManager.beginCameraRendering += Count;
            for (var i = 0; i < 10; i++)
                yield return null;
            RenderPipelineManager.beginCameraRendering -= Count;
            var text = new StringBuilder();
            text.AppendLine("# render counters (last frame): " + string.Join(", ", counterNames.Select((n, i) => $"{n} {recorders[i].LastValue}")));
            foreach (var r in recorders)
                r.Dispose();

            var eye = haveShot ? lastShotPosition : MainCamera()?.transform.position ?? Vector3.zero;
            var view = haveShot ? lastShotView : MainCamera()?.worldToCameraMatrix ?? Matrix4x4.identity;
            var forward = view.inverse.MultiplyVector(Vector3.back).normalized;
            text.AppendLine(I($"# at {eye:F1} looking {forward:F2}"));
            text.AppendLine("# cameras that rendered in 10 frames: frames, name, enabled, target, far, depth, mask, layer cull, renderer");
            foreach (var (c, n) in rendered.OrderByDescending(p => p.Value))
            {
                var data = c.GetComponent<UniversalAdditionalCameraData>();
                text.AppendLine(I($"{n}\t{c.name}\t{c.enabled}\t{(c.targetTexture != null ? $"{c.targetTexture.name} {c.targetTexture.width}x{c.targetTexture.height}" : "screen")}\t") +
                                I($"far {c.farClipPlane:F0}\tdepth {c.depth}\tmask {c.cullingMask:X8}\t{LayerCull(c)}\t") +
                                $"{data?.renderType} post {data?.renderPostProcessing} shadows {data?.renderShadows} stack {data?.cameraStack?.Count ?? 0}");
            }

            var sky = RenderSettings.skybox;
            text.AppendLine($"# sky {(sky != null ? $"{sky.name} [{sky.shader?.name}]" : "none")}, fog {RenderSettings.fog} {RenderSettings.fogMode} " +
                            I($"density {RenderSettings.fogDensity} {RenderSettings.fogStartDistance:F0}-{RenderSettings.fogEndDistance:F0} m, sun {(RenderSettings.sun != null ? RenderSettings.sun.name : "-")}"));

            var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.enabled && l.gameObject.activeInHierarchy)
                .OrderBy(l => l.type == LightType.Directional ? 0 : Vector3.Distance(l.transform.position, eye)).ToList();
            text.AppendLine($"# lights on: {lights.Count} ({string.Join(", ", lights.GroupBy(l => l.type).Select(g => $"{g.Count()} {g.Key}"))}); nearest 30:");
            foreach (var l in lights.Take(30))
                text.AppendLine(I($"  {l.type}\t{l.name}\t{Vector3.Distance(l.transform.position, eye):F0} m\trange {l.range:F0}\tintensity {l.intensity:F1}\tshadows {l.shadows}\tmode {l.bakingOutput.lightmapBakeType} {l.renderMode}"));

            text.AppendLine($"# terrains: {Terrain.activeTerrains.Length}");
            foreach (var t in Terrain.activeTerrains)
                text.AppendLine(I($"  {t.name}\t{t.terrainData?.size:F0}\tpixelError {t.heightmapPixelError}\tbasemap {t.basemapDistance:F0}\tdraw {t.drawHeightmap} trees {t.drawTreesAndFoliage}\tmaterial {t.materialTemplate?.shader?.name}"));
            foreach (var typeName in new[] { "SimpleDrawMesh", "GrassRenderer" })
            {
                var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(typeName)).FirstOrDefault(t => t != null);
                if (type == null)
                {
                    text.AppendLine($"# {typeName}: no such type");
                    continue;
                }
                var found = UnityEngine.Object.FindObjectsByType(type, FindObjectsSortMode.None).Cast<Behaviour>().Where(b => b.isActiveAndEnabled).ToList();
                text.AppendLine($"# {typeName} active: {found.Count}");
                foreach (var b in found.OrderBy(b => Vector3.Distance(b.transform.position, eye)).Take(20))
                {
                    var line = I($"  {b.name}\t{Vector3.Distance(b.transform.position, eye):F0} m");
                    if (Member(b, typeName == "SimpleDrawMesh" ? "drawPools" : "m_grassRenderMaterial") is Array pools)
                    {
                        line += I($"\tcull {Member(b, "cullDistance")}");
                        foreach (var pool in pools)
                        {
                            var mesh = Member(pool, "mesh") as Mesh;
                            var material = Member(pool, "material") as Material;
                            var count = (Member(pool, "matricies") as Array)?.Length ?? 0;
                            line += I($" | {count} x {mesh?.name} ({(mesh != null ? mesh.GetIndexCount(0) / 3 : 0)} tris) [{material?.shader?.name}]");
                        }
                    }
                    text.AppendLine(line);
                }
            }

            // Every renderer drawn last frame, by its share of the shot's view (bounding sphere against the 90° view)
            var halfFov = Fov * 0.5f * Mathf.Deg2Rad;
            var rows = new List<(float share, string line, long tris)>();
            long allTris = 0;
            var allVisible = 0;
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || !r.isVisible || r.forceRenderingOff)
                    continue;
                allVisible++;
                var mesh = SharedMesh(r);
                long tris = mesh != null ? TriangleCount(r) : 0;
                allTris += tris;
                var b = r.bounds;
                var radius = b.extents.magnitude;
                var toCentre = b.center - eye;
                var distance = toCentre.magnitude;
                float share;
                if (distance <= radius)
                    share = 1f;
                else
                {
                    var angular = Mathf.Asin(Mathf.Clamp01(radius / distance));
                    var off = Mathf.Acos(Mathf.Clamp(Vector3.Dot(toCentre / distance, forward), -1f, 1f));
                    share = off - angular > halfFov * 1.42f ? 0f : Mathf.Min(1f, angular * angular / (halfFov * halfFov));
                }
                var path = r.name;
                for (var p = r.transform.parent; p != null && path.Length < 90; p = p.parent)
                    path = p.name + "/" + path;
                var extra = r is ParticleSystemRenderer psr && r.TryGetComponent<ParticleSystem>(out var ps)
                    ? I($"\tparticles {ps.particleCount}/{ps.main.maxParticles} {psr.renderMode} size {ps.main.startSize.constantMax:F1}")
                    : "";
                rows.Add((share, I($"{share:F3}\t{Vector3.Distance(b.ClosestPoint(eye), eye):F0} m\tr {radius:F0}\t{tris / 1000.0:F1}k\t{r.GetType().Name}\t") +
                                 $"{LayerMask.LayerToName(r.gameObject.layer)}\t{string.Join(", ", r.sharedMaterials.Select(m => m == null ? "null" : I($"{m.name} [{m.shader?.name} q{m.renderQueue}]")))}\t{path}{extra}", tris));
            }
            text.AppendLine(I($"# renderers drawn last frame (isVisible): {allVisible}, {allTris / 1000}k triangles; by share of the view (top 120): share, distance, radius, tris, type, layer, materials, path"));
            foreach (var row in rows.OrderByDescending(r => r.share).ThenByDescending(r => r.tris).Take(120))
                text.AppendLine(row.line);
            text.AppendLine("# the most triangles (top 30)");
            foreach (var row in rows.OrderByDescending(r => r.tris).Take(30))
                text.AppendLine(row.line);
            File.WriteAllText(Path.Combine(outDir, "scene-" + name + ".txt"), text.ToString());
            Note($"scene {name}: {rendered.Count} cameras, {lights.Count} lights, {allVisible} renderers drawn");
        }

        /// <summary>
        /// The main thread's time by profiler marker over some seconds: every marker Unity offers that measures time,
        /// recorded on the main thread (nested markers overlap: PlayerLoop holds everything). Development builds only.
        /// -> cpu-&lt;name&gt;.txt, the top 120 by mean ms a frame
        /// </summary>
        private static IEnumerator Cpu(string outDir, string name, float seconds, bool allThreads = false)
        {
            var handles = new List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
            Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(handles);
            var recorders = new List<(string name, string category, Unity.Profiling.ProfilerRecorder recorder)>();
            foreach (var h in handles)
            {
                var d = Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(h);
                if (d.UnitType != Unity.Profiling.ProfilerMarkerDataUnit.TimeNanoseconds)
                    continue;
                // all threads: a marker's time summed over the render thread, the job workers and the main thread
                var options = Unity.Profiling.ProfilerRecorderOptions.Default | Unity.Profiling.ProfilerRecorderOptions.StartImmediately;
                if (!allThreads)
                    options |= Unity.Profiling.ProfilerRecorderOptions.CollectOnlyOnCurrentThread;
                recorders.Add((d.Name, d.Category.Name, new Unity.Profiling.ProfilerRecorder(h, 1, options)));
            }
            yield return null;
            var sums = new double[recorders.Count];
            var calls = new long[recorders.Count];
            var frames = 0;
            // every frame's value of every marker, for the slow frames below (float ms: ~3000 markers x a few hundred frames)
            var perFrame = new List<float[]>();
            var end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                frames++;
                var row = new float[recorders.Count + 1];
                row[recorders.Count] = Time.unscaledDeltaTime * 1000f;
                for (var i = 0; i < recorders.Count; i++)
                {
                    var r = recorders[i].recorder;
                    if (r.Count == 0)
                        continue;
                    sums[i] += r.LastValue;
                    calls[i] += r.GetSample(0).Count;
                    row[i] = r.LastValue / 1e6f;
                }
                perFrame.Add(row);
            }
            var text = new StringBuilder();
            text.AppendLine(I($"# {(allThreads ? "all threads" : "main thread")} over {frames} frames ({seconds:F0} s), {recorders.Count} time markers: mean ms a frame, calls a frame, category, marker"));
            foreach (var i in Enumerable.Range(0, recorders.Count).OrderByDescending(i => sums[i]).Take(120))
                text.AppendLine(I($"{sums[i] / frames / 1e6:F3}\t{(double)calls[i] / frames:F1}\t{recorders[i].category}\t{recorders[i].name}"));
            // The slow frames: those whose main thread work ("CPU Main Thread Frame Time": without the waits for the
            // render thread and the XR frame) is above 1.5 times the median. Which markers are longer in them, by
            // how much on average: what a hitch every few frames is made of (the mean above hides it)
            // (FrameTimingManager's counters, "CPU Main Thread Frame Time" too, tell of a frame several frames back:
            // sp90's slow frames by it had no longer marker at all. The work is taken from the markers of the frame
            // itself: the player loop without its wait for the XR frame and the render thread)
            var loop = recorders.FindIndex(r => r.name == "PlayerLoop");
            var wait = recorders.FindIndex(r => r.name == "FrameEvents.XRBeginFrame");
            if (loop >= 0 && !allThreads && perFrame.Count >= 20)
            {
                var work = recorders.Count + 1;
                for (var f = 0; f < perFrame.Count; f++)
                {
                    var row = perFrame[f];
                    Array.Resize(ref row, recorders.Count + 2);
                    row[work] = row[loop] - (wait >= 0 ? row[wait] : 0f);
                    perFrame[f] = row;
                }
                // every frame's top markers, for a look offline (lags, periods): cpu-<name>.frames.tsv
                var top = Enumerable.Range(0, recorders.Count).OrderByDescending(i => sums[i]).Take(160).ToArray();
                var table = new StringBuilder();
                table.AppendLine("delta_ms\twork_ms\t" + string.Join("\t", top.Select(i => recorders[i].name)));
                foreach (var f in perFrame)
                    table.AppendLine(I($"{f[recorders.Count]:F2}\t{f[work]:F2}\t") +
                                     string.Join("\t", top.Select(i => f[i].ToString("F2", CultureInfo.InvariantCulture))));
                File.WriteAllText(Path.Combine(outDir, "cpu-" + name + ".frames.tsv"), table.ToString());
                var times = perFrame.Select(f => f[work]).OrderBy(v => v).ToArray();
                var median = times[times.Length / 2];
                var slow = perFrame.Where(f => f[work] > median * 1.5f).ToList();
                var normal = perFrame.Where(f => f[work] <= median * 1.5f).ToList();
                text.AppendLine();
                text.AppendLine(I($"# main thread work a frame: median {median:F2} ms, p95 {times[(int)(times.Length * 0.95f)]:F2}, max {times[times.Length - 1]:F2}; {slow.Count} slow frames of {perFrame.Count} (above {median * 1.5f:F2} ms)"));
                text.AppendLine("# the frames in order, ms: " + string.Join(" ", perFrame.Select(f => f[work].ToString("F0", CultureInfo.InvariantCulture))));
                if (slow.Count > 0 && normal.Count > 0)
                {
                    text.AppendLine("# markers longer in the slow frames: ms more than in the others, mean in slow, mean in the others, category, marker");
                    var extra = Enumerable.Range(0, recorders.Count)
                        .Select(i => (i, slow: slow.Average(f => f[i]), normal: normal.Average(f => f[i])))
                        .OrderByDescending(x => x.slow - x.normal).Take(60);
                    foreach (var x in extra)
                        text.AppendLine(I($"{x.slow - x.normal:F3}\t{x.slow:F3}\t{x.normal:F3}\t{recorders[x.i].category}\t{recorders[x.i].name}"));
                }
            }
            foreach (var r in recorders)
                r.recorder.Dispose();
            File.WriteAllText(Path.Combine(outDir, "cpu-" + name + ".txt"), text.ToString());
            Note($"cpu {name}: {frames} frames, {recorders.Count} markers");
        }

        private static readonly Dictionary<Transform, string> kinds = new Dictionary<Transform, string>();

        private static string CleanName(string n)
        {
            n = n.Replace("(Clone)", "");
            var cut = n.Length;
            while (cut > 0 && (char.IsDigit(n[cut - 1]) || " ()._-".IndexOf(n[cut - 1]) >= 0))
                cut--;
            return cut > 0 ? n.Substring(0, cut) : n;
        }

        /// <summary>An object's kind for the physics census: its name under its two parents, with the nearest game script.</summary>
        private static string Kind(Transform t)
        {
            if (kinds.TryGetValue(t, out var known))
                return known;
            var path = CleanName(t.name);
            var up = t.parent;
            for (var i = 0; i < 2 && up != null; i++, up = up.parent)
                path = CleanName(up.name) + "/" + path;
            var script = "";
            up = t;
            for (var i = 0; i < 5 && up != null && script == ""; i++, up = up.parent)
                foreach (var m in up.GetComponents<MonoBehaviour>())
                    if (m != null && !(m.GetType().Namespace ?? "").StartsWith("Unity"))
                    {
                        script = m.GetType().Name;
                        break;
                    }
            return kinds[t] = path + (script != "" ? " [" + script + "]" : "");
        }

        private static string Shape(Collider c)
        {
            if (c is MeshCollider m)
                return (m.convex ? "convex " : "mesh ") + (m.sharedMesh != null ? TriangleCount(m.sharedMesh) : 0);
            return c.GetType().Name.Replace("Collider", "").ToLowerInvariant();
        }

        private static long TriangleCount(Mesh mesh)
        {
            long indices = 0;
            for (var i = 0; i < mesh.subMeshCount; i++)
                indices += mesh.GetIndexCount(i);
            return indices / 3;
        }

        /// <summary>
        /// 'colliders &lt;text&gt; on|off': switches the colliders whose kind (as bodies-*.txt names it) holds the text;
        /// 'triggers' for every trigger, 'items' for every collider of a kinematic rigidbody. An A/B for the physics'
        /// cost with cpu; the character's own colliders (within 3 m of the camera) stay.
        /// </summary>
        private static void SetColliders(string text, bool on)
        {
            if (!switchedOff.TryGetValue(text, out var mine))
                switchedOff[text] = mine = new List<Collider>();
            if (on)
            {
                foreach (var c in mine)
                    if (c != null)
                        c.enabled = true;
                Note($"colliders {text} on: {mine.Count} back");
                mine.Clear();
                return;
            }
            var eye = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            kinds.Clear();
            foreach (var c in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!c.enabled || (c.transform.position - eye).sqrMagnitude < 9f)
                    continue;
                var match = text == "triggers" ? c.isTrigger
                    : text == "items" ? c.attachedRigidbody != null && c.attachedRigidbody.isKinematic
                    : Kind(c.transform).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!match)
                    continue;
                c.enabled = false;
                mine.Add(c);
            }
            Note($"colliders {text} off: {mine.Count} switched");
        }

        private static readonly Dictionary<string, List<Collider>> switchedOff = new Dictionary<string, List<Collider>>();

        private static readonly List<(Transform mover, Transform parent)> movers = new List<(Transform, Transform)>();
        private static readonly List<(Transform mover, Transform parent)> detached = new List<(Transform, Transform)>();

        /// <summary>
        /// Which transforms change every frame, and in how big a hierarchy ('transforms &lt;name&gt; [frames]'): a change
        /// anywhere under a root makes the engine's transform change dispatch (TransformChangeSystem: physics sync,
        /// renderer bounds...) go through that root's hierarchy, so a mover inside a level's root of tens of
        /// thousands of transforms costs far more than the same mover alone. Clears Transform.hasChanged on every
        /// transform, then each frame counts the set ones: the topmost changed of each branch is a mover, the changed
        /// ones below it are carried. By kind and root. -> transforms-&lt;name&gt;.txt
        /// </summary>
        private static IEnumerator Transforms(string outDir, string name, int frames)
        {
            var eye = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            var all = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var t in all)
                t.hasChanged = false;
            var moved = new Dictionary<Transform, int>();   // mover -> frames it changed in
            var carried = new Dictionary<Transform, int>(); // mover -> changed transforms under it, summed
            var changedAll = 0L;
            var hit = new List<Transform>();
            for (var f = 0; f < frames; f++)
            {
                yield return null;
                hit.Clear();
                foreach (var t in all)
                    if (t != null && t.hasChanged)
                        hit.Add(t);
                changedAll += hit.Count;
                foreach (var t in hit)
                {
                    var top = t;
                    while (top.parent != null && top.parent.hasChanged)
                        top = top.parent;
                    if (top == t)
                        moved[t] = moved.TryGetValue(t, out var n) ? n + 1 : 1;
                    else
                        carried[top] = carried.TryGetValue(top, out var m) ? m + 1 : 1;
                }
                foreach (var t in hit)
                    t.hasChanged = false;
            }

            kinds.Clear();
            movers.Clear();
            var roots = new Dictionary<Transform, int>();
            foreach (var t in all)
                if (t != null && t.parent == null)
                    roots[t] = t.hierarchyCount;
            var groups = new Dictionary<string, (int transforms, int frames, int carried, float nearest, int rootSize)>();
            var dirtyRoots = new Dictionary<Transform, int>();
            foreach (var m in moved)
            {
                var t = m.Key;
                if (t == null)
                    continue;
                movers.Add((t, t.parent));
                var root = t.root;
                dirtyRoots[root] = dirtyRoots.TryGetValue(root, out var d) ? d + m.Value : m.Value;
                var key = Kind(t) + "\t" + CleanName(root.name) + "\t" + root.hierarchyCount;
                var g = groups.TryGetValue(key, out var have) ? have : (0, 0, 0, float.MaxValue, root.hierarchyCount);
                groups[key] = (g.Item1 + 1, g.Item2 + m.Value, g.Item3 + (carried.TryGetValue(t, out var c) ? c : 0),
                    Mathf.Min(g.Item4, Vector3.Distance(t.position, eye)), g.Item5);
            }

            var text = new StringBuilder();
            text.AppendLine(I($"# transforms at {eye.x:F1} {eye.y:F1} {eye.z:F1} over {frames} frames: {all.Length} transforms under {roots.Count} roots; changed a frame: {moved.Values.Sum() / (float)frames:F1} movers, {changedAll / (float)frames:F1} transforms with those they carry"));
            text.AppendLine("# the biggest roots: transforms, movers in it a frame, root");
            foreach (var r in roots.OrderByDescending(r => r.Value).Take(12))
                text.AppendLine(I($"{r.Value}\t{(dirtyRoots.TryGetValue(r.Key, out var d) ? d / (float)frames : 0f):F1}\t{r.Key.name}"));
            text.AppendLine();
            text.AppendLine("# movers by kind and root: movers a frame, transforms of the kind that moved, carried a frame, nearest m, kind, root, the root's transforms");
            foreach (var g in groups.OrderByDescending(g => g.Value.frames).Take(80))
                text.AppendLine(I($"{g.Value.frames / (float)frames:F1}\t{g.Value.transforms}\t{g.Value.carried / (float)frames:F1}\t{g.Value.nearest:F0}\t{g.Key}"));
            File.WriteAllText(Path.Combine(outDir, "transforms-" + name + ".txt"), text.ToString());
            Note($"transforms {name}: {all.Length} transforms, {moved.Values.Sum() / (float)frames:F1} movers a frame in {dirtyRoots.Count} roots, the biggest of them {(dirtyRoots.Count > 0 ? dirtyRoots.Keys.Max(r => r.hierarchyCount) : 0)}");
        }

        /// <summary>
        /// 'detach &lt;text|*&gt; [min root size]': the movers of the last 'transforms' whose kind holds the text and whose
        /// root has at least that many transforms (1000) become roots themselves, where they stand; 'detach -' puts
        /// them back. An A/B of the transform change dispatch's cost with cpu: detached things no longer follow
        /// their parents, so for a bench only.
        /// </summary>
        private static void Detach(string text, int minRoot)
        {
            if (text == "-")
            {
                foreach (var d in detached)
                    if (d.mover != null && d.parent != null)
                        d.mover.SetParent(d.parent, true);
                Note($"detach -: {detached.Count} back");
                detached.Clear();
                return;
            }
            var n = 0;
            foreach (var m in movers)
            {
                if (m.mover == null || m.mover.parent == null || m.mover.root.hierarchyCount < minRoot)
                    continue;
                if (text != "*" && Kind(m.mover).IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                detached.Add((m.mover, m.mover.parent));
                m.mover.SetParent(null, true);
                n++;
            }
            Note($"detach {text}: {n} movers made roots");
        }

        /// <summary>
        /// What the physics has to do here ('bodies &lt;name&gt; [seconds]'): the settings, the profiler's physics
        /// counters averaged over the seconds, the rigidbodies by kind (how many, awake, kinematic, moved in the
        /// seconds, their colliders, the nearest to the camera) and the colliders without a rigidbody that moved or
        /// were switched in the seconds (each costs a transform sync and a place in the broadphase).
        /// A kind is the object's name under its two parents with the nearest game script. -> bodies-&lt;name&gt;.txt
        /// </summary>
        private static IEnumerator Bodies(string outDir, string name, float seconds)
        {
            var eye = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            var bodies = UnityEngine.Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None);
            var colliders = UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None);
            var perBody = new Dictionary<Rigidbody, int>();
            var loose = new List<Collider>();
            var triggers = 0;
            var meshes = 0;
            foreach (var c in colliders)
            {
                if (c.isTrigger)
                    triggers++;
                if (c is MeshCollider)
                    meshes++;
                var b = c.attachedRigidbody;
                if (b == null)
                    loose.Add(c);
                else
                    perBody[b] = perBody.TryGetValue(b, out var n) ? n + 1 : 1;
            }
            var bodyAt = bodies.Select(b => (b.transform.position, b.transform.rotation)).ToArray();
            var looseAt = loose.Select(c => (c.transform.position, c.transform.rotation, c.transform.lossyScale, c.enabled)).ToArray();

            var handles = new List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
            Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(handles);
            var counters = new List<(string name, Unity.Profiling.ProfilerRecorder recorder)>();
            foreach (var h in handles)
            {
                var d = Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(h);
                if (d.Category.Name == "Physics" && d.UnitType == Unity.Profiling.ProfilerMarkerDataUnit.Count)
                    counters.Add((d.Name, new Unity.Profiling.ProfilerRecorder(h, 1, Unity.Profiling.ProfilerRecorderOptions.Default | Unity.Profiling.ProfilerRecorderOptions.StartImmediately)));
            }
            var sums = new double[counters.Count];
            var frames = 0;
            var fixedSteps = Time.fixedTime;
            var end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                frames++;
                for (var i = 0; i < counters.Count; i++)
                    sums[i] += counters[i].recorder.LastValue;
            }
            foreach (var c in counters)
                c.recorder.Dispose();
            fixedSteps = (Time.fixedTime - fixedSteps) / Time.fixedDeltaTime;

            kinds.Clear();
            var text = new StringBuilder();
            text.AppendLine(I($"# physics at {eye.x:F1} {eye.y:F1} {eye.z:F1} over {seconds:F0} s: {frames} frames, {fixedSteps:F0} fixed steps ({fixedSteps / Mathf.Max(frames, 1):F2} a frame), fixedDeltaTime {Time.fixedDeltaTime:F4}, simulation {Physics.simulationMode}, autoSyncTransforms {Physics.autoSyncTransforms}, solver iterations {Physics.defaultSolverIterations}/{Physics.defaultSolverVelocityIterations}"));
            text.AppendLine(I($"# {bodies.Length} rigidbodies, {colliders.Length} colliders: {loose.Count} without a rigidbody, {triggers} triggers, {meshes} mesh colliders"));
            text.AppendLine("# the profiler's physics counters, mean a frame");
            for (var i = 0; i < counters.Count; i++)
                text.AppendLine(I($"{sums[i] / Mathf.Max(frames, 1):F1}\t{counters[i].name}"));

            var groups = new Dictionary<string, (int count, int awake, int kinematic, int moved, int colliders, float nearest)>();
            int awakeAll = 0, movedAll = 0, kinematicAll = 0;
            for (var i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                if (b == null)
                    continue;
                var g = groups.TryGetValue(Kind(b.transform), out var have) ? have : (0, 0, 0, 0, 0, float.MaxValue);
                var awake = !b.isKinematic && !b.IsSleeping();
                var moved = (b.transform.position - bodyAt[i].position).sqrMagnitude > 1e-8f || Quaternion.Angle(b.transform.rotation, bodyAt[i].rotation) > 0.01f;
                awakeAll += awake ? 1 : 0;
                movedAll += moved ? 1 : 0;
                kinematicAll += b.isKinematic ? 1 : 0;
                groups[Kind(b.transform)] = (g.Item1 + 1, g.Item2 + (awake ? 1 : 0), g.Item3 + (b.isKinematic ? 1 : 0), g.Item4 + (moved ? 1 : 0),
                    g.Item5 + (perBody.TryGetValue(b, out var n) ? n : 0), Mathf.Min(g.Item6, Vector3.Distance(b.transform.position, eye)));
            }
            text.AppendLine();
            text.AppendLine(I($"# rigidbodies: {awakeAll} awake (not kinematic), {kinematicAll} kinematic, {movedAll} moved in the {seconds:F0} s"));
            text.AppendLine("# bodies, awake, kinematic, moved, their colliders, nearest m, kind");
            foreach (var g in groups.OrderByDescending(g => g.Value.moved + g.Value.awake).ThenByDescending(g => g.Value.count).Take(80))
                text.AppendLine(I($"{g.Value.count}\t{g.Value.awake}\t{g.Value.kinematic}\t{g.Value.moved}\t{g.Value.colliders}\t{g.Value.nearest:F0}\t{g.Key}"));

            var looseGroups = new Dictionary<string, (int moved, int switched, float nearest)>();
            int looseMoved = 0, looseSwitched = 0, looseGone = 0;
            for (var i = 0; i < loose.Count; i++)
            {
                var c = loose[i];
                if (c == null)
                {
                    looseGone++;
                    continue;
                }
                var t = c.transform;
                var moved = (t.position - looseAt[i].position).sqrMagnitude > 1e-8f || Quaternion.Angle(t.rotation, looseAt[i].rotation) > 0.01f ||
                            (t.lossyScale - looseAt[i].lossyScale).sqrMagnitude > 1e-8f;
                var switched = c.enabled != looseAt[i].enabled;
                if (!moved && !switched)
                    continue;
                looseMoved += moved ? 1 : 0;
                looseSwitched += switched ? 1 : 0;
                var g = looseGroups.TryGetValue(Kind(t), out var have) ? have : (0, 0, float.MaxValue);
                looseGroups[Kind(t)] = (g.Item1 + (moved ? 1 : 0), g.Item2 + (switched ? 1 : 0), Mathf.Min(g.Item3, Vector3.Distance(t.position, eye)));
            }
            text.AppendLine();
            text.AppendLine(I($"# colliders without a rigidbody: {looseMoved} moved, {looseSwitched} switched on or off, {looseGone} destroyed in the {seconds:F0} s"));
            text.AppendLine("# moved, switched, nearest m, kind");
            foreach (var g in looseGroups.OrderByDescending(g => g.Value.moved + g.Value.switched).Take(60))
                text.AppendLine(I($"{g.Value.moved}\t{g.Value.switched}\t{g.Value.nearest:F0}\t{g.Key}"));

            // What the scene is made of: every collider by kind, the triggers apart
            var all = new Dictionary<string, (int count, int triggers, int onBody, float nearest, string shape)>();
            foreach (var c in colliders)
            {
                if (c == null)
                    continue;
                var k = Kind(c.transform);
                var g = all.TryGetValue(k, out var have) ? have : (0, 0, 0, float.MaxValue, Shape(c));
                all[k] = (g.Item1 + 1, g.Item2 + (c.isTrigger ? 1 : 0), g.Item3 + (c.attachedRigidbody != null ? 1 : 0),
                    Mathf.Min(g.Item4, Vector3.Distance(c.transform.position, eye)), g.Item5);
            }
            text.AppendLine();
            text.AppendLine("# triggers by kind: triggers, colliders of the kind, on a rigidbody, nearest m, shape of the first, kind");
            foreach (var g in all.Where(g => g.Value.triggers > 0).OrderByDescending(g => g.Value.triggers).Take(60))
                text.AppendLine(I($"{g.Value.triggers}\t{g.Value.count}\t{g.Value.onBody}\t{g.Value.nearest:F0}\t{g.Value.shape}\t{g.Key}"));
            text.AppendLine();
            text.AppendLine("# solid colliders by kind: colliders, on a rigidbody, nearest m, shape of the first (mesh: triangles), kind");
            foreach (var g in all.Where(g => g.Value.count > g.Value.triggers).OrderByDescending(g => g.Value.count - g.Value.triggers).Take(60))
                text.AppendLine(I($"{g.Value.count - g.Value.triggers}\t{g.Value.onBody}\t{g.Value.nearest:F0}\t{g.Value.shape}\t{g.Key}"));

            // What the character's bodies can touch: everything within 3 m of the camera, triggers too
            var near = Physics.OverlapSphere(eye, 3f, ~0, QueryTriggerInteraction.Collide);
            text.AppendLine();
            text.AppendLine(I($"# within 3 m of the camera: {near.Length} colliders ({near.Count(c => c.isTrigger)} triggers)"));
            text.AppendLine("# colliders, triggers, shape of the first (mesh: triangles), kind");
            foreach (var g in near.GroupBy(c => Kind(c.transform)).OrderByDescending(g => g.Count()).Take(40))
                text.AppendLine(I($"{g.Count()}\t{g.Count(c => c.isTrigger)}\t{Shape(g.First())}\t{g.Key}"));
            File.WriteAllText(Path.Combine(outDir, "bodies-" + name + ".txt"), text.ToString());
            Note($"bodies {name}: {bodies.Length} rigidbodies ({awakeAll} awake, {movedAll} moved), {loose.Count} loose colliders ({looseMoved} moved)");
        }

        /// <summary>
        /// Horizontal rays from (x, y, z) along (dx, dz) at heights y0..y1 every step: what each hits (object, the
        /// material of the hit triangle's submesh, distance). Finds the bands of a wall (heights, materials) in a level
        /// whose walls are combined meshes. -> scan-&lt;name&gt;.txt
        /// </summary>
        private static void Scan(string outDir, string name, Vector3 from, Vector2 direction, float y0, float y1, float step)
        {
            var dir = new Vector3(direction.x, 0f, direction.y).normalized;
            var text = new StringBuilder();
            text.AppendLine(I($"# rays from {from:F2} along {dir:F2}, heights {y0}..{y1} every {step}: height, distance, hit point, object, material"));
            for (var y = y0; y <= y1 + 0.0001f; y += step)
            {
                var origin = new Vector3(from.x, y, from.z);
                if (!Physics.Raycast(origin, dir, out var hit, 200f, ~0, QueryTriggerInteraction.Ignore))
                {
                    text.AppendLine(I($"{y:F2}\t-"));
                    continue;
                }
                var renderer = hit.collider.GetComponent<Renderer>();
                var material = "-";
                if (renderer != null)
                {
                    var materials = renderer.sharedMaterials;
                    var mesh = SharedMesh(renderer);
                    var sub = 0;
                    if (mesh != null && hit.triangleIndex >= 0 && mesh.isReadable)
                    {
                        // The submesh holding the hit triangle
                        var first = hit.triangleIndex * 3;
                        for (var s = 0; s < mesh.subMeshCount; s++)
                        {
                            var d = mesh.GetSubMesh(s);
                            if (first >= d.indexStart && first < d.indexStart + d.indexCount)
                            {
                                sub = s;
                                break;
                            }
                        }
                    }
                    material = mesh != null && !mesh.isReadable
                        ? "one of " + string.Join(" / ", materials.Select(m => m != null ? m.name : "null")) + " (mesh not readable)"
                        : sub < materials.Length && materials[sub] != null ? $"{materials[sub].name} (submesh {sub} of {materials.Length})" : "-";
                }
                var t = hit.collider.transform;
                var path = t.name;
                for (var p = t.parent; p != null && path.Length < 90; p = p.parent)
                    path = p.name + "/" + path;
                text.AppendLine(I($"{y:F2}\t{hit.distance:F2}\t{hit.point:F2}\t{path}\t{material}"));
            }
            File.WriteAllText(Path.Combine(outDir, "scan-" + name + ".txt"), text.ToString());
            Note($"scan {name}");
        }

        private static string I(FormattableString text) => FormattableString.Invariant(text);

        private static object DecalTechnique(DecalRendererFeature decals)
        {
            var settings = typeof(DecalRendererFeature).GetField("m_Settings", All)?.GetValue(decals);
            return settings?.GetType().GetField("technique", All)?.GetValue(settings) ?? "?";
        }

        /// <summary>What makes the frame look the way it does, apart from the materials: for comparing the platforms</summary>
        private static void RenderRecipe(string outDir, string name)
        {
            var text = new StringBuilder();
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var camera = MainCamera();
            if (asset != null)
            {
                text.AppendLine(I($"pipeline {asset.name}: hdr {asset.supportsHDR} msaa {asset.msaaSampleCount} renderScale {asset.renderScale:F2} ") +
                                I($"grading {asset.colorGradingMode} lut {asset.colorGradingLutSize} shadows {asset.shadowDistance:F0} m ") +
                                I($"cascades {asset.shadowCascadeCount} mainLightShadows {asset.supportsMainLightShadows} additionalLights {asset.additionalLightsRenderingMode} ") +
                                I($"depthTexture {asset.supportsCameraDepthTexture} opaqueTexture {asset.supportsCameraOpaqueTexture}"));
                var list = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", All)?.GetValue(asset) as ScriptableRendererData[];
                var data = camera != null ? camera.GetUniversalAdditionalCameraData() : null;
                var index = data != null ? (int)(typeof(UniversalAdditionalCameraData).GetField("m_RendererIndex", All)?.GetValue(data) ?? -1) : -1;
                if (index < 0)
                    index = (int)(typeof(UniversalRenderPipelineAsset).GetField("m_DefaultRendererIndex", All)?.GetValue(asset) ?? 0);
                if (data != null)
                    text.AppendLine($"camera {camera.name}: renderer {index} post {data.renderPostProcessing} aa {data.antialiasing} hdr {camera.allowHDR} " +
                                    $"msaa {camera.allowMSAA} volumeMask {data.volumeLayerMask.value:X} trigger {(data.volumeTrigger != null ? data.volumeTrigger.name : "-")}");
                if (list != null && index < list.Length && list[index] != null)
                {
                    var rendererData = list[index];
                    text.AppendLine($"renderer {rendererData.name} ({rendererData.GetType().Name})");
                    foreach (var feature in rendererData.rendererFeatures)
                        if (feature != null)
                        {
                            // what starts URP's depth prepass: a full-screen pass's inputs, the decals' technique
                            var detail = feature switch
                            {
                                FullScreenPassRendererFeature pass => $" material {(pass.passMaterial != null ? pass.passMaterial.name : "-")} needs {pass.requirements}",
                                DecalRendererFeature decals => $" technique {DecalTechnique(decals)}",
                                _ => ""
                            };
                            text.AppendLine($"  feature {feature.name} [{feature.GetType().Name}] {(feature.isActive ? "on" : "off")}{detail}");
                        }
                }
            }
            var stack = VolumeManager.instance.stack;
            var components = typeof(VolumeStack).GetField("components", All)?.GetValue(stack) as System.Collections.IDictionary;
            if (components != null)
            {
                foreach (var component in components.Values.Cast<VolumeComponent>().OrderBy(c => c.GetType().Name))
                {
                    text.AppendLine($"volume {component.GetType().Name} active {component.active}");
                    foreach (var field in component.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                                 .Where(f => typeof(VolumeParameter).IsAssignableFrom(f.FieldType)))
                    {
                        var parameter = (VolumeParameter)field.GetValue(component);
                        var value = parameter?.GetType().GetProperty("value")?.GetValue(parameter);
                        text.AppendLine(I($"  {field.Name} = {(value is UnityEngine.Object o ? (o != null ? o.name : "null") : value)}{(parameter != null && parameter.overrideState ? " (override)" : "")}"));
                    }
                }
            }
            // The game's global shader values the fog and its sphere read (FogSphere, the fog features)
            text.AppendLine("globals " + string.Join(" ", new[] { "FogEnabled", "_FogSphereSize", "USEFOG", "EXTRAFOG", "MAXFOG", "HeightFogAmount", "BandFogAmount", "InSpace" }
                .Select(n => I($"{n} {Shader.GetGlobalFloat(n):G4}"))) + I($" FogCenter {(Vector3)Shader.GetGlobalVector("FogCenter")}"));
            File.WriteAllText(Path.Combine(outDir, "render-" + name + ".txt"), text.ToString());
            Note($"render {name}");
        }

        private static string LayerCull(Camera camera)
        {
            if (camera == null)
                return "-";
            var distances = camera.layerCullDistances;
            var set = Enumerable.Range(0, 32).Where(i => distances[i] > 0)
                .Select(i => FormattableString.Invariant($"{LayerMask.LayerToName(i)}:{distances[i]:F0}")).ToList();
            return set.Count == 0 ? "none" : string.Join(" ", set) + (camera.layerCullSpherical ? " (spherical)" : "");
        }

        private static void Warp(Vector3 position)
        {
            var character = LocalCharacter() ?? throw new InvalidOperationException("no local character");
            CallMethod(character.GetType(), character, "WarpPlayer", position, false);
        }

        /// <summary>Next to an object of a game type (e.g. Peak.ScoutStatue), then a shot named `name` from the eyes
        /// looking at it (a bench can pin the view to it: @name). Every object of the type is noted with its position
        /// and whether it is active; the character goes to the index-th active one, nearest first, `distance` metres
        /// in front of the centre of its renderers (particles aside) and 1 m up</summary>
        private static IEnumerator WarpTo(string outDir, string name, string type, int index, float distance)
        {
            var character = LocalCharacter() ?? throw new InvalidOperationException("no local character");
            var from = character.transform.position;
            var all = UnityEngine.Object.FindObjectsByType(GameType(type), FindObjectsInactive.Include, FindObjectsSortMode.None)
                .OfType<Component>().OrderBy(c => (c.transform.position - from).sqrMagnitude).ToList();
            foreach (var c in all)
            {
                var at = c.transform.position;
                var state = c.gameObject.activeInHierarchy ? "active" : "inactive";
                Note(FormattableString.Invariant($"  {type} '{c.name}' at {at.x:F1} {at.y:F1} {at.z:F1} {state}, {Vector3.Distance(at, from):F0} m away"));
            }
            var target = all.Where(c => c.gameObject.activeInHierarchy).Skip(index).FirstOrDefault()
                         ?? throw new InvalidOperationException($"no active {type} number {index} ({all.Count} in all)");
            // What is drawn of it: a spawner's prop lands elsewhere (on the ground below), so the centre of its
            // renderers, not its transform, is where to go
            var renderers = target.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToList();
            var center = target.transform.position;
            if (renderers.Count > 0)
            {
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                center = bounds.center;
                Note(FormattableString.Invariant($"  {renderers.Count} renderers around {center.x:F1} {center.y:F1} {center.z:F1}, size {bounds.size.x:F1} {bounds.size.y:F1} {bounds.size.z:F1}"));
            }
            var forward = Vector3.ProjectOnPlane(target.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            var position = center + forward.normalized * distance + Vector3.up;
            Note(FormattableString.Invariant($"  warp to {position.x:F1} {position.y:F1} {position.z:F1}"));
            Warp(position);
            yield return Wait(3f);
            var eye = (Vector3)Member(LocalCharacter(), "Head");
            var look = center - eye;
            var yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
            var pitch = -Mathf.Atan2(look.y, new Vector2(look.x, look.z).magnitude) * Mathf.Rad2Deg;
            yield return Shot(outDir, name, eye, yaw, pitch);
        }

        // --- the game's events ---

        /// <summary>Where a character is: its Center (the root transform stays where the character was spawned)</summary>
        private static Vector3 Where(object character) => (Vector3)Member(character, "Center");

        private static IEnumerator Summon(string what, float distance)
        {
            var all = Static("Scoutmaster", "AllScoutmasters") as System.Collections.IList;
            if (all == null || all.Count == 0)
            {
                Note("summon: no Scoutmaster in the scene (ScoutmasterSpawner spawns one for the master client in a room)");
                yield break;
            }
            var master = (Component)all[0];
            var type = master.GetType();
            // a character that fell on a route is dead far above the map: he would be summoned there
            yield return Alive();
            var character = LocalCharacter() ?? throw new InvalidOperationException("no local character");
            if (what == "off")
            {
                CallMethod(type, master, "SetCurrentTarget", null, 0f);
                CallMethod(type, master, "TeleportFarAway");
                Note("summon off: the Scoutmaster sent away");
                yield break;
            }
            Note($"summon: preventSpawning {Safe(() => Member(master, "preventSpawning"))}, ascent {Safe(() => Static("Ascents", "currentAscent"))}, " +
                 $"he is at {Where(Member(master, "character")).ToString("F1")}, {all.Count} in the scene");
            CallMethod(type, master, "SetCurrentTarget", character, 30f);
            var forward = Vector3.ProjectOnPlane(MainCamera() != null ? MainCamera().transform.forward : character.transform.forward, Vector3.up).normalized;
            var at = Where(character) + forward * distance;
            var ground = GroundNear(at, character.transform);
            var his = Member(master, "character");
            // unseen for 30 s he teleports 50-70 m away (Scoutmaster.Chase): seen now, and put back if he left
            for (var attempt = 0; attempt < 3; attempt++)
            {
                CallMethod(his.GetType(), his, "WarpPlayer", (ground ?? at) + Vector3.up, false);
                Safe(() => { type.GetField("sinceSeenTarget", All).SetValue(master, 0f); return null; });
                // and he stands where he is put for the benches (his Update returns early, the effect still follows
                // the distance): chasing, he grabs the character and throws it to its death within seconds
                Safe(() => { type.GetField("chillForSeconds", All).SetValue(master, 60f); return null; });
                yield return Wait(2f);
                if (Vector3.Distance(Where(his), Where(character)) < distance + 15f)
                    break;
            }
            Note($"summon: target {Safe(() => Member(master, "currentTarget"))}, he is at {Where(his).ToString("F1")}, " +
                 $"{Vector3.Distance(Where(his), Where(character)):F1} m from the character, _Strength {Safe(() => ((Material)Member(master, "mat")).GetFloat("_Strength"))}");
        }

        // --- a segment's route ---

        private static double lastBenchFrame, lastBenchMain;

        /// <summary>Where a segment's route ends: its campfire, or the Peak's respawn point where there is none (the Kiln)</summary>
        private static Vector3? RouteEnd()
        {
            if (Safe(() => Static("MapHandler", "CurrentCampfire")) is Component fire && fire != null)
                return fire.transform.position;
            var handler = FindActive("MapHandler");
            if (handler != null && Safe(() => Member(handler, "respawnThePeak")) is Transform peak && peak != null)
                return peak.position;
            return null;
        }

        /// <summary>The ground at (x, z) nearest to the height y: a ray down from 250 m above, the hit that faces up
        /// (a slope under 60 degrees) and is not the character</summary>
        private static Vector3? GroundNear(Vector3 at, Transform character)
        {
            var hits = Physics.RaycastAll(new Vector3(at.x, at.y + 250f, at.z), Vector3.down, 600f, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => h.normal.y > 0.5f && !h.collider.transform.IsChildOf(character)).ToList();
            if (hits.Count == 0)
                return null;
            return hits.OrderBy(h => Mathf.Abs(h.point.y - at.y)).First().point;
        }

        private static IEnumerator Route(string outDir, string name, int count, float seconds)
        {
            var character = LocalCharacter() ?? throw new InvalidOperationException("no local character");
            var start = Where(character);
            var end = RouteEnd();
            var report = new StringBuilder();
            report.AppendLine(I($"route {name}: segment {Safe(() => Static("MapHandler", "CurrentSegmentNumber"))}, biome {Safe(() => CallMethod(GameType("MapHandler"), FindActive("MapHandler"), "GetCurrentBiome"))}"));
            report.AppendLine(I($"from {start.x:F1} {start.y:F1} {start.z:F1} to {(end.HasValue ? I($"{end.Value.x:F1} {end.Value.y:F1} {end.Value.z:F1}") : "- (no campfire: benches where the character stands)")}"));
            var worst = -1;
            double worstFrame = 0, worstMain = 0;
            var points = new List<Vector3>();
            for (var i = 0; i < count; i++)
            {
                var point = start;
                if (end.HasValue)
                {
                    // from 10 % to 90 % of the way: the ends are the campfires themselves
                    var t = count == 1 ? 0.5f : 0.1f + 0.8f * i / (count - 1);
                    var on = Vector3.Lerp(start, end.Value, t);
                    var ground = GroundNear(on, character.transform);
                    if (ground == null)
                    {
                        report.AppendLine(I($"{name}-{i + 1}: no ground at {on.x:F1} {on.z:F1}, skipped"));
                        continue;
                    }
                    point = ground.Value + Vector3.up;
                    yield return Alive();
                    Warp(point);
                    yield return Wait(3f);
                    character = LocalCharacter();
                }
                var eye = (Vector3)Member(character, "Head");
                var along = end.HasValue ? Vector3.ProjectOnPlane(end.Value - start, Vector3.up) : character.transform.forward;
                var yaw = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg;
                // up the route looking 10 degrees up, then down it looking 10 degrees down: the sweep passes the side view
                shotPoses[$"{name}-{i + 1}-up"] = (eye, Quaternion.Euler(-10f, yaw, 0f));
                shotPoses[$"{name}-{i + 1}-down"] = (eye, Quaternion.Euler(10f, yaw + 180f, 0f));
                yield return Bench(outDir, $"{name}-{i + 1}", seconds, $"{name}-{i + 1}-up~{name}-{i + 1}-down");
                var now = LocalCharacter() != null ? Where(LocalCharacter()) : point;
                report.AppendLine(I($"{name}-{i + 1}: eye {eye.x:F1} {eye.y:F1} {eye.z:F1} yaw {yaw:F0}, frame {lastBenchFrame:F1} ms, main {lastBenchMain:F1} ms, character moved {Vector3.Distance(now, point):F1} m"));
                points.Add(point);
                if (lastBenchFrame > worstFrame + 0.5 || (Math.Abs(lastBenchFrame - worstFrame) <= 0.5 && lastBenchMain > worstMain))
                {
                    worst = i + 1; worstFrame = lastBenchFrame; worstMain = lastBenchMain;
                }
            }
            if (worst > 0)
            {
                report.AppendLine(I($"worst {name}-{worst}: frame {worstFrame:F1} ms, main {worstMain:F1} ms"));
                File.WriteAllText(Path.Combine(outDir, $"route-{name}.txt"), report.ToString());
                if (end.HasValue)
                {
                    Warp(shotPoses[$"{name}-{worst}-up"].position - Vector3.up * 0.6f);
                    yield return Wait(3f);
                }
                var pin = new GameObject("PeakViews Pin").AddComponent<ViewPin>();
                pin.Poses.Add(shotPoses[$"{name}-{worst}-up"]);
                yield return new WaitForSecondsRealtime(1f);
                yield return Cpu(outDir, $"{name}-worst", 4f);
                UnityEngine.Object.Destroy(pin.gameObject);
            }
            yield return Alive();
            if (points.Count > 0 && end.HasValue)
            {
                // back to the route's first point: the next command (a summon, a bench) starts on the ground
                Warp(points[0]);
                yield return Wait(2f);
            }
            File.WriteAllText(Path.Combine(outDir, $"route-{name}.txt"), report.ToString());
            Note(report.ToString().TrimEnd());
        }

        // --- frame times ---

        private static IEnumerator Bench(string outDir, string name, float seconds, string pinTo)
        {
            ViewPin pin = null;
            if (pinTo != null)
            {
                // @a/b: the view alternates between shots a and b every frame, so every frame culls anew while
                // every other frame must come out the same (the Airport's flicker needs a moving view, 05.11)
                // @a~b: a smooth sweep from a to b and back, a new view and a new cull every frame like a turning head
                // (flicker_spikes.py counts one-frame spikes in it)
                var sweep = pinTo.Contains('~');
                var names = pinTo.Split('/', '~');
                pin = new GameObject("PeakViews Pin").AddComponent<ViewPin>();
                pin.SweepSeconds = sweep ? 4f : 0f;
                foreach (var n in names)
                {
                    if (!shotPoses.TryGetValue(n, out var pose))
                        throw new InvalidOperationException($"no shot '{n}' to pin the view to");
                    pin.Poses.Add((pose.position, pose.rotation));
                }
                yield return new WaitForSecondsRealtime(1f);  // streaming and LOD settle on the new view
            }
            Note($"bench {name} start");
            var frame = new List<double>();
            var main = new List<double>();
            var render = new List<double>();
            var gpu = new List<double>();
            var timing = new FrameTiming[1];
            var end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                frame.Add(Time.unscaledDeltaTime * 1000.0);
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
                {
                    main.Add(timing[0].cpuMainThreadFrameTime);
                    render.Add(timing[0].cpuRenderThreadFrameTime);
                    gpu.Add(timing[0].gpuFrameTime);
                }
            }
            var camera = MainCamera();
            var info = new StringBuilder();
            info.AppendLine(FormattableString.Invariant($"bench {name} {seconds:F0} s"));
            if (camera != null)
            {
                var p = camera.transform.position;
                var f = camera.transform.forward;
                info.AppendLine(FormattableString.Invariant($"view {p.x:F2} {p.y:F2} {p.z:F2} forward {f.x:F2} {f.y:F2} {f.z:F2}"));
            }
            info.AppendLine($"scenes {string.Join(", ", Enumerable.Range(0, SceneManager.sceneCount).Select(i => SceneManager.GetSceneAt(i).name))}");
            lastBenchFrame = frame.Count > 0 ? frame.Average() : 0;
            lastBenchMain = main.Count > 0 ? main.Average() : 0;
            info.AppendLine(Stats("frame", frame));
            info.AppendLine(Stats("main", main));
            info.AppendLine(Stats("render", render));
            info.AppendLine(Stats("gpu", gpu));
            if (pinTo != null)
                info.AppendLine($"pinned to {pinTo}");
            const long mb = 1024 * 1024;
            var allocated = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / mb;
            var reserved = UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / mb;
            info.AppendLine(FormattableString.Invariant(
                $"memory unity {allocated} MB reserved {reserved} MB textures {Texture.currentTextureMemory / mb} MB (mip limit {QualitySettings.globalTextureMipmapLimit})"));
            File.WriteAllText(Path.Combine(outDir, name + ".bench.txt"), info.ToString());
            Note($"bench {name} end");
            if (pin != null)
                UnityEngine.Object.Destroy(pin.gameObject);
        }

        /// <summary>
        /// Holds the main camera at a pose for whatever renders next: before each frame's rendering it moves the
        /// camera's parent (the VR rig) so that the camera, with the headset's own local pose, lands exactly there.
        /// Without a parent (the PC) it moves the camera. The rig gets its pose back afterwards.
        /// </summary>
        private class ViewPin : MonoBehaviour
        {
            public readonly List<(Vector3 position, Quaternion rotation)> Poses = new();
            /// <summary>Above 0: the view sweeps between the first two poses and back in that many seconds</summary>
            public float SweepSeconds;
            private Transform rig;
            private Vector3 rigPosition;
            private Quaternion rigRotation;

            private void OnEnable() => RenderPipelineManager.beginContextRendering += Pin;

            private void OnDisable()
            {
                RenderPipelineManager.beginContextRendering -= Pin;
                if (rig != null)
                    rig.SetPositionAndRotation(rigPosition, rigRotation);
            }

            private void Pin(ScriptableRenderContext context, List<Camera> cameras)
            {
                var main = MainCamera();
                if (main == null || Poses.Count == 0)
                    return;
                var (Position, Rotation) = Poses[Time.frameCount % Poses.Count];
                if (SweepSeconds > 0f && Poses.Count >= 2)
                {
                    var t = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * Time.unscaledTime / SweepSeconds);
                    Position = Vector3.Lerp(Poses[0].position, Poses[1].position, t);
                    Rotation = Quaternion.Slerp(Poses[0].rotation, Poses[1].rotation, t);
                }
                var parent = main.transform.parent;
                if (parent == null)
                {
                    main.transform.SetPositionAndRotation(Position, Rotation);
                    return;
                }
                if (rig != parent)
                {
                    rig = parent;
                    rigPosition = parent.position;
                    rigRotation = parent.rotation;
                }
                var localRotation = Quaternion.Inverse(parent.rotation) * main.transform.rotation;
                var localPosition = parent.InverseTransformPoint(main.transform.position);
                parent.rotation = Rotation * Quaternion.Inverse(localRotation);
                parent.position += Position - parent.TransformPoint(localPosition);
            }
        }

        private static string Stats(string what, List<double> values)
        {
            if (values.Count == 0 || values.All(v => v <= 0))
                return $"{what} -";
            values.Sort();
            return FormattableString.Invariant(
                $"{what} mean {values.Average():F2} p50 {values[values.Count / 2]:F2} p95 {values[(int)(values.Count * 0.95)]:F2} max {values[values.Count - 1]:F2} ms ({values.Count})");
        }

        // --- shots ---

        private static Camera MainCamera()
        {
            var main = Camera.main;
            if (main != null)
                return main;
            var instance = Static("MainCamera", "instance") as Component;
            return instance != null ? instance.GetComponent<Camera>() : null;
        }

        /// <summary>Far plane of the census frustum: the same on both platforms, whatever the camera's far plane</summary>
        public const float CensusFar = 2000f;

        /// <summary>
        /// What the shot can show, by shader: enabled renderers in the camera's culling mask whose bounds touch its
        /// frustum (out to CensusFar, before occlusion), with up to 3 of their materials. Renderers of an LODGroup
        /// count only in the LOD this view picks at the current lodBias; those the LOD hides are counted apart.
        /// Comparing the two platforms' lists tells a missing object from a shader that draws it wrong.
        /// </summary>
        private static void Census(Camera camera, string path)
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(
                Matrix4x4.Perspective(camera.fieldOfView, camera.aspect, camera.nearClipPlane, CensusFar) * camera.worldToCameraMatrix);
            var lodHidden = LodHidden(camera, out var groups, out var culledGroups);
            var byShader = new Dictionary<string, (int count, HashSet<string> materials)>();
            // Within the camera's far plane, by distance band: renderers and vertices per shader (what the GPU gets)
            var bands = new[] { 30f, 60f, 120f, float.MaxValue };
            var byBand = new Dictionary<string, (int[] renderers, long[] vertices, long[] triangles)>();
            var total = 0;
            var hiddenByLod = 0;
            var beyondFar = 0;
            var forcedOff = 0;
            // Every foliage renderer (leaves, grass, vines) in the frustum: what a rule by size and distance would keep
            // What the far plane or the LOD hides (11.11, the far mountain popping in): a rule by size and distance
            // to draw the big things further needs their sizes, layers and triangles
            var far = new StringBuilder("# why\tradius m\tdistance m\tlayer\ttriangles\tlod group\tshader\tmesh\tobject\n");
            var foliage = new StringBuilder("# shader\tradius m\tdistance m\tvertices\tforced off\ttriangles\tmesh\tmaterial\n");
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || (camera.cullingMask & (1 << r.gameObject.layer)) == 0
                    || !GeometryUtility.TestPlanesAABB(planes, r.bounds))
                    continue;
                var nearest = Vector3.Distance(r.bounds.ClosestPoint(camera.transform.position), camera.transform.position);
                if (lodHidden.Contains(r))
                {
                    hiddenByLod++;
                    if (nearest > 60f && !r.forceRenderingOff)
                        FarLine(far, "lod", r, nearest);
                    continue;
                }
                var first = r.sharedMaterial;
                if (first != null && first.shader != null && IsFoliage(first.shader.name))
                    foliage.AppendLine(I($"{first.shader.name}\t{r.bounds.extents.magnitude:F2}\t{Vector3.Distance(r.bounds.center, camera.transform.position):F1}\t{VertexCount(r)}\t{(r.forceRenderingOff ? 1 : 0)}\t{TriangleCount(r)}\t{(r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null ? mf.sharedMesh.name : "-")}\t{first.name}"));
                // PeakVR's foliage distance and the like: enabled, but not drawn
                if (r.forceRenderingOff)
                {
                    forcedOff++;
                    continue;
                }
                total++;
                var distance = Vector3.Distance(r.bounds.ClosestPoint(camera.transform.position), camera.transform.position);
                if (distance > camera.farClipPlane)
                {
                    beyondFar++;
                    FarLine(far, "far", r, distance);
                }
                else
                {
                    var band = Array.FindIndex(bands, b => distance < b);
                    // vertices: the whole mesh under each of its materials; triangles: each material's own submesh
                    var vertices = VertexCount(r);
                    var mesh = SharedMesh(r);
                    var materials = r.sharedMaterials;
                    for (var i = 0; i < materials.Length; i++)
                    {
                        var m = materials[i];
                        var key = m == null || m.shader == null ? "(none)" : m.shader.name;
                        if (!byBand.TryGetValue(key, out var entry))
                            byBand[key] = entry = (new int[bands.Length], new long[bands.Length], new long[bands.Length]);
                        entry.renderers[band]++;
                        entry.vertices[band] += vertices;
                        if (mesh != null && mesh.subMeshCount > 0)
                        {
                            var sub = Math.Min(i, mesh.subMeshCount - 1);
                            if (mesh.GetTopology(sub) == MeshTopology.Triangles)
                                entry.triangles[band] += (long)mesh.GetIndexCount(sub) / 3;
                        }
                    }
                }
                foreach (var m in r.sharedMaterials)
                {
                    var key = m == null ? "(no material)" : m.shader == null ? "(no shader)" : m.shader.name;
                    if (!byShader.TryGetValue(key, out var entry))
                        entry = (0, new HashSet<string>());
                    if (m != null && entry.materials.Count < 3)
                        entry.materials.Add(m.name);
                    byShader[key] = (entry.count + 1, entry.materials);
                }
            }
            var text = new StringBuilder();
            text.AppendLine($"# {total} renderers in the frustum out to {CensusFar:F0} m, {beyondFar} of them beyond the camera's far plane " +
                            $"({camera.farClipPlane:F0} m); {hiddenByLod} hidden by LOD; LOD groups {groups}, {culledGroups} culled whole " +
                            $"(lodBias {QualitySettings.lodBias:F2}); {forcedOff} forced off; count, shader, some of its materials");
            foreach (var pair in byShader.OrderByDescending(p => p.Value.count))
                text.AppendLine($"{pair.Value.count}\t{pair.Key}\t{string.Join(", ", pair.Value.materials)}");
            text.AppendLine($"# within the far plane by distance (0-30, 30-60, 60-120, 120-{camera.farClipPlane:F0} m): renderers / thousand vertices / thousand triangles, shader");
            foreach (var pair in byBand.OrderByDescending(p => p.Value.triangles.Sum()))
                text.AppendLine($"# band\t{string.Join(" ", pair.Value.renderers.Select((n, i) => $"{n}/{pair.Value.vertices[i] / 1000.0:F0}/{pair.Value.triangles[i] / 1000.0:F0}"))}\t{pair.Key}");
            File.WriteAllText(path, text.ToString());
            File.WriteAllText(path.Replace(".census.txt", ".foliage.tsv"), foliage.ToString());
            File.WriteAllText(path.Replace(".census.txt", ".far.tsv"), far.ToString());
        }

        private static bool IsFoliage(string shader) =>
            shader.Contains("Foliage") || shader.Contains("Grass") || shader.Contains("Vine") || shader.Contains("Leaf");

        private static Mesh SharedMesh(Renderer r) =>
            r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh
            : r is SkinnedMeshRenderer skinned ? skinned.sharedMesh : null;

        /// <summary>Triangles of the submeshes the renderer draws (one per material; GetIndexCount needs no read
        /// access to the mesh)</summary>
        private static long TriangleCount(Renderer r)
        {
            var mesh = SharedMesh(r);
            if (mesh == null)
                return 0;
            long triangles = 0;
            var count = Math.Min(mesh.subMeshCount, Math.Max(1, r.sharedMaterials.Length));
            for (var i = 0; i < count; i++)
                if (mesh.GetTopology(i) == MeshTopology.Triangles)
                    triangles += (long)mesh.GetIndexCount(i) / 3;
            return triangles;
        }

        private static int VertexCount(Renderer r) =>
            r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null ? filter.sharedMesh.vertexCount
            : r is SkinnedMeshRenderer skinned && skinned.sharedMesh != null ? skinned.sharedMesh.vertexCount : 0;

        /// <summary>Renderers of LODGroups in the LODs this camera does not pick (Unity's rule: relative screen height
        /// times lodBias against each LOD's transition height; maximumLODLevel as the floor)</summary>
        private static void FarLine(StringBuilder far, string why, Renderer r, float distance)
        {
            var first = r.sharedMaterial;
            var group = r.GetComponentInParent<LODGroup>();
            far.AppendLine(I($"{why}\t{r.bounds.extents.magnitude:F1}\t{distance:F0}\t{LayerMask.LayerToName(r.gameObject.layer)}\t{TriangleCount(r)}\t{(group != null ? group.GetLODs().Length.ToString() : "-")}\t{(first != null && first.shader != null ? first.shader.name : "-")}\t{(SharedMesh(r) is Mesh m && m != null ? m.name : "-")}\t{r.name}"));
        }

        private static HashSet<Renderer> LodHidden(Camera camera, out int groups, out int culledGroups)
        {
            var hidden = new HashSet<Renderer>();
            var shown = new List<Renderer>();
            groups = 0;
            culledGroups = 0;
            var position = camera.transform.position;
            var tan = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            foreach (var group in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                if (!group.enabled || !group.gameObject.activeInHierarchy)
                    continue;
                groups++;
                var lods = group.GetLODs();
                var scale = group.transform.lossyScale;
                var size = group.size * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                var distance = Mathf.Max(Vector3.Distance(position, group.transform.TransformPoint(group.localReferencePoint)), 0.001f);
                var height = size / (2f * distance * tan) * QualitySettings.lodBias;
                var pick = -1;
                for (var i = QualitySettings.maximumLODLevel; i < lods.Length && pick < 0; i++)
                    if (height >= lods[i].screenRelativeTransitionHeight)
                        pick = i;
                if (pick < 0)
                    culledGroups++;
                for (var i = 0; i < lods.Length; i++)
                    foreach (var r in lods[i].renderers)
                        if (r != null)
                            (i == pick ? shown : (ICollection<Renderer>)hidden).Add(r);
            }
            // A renderer in several LODs is drawn if the picked one has it
            foreach (var r in shown)
                hidden.Remove(r);
            return hidden;
        }

        private static IEnumerator Around(string outDir, string name, int count, float pitch)
        {
            var character = LocalCharacter() ?? throw new InvalidOperationException("no local character");
            var head = (Vector3)Member(character, "Head");
            // At eye height above the ground under the head: the character may still lie where it spawned
            var eye = head;
            var hits = Physics.RaycastAll(head + Vector3.up * 0.5f, Vector3.down, 10f, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => !h.collider.transform.IsChildOf(character.transform)).OrderBy(h => h.distance).ToList();
            if (hits.Count > 0)
                eye = hits[0].point + Vector3.up * 1.65f;
            for (var i = 0; i < count; i++)
            {
                var yaw = 360f * i / count;
                yield return Shot(outDir, $"{name}-{yaw:000}", eye, yaw, pitch);
            }
        }

        /// <summary>The game's render scale while shots render at 1; null when the game's own is in place</summary>
        private static float? heldRenderScale;

        /// <summary>The render scale at 1 for shots (the Quest's QuestPerformance holds its own every frame, so that
        /// too); returns the game's scale</summary>
        private static float HoldRenderScale()
        {
            var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline == null)
                return 1f;
            if (heldRenderScale == null)
            {
                heldRenderScale = pipeline.renderScale;
                if (Mathf.Abs(pipeline.renderScale - 1f) > 0.001f)
                    SetRenderScale(pipeline, 1f);
            }
            return heldRenderScale.Value;
        }

        private static void ReleaseRenderScale()
        {
            if (heldRenderScale is not float scale)
                return;
            heldRenderScale = null;
            var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null && Mathf.Abs(pipeline.renderScale - scale) > 0.001f)
                SetRenderScale(pipeline, scale);
        }

        private static void SetRenderScale(UniversalRenderPipelineAsset pipeline, float scale)
        {
            pipeline.renderScale = scale;
            var quest = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("PeakQuest.QuestPerformance")).FirstOrDefault(t => t != null);
            quest?.GetField("RenderScale", All)?.SetValue(null, scale);
        }

        private static IEnumerator Shot(string outDir, string name, Vector3 position, float yaw, float pitch)
        {
            var main = MainCamera() ?? throw new InvalidOperationException("no main camera");
            // The frame as built for the shot (QuestPerformance.ShotHold): the on-tile frame cannot draw a camera that
            // renders into a texture. Two frames for the switch
            QuestPerformance.ShotHold = true;
            yield return null;
            yield return null;
            var go = new GameObject("PeakViews Camera");
            var camera = go.AddComponent<Camera>();
            camera.CopyFrom(main);
            // Into a texture: no MSAA (QuestPerformance.Msaa: the on-tile frame draws such a camera black with it)
            camera.allowMSAA = false;
            // CopyFrom also copies explicit matrices: PeakVR's VRStereoCulling gives the main camera an eye's
            // projection and a culling matrix built from the head, so the shot would cull by the player's view
            camera.ResetWorldToCameraMatrix();
            camera.ResetProjectionMatrix();
            camera.ResetCullingMatrix();
            camera.ResetStereoViewMatrices();
            camera.ResetStereoProjectionMatrices();
            var mainData = main.GetUniversalAdditionalCameraData();
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = mainData.renderPostProcessing;
            // TAA needs the frames before; a single render of a new view only shows its ghosts (PC default: TAA)
            data.antialiasing = mainData.antialiasing == AntialiasingMode.TemporalAntiAliasing
                ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : mainData.antialiasing;
            data.renderShadows = mainData.renderShadows;
            data.requiresDepthOption = mainData.requiresDepthOption;
            data.requiresColorOption = mainData.requiresColorOption;
            data.volumeLayerMask = mainData.volumeLayerMask;
            data.volumeTrigger = main.transform;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.fieldOfView = Fov;
            camera.aspect = 1f;
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(pitch, yaw, 0f));
            camera.enabled = false;
            if (shotOcclusion.HasValue)
                camera.useOcclusionCulling = shotOcclusion.Value;
            lastShotView = camera.worldToCameraMatrix;
            shotPoses[name] = (position, Quaternion.Euler(pitch, yaw, 0f));
            lastShotPosition = position;
            haveShot = true;

            // The local character's body, hands and held item sit around the head: small things within 1.5 m of the
            // camera are hidden for the shot, the same on both platforms,
            // and the local character as a whole: it stands or lies wherever the run left it
            var self = LocalCharacter();
            var hidden = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                .Where(r => r.enabled && (Vector3.Distance(r.bounds.center, position) < 1.5f && r.bounds.extents.magnitude < 2f
                                          || self != null && r.transform.IsChildOf(self.transform)))
                .ToList();
            foreach (var r in hidden) r.enabled = false;

            Census(camera, Path.Combine(outDir, name + ".census.txt"));

            // The render scale: URP scales a camera that renders into a texture too, and on the Quest (XR on) the
            // result was the lower left 80% of the view stretched over the image (2026-11-01, renderScale 0.8). Shots
            // render at scale 1 into a texture that much smaller, stretched to Size afterwards: the eye's pixel count,
            // the right framing. The scale stays at 1 from one shot to the next: each change reallocates the XR eye
            // textures (switching it around every render did that 844 times in one run, 15 s a shot, then the game died)
            var renderScale = HoldRenderScale();
            var scaledSize = Mathf.Clamp(Mathf.RoundToInt(Size * renderScale), 64, Size * 2);
            var rt = new RenderTexture(scaledSize, scaledSize, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            camera.targetTexture = rt;
            // A few frames for the view to settle (LOD fades, shadows, streaming), then the shot
            for (var i = 0; i < 3; i++)
            {
                camera.Render();
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.5f);
            camera.Render();
            var shotOcclusionUsed = camera.useOcclusionCulling;
            // What was really rendered: the view and projection matrices the shot used
            var shotPosition = camera.cameraToWorldMatrix.GetColumn(3);
            var shotFov = 2f * Mathf.Atan(1f / camera.projectionMatrix.m11) * Mathf.Rad2Deg;
            var shotNear = camera.nearClipPlane;
            var shotFar = camera.farClipPlane;
            var full = rt;
            if (scaledSize != Size)
            {
                full = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGB32);
                rt.filterMode = FilterMode.Bilinear;
                Graphics.Blit(rt, full);
            }
            var previous = RenderTexture.active;
            RenderTexture.active = full;
            var image = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            RenderTexture.active = previous;
            if (full != rt)
            {
                full.Release();
                UnityEngine.Object.Destroy(full);
            }
            var pixels = image.GetPixels32();
            for (var i = 0; i < pixels.Length; i++) pixels[i].a = 255;
            image.SetPixels32(pixels);
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
            foreach (var r in hidden.Where(r => r != null)) r.enabled = true;
            camera.targetTexture = null;
            rt.Release();
            UnityEngine.Object.Destroy(rt);
            UnityEngine.Object.Destroy(go);
            QuestPerformance.ShotHold = false;

            var info = new StringBuilder();
            info.AppendLine(FormattableString.Invariant($"pose {name} {position.x:F3} {position.y:F3} {position.z:F3} {yaw:F1} {pitch:F1}"));
            info.AppendLine($"platform {Application.platform} {SystemInfo.graphicsDeviceType} unity {Application.unityVersion} game {Application.version}");
            info.AppendLine($"scenes {string.Join(", ", Enumerable.Range(0, SceneManager.sceneCount).Select(i => SceneManager.GetSceneAt(i).name))}");
            var manager = Static("DayNightManager", "instance");
            if (manager is UnityEngine.Object o && o != null)
                info.AppendLine(FormattableString.Invariant($"time {(float)Member(manager, "timeOfDay"):F2}"));
            info.AppendLine($"camera far {main.farClipPlane:F0} mask {main.cullingMask:X} post {mainData.renderPostProcessing} aa {mainData.antialiasing} " +
                            $"occlusion main {main.useOcclusionCulling} shot {shotOcclusionUsed} layer cull {LayerCull(main)}");
            info.AppendLine(FormattableString.Invariant(
                $"shot camera at {shotPosition.x:F3} {shotPosition.y:F3} {shotPosition.z:F3} fov {shotFov:F1} near {shotNear:F2} far {shotFar:F0}"));
            var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            info.AppendLine(string.Join(" ",
                FormattableString.Invariant($"quality lodBias {QualitySettings.lodBias:F2} maxLOD {QualitySettings.maximumLODLevel}"),
                FormattableString.Invariant($"textures {QualitySettings.globalTextureMipmapLimit}"),
                FormattableString.Invariant($"renderScale {renderScale:F2} (shot {scaledSize} px stretched to {Size})"),
                FormattableString.Invariant($"msaa {(pipeline != null ? pipeline.msaaSampleCount : 0)} hdr {pipeline != null && pipeline.supportsHDR}"),
                FormattableString.Invariant($"shadows {(pipeline != null ? pipeline.shadowDistance : 0f):F0} m")));
            FrameTimingManager.CaptureFrameTimings();
            var timings = new FrameTiming[30];
            var count = (int)FrameTimingManager.GetLatestTimings((uint)timings.Length, timings);
            if (count > 0)
                info.AppendLine(FormattableString.Invariant(
                    $"frame cpu {timings.Take(count).Average(t => t.cpuFrameTime):F1} main {timings.Take(count).Average(t => t.cpuMainThreadFrameTime):F1} gpu {timings.Take(count).Average(t => t.gpuFrameTime):F1} ms ({count})"));
            File.WriteAllText(Path.Combine(outDir, name + ".txt"), info.ToString());
            Note($"shot {name}");
        }
    }
}
