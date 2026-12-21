using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SteamKit2;
using SteamKit2.Internal;
using Shim = Steamworks;

namespace PeakQuest.Steam
{
    /// <summary>
    /// SteamKit asks the OS for machine identifiers at logon (IOKit on macOS, machine-id files on Linux), which is
    /// fragile off the desktop; a random id saved with the session serves the same purpose and stays stable
    /// </summary>
    internal sealed class SessionMachineInfo : IMachineInfoProvider
    {
        private readonly byte[] id;

        public SessionMachineInfo(string machineId)
        {
            id = Guid.ParseExact(machineId, "N").ToByteArray();
        }

        public byte[] GetMachineGuid() => id;
        public byte[] GetMacAddress() => id.Take(6).ToArray();
        public byte[] GetDiskId() => Enumerable.Reverse(id).ToArray();
    }

    /// <summary>
    /// Real Steam for the Quest, without the Steam client (from the REPO port, with hosting added for PEAK): logs into
    /// the player's account with SteamKit2 using the refresh token of an earlier login (<see cref="SessionStore"/>,
    /// <see cref="PasswordLogin"/>), shows the player as playing PEAK, makes auth session tickets for Photon, creates
    /// and joins lobbies and carries their chat (PEAK hands the Photon room name over lobby chat).
    ///
    /// SteamKit callbacks run on a pump thread. Results go back through the callbacks given and the events, from that
    /// thread; the Steamworks.NET API (Api.cs) queues them for SteamAPI.RunCallbacks on the game's thread.
    /// </summary>
    public sealed class SteamKitBackend : Shim.ISteamBackend
    {
        private static void Log(string message) => Shim.SteamBackend.Log(message);

        private static readonly TimeSpan LogOnWait = TimeSpan.FromSeconds(8);
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);
        /// <summary>
        /// How long GetAuthSessionTicket (synchronous, on the game's thread) waits for Steam's ack before returning the
        /// ticket anyway. An ack normally comes in well under a second; Steam may skip it for a repeated auth list
        /// </summary>
        private static readonly TimeSpan TicketAckTimeout = TimeSpan.FromSeconds(5);
        private const string MachineName = "PEAK VR Quest";

        private readonly SessionStore session;
        private readonly SteamClient client;
        private readonly CallbackManager callbacks;
        private readonly SteamUser user;
        private readonly SteamFriends friends;
        private readonly SteamMatchmaking matchmaking;
        private readonly SteamApps apps;
        private readonly AuthTicketHandler tickets = new AuthTicketHandler();
        private readonly FriendPresence presence = new FriendPresence();
        private readonly InviteWatcher invites = new InviteWatcher();
        private readonly LobbyChatHandler lobbyChat = new LobbyChatHandler();
        private readonly ManualResetEventSlim loggedOn = new ManualResetEventSlim(false);
        private readonly ManualResetEventSlim personaKnown = new ManualResetEventSlim(false);
        private readonly HashSet<ulong> joinedLobbies = new HashSet<ulong>();
        private readonly HashSet<ulong> refreshing = new HashSet<ulong>();
        /// <summary>The lobbies this device owns, with the data it set (Steam's SetLobbyData sends all of it at once)</summary>
        private readonly Dictionary<ulong, OwnedLobby> owned = new Dictionary<ulong, OwnedLobby>();
        private readonly LocalStats stats;

        private sealed class OwnedLobby
        {
            public ELobbyType Type;
            public int MaxMembers;
            public readonly Dictionary<string, string> Data = new Dictionary<string, string>();
        }

        private Thread pump;
        private volatile bool running;
        private volatile bool loginRejected;
        private volatile bool signingOut;
        private uint appId;
        private byte[] ownershipTicket;
        private int reconnectDelaySeconds = 1;

        public event Action<ulong, ulong, byte[]> LobbyChat;
        public event Action<ulong, ulong> JoinRequested;

