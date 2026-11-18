using System;
using System.IO;
using System.Threading.Tasks;
using PeakQuest.Steam;
using UnityEngine;

namespace PeakVR.Bootstrap
{
    /// <summary>
    /// Steam on the Quest (roadmap B2): the Steamworks.NET stand-in (tools/SteamShim) runs on its SteamKit2 backend
    /// when a Steam login is saved on the device, otherwise on its offline backend (a local identity, no lobbies, no
    /// Photon ticket: the game plays offline). The login is made in the main menu (<see cref="SteamMenu"/>) or copied
    /// from the Mac (scripts/quest-steam-login.sh). Before the first scene: the game's SteamManager calls SteamAPI.Init
    /// in its Awake, so a new login or a logout takes a restart. Android only, like this assembly.
    /// </summary>
    internal static class SteamSetup
    {
        private static string SessionPath => Path.Combine(Application.persistentDataPath, "steam-session.json");

        /// <summary>The backend the game runs on (SteamKitBackend or OfflineSteamBackend)</summary>
        internal static Steamworks.ISteamBackend Backend => Steamworks.SteamBackend.Current;

        /// <summary>The device's session file as it is now</summary>
        internal static SessionStore Session => SessionStore.Load(SessionPath);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install()
        {
            Steamworks.SteamBackend.Log = message => Debug.Log(message);
            Steamworks.CallbackDispatcher.ExceptionHandler = Debug.LogException;
            var session = SessionStore.Load(SessionPath);
            if (session.HasLogin)
            {
                Steamworks.SteamBackend.Current = new SteamKitBackend(SessionPath);
                Debug.Log($"[PeakQuest] Steam: logging in as {session.AccountName} with the saved login");
            }
            else
            {
                var offline = new Steamworks.OfflineSteamBackend();
                // The last account's identity, so saves keyed on the SteamID stay the player's
                if (session.HasIdentity)
                    offline.Id = session.SteamId;
                if (session.PersonaName.Length > 0)
                    offline.Name = session.PersonaName;
                Steamworks.SteamBackend.Current = offline;
                Debug.Log("[PeakQuest] Steam: no login saved on this device, offline (log in from the main menu's STEAM button)");
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InstallMenu() => SteamMenu.Install();

        /// <summary>Starts a password login with this device's ids</summary>
        internal static PasswordLogin StartLogin(string accountName, string password)
        {
            var session = SessionStore.Load(SessionPath);
            session.EnsureDeviceIds();
            session.Save();
            return PasswordLogin.Start(accountName, password, session.GuardData, session.MachineId);
        }

        /// <summary>A login made on the headset becomes the device's session, used from the next start</summary>
        internal static void SaveLogin(PasswordLogin login)
        {
            var session = SessionStore.Load(SessionPath);
            session.SetLogin(login.AccountName, login.RefreshToken, login.SteamId, login.GuardData);
            session.Save();
            Debug.Log($"[PeakQuest] Steam: login for {login.AccountName} saved");
        }

        /// <summary>
        /// Back to offline from the next start: Steam revokes the token, the session file forgets it (the account's
        /// SteamID and name stay, for saves keyed on them)
        /// </summary>
        internal static void LogOut()
        {
            var session = SessionStore.Load(SessionPath);
            session.ClearLogin();
            session.Save();
            if (Backend is SteamKitBackend backend)
            {
                var revoking = backend.LogOutAsync();
                // A moment for the revoke before the restart; the token is gone from the file either way
                Task.WaitAny(new Task[] { revoking }, TimeSpan.FromSeconds(3));
            }
            Debug.Log("[PeakQuest] Steam: logged out");
        }

        /// <summary>
        /// Starts the game's activity again in a new process: the game takes its Steam path (SteamManager, Photon's
        /// ticket) at start only
        /// </summary>
        internal static void RestartGame()
        {
            Debug.Log("[PeakQuest] restarting the game");
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var component = activity.Call<AndroidJavaObject>("getComponentName"))
                using (var intents = new AndroidJavaClass("android.content.Intent"))
                using (var intent = intents.CallStatic<AndroidJavaObject>("makeRestartActivityTask", component))
                {
                    activity.Call("startActivity", intent);
                }
                using (var system = new AndroidJavaClass("java.lang.System"))
                    system.CallStatic("exit", 0);
            }
            catch (Exception e)
            {
                Debug.LogError($"[PeakQuest] restart failed, quitting instead: {e}");
                Application.Quit();
            }
        }
    }
}
