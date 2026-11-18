using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PeakQuest
{
    /// <summary>
    /// The Airport's photo booth (AirportPhotoboothKiosk.PhotoboothRoutine) takes 4 photos into RenderTextures, then
    /// shows them as a strip on FinishedPhotoCanvas for 5 s and asks Steam for a screenshot of the screen at +3 s. That
    /// canvas is Screen Space Overlay, which the headset never draws, and the Steam stand-in's TriggerScreenshot does
    /// nothing: the strip never showed (the user, 04.11, task A3). Here the canvas becomes a world-space card in front
    /// of the player while the game shows it (drawn over the booth's walls, as PeakVR's menus), and the strip itself is
    /// rendered once into a picture saved to the headset's shared Pictures/PEAK (MediaStore, no permission needed for
    /// the app's own files), with a copy in the app's files/photos.
    /// </summary>
    public sealed class QuestPhotobooth : MonoBehaviour
    {
        /// <summary>How far in front of the eyes, how far below them, and how tall the strip (the canvas' "Photo"
        /// child, 904 of the canvas' 1080 reference units) stands</summary>
        public static float Distance = 0.8f, Below = 0.12f, Height = 0.42f;

        public static bool Save = true;

        private const int ZTestAlways = (int)CompareFunction.Always;
        private const int Queue = 3005;

        private sealed class Booth
        {
            public Component Kiosk;
            public GameObject CanvasObject;
            public bool Shown;
        }

        private Booth[] booths = Array.Empty<Booth>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded += (scene, _) =>
            {
                if (scene.name != "Airport")
                    return;
                var go = new GameObject("PeakQuest Photobooth");
                SceneManager.MoveGameObjectToScene(go, scene);
                go.AddComponent<QuestPhotobooth>();
            };
        }

        private static QuestPhotobooth instance;

        /// <summary>For a view script (call PeakQuest.QuestPhotobooth.Take): the local character into the first
        /// booth (behind its insidePlaneTf, on the floor), then the booth started as the player's interaction would.
        /// The strip shows ~17 s later</summary>
        public static void Take()
        {
            var booth = instance != null ? instance.booths.FirstOrDefault() : null;
            if (booth == null)
                throw new InvalidOperationException("no photo booth (not in the Airport?)");
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            var kiosk = booth.Kiosk;
            var plane = (Transform)kiosk.GetType().GetField("insidePlaneTf", all).GetValue(kiosk);
            var characterType = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Character")).First(t => t != null);
            var character = (Component)characterType.GetField("localCharacter", all).GetValue(null)
                            ?? throw new InvalidOperationException("no local character");
            var inside = plane.position + Vector3.left * 0.7f;
            if (Physics.Raycast(inside + Vector3.up * 1.5f, Vector3.down, out var floor, 5f, ~0, QueryTriggerInteraction.Ignore))
                inside = floor.point + Vector3.up * 1f;
            characterType.GetMethod("WarpPlayer", all).Invoke(character, new object[] { inside, false });
            Debug.Log($"[QuestPhotobooth] Take: kiosk at {kiosk.transform.position}, inside plane at {plane.position}, character to {inside}");
            instance.StartCoroutine(Interact(kiosk, character));
        }

        private static IEnumerator Interact(Component kiosk, Component character)
        {
            yield return new WaitForSeconds(1f);
            kiosk.GetType().GetMethod("Interact", BindingFlags.Public | BindingFlags.Instance).Invoke(kiosk, new object[] { character });
            Debug.Log("[QuestPhotobooth] Take: started");
        }

        private void Start()
        {
            instance = this;
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("AirportPhotoboothKiosk")).FirstOrDefault(t => t != null);
            if (type == null)
            {
                Debug.Log("[QuestPhotobooth] no AirportPhotoboothKiosk type");
                Destroy(this);
                return;
            }
            var canvasField = type.GetField("photoCanvas", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            booths = FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Cast<Component>()
                .Select(k => new Booth { Kiosk = k, CanvasObject = canvasField?.GetValue(k) as GameObject })
                .Where(b => b.CanvasObject != null)
                .ToArray();
            foreach (var b in booths)
                Debug.Log($"[QuestPhotobooth] booth '{b.Kiosk.name}', strip canvas '{b.CanvasObject.name}'");
            if (booths.Length == 0)
                Destroy(this);
        }

        private void LateUpdate()
        {
            foreach (var booth in booths)
            {
                if (booth.CanvasObject == null)
                    continue;
                var active = booth.CanvasObject.activeInHierarchy;
                if (active && !booth.Shown)
                {
                    booth.Shown = true;
                    Show(booth);
                }
                else if (!active)
                {
                    booth.Shown = false;
                }
            }
        }

        private void Show(Booth booth)
        {
            var canvas = booth.CanvasObject.GetComponent<Canvas>();
            var cam = Camera.main;
            if (canvas == null || cam == null || !UnityEngine.XR.XRSettings.enabled)
                return;
            var rt = (RectTransform)canvas.transform;
            if (canvas.renderMode != RenderMode.WorldSpace)
            {
                var scaler = canvas.GetComponent<CanvasScaler>();
                var size = scaler != null && scaler.referenceResolution.y > 1f ? scaler.referenceResolution : new Vector2(1920f, 1080f);
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = cam;
                rt.sizeDelta = size;
                rt.localScale = Vector3.one * (Height / (size.y * 904f / 1080f));
                // The dark full-screen backing: in the room it would be a dark board behind the strip
                var bg = rt.Find("BG");
                if (bg != null && bg.TryGetComponent<Graphic>(out var backing))
                    backing.enabled = false;
                foreach (var graphic in canvas.GetComponentsInChildren<Graphic>(true))
                    OverEverything(graphic);
                // The canvas is on layer 27 (an overlay ignores layers): on UI the main camera draws it, and in URP's
                // own transparent pass, where its ZTest Always holds (QuestTransparents forces LessEqual on the rest)
                var ui = LayerMask.NameToLayer("UI");
                if (ui >= 0)
                    foreach (var t in canvas.GetComponentsInChildren<Transform>(true))
                        t.gameObject.layer = ui;
                Debug.Log($"[QuestPhotobooth] '{canvas.name}' {size.x:F0}x{size.y:F0} -> world space, {Height:F2} m strip at {Distance:F2} m");
            }
            var head = cam.transform;
            var forward = head.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude < 0.001f ? Vector3.forward : forward.normalized;
            var position = head.position + forward * Distance + Vector3.down * Below;
            // The canvas faces away from its viewer: the eyes look along its forward
            rt.SetPositionAndRotation(position, Quaternion.LookRotation(position - head.position, Vector3.up));
            Debug.Log($"[QuestPhotobooth] strip shown at {position}, head {head.position}");
            if (Save)
                StartCoroutine(SaveStrip(canvas));
        }

        /// <summary>ZTest Always and a queue above the world's transparents, on a copy of the graphic's material (the
        /// booth's walls stand closer than the card)</summary>
        private static void OverEverything(Graphic graphic)
        {
            Material material;
            if (graphic is TMPro.TMP_Text text)
            {
                material = text.fontMaterial;
            }
            else
            {
                var source = graphic.material != null ? graphic.material : graphic.defaultMaterial;
                if (source == null)
                    return;
                material = new Material(source) { name = source.name + " (PeakQuest photobooth)" };
                graphic.material = material;
            }
            if (material == null)
                return;
            material.SetInt("unity_GUIZTestMode", ZTestAlways);
            material.SetInt("_ZTestMode", ZTestAlways);
            material.renderQueue = Queue;
        }

        /// <summary>The strip ("Photo": its border, the 4 photos and the logo) rendered by an orthographic camera
        /// that sees only the canvas, read back and written as a PNG</summary>
        private IEnumerator SaveStrip(Canvas canvas)
        {
            // The canvas fades in: taken in its second frame the strip came out almost white (sp64). The PC's Steam
            // screenshot is taken at +3 s
            yield return new WaitForSeconds(2.5f);
            if (canvas == null || !canvas.isActiveAndEnabled)
                yield break;
            var strip = canvas.transform.Find("Photo") as RectTransform ?? (RectTransform)canvas.transform;
            var frame = strip.Find("Border") as RectTransform ?? strip.Find("Image") as RectTransform ?? strip;
            var corners = new Vector3[4];
            frame.GetWorldCorners(corners);
            var width = Vector3.Distance(corners[0], corners[3]);
            var height = Vector3.Distance(corners[0], corners[1]);
            if (width < 0.001f || height < 0.001f)
            {
                Debug.Log("[QuestPhotobooth] the strip has no size, not saved");
                yield break;
            }
            const int pixelHeight = 1600;
            var pixelWidth = Mathf.RoundToInt(pixelHeight * width / height);
            var target = new RenderTexture(pixelWidth, pixelHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "PeakQuest photo strip" };
            target.Create();
            var shot = new GameObject("PeakQuest photo strip camera").AddComponent<Camera>();
            try
            {
                // The canvas' own layer (UI): our renderer leaves only the UI layers to URP's transparent pass. A thin
                // box just in front of the card, so the hand's HUD and the like on that layer stay out
                var centre = (corners[0] + corners[2]) * 0.5f;
                shot.enabled = false;
                shot.stereoTargetEye = StereoTargetEyeMask.None;
                shot.orthographic = true;
                shot.orthographicSize = height * 0.5f;
                shot.aspect = width / height;
                shot.nearClipPlane = 0.01f;
                shot.farClipPlane = 0.3f;
                shot.cullingMask = 1 << canvas.gameObject.layer;
                shot.clearFlags = CameraClearFlags.SolidColor;
                shot.backgroundColor = Color.white;
                shot.transform.SetPositionAndRotation(centre - canvas.transform.forward * 0.05f, canvas.transform.rotation);
                shot.targetTexture = target;
                shot.Render();
            }
            finally
            {
                shot.targetTexture = null;
                Destroy(shot.gameObject);
            }
            var request = AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32);
            yield return new WaitUntil(() => request.done);
            var format = target.graphicsFormat;
            Destroy(target);
            if (request.hasError)
            {
                Debug.LogWarning("[QuestPhotobooth] read back failed, not saved");
                yield break;
            }
            var pixels = request.GetData<byte>().ToArray();
            byte[] png = null;
            Exception failed = null;
            var encoding = new System.Threading.Thread(() =>
            {
                try
                {
                    // The UI's blending leaves the alpha below 1 where it draws: the picture is opaque
                    for (var i = 3; i < pixels.Length; i += 4)
                        pixels[i] = 255;
                    png = ImageConversion.EncodeArrayToPNG(pixels, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB, (uint)pixelWidth, (uint)pixelHeight);
                }
                catch (Exception e)
                {
                    failed = e;
                }
            });
            encoding.Start();
            yield return new WaitUntil(() => !encoding.IsAlive);
            if (png == null)
            {
                Debug.LogWarning($"[QuestPhotobooth] PNG encoding failed: {failed}");
                yield break;
            }
            var name = $"PEAK-photobooth-{DateTime.Now:yyyyMMdd-HHmmss}.png";
            try
            {
                var dir = Path.Combine(Application.persistentDataPath, "photos");
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, name), png);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[QuestPhotobooth] files/photos: {e.Message}");
            }
            var where = ToPictures(name, png);
            Debug.Log($"[QuestPhotobooth] strip {pixelWidth}x{pixelHeight} ({format}, {png.Length / 1024} KB) saved: {where}");
        }

        /// <summary>Pictures/PEAK on the shared storage through MediaStore (Android 10+: an app may add its own media
        /// there without a storage permission)</summary>
        private static string ToPictures(string name, byte[] png)
        {
            if (Application.platform != RuntimePlatform.Android)
                return "not Android";
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var resolver = activity.Call<AndroidJavaObject>("getContentResolver");
                using var values = new AndroidJavaObject("android.content.ContentValues");
                values.Call("put", "_display_name", name);
                values.Call("put", "mime_type", "image/png");
                values.Call("put", "relative_path", "Pictures/PEAK");
                using var media = new AndroidJavaClass("android.provider.MediaStore$Images$Media");
                using var collection = media.GetStatic<AndroidJavaObject>("EXTERNAL_CONTENT_URI");
                using var item = resolver.Call<AndroidJavaObject>("insert", collection, values);
                if (item == null)
                    return "MediaStore refused the insert";
                using var stream = resolver.Call<AndroidJavaObject>("openOutputStream", item);
                var bytes = new sbyte[png.Length];
                Buffer.BlockCopy(png, 0, bytes, 0, png.Length);
                stream.Call("write", bytes);
                stream.Call("close");
                return $"Pictures/PEAK/{name} ({item.Call<string>("toString")})";
            }
            catch (Exception e)
            {
                return $"MediaStore failed: {e.Message}";
            }
        }
    }
}