        public SteamKitBackend(string sessionPath)
        {
            // IL2CPP cannot emit code: make protobuf-net (SteamKit's message serializer) use reflection only. Set here
            // for every platform, so the Mac probe runs the same way the Quest does
            ProtoBuf.Meta.RuntimeTypeModel.Default.AutoCompile = false;

            session = SessionStore.Load(sessionPath);
            stats = new LocalStats(sessionPath + ".stats");

            // "<session>.debug" next to the session file: SteamKit's own log too (bring-up on new platforms)
            if (System.IO.File.Exists(sessionPath + ".debug"))
            {
                DebugLog.Enabled = true;
                DebugLog.AddListener((category, message) => Log($"[SteamKit] {category}: {message}"));
                invites.Trace = true;
            }

            session.EnsureDeviceIds();
            client = new SteamClient(CreateConfiguration(session.MachineId));
            client.AddHandler(tickets);
            client.AddHandler(presence);
            client.AddHandler(invites);
            client.AddHandler(lobbyChat);
            invites.Invited += (friend, lobby) => OnInvited(friend, lobby);
            lobbyChat.Received += (lobby, sender, data) =>
            {
                if (sender != SteamId) LobbyChat?.Invoke(lobby, sender, data);
            };
            user = client.GetHandler<SteamUser>();
            friends = client.GetHandler<SteamFriends>();
            matchmaking = client.GetHandler<SteamMatchmaking>();
            apps = client.GetHandler<SteamApps>();

            callbacks = new CallbackManager(client);
            callbacks.Subscribe<SteamClient.ConnectedCallback>(_ => OnConnected());
            callbacks.Subscribe<SteamClient.DisconnectedCallback>(OnDisconnected);
            callbacks.Subscribe<SteamUser.LoggedOnCallback>(OnLoggedOn);
            callbacks.Subscribe<SteamUser.LoggedOffCallback>(cb => Log($"[Steam] logged off: {cb.Result}"));
            callbacks.Subscribe<SteamUser.AccountInfoCallback>(OnAccountInfo);
        }

        /// <summary>
        /// How this device talks to Steam: WebSocket (wss :443), and the session's machine id instead of the OS's
        /// (see <see cref="SessionMachineInfo"/>). Since 21.12.2026 Steam's CMs refuse logons over TCP
        /// (ServiceUnavailable) and GetCMListForConnect lists only WebSocket servers; WebSocket alone, so SteamKit
        /// never picks a TCP server from its list.
        /// </summary>
        public const ProtocolTypes Protocol = ProtocolTypes.WebSocket;

        public static SteamConfiguration CreateConfiguration(string machineId) =>
            SteamConfiguration.Create(b => b
                .WithProtocolTypes(Protocol)
                .WithMachineInfoProvider(new SessionMachineInfo(machineId)));

        /// <summary>A login was saved earlier; without one the game should use the offline backend</summary>
        public bool HasLogin => session.HasLogin;

        public bool LoggedOn => loggedOn.IsSet;

        /// <summary>The saved login was refused by Steam (revoked or expired): a new login is needed</summary>
        public bool LoginRejected => loginRejected;

        public bool Initialize(uint appId)
        {
            if (!Start(appId))
                return false;

            // The game reads the SteamID and name right away; both are known from a session that has logged on
            // before. Lobbies and tickets need the connection, but the first of them comes in the main menu, 15 s or
            // more later, and they wait for the logon themselves (a ticket asked for before it is empty): no wait here.
            // The wait was 1.7 s of the first frame (17.11, sp109r-ht: logged on 5 s after the process started)
            if (session.PersonaName.Length > 0)
            {
                Log("[Steam] logging on in the background (the saved identity is known)");
                return true;
            }
            // first logon on this device: the name follows the logon
            if (!loggedOn.Wait(LogOnWait))
                Log("[Steam] still logging on; continuing with the saved identity");
            else
                personaKnown.Wait(TimeSpan.FromSeconds(3));
            return true;
        }

        /// <summary>Connects and logs on without waiting for it</summary>
        public bool Start(uint appId)
        {
            if (!session.HasLogin)
            {
                Log("[Steam] no saved Steam login");
                return false;
            }

            this.appId = appId;
            invites.AppId = appId;
            lobbyChat.AppId = appId;
            try
            {
                session.Save();
            }
            catch (Exception e)
            {
                // The device ids then change at every start: Steam sees a new device, the login still works
                Log($"[Steam] saving the session failed: {e.Message}");
            }

            running = true;
            pump = new Thread(Pump) { IsBackground = true, Name = "SteamKit callbacks" };
            pump.Start();
            // Not from this thread: SteamKit's async code does not use ConfigureAwait(false), so starting it on Unity's
            // main thread ties its continuations to that thread, which Initialize blocks while it waits
            Task.Run(() => client.Connect());
            return true;
        }

