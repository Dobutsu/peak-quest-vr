using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace PeakQuest
{
    /// <summary>
    /// What a Pico headset needs on top of the Quest build (docs/pico.md), plus two things any headset gets:
    ///
    /// The light profile. A Pico 4 (XR2 Gen 1, Adreno 650) ran the main menu at 20-24 fps, GPU-bound (PxrMetric
    /// FrmGpu 36-40 ms, CPU 6 ms) with the Quest 3's settings. On a Pico other than the 4 Ultra this switches, before the first frame,
    /// to a lighter render: render scale 0.7, MSAA 1x, no real-time shadows. MSAA is set before the first frame only:
    /// switching it while the game runs breaks the on-tile frame (QuestPerformance.Msaa). The values can be changed
    /// without a rebuild in files/pico-profile.txt, read at every start, one "key=value" a line:
    ///   scale=0.7      render scale (QuestPerformance.RenderScale)
    ///   msaa=1         1, 2 or 4
    ///   shadows=0      the shadow distance in metres (0: none)
    ///   force=1        apply the profile on any device (to try it on a Quest); force=0 never
    ///
    /// No Steam login, no dead end. Photon refuses a peer without a Steam ticket (02.11), so with no login saved the
    /// main menu opens "Failed to connect", and its buttons (PLAY, STEAM) only show once connected or offline. A
    /// tester's Pico 4 stayed there (13.11). With no login this presses PLAY OFFLINE itself: the menu's buttons come,
    /// STEAM among them, and a login restarts the game onto the online path.
    ///
    /// The UI's selections in the log: every change of the selected UI object ("[QuestPico] ui ..."), to tell from a
    /// tester's log whether the controllers' pointer reaches the menus at all.
    /// </summary>
    public class QuestPico : MonoBehaviour
    {
        private static QuestPico instance;

        /// <summary>The profile applied at this start (null: none)</summary>
        public static string Profile { get; private set; }
        private static float profileShadows = -1f;

        private float nextCheck;
        private bool offlinePressed;
        private GameObject lastSelected;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            ApplyProfile();
            var go = new GameObject("PeakQuest Pico");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            instance = go.AddComponent<QuestPico>();
            SceneManager.sceneLoaded += (_, _) => instance.offlinePressed = false;
        }

        private static bool IsPico => SystemInfo.deviceModel.IndexOf("pico", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>A Pico 4 / 4 Pro (XR2 Gen 1, Adreno 650); a Pico 4 Ultra has an Adreno 740, the Quest 3's class,
        /// and keeps the Quest's settings. Any other Pico GPU gets the light profile too</summary>
        private static bool IsUltra => SystemInfo.graphicsDeviceName.Contains("740");

        private static void ApplyProfile()
        {
            float scale = 0.7f, shadows = 0f;
            var msaa = 1;
            string force = null;
            var path = Path.Combine(Application.persistentDataPath, "pico-profile.txt");
            try
            {
                if (File.Exists(path))
                {
                    foreach (var raw in File.ReadAllLines(path))
                    {
                        var line = raw.Trim();
                        var eq = line.IndexOf('=');
                        if (line.StartsWith("#") || eq <= 0)
                            continue;
                        var key = line.Substring(0, eq).Trim().ToLowerInvariant();
                        var value = line.Substring(eq + 1).Trim();
                        switch (key)
                        {
                            case "scale": scale = Mathf.Clamp(float.Parse(value, CultureInfo.InvariantCulture), 0.4f, 1.2f); break;
                            case "msaa": msaa = int.Parse(value, CultureInfo.InvariantCulture); break;
                            case "shadows": shadows = Mathf.Max(0f, float.Parse(value, CultureInfo.InvariantCulture)); break;
                            case "force": force = value; break;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[QuestPico] {path}: {e.Message} (the defaults stay)");
            }
            if (msaa != 1 && msaa != 2 && msaa != 4)
                msaa = 1;

            var device = $"{SystemInfo.deviceModel}, {SystemInfo.graphicsDeviceName}";
            var apply = force == "1" || (force != "0" && IsPico && !IsUltra);
            if (!apply)
            {
                Debug.Log($"[QuestPico] no light profile ({device}{(force == "0" ? ", force=0" : "")})");
                return;
            }

            QuestPerformance.RenderScale = scale;
            QuestPerformance.FrameMsaa = msaa;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset asset)
            {
                asset.renderScale = scale;
                asset.msaaSampleCount = msaa;
                asset.shadowDistance = shadows;
            }
            profileShadows = shadows;
            Profile = string.Format(CultureInfo.InvariantCulture, "scale {0}, MSAA {1}x, shadows {2} m", scale, msaa, shadows);
            Debug.Log($"[QuestPico] light profile ({device}{(force == "1" ? ", force=1" : "")}): {Profile}");
        }

        private void Update()
        {
            LogSelection();
            if (Time.unscaledTime < nextCheck)
                return;
            nextCheck = Time.unscaledTime + 0.5f;
            KeepShadows();
            PlayOfflineWithoutLogin();
        }

        /// <summary>The game's graphics settings may set the shadow distance again after the start. Kept at 0 only: a
        /// distance above 0 is left to the rest once set, since QuestStaticShadows sets 0 itself in the Airport (its
        /// baked map) and puts the distance back when it leaves (the Airport keeps its baked shadows at 0 too: the bake
        /// sets its own distance for the moment it renders)</summary>
        private static void KeepShadows()
        {
            if (profileShadows == 0f && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset asset
                && asset.shadowDistance != profileShadows)
            {
                Debug.Log($"[QuestPico] shadow distance was set to {asset.shadowDistance} m, back to {profileShadows} m");
                asset.shadowDistance = profileShadows;
            }
        }

        private void LogSelection()
        {
            var system = EventSystem.current;
            var selected = system ? system.currentSelectedGameObject : null;
            if (selected == lastSelected)
                return;
            lastSelected = selected;
            if (selected)
                Debug.Log($"[QuestPico] ui {PathOf(selected.transform)}");
        }

        private static string PathOf(Transform t)
        {
            var path = t.name;
            for (var p = t.parent; p != null; p = p.parent)
                path = p.name + "/" + path;
            return path;
        }

        /// <summary>"Failed to connect" with no Steam login: PLAY OFFLINE, as the modal's button does
        /// (MainMenuPageHandler.Update: PhotonNetwork.OfflineMode = true)</summary>
        private void PlayOfflineWithoutLogin()
        {
            if (offlinePressed)
                return;
            try
            {
                var backend = StaticValue("Steamworks.SteamBackend", "Current");
                if (backend == null || backend.GetType().Name != "OfflineSteamBackend")
                    return;   // logged in: the modal means a real network problem, the player decides
                if (!(StaticValue("Zorro.UI.Modal.Modal", "IsOpen") is bool open) || !open)
                    return;
                if (StaticValue("Photon.Pun.PhotonNetwork", "OfflineMode") is bool offline && offline)
                    return;
                var handlerType = FindType("MainMenuPageHandler");
                var handler = handlerType != null ? FindObjectOfType(handlerType) : null;
                var checking = handlerType?.GetField("m_checkingInternet", BindingFlags.Instance | BindingFlags.NonPublic);
                if (handler == null || checking == null || !(checking.GetValue(handler) is bool c) || !c)
                    return;   // another modal (the Steam login's)

                offlinePressed = true;
                FindType("Photon.Pun.PhotonNetwork").GetProperty("OfflineMode", BindingFlags.Static | BindingFlags.Public)
                    .SetValue(null, true);
                FindType("Zorro.UI.Modal.Modal").GetMethod("CloseModal", BindingFlags.Static | BindingFlags.Public)
                    .Invoke(null, null);
                Debug.Log("[QuestPico] no Steam login and \"Failed to connect\": PLAY OFFLINE pressed " +
                          "(log in from the main menu's STEAM button to play online)");
            }
            catch (Exception e)
            {
                offlinePressed = true;
                Debug.LogWarning($"[QuestPico] PLAY OFFLINE failed: {e}");
            }
        }

        private static object StaticValue(string typeName, string member)
        {
            var type = FindType(typeName);
            if (type == null)
                return null;
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var property = type.GetProperty(member, flags);
            if (property != null)
                return property.GetValue(null);
            return type.GetField(member, flags)?.GetValue(null);
        }

        private static readonly System.Collections.Generic.Dictionary<string, Type> Types = new();

        private static Type FindType(string name)
        {
            if (Types.TryGetValue(name, out var cached))
                return cached;
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType(name, false))
                .FirstOrDefault(t => t != null);
            Types[name] = type;
            return type;
        }
    }
}
