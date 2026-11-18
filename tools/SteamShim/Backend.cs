using System;
using System.Collections.Generic;

namespace Steamworks
{
    /// <summary>
    /// What the Steamworks.NET-compatible API (Api.cs) needs from Steam. The offline backend lets the game run without
    /// Steam (singleplayer); the SteamKit2 backend (SteamKit/) logs into the player's account for Photon's auth ticket,
    /// lobbies and friends. Methods are called on the game's thread; results that take a round trip come back through
    /// the callbacks given, from any thread (Api.cs posts them to <see cref="CallbackDispatcher"/>).
    /// </summary>
    public interface ISteamBackend
    {
        /// <summary>SteamAPI.Init: true when there is an identity to play with (a saved login is enough; the
        /// connection may still be coming up)</summary>
        bool Initialize(uint appId);
        void Shutdown();
        bool LoggedOn { get; }

        ulong SteamId { get; }
        string PersonaName { get; }

        /// <summary>The ticket bytes; <paramref name="handle"/> identifies it for CancelAuthTicket (0: nothing to cancel)</summary>
        byte[] GetAuthSessionTicket(out uint handle);
        void CancelAuthTicket(uint handle);

        void CreateLobby(ELobbyType type, int maxMembers, Action<EResult, ulong> done);
        void JoinLobby(ulong lobbyId, Action<EChatRoomEnterResponse> done);
        void LeaveLobby(ulong lobbyId);
        /// <summary>Asks Steam for a lobby's data; false if the request could not be sent</summary>
        bool RequestLobbyData(ulong lobbyId, Action<bool> done);
        string GetLobbyData(ulong lobbyId, string key);
        bool SetLobbyData(ulong lobbyId, string key, string value);
        IReadOnlyList<ulong> GetLobbyMembers(ulong lobbyId);
        bool SendLobbyChatMsg(ulong lobbyId, byte[] data);

        /// <summary>Lobby chat from others (lobby, sender, bytes) and invites (lobby, friend): raised from any thread</summary>
        event Action<ulong, ulong, byte[]> LobbyChat;
        event Action<ulong, ulong> JoinRequested;

        bool SetRichPresence(string key, string value);
        void ClearRichPresence();

        /// <summary>The player's stats and achievements for the game (Steam's, or kept on the device)</summary>
        void RequestUserStats(Action<EResult> done);
        bool GetStat(string name, out int value);
        bool SetStat(string name, int value);
        bool GetAchievement(string name, out bool achieved);
        bool SetAchievement(string name);
        bool StoreStats();
    }

    public static class SteamBackend
    {
        private static ISteamBackend current = new OfflineSteamBackend();

        /// <summary>Set before the game calls SteamAPI.Init (SteamManager.Awake), e.g. from a
        /// RuntimeInitializeOnLoadMethod</summary>
        public static ISteamBackend Current
        {
            get => current;
            set => current = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Diagnostics sink; the host sets it (Debug.Log in the game, Console in the probe)</summary>
        public static Action<string> Log = _ => { };
    }

    /// <summary>
    /// No Steam at all: a local identity, no lobbies, and stats kept only for this run (the game's achievement code
    /// still gets its UserStatsReceived and stops asking).
    /// </summary>
    public sealed class OfflineSteamBackend : ISteamBackend
    {
        // Individual account id space, local universe; never collides with a real account (universe 1)
        private const ulong LocalSteamId = 0x0240_0001_0000_0001;

        private readonly Dictionary<string, int> stats = new Dictionary<string, int>();
        private readonly HashSet<string> achievements = new HashSet<string>();

        public string Name { get; set; } = "Quest Player";
        public ulong Id { get; set; } = LocalSteamId;

        public bool Initialize(uint appId) => true;
        public void Shutdown() { }
        public bool LoggedOn => false;

        public ulong SteamId => Id;
        public string PersonaName => Name;

        public byte[] GetAuthSessionTicket(out uint handle)
        {
            handle = 0;
            return Array.Empty<byte>();
        }

        public void CancelAuthTicket(uint handle) { }

        public void CreateLobby(ELobbyType type, int maxMembers, Action<EResult, ulong> done) => done(EResult.k_EResultNoConnection, 0);
        public void JoinLobby(ulong lobbyId, Action<EChatRoomEnterResponse> done) => done(EChatRoomEnterResponse.k_EChatRoomEnterResponseError);
        public void LeaveLobby(ulong lobbyId) { }
        public bool RequestLobbyData(ulong lobbyId, Action<bool> done) => false;
        public string GetLobbyData(ulong lobbyId, string key) => "";
        public bool SetLobbyData(ulong lobbyId, string key, string value) => false;
        public IReadOnlyList<ulong> GetLobbyMembers(ulong lobbyId) => Array.Empty<ulong>();
        public bool SendLobbyChatMsg(ulong lobbyId, byte[] data) => false;

        public event Action<ulong, ulong, byte[]> LobbyChat { add { } remove { } }
        public event Action<ulong, ulong> JoinRequested { add { } remove { } }

        public bool SetRichPresence(string key, string value) => true;
        public void ClearRichPresence() { }

        public void RequestUserStats(Action<EResult> done) => done(EResult.k_EResultOK);
        public bool GetStat(string name, out int value) => stats.TryGetValue(name, out value) || true;
        public bool SetStat(string name, int value)
        {
            stats[name] = value;
            return true;
        }
        public bool GetAchievement(string name, out bool achieved)
        {
            achieved = achievements.Contains(name);
            return true;
        }
        public bool SetAchievement(string name) => achievements.Add(name) || true;
        public bool StoreStats() => true;
    }
}
