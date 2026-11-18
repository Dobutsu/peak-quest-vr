using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakQuest
{
    /// <summary>
    /// The studios' logos at the start (scene Pretitle) are on a canvas in Screen Space - Camera. In the headset that
    /// canvas followed the head (the user, 02.11): here it becomes a world-space panel in front of the player, as big
    /// as the PC's 60-degree view at its distance, so the logos stay in the room while the head moves. The scene's
    /// particles stand 4-6 m in front of the camera, and the black ones of the first 4 s (BG at 5.8 m, Hole at 5.0 m)
    /// write depth: a panel behind them (8 m until 17.11) lost the first logo, white on black, to a black screen (the
    /// user, 17.11; both eyes captured at the start: black with the hole's white ring, then the second logo). At 3.5 m
    /// the panel is in front of them.
    /// </summary>
    public sealed class QuestPretitle : MonoBehaviour
    {
        private const float Distance = 3.5f;
        private const float VerticalFov = 60f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded += (scene, _) =>
            {
                if (scene.name == "Pretitle")
                    new GameObject("PeakQuest Pretitle").AddComponent<QuestPretitle>();
            };
        }

        private readonly System.Collections.Generic.List<RectTransform> panels = new();

        /// <summary>At once, in the frame the scene loads: waiting 3 frames for the head's pose was 9 s on the first
        /// frames of the game, with the logo stuck to the eyes all that time (the user, 03.11, sp53)</summary>
        private void Awake()
        {
            var cam = Camera.main;
            if (cam == null || !UnityEngine.XR.XRSettings.enabled)
            {
                Destroy(gameObject);
                return;
            }
            TrackHead(cam);
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas || canvas.renderMode != RenderMode.ScreenSpaceCamera)
                    continue;
                var rt = (RectTransform)canvas.transform;
                var size = rt.rect.size;
                if (size.y < 1f)
                    size = new Vector2(3200f, 1800f);
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = cam;
                rt.sizeDelta = size;
                var height = 2f * Distance * Mathf.Tan(VerticalFov * 0.5f * Mathf.Deg2Rad);
                rt.localScale = Vector3.one * (height / size.y);
                panels.Add(rt);
                Debug.Log($"[QuestPretitle] '{canvas.name}' {size.x:F0}x{size.y:F0} -> world space, {height:F1} m high at {Distance} m");
                PlainLogos(canvas);
            }
            if (panels.Count == 0)
            {
                Debug.Log("[QuestPretitle] no screen-space canvas found");
                Destroy(gameObject);
                return;
            }
            Place(cam, "at load");
            Hold(true);
        }

        /// <summary>The first logo (Landfall and Aggro, white on black) is drawn with LogoMESH, the game's
        /// GD/UIScreenMesh (a pull and streak effect worked out in screen space): on the world-space panel nothing of
        /// it showed in either eye (17.11, sp106r-ht: black with the hole's ring, the logo's time rewound and the
        /// panel in front of the particles), while the second logo, on the default UI material, shows. Those images
        /// get the default UI material: the logo is seen, without the effect</summary>
        private static void PlainLogos(Canvas canvas)
        {
            var n = 0;
            foreach (var graphic in canvas.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
            {
                var material = graphic.material;
                if (material == null || material.shader == null || material.shader.name != "GD/UIScreenMesh")
                    continue;
                graphic.material = null;
                n++;
            }
            if (n > 0)
                Debug.Log($"[QuestPretitle] {n} logo image(s) off GD/UIScreenMesh, on the default UI material");
        }

        /// <summary>The Pretitle's camera has no MainCamera component, so PeakVR's MainCameraPatch builds no rig for it:
        /// nothing moved the camera with the head, and the whole scene (logos, sharps, hole) stayed fixed to the eyes
        /// whatever was done with the canvas (the user, 03.11, sp61: the logo still stuck to the face; the log had the
        /// head at the scene's (0, 1, -10) all along). The same rig as PeakVR's: the camera under a parent at its
        /// pose, driven by the headset's centre eye</summary>
        private static void TrackHead(Camera cam)
        {
            if (cam.GetComponent<UnityEngine.SpatialTracking.TrackedPoseDriver>() != null)
                return;
            var rig = new GameObject("PeakQuest Pretitle Rig").transform;
            Origin = cam.transform.position;
            OriginRotation = cam.transform.rotation;
            rig.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
            SceneManager.MoveGameObjectToScene(rig.gameObject, cam.gameObject.scene);
            cam.transform.SetParent(rig, false);
            cam.transform.localPosition = Vector3.zero;
            cam.transform.localRotation = Quaternion.identity;
            cam.stereoTargetEye = StereoTargetEyeMask.Both;
            cam.nearClipPlane = 0.05f;
            var driver = cam.gameObject.AddComponent<UnityEngine.SpatialTracking.TrackedPoseDriver>();
            driver.SetPoseSource(UnityEngine.SpatialTracking.TrackedPoseDriver.DeviceType.GenericXRDevice,
                UnityEngine.SpatialTracking.TrackedPoseDriver.TrackedPose.Center);
            driver.trackingType = UnityEngine.SpatialTracking.TrackedPoseDriver.TrackingType.RotationAndPosition;
            driver.updateType = UnityEngine.SpatialTracking.TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            Debug.Log($"[QuestPretitle] camera '{cam.name}' tracked: rig at {rig.position}");
        }

        /// <summary>Once more when the head's pose has come (PeakVR's rig and tracking, a few frames in)</summary>
        private IEnumerator Start()
        {
            var since = Time.realtimeSinceStartup;
            var cam = Camera.main;
            while (cam != null && cam.transform.localPosition.sqrMagnitude < 0.0001f && Time.realtimeSinceStartup - since < 15f)
                yield return null;
            for (var i = 0; i < 3; i++)
                yield return null;
            if (cam != null)
            {
                Recenter(cam);
                Place(cam, "with the head's pose");
            }
            // the system's own loading view fades out over the game's first focused frames (17.11, sp105r-ht: the
            // hole's ring over the system's sky in a capture just after focus)
            yield return new WaitForSecondsRealtime(HoldAfterPose);
            Hold(false);
            Destroy(gameObject);
        }

        private const float HoldAfterPose = 1f;

        /// <summary>The logos' animation (Logo Combine, 8.5 s: the first logo, white on black, for its first 4 s)
        /// starts with the scene, and the headset shows the game only once its XR session is focused, after the start's
        /// long frames (17.11, sp104r-ht: the scene at 6.0 s, a 6.1 s and a 1.1 s frame, focus 1.4 s after the
        /// scene): the first logo went by mostly unseen (the user, 17.11: a black screen, then the second logo).
        /// sp107r-sp108r rewound the logos 1.5 s after the head's pose, which the user saw as the logo starting, being
        /// cut and starting again (17.11, sp108r). Now they are held at their first frame from the scene's load
        /// (animators stopped, the scene's sounds and particles paused) and let go once, a second after the head's
        /// pose. Pretitle loads the title 11 s after its start, so up to about 1 s of the second logo's end can go</summary>
        private void Hold(bool on)
        {
            var n = 0;
            foreach (var animator in FindObjectsByType<Animator>(FindObjectsSortMode.None))
            {
                if (animator.gameObject.scene.name != "Pretitle" || animator.runtimeAnimatorController == null)
                    continue;
                animator.speed = on ? 0f : 1f;
                n++;
            }
            foreach (var source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            {
                if (source.gameObject.scene.name != "Pretitle")
                    continue;
                if (on && source.isPlaying)
                {
                    source.Pause();
                    pausedSounds.Add(source);
                }
            }
            if (!on)
            {
                foreach (var source in pausedSounds)
                    if (source != null)
                        source.UnPause();
            }
            foreach (var system in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
            {
                if (system.gameObject.scene.name != "Pretitle" || system.transform.parent?.GetComponentInParent<ParticleSystem>() != null)
                    continue;
                if (on && system.isPlaying)
                {
                    system.Pause(true);
                    pausedParticles.Add(system);
                }
            }
            if (!on)
            {
                foreach (var system in pausedParticles)
                    if (system != null)
                        system.Play(true);
            }
            Debug.Log(on
                ? $"[QuestPretitle] logos held: {n} animator(s), {pausedSounds.Count} sound(s), {pausedParticles.Count} particle system(s)"
                : $"[QuestPretitle] logos let go, {Time.realtimeSinceStartup:F1} s");
            if (!on)
            {
                pausedSounds.Clear();
                pausedParticles.Clear();
            }
        }

        private readonly System.Collections.Generic.List<AudioSource> pausedSounds = new();
        private readonly System.Collections.Generic.List<ParticleSystem> pausedParticles = new();

        /// <summary>The eyes where the PC camera was and looking its way, wherever the player stands in the room and
        /// faces at start: the rig turned about the head by the yaw between them, then moved by the offset</summary>
        private static void Recenter(Camera cam)
        {
            var head = cam.transform;
            var rig = head.parent;
            if (rig == null || rig.name != "PeakQuest Pretitle Rig")
                return;
            var look = head.forward;
            look.y = 0f;
            var want = rig.forward;
            want.y = 0f;
            if (look.sqrMagnitude > 0.001f && want.sqrMagnitude > 0.001f)
                rig.RotateAround(head.position, Vector3.up, Vector3.SignedAngle(look, want, Vector3.up));
            rig.position += Origin - head.position;
            Debug.Log($"[QuestPretitle] recentred: head {head.position}, looking {head.forward}");
        }

        private static Vector3 Origin;
        private static Quaternion OriginRotation;

        private void Place(Camera cam, string when)
        {
            var head = cam.transform;
            // Straight ahead the way the PC camera looked (where the particles are), at the eyes' height
            var forward = OriginRotation * Vector3.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude < 0.001f ? Vector3.forward : forward.normalized;
            foreach (var rt in panels)
                if (rt != null)
                    rt.SetPositionAndRotation(head.position + forward * Distance, Quaternion.LookRotation(forward, Vector3.up));
            Debug.Log($"[QuestPretitle] {panels.Count} panel(s) placed {when}: head {head.position}, {Time.frameCount} frames, {Time.realtimeSinceStartup:F1} s");
        }
    }
}
