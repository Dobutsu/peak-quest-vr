using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PeakQuest
{
    /// <summary>
    /// On-device snapshot and remote control for testing on the Quest, where adb screencap sees nothing. Idle until
    /// asked through files in persistentDataPath (/sdcard/Android/data/io.peakvr.quest/files; scripts/quest-diag.sh).
    /// Ported from the Lethal Company port without its game-specific commands:
    ///   diag-request  -> diag/&lt;time&gt;/screen.png, rt-*.png (cameras' render textures), report.txt (scenes, cameras,
    ///                    the clickable buttons with their labels)
    ///   ui-click      -> clicks the active button whose name, path or label contains the file's text
    ///   invoke        -> "Type.Method [args]": calls the method on the first live object of that type (an active one
    ///                    first, else an inactive one; or a static method); "Type.?" logs the fields of that object
    ///                    instead
    ///   hide          -> switches off (or back on) the renderers whose path contains the file's text
    ///   views-request -> a PeakViews script (fixed views, the same as on the PC) -> views/out/ (scripts/peak_views.py)
    /// </summary>
    public class QuestDiagnostics : MonoBehaviour
    {
        private string requestPath, clickPath, invokePath, hidePath, viewsPath, outputRoot;
        private bool viewsRunning;
        private string pendingClick;
        private float pendingSince;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var go = new GameObject("PeakQuest Diagnostics");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<QuestDiagnostics>();
        }

        private void Awake()
        {
            requestPath = Path.Combine(Application.persistentDataPath, "diag-request");
            clickPath = Path.Combine(Application.persistentDataPath, "ui-click");
            invokePath = Path.Combine(Application.persistentDataPath, "invoke");
            hidePath = Path.Combine(Application.persistentDataPath, "hide");
            viewsPath = Path.Combine(Application.persistentDataPath, "views-request");
            outputRoot = Path.Combine(Application.persistentDataPath, "diag");
            StartCoroutine(Poll());
        }

        private IEnumerator Poll()
        {
            var wait = new WaitForSecondsRealtime(0.5f);
            while (true)
            {
                yield return wait;
                // A click waits up to 30 s for its button (scenes load slowly); the file goes once it is done
                if (File.Exists(clickPath))
                {
                    var text = File.ReadAllText(clickPath).Trim();
                    if (text != pendingClick) { pendingClick = text; pendingSince = Time.realtimeSinceStartup; }
                    if (Click(text, Time.realtimeSinceStartup - pendingSince > 30f))
                    {
                        File.Delete(clickPath);
                        pendingClick = null;
                    }
                }
                if (File.Exists(invokePath))
                {
                    var text = File.ReadAllText(invokePath).Trim();
                    File.Delete(invokePath);
                    Invoke(text);
                }
                if (File.Exists(hidePath))
                {
                    var text = File.ReadAllText(hidePath).Trim();
                    File.Delete(hidePath);
                    foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => PathOf(r.transform).Contains(text)))
                    {
                        r.enabled = !r.enabled;
                        Debug.Log($"[QuestDiagnostics] {PathOf(r.transform)} {(r.enabled ? "shown" : "hidden")}");
                    }
                }
                if (!viewsRunning && File.Exists(viewsPath))
                {
                    var script = File.ReadAllLines(viewsPath).ToList();
                    File.Delete(viewsPath);
                    StartCoroutine(RunViews(script));
                }
                if (File.Exists(requestPath))
                {
                    File.Delete(requestPath);
                    yield return Snapshot();
                }
            }
        }

        private IEnumerator RunViews(List<string> script)
        {
            viewsRunning = true;
            var output = Path.Combine(Application.persistentDataPath, "views", "out");
            if (Directory.Exists(output))
                Directory.Delete(output, true);
            yield return PeakViews.Run(script, output, message => Debug.Log($"[PeakViews] {message}"));
            viewsRunning = false;
        }

        private static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

        private static string Label(Component c)
        {
            var tmp = c.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null) return tmp.text;
            var legacy = c.GetComponentInChildren<Text>(true);
            return legacy != null ? legacy.text : "";
        }

        /// <summary>True when done: clicked, or given up (<paramref name="last"/>)</summary>
        private static bool Click(string what, bool last)
        {
            var buttons = FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b => b.isActiveAndEnabled && b.interactable).ToList();
            var match = buttons.FirstOrDefault(b => b.name.Equals(what, StringComparison.OrdinalIgnoreCase))
                        ?? buttons.FirstOrDefault(b => PathOf(b.transform).IndexOf(what, StringComparison.OrdinalIgnoreCase) >= 0)
                        ?? buttons.FirstOrDefault(b => Label(b).IndexOf(what, StringComparison.OrdinalIgnoreCase) >= 0);
            if (match == null)
            {
                if (last) Debug.Log($"[QuestDiagnostics] no active button matches '{what}'");
                return last;
            }
            Debug.Log($"[QuestDiagnostics] click {PathOf(match.transform)} ('{Label(match).Trim()}')");
            match.onClick.Invoke();
            return true;
        }

        /// <summary>"Type.Method [args]": the first live object of that type (or a static method), arguments parsed to
        /// the method's parameter types (int, float, bool, string), matched by name and argument count</summary>
        private static void Invoke(string what)
        {
            var words = what.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var head = words.Length > 0 ? words[0] : "";
            var args = words.Skip(1).ToArray();
            var dot = head.LastIndexOf('.');
            var typeName = dot > 0 ? head.Substring(0, dot) : head;
            var methodName = dot > 0 ? head.Substring(dot + 1) : "";
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return Type.EmptyTypes; } })
                .FirstOrDefault(t => t.Name == typeName || t.FullName == typeName);
            var info = type?.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static)
                .FirstOrDefault(m => m.Name == methodName && m.GetParameters().Length == args.Length);
            // An active object first, else an inactive one (the pause menu's pages while it is closed)
            UnityEngine.Object target = null;
            if (type != null && typeof(UnityEngine.Object).IsAssignableFrom(type))
            {
                target = FindFirstObjectByType(type);
                if (target == null) target = FindFirstObjectByType(type, FindObjectsInactive.Include);
            }
            if (methodName == "?" && type != null)
            {
                Dump(type, target);
                return;
            }
            if (info == null || (!info.IsStatic && target == null))
            {
                Debug.Log($"[QuestDiagnostics] cannot invoke '{what}' (type {(type != null ? "found" : "missing")}, object {(target != null ? "found" : "missing")})");
                return;
            }
            var values = info.GetParameters().Select((p, i) => Convert.ChangeType(args[i], p.ParameterType, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            Debug.Log($"[QuestDiagnostics] invoke {type.FullName}.{methodName}({string.Join(", ", args)})");
            try { info.Invoke(info.IsStatic ? null : target, values); }
            catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>"Type.?": the fields of the first live object of that type (Unity objects: destroyed ones show null)</summary>
        private static void Dump(Type type, object target)
        {
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
            var lines = new List<string>();
            for (var t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
            foreach (var field in t.GetFields(flags | System.Reflection.BindingFlags.DeclaredOnly))
            {
                if (!field.IsStatic && target == null) continue;
                object value;
                try { value = field.GetValue(field.IsStatic ? null : target); }
                catch (Exception e) { value = e.GetType().Name; }
                var shown = value is UnityEngine.Object unityObject ? (unityObject != null ? unityObject.name : "null (Unity)") : value ?? "null";
                lines.Add($"  {field.Name} = {shown}");
            }
            Debug.Log($"[QuestDiagnostics] {type.FullName} ({(target != null ? "object found" : "statics only")}):\n{string.Join("\n", lines)}");
        }

        private static void RenderFlat(Camera camera, string path)
        {
            var rt = RenderTexture.GetTemporary(1024, 1024, 24, RenderTextureFormat.ARGB32);
            var target = camera.stereoTargetEye;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.targetTexture = rt;
            camera.Render();
            camera.targetTexture = null;
            camera.stereoTargetEye = target;
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var flat = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            flat.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(path, flat.EncodeToPNG());
            Destroy(flat);
        }

        private IEnumerator Snapshot()
        {
            var dir = Path.Combine(outputRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(dir);
            yield return new WaitForEndOfFrame();
            var screen = ScreenCapture.CaptureScreenshotAsTexture();
            // The camera clears to alpha 0; the display ignores alpha, a PNG viewer does not
            var pixels = screen.GetPixels32();
            for (var i = 0; i < pixels.Length; i++) pixels[i].a = 255;
            screen.SetPixels32(pixels);
            File.WriteAllBytes(Path.Combine(dir, "screen.png"), screen.EncodeToPNG());
            // In VR the screen is black: the headset's camera drawn once more, flat, into a texture
            var vr = Camera.allCameras.FirstOrDefault(c => c.targetTexture == null && c.stereoEnabled);
            if (vr != null)
            {
                RenderFlat(vr, Path.Combine(dir, $"flat-{vr.name}.png"));
                // Over grey: tells a picture that blends with what is behind from one that is cut away
                var (flags, background) = (vr.clearFlags, vr.backgroundColor);
                vr.clearFlags = CameraClearFlags.SolidColor;
                vr.backgroundColor = new Color(0.5f, 0.5f, 0.5f, 1f);
                RenderFlat(vr, Path.Combine(dir, $"flat-{vr.name}-grey.png"));
                (vr.clearFlags, vr.backgroundColor) = (flags, background);
            }
            Destroy(screen);

            var report = new StringBuilder();
            FrameTimingManager.CaptureFrameTimings();
            var timings = new FrameTiming[30];
            var count = (int)FrameTimingManager.GetLatestTimings((uint)timings.Length, timings);
            if (count > 0)
            {
                double cpu = 0, mainThread = 0, render = 0, gpu = 0;
                for (var i = 0; i < count; i++)
                {
                    cpu += timings[i].cpuFrameTime; mainThread += timings[i].cpuMainThreadFrameTime;
                    render += timings[i].cpuRenderThreadFrameTime; gpu += timings[i].gpuFrameTime;
                }
                report.AppendLine($"frame timings ({count}): cpu {cpu / count:F1} ms (main {mainThread / count:F1}, render {render / count:F1}), gpu {gpu / count:F1} ms");
            }
            report.AppendLine($"time {Time.realtimeSinceStartup:F1}s, fps {1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f):F0}, screen {Screen.width}x{Screen.height}");
            report.AppendLine($"fog {RenderSettings.fog} density {RenderSettings.fogDensity:F4} color {RenderSettings.fogColor} sky {(RenderSettings.skybox != null ? RenderSettings.skybox.name : "-")}");
            var main = Camera.main;
            if (main != null)
                foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.isActiveAndEnabled && l.type != LightType.Directional)
                             .OrderBy(l => Vector3.Distance(l.transform.position, main.transform.position)).Take(16))
                    report.AppendLine($"light {PathOf(light.transform)} {light.type} I {light.intensity:F3} range {light.range:F1} " +
                                      $"dist {Vector3.Distance(light.transform.position, main.transform.position):F1} shadows {light.shadows} layers {light.renderingLayerMask}");
            var stack = UnityEngine.Rendering.VolumeManager.instance.stack;
            var urpColor = stack?.GetComponent<UnityEngine.Rendering.Universal.ColorAdjustments>();
            if (urpColor != null) report.AppendLine($"urp stack: exposure {urpColor.postExposure.value:F2} active {urpColor.active}");
            for (var i = 0; i < SceneManager.sceneCount; i++)
                report.AppendLine($"scene {SceneManager.GetSceneAt(i).name}");
            var n = 0;
            foreach (var camera in Camera.allCameras)
            {
                var rt = camera.targetTexture;
                var e = camera.transform.eulerAngles;
                report.AppendLine($"pose {camera.name} | {camera.transform.position.x:F3} {camera.transform.position.y:F3} {camera.transform.position.z:F3} | {e.x:F1} {e.y:F1}");
                report.AppendLine($"camera {PathOf(camera.transform)} depth {camera.depth} mask {camera.cullingMask:X} " +
                                  (rt != null ? $"-> {rt.name} {rt.width}x{rt.height} {rt.graphicsFormat}" : "-> screen") +
                                  $" clear {camera.clearFlags} {camera.backgroundColor}");
                if (rt == null) continue;
                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                RenderTexture.active = previous;
                File.WriteAllBytes(Path.Combine(dir, $"rt-{n++}-{camera.name}.png"), tex.EncodeToPNG());
                Destroy(tex);
            }
            foreach (var g in FindObjectsByType<Graphic>(FindObjectsSortMode.None).Where(g => g.isActiveAndEnabled && !(g is TMP_Text) && !(g is Text)))
            {
                var size = g.rectTransform.rect.size;
                report.AppendLine($"graphic {PathOf(g.transform)} {g.GetType().Name} color {g.color} " +
                                  $"tex {(g.mainTexture != null ? g.mainTexture.name : "-")} mat {g.materialForRendering?.shader?.name} {size.x:F0}x{size.y:F0}");
            }
            // Texts within 5 m of the player's view (world-space HUD in VR), with the shader they draw with
            var eye = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isActiveAndEnabled && c.isRootCanvas))
                report.AppendLine($"canvas {PathOf(c.transform)} {c.renderMode} camera {(c.worldCamera != null ? c.worldCamera.name : "-")} " +
                                  $"at {c.transform.position} scale {c.transform.lossyScale.x:F4} layer {c.gameObject.layer} " +
                                  $"order {c.sortingLayerName}/{c.sortingOrder} {Vector3.Distance(c.transform.position, eye):F2} m");
            foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Where(t => t.isActiveAndEnabled && Vector3.Distance(t.transform.position, eye) < 5f))
            {
                var text = t.text ?? "";
                report.AppendLine($"text {PathOf(t.transform)} '{text.Substring(0, Math.Min(40, text.Length)).Replace('\n', ' ')}' " +
                                  $"shader {t.fontMaterial?.shader?.name} ({(t.fontMaterial != null && t.fontMaterial.shader != null && t.fontMaterial.shader.isSupported ? "ok" : "unsupported")}) " +
                                  $"font {t.font?.name} {Vector3.Distance(t.transform.position, eye):F2} m");
            }
            // Renderers around the view (few in the menus): what draws over what
            var near = FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer) &&
                                                                Vector3.Distance(r.bounds.center, eye) < 10f).Take(60);
            foreach (var r in near)
                report.AppendLine($"renderer {PathOf(r.transform)} {string.Join(", ", r.sharedMaterials.Where(m => m != null).Select(m => $"{m.name}:{m.shader.name}@{m.renderQueue}"))} " +
                                  $"bounds {r.bounds.center} {r.bounds.extents.magnitude:F1} {Vector3.Distance(r.bounds.center, eye):F2} m");
            // Memory by asset type, and the largest assets (development builds measure them)
            foreach (var type in new[] { typeof(Texture2D), typeof(Cubemap), typeof(Texture2DArray), typeof(RenderTexture), typeof(Mesh), typeof(AudioClip), typeof(AnimationClip), typeof(Shader), typeof(Font), typeof(Material) })
            {
                var assets = Resources.FindObjectsOfTypeAll(type);
                var sizes = assets.Select(a => (asset: a, size: UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(a))).OrderByDescending(x => x.size).ToList();
                report.AppendLine($"memory {type.Name}: {sizes.Count} assets, {sizes.Sum(x => x.size) / 1048576f:F0} MB");
                foreach (var (asset, size) in sizes.Take(12))
                    report.AppendLine($"  {size / 1048576f:F1} MB {asset.name}" + (asset is RenderTexture r ? $" {r.width}x{r.height} {r.graphicsFormat} {r.dimension} slices {r.volumeDepth} depth {r.depthStencilFormat} msaa {r.antiAliasing} vr {r.vrUsage} created {r.IsCreated()}" : asset is Texture t ? $" {t.width}x{t.height} {t.graphicsFormat} mips {t.mipmapCount}" : asset is Mesh m ? $" {m.vertexCount} verts readable {m.isReadable}" : asset is AudioClip c ? $" {c.length:F0} s {c.loadType}" : ""));
            }
            foreach (var b in FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b => b.isActiveAndEnabled))
                report.AppendLine($"button {PathOf(b.transform)} '{Label(b).Trim()}' {(b.interactable ? "" : "(disabled)")}");
            File.WriteAllText(Path.Combine(dir, "report.txt"), report.ToString());
            Debug.Log($"[QuestDiagnostics] snapshot {dir}");
        }
    }
}