        /// <summary>
        /// Signs this device out, as the Steam client's Sign out does: Steam revokes the refresh token, then the
        /// connection closes. From here on the session file is left alone; clearing it is the caller's job.
        /// </summary>
        public Task LogOutAsync()
        {
            signingOut = true;
            return Task.Run(async () =>
            {
                if (loggedOn.IsSet)
                {
                    try
                    {
                        var job = client.GetHandler<SteamUnifiedMessages>().SendMessage("Authentication.RevokeToken#1",
                            new CAuthentication_Token_Revoke_Request
                            {
                                token = session.RefreshToken,
                                revoke_action = EAuthTokenRevokeAction.k_EAuthTokenRevokePermanent,
                            });
                        var response = await WithTimeout(job.ToTask()).ConfigureAwait(false);
                        Log($"[Steam] login token revoked: {response.Result}");
                    }
                    catch (Exception e)
                    {
                        Log($"[Steam] revoking the login token failed: {e.GetBaseException().Message}");
                    }
                }
                else
                    Log("[Steam] not connected: the login token is forgotten here, but stays valid until it expires");

                Shutdown();
            });
        }

        public void Shutdown()
        {
            foreach (var lobby in JoinedLobbies())
                LeaveLobby(lobby);
            running = false;
            if (client.IsConnected)
            {
                user.LogOff();
                client.Disconnect();
            }

            pump?.Join(TimeSpan.FromSeconds(2));
        }

        public ulong SteamId => client.SteamID?.ConvertToUInt64() ?? session.SteamId;
        public string PersonaName => session.PersonaName;

        // --- Auth tickets (Photon custom authentication) --------------------------------------------------------------

        public byte[] GetAuthSessionTicket(out uint handle)
        {
            handle = 0;
            try
            {
                // ISteamUser::GetAuthSessionTicket is synchronous; all awaits below avoid the calling context.
                // The game asks on the main thread, and for a new ticket every 60 s (SteamAuthTicketService), and
                // making one waits for Steam's acknowledgement: a 0.4-0.9 s frozen frame once a minute on the Quest
                // (11.11). So the next ticket is made in the background as soon as one is handed out, and only the
                // first one (or one after a failed attempt) is waited for here
                // Not logged on (no network, Steam down): no wait at all. Waiting here froze the game for 15 s once a
                // minute on a headset without Wi-Fi (16.11, every level of a sweep); the next try runs in the
                // background and is handed out once it is there
                Task<(byte[] Ticket, uint Crc, bool Acknowledged)> task;
                lock (ticketGate)
                {
                    var ready = nextTicket != null && nextTicket.Status == TaskStatus.RanToCompletion;
                    if (!ready && !loggedOn.IsSet)
                    {
                        if (nextTicket == null || nextTicket.IsCompleted)
                            nextTicket = Task.Run(CreateTicketAsync);
                        Log("[Steam] not logged on: no auth ticket (not waiting)");
                        return Array.Empty<byte>();
                    }
                    task = nextTicket != null && !nextTicket.IsFaulted && !nextTicket.IsCanceled
                        ? nextTicket
                        : Task.Run(CreateTicketAsync);
                    nextTicket = null;
                }
                if (!task.Wait(RequestTimeout))
                {
                    Log("[Steam] auth ticket timed out");
                    return Array.Empty<byte>();
                }

                lock (ticketGate)
                    nextTicket = Task.Run(CreateTicketAsync);
                handle = task.Result.Crc;
                return task.Result.Ticket;
            }
            catch (Exception e)
            {
                Log($"[Steam] auth ticket failed: {e.GetBaseException().Message}");
                return Array.Empty<byte>();
            }
        }

        private readonly object ticketGate = new object();
        private Task<(byte[] Ticket, uint Crc, bool Acknowledged)> nextTicket;

        public void CancelAuthTicket(uint handle)
        {
            if (loggedOn.IsSet)
                tickets.Cancel(appId, handle);
        }

        private async Task<(byte[] Ticket, uint Crc, bool Acknowledged)> CreateTicketAsync()
        {
            if (!await WaitLoggedOnAsync().ConfigureAwait(false))
                throw new InvalidOperationException("not logged on to Steam");

            if (ownershipTicket == null)
            {
                var ownership = await apps.GetAppOwnershipTicket(appId).ToTask().ConfigureAwait(false);
                if (ownership.Result != EResult.OK)
                    throw new InvalidOperationException($"no ownership ticket for app {appId}: {ownership.Result}");
                ownershipTicket = ownership.Ticket;
            }

            var ticket = await tickets.CreateAsync(appId, ownershipTicket, TicketAckTimeout).ConfigureAwait(false);
            if (!ticket.Acknowledged)
                Log($"[Steam] auth ticket {ticket.Crc:x8} not acknowledged by Steam in {TicketAckTimeout.TotalSeconds:0}s, using it anyway");
            return ticket;
        }

        // --- Lobbies ----------------------------------------------------------------------------------------------------

        public void CreateLobby(Shim.ELobbyType type, int maxMembers, Action<Shim.EResult, ulong> done)
        {
            Task.Run(async () =>
            {
                if (!await WaitLoggedOnAsync().ConfigureAwait(false))
                {
                    done(Shim.EResult.k_EResultNoConnection, 0);
                    return;
                }
                try
                {
                    var job = matchmaking.CreateLobby(appId, (ELobbyType)(int)type, maxMembers);
                    if (job == null)
                    {
                        done(Shim.EResult.k_EResultFail, 0);
                        return;
                    }
                    var created = await WithTimeout(job.ToTask()).ConfigureAwait(false);
                    var lobby = created.LobbySteamID?.ConvertToUInt64() ?? 0;
                    if (created.Result == EResult.OK && lobby != 0)
                    {
                        lock (owned)
                            owned[lobby] = new OwnedLobby { Type = (ELobbyType)(int)type, MaxMembers = maxMembers };
                        lock (joinedLobbies)
                            joinedLobbies.Add(lobby);
                    }
                    Log($"[Steam] lobby created: {created.Result}, {lobby} ({type}, {maxMembers} members)");
                    done((Shim.EResult)(int)created.Result, lobby);
                }
                catch (Exception e)
                {
                    Log($"[Steam] creating a lobby failed: {e.GetBaseException().Message}");
                    done(Shim.EResult.k_EResultTimeout, 0);
                }
            });
        }

        public void JoinLobby(ulong lobbyId, Action<Shim.EChatRoomEnterResponse> done)
        {
            Task.Run(async () =>
            {
                if (!await WaitLoggedOnAsync().ConfigureAwait(false))
                {
                    done(Shim.EChatRoomEnterResponse.k_EChatRoomEnterResponseError);
                    return;
                }
                try
                {
                    var job = matchmaking.JoinLobby(appId, lobbyId);
                    if (job == null)
                    {
                        done(Shim.EChatRoomEnterResponse.k_EChatRoomEnterResponseError);
                        return;
                    }
                    var joined = await WithTimeout(job.ToTask()).ConfigureAwait(false);
                    if (joined.ChatRoomEnterResponse == EChatRoomEnterResponse.Success)
                    {
                        lock (joinedLobbies)
                            joinedLobbies.Add(lobbyId);
                        Log($"[Steam] joined lobby {lobbyId}: {Describe(joined.Lobby)}");
                    }
                    else
                        Log($"[Steam] joining lobby {lobbyId} failed: {joined.ChatRoomEnterResponse}");
                    done((Shim.EChatRoomEnterResponse)(int)joined.ChatRoomEnterResponse);
                }
                catch (Exception e)
                {
                    Log($"[Steam] joining lobby {lobbyId} failed: {e.GetBaseException().Message}");
                    done(Shim.EChatRoomEnterResponse.k_EChatRoomEnterResponseError);
                }
            });
        }

        public void LeaveLobby(ulong lobbyId)
        {
            bool wasJoined;
            lock (joinedLobbies)
                wasJoined = joinedLobbies.Remove(lobbyId);
            lock (owned)
                owned.Remove(lobbyId);
            if (wasJoined && loggedOn.IsSet)
                matchmaking.LeaveLobby(appId, lobbyId);
        }

        public bool RequestLobbyData(ulong lobbyId, Action<bool> done)
        {
            if (lobbyId == 0)
                return false;
            Task.Run(async () =>
            {
                if (!await WaitLoggedOnAsync().ConfigureAwait(false))
                {
                    done(false);
                    return;
                }
                try
                {
                    var data = await WithTimeout(matchmaking.GetLobbyData(appId, lobbyId).ToTask()).ConfigureAwait(false);
                    // A lobby that no longer exists comes back without an owner or members
                    var ok = data.Lobby != null && (data.Lobby.NumMembers > 0 || data.Lobby.Metadata.Count > 0);
                    Log($"[Steam] lobby {lobbyId} data: {(ok ? Describe(data.Lobby) : "none")}");
                    done(ok);
                }
                catch (Exception e)
                {
                    Log($"[Steam] lobby {lobbyId} data failed: {e.GetBaseException().Message}");
                    done(false);
                }
            });
            return true;
        }

        public string GetLobbyData(ulong lobbyId, string key)
        {
            lock (owned)
                if (owned.TryGetValue(lobbyId, out var mine))
                    return mine.Data.TryGetValue(key, out var own) ? own : "";
            var lobby = Lobby(lobbyId);
            if (lobby != null && lobby.Metadata.TryGetValue(key, out var value))
                return value;
            RefreshJoinedLobby(lobbyId, key);
            return "";
        }

        /// <summary>
        /// A key missing from a lobby this device is in: SteamKit2's copy is the one from the join (or the last
        /// fetch), and the owner may have set the key since (PEAK's RunId, set two seconds into the host's level, is
        /// read by a guest at its own level start: a FormatException in RunManager.GetRunId in the first friend game,
        /// 02.11). Fetching updates the copy for the next read; no LobbyDataUpdate_t is posted, since PEAK reacts to
        /// one as to its own request (a second join from a session invite). At most one fetch per lobby at a time.
        /// Real Steam keeps the copy current, so this only narrows the gap
        /// </summary>
        private void RefreshJoinedLobby(ulong lobbyId, string key)
        {
            lock (joinedLobbies)
                if (!joinedLobbies.Contains(lobbyId) || !refreshing.Add(lobbyId))
                    return;
            Task.Run(async () =>
            {
                try
                {
                    if (loggedOn.IsSet)
                    {
                        var data = await WithTimeout(matchmaking.GetLobbyData(appId, lobbyId).ToTask()).ConfigureAwait(false);
                        var found = data.Lobby != null && data.Lobby.Metadata.ContainsKey(key);
                        Log($"[Steam] lobby {lobbyId} refreshed for '{key}': {(found ? "now there" : "still missing")}");
                    }
                }
                catch (Exception e)
                {
                    Log($"[Steam] lobby {lobbyId} refresh failed: {e.GetBaseException().Message}");
                }
                finally
                {
                    lock (joinedLobbies)
                        refreshing.Remove(lobbyId);
                }
            });
        }

        /// <summary>Only the owner sets lobby data; Steam takes the whole set each time</summary>
        public bool SetLobbyData(ulong lobbyId, string key, string value)
        {
            OwnedLobby lobby;
            Dictionary<string, string> data;
            lock (owned)
            {
                if (!owned.TryGetValue(lobbyId, out lobby))
                    return false;
                lobby.Data[key] = value ?? "";
                data = new Dictionary<string, string>(lobby.Data);
            }
            if (!loggedOn.IsSet)
                return false;
            var job = matchmaking.SetLobbyData(appId, lobbyId, lobby.Type, lobby.MaxMembers, 0, data);
            Task.Run(async () =>
            {
                try
                {
                    var result = await WithTimeout(job.ToTask()).ConfigureAwait(false);
                    if (result.Result != EResult.OK)
                        Log($"[Steam] lobby {lobbyId} data {key}: {result.Result}");
                }
                catch (Exception e)
                {
                    Log($"[Steam] lobby {lobbyId} data {key} failed: {e.GetBaseException().Message}");
                }
            });
            return true;
        }

        public IReadOnlyList<ulong> GetLobbyMembers(ulong lobbyId)
        {
            var members = Lobby(lobbyId)?.Members.Select(m => m.SteamID.ConvertToUInt64()).ToList() ?? new List<ulong>();
            // A lobby just created is not in SteamKit's cache: its only member is this device
            if (members.Count == 0)
                lock (owned)
                    if (owned.ContainsKey(lobbyId))
                        members.Add(SteamId);
            return members;
        }

        public bool SendLobbyChatMsg(ulong lobbyId, byte[] data)
        {
            bool joined;
            lock (joinedLobbies)
                joined = joinedLobbies.Contains(lobbyId);
            if (!joined || !loggedOn.IsSet)
                return false;
            var msg = new ClientMsgProtobuf<CMsgClientMMSSendLobbyChatMsg>(EMsg.ClientMMSSendLobbyChatMsg);
            msg.Body.app_id = appId;
            msg.Body.steam_id_lobby = lobbyId;
            msg.Body.steam_id_target = 0;
            msg.Body.lobby_message = data;
            matchmaking.Send(msg, appId);
            return true;
        }

        // --- Presence -----------------------------------------------------------------------------------------------

        /// <summary>Rich presence is not uploaded yet (PEAK only names its room there: friends see it grouped)</summary>
        public bool SetRichPresence(string key, string value) => true;

        public void ClearRichPresence() { }

        // --- Stats and achievements --------------------------------------------------------------------------------

        // Kept on the device for now (LocalStats): reading the account's own from Steam is a later step
        public void RequestUserStats(Action<Shim.EResult> done) => done(Shim.EResult.k_EResultOK);
        public bool GetStat(string name, out int value) => stats.GetStat(name, out value);
        public bool SetStat(string name, int value) => stats.SetStat(name, value);
        public bool GetAchievement(string name, out bool achieved) => stats.GetAchievement(name, out achieved);
        public bool SetAchievement(string name) => stats.SetAchievement(name);
        public bool StoreStats() => stats.Store();

        // --- Friends ----------------------------------------------------------------------------------------------------

        /// <summary>Asks Steam for friends' presence including the lobby they are in (arrives within seconds)</summary>
        public void RefreshFriends()
        {
            if (!loggedOn.IsSet)
                return;

            var ids = Enumerable.Range(0, friends.GetFriendCount()).Select(friends.GetFriendByIndex)
                .Where(id => id.IsIndividualAccount).ToList();
            friends.RequestFriendInfo(ids,
                EClientPersonaStateFlag.PlayerName | EClientPersonaStateFlag.Presence |
                EClientPersonaStateFlag.GameExtraInfo | EClientPersonaStateFlag.GameDataBlob);
        }

        /// <summary>Friends playing this game, with the lobby they are in (0 if none)</summary>
        public IReadOnlyList<FriendInfo> FriendsInGame() =>
            presence.Snapshot().Where(f => f.AppId == appId && f.SteamId != SteamId).OrderBy(f => f.Name).ToList();

        /// <summary>
        /// What "Join game" in the Steam friends list does: GameLobbyJoinRequested_t, on which PEAK's SteamLobbyAPI
        /// joins the lobby and the Photon room behind it. False if the friend is not in a lobby.
        /// </summary>
        public bool JoinFriend(ulong friendSteamId)
        {
            var friend = presence.Snapshot().FirstOrDefault(f => f.SteamId == friendSteamId);
            if (friend == null || friend.LobbyId == 0)
                return false;

            JoinRequested?.Invoke(friend.LobbyId, friend.SteamId);
            return true;
        }

        private void OnInvited(ulong friend, ulong lobby)
        {
            if (lobby != 0)
                JoinRequested?.Invoke(lobby, friend);
            else if (friend != 0)
                JoinFriend(friend);
        }

        // --- Connection -------------------------------------------------------------------------------------------------

        private void Pump()
        {
            while (running)
            {
                try
                {
                    callbacks.RunWaitCallbacks(TimeSpan.FromMilliseconds(100));
                }
                catch (Exception e)
                {
                    Log($"[Steam] callback failed: {e}");
                }
            }
        }

        private void OnConnected()
        {
            Log("[Steam] connected, logging on");
            user.LogOn(new SteamUser.LogOnDetails
            {
                Username = session.AccountName,
                AccessToken = session.RefreshToken,
                ShouldRememberPassword = true,
                LoginID = session.LoginId,
                MachineName = MachineName,
            });
        }

        private void OnLoggedOn(SteamUser.LoggedOnCallback cb)
        {
            if (cb.Result != EResult.OK)
            {
                Log($"[Steam] logon failed: {cb.Result} / {cb.ExtendedResult}");
                if (cb.Result == EResult.InvalidPassword || cb.Result == EResult.AccessDenied || cb.Result == EResult.Expired ||
                    cb.Result == EResult.Revoked || cb.Result == EResult.InvalidSignature)
                    loginRejected = true;
                return;
            }

            reconnectDelaySeconds = 1;
            friends.SetPersonaState(EPersonaState.Online);
            SendGamesPlayed();
            loggedOn.Set();
            Log($"[Steam] logged on as {client.SteamID?.ConvertToUInt64()}");
            RefreshFriends();
        }

        private void OnAccountInfo(SteamUser.AccountInfoCallback cb)
        {
            if (!string.IsNullOrEmpty(cb.PersonaName) && cb.PersonaName != session.PersonaName)
            {
                session.PersonaName = cb.PersonaName;
                if (!signingOut)
                    session.Save();
            }

            personaKnown.Set();
        }

        private void OnDisconnected(SteamClient.DisconnectedCallback cb)
        {
            loggedOn.Reset();
            tickets.Reset();
            ownershipTicket = null;
            lock (joinedLobbies)
                joinedLobbies.Clear();
            lock (owned)
                owned.Clear();

            if (!running || cb.UserInitiated || loginRejected)
                return;

            var delay = reconnectDelaySeconds;
            reconnectDelaySeconds = Math.Min(reconnectDelaySeconds * 2, 60);
            Log($"[Steam] disconnected, reconnecting in {delay} s");
            Task.Delay(TimeSpan.FromSeconds(delay)).ContinueWith(_ =>
            {
                if (running)
                    client.Connect();
            });
        }

        /// <summary>Shows the player as playing the game, which is what lets friends see them in it</summary>
        private void SendGamesPlayed()
        {
            var msg = new ClientMsgProtobuf<CMsgClientGamesPlayed>(EMsg.ClientGamesPlayed);
            msg.Body.games_played.Add(new CMsgClientGamesPlayed.GamePlayed { game_id = new GameID(appId) });
            client.Send(msg);
        }

        // --- Helpers ----------------------------------------------------------------------------------------------------

        private SteamMatchmaking.Lobby Lobby(ulong lobbyId) => matchmaking.GetLobby(appId, lobbyId);

        private IReadOnlyList<ulong> JoinedLobbies()
        {
            lock (joinedLobbies)
                return joinedLobbies.ToList();
        }

        private Task<bool> WaitLoggedOnAsync() => Task.Run(() => loggedOn.Wait(RequestTimeout));

        private static async Task<T> WithTimeout<T>(Task<T> task)
        {
            if (await Task.WhenAny(task, Task.Delay(RequestTimeout)).ConfigureAwait(false) != task)
                throw new TimeoutException("Steam did not answer");
            return await task.ConfigureAwait(false);
        }

        private static string Describe(SteamMatchmaking.Lobby lobby) =>
            $"owner {lobby.OwnerSteamID?.ConvertToUInt64()}, {lobby.NumMembers}/{lobby.MaxMembers} members, " +
            string.Join(", ", lobby.Metadata.Select(kv => $"{kv.Key}={kv.Value}"));
    }

    /// <summary>Lobby chat, which SteamKit has no handler for: ClientMMSLobbyChatMsg in (lobby, sender, bytes)</summary>
    internal sealed class LobbyChatHandler : ClientMsgHandler
    {
        public uint AppId { get; set; }

        /// <summary>(lobby, sender, message); raised on SteamKit's thread</summary>
        public event Action<ulong, ulong, byte[]> Received;

        public override void HandleMsg(IPacketMsg packetMsg)
        {
            if (packetMsg.MsgType != EMsg.ClientMMSLobbyChatMsg)
                return;
            var msg = new ClientMsgProtobuf<CMsgClientMMSLobbyChatMsg>(packetMsg).Body;
            if (AppId != 0 && msg.app_id != AppId)
                return;
            Received?.Invoke(msg.steam_id_lobby, msg.steam_id_sender, msg.lobby_message ?? Array.Empty<byte>());
        }
    }
}
