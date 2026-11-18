using System;
using System.Collections.Generic;
using System.Text;

// Steamworks.NET's API, as far as PEAK 3.0 uses it (work/steamworks-refs.txt, from tools/SteamRefScan): same assembly
// name, types and signatures, so the game's assemblies link against it unchanged. Behind it is SteamBackend.Current
// instead of steam_api64. Calls the game makes that a headset cannot honour (overlay, Big Picture, screenshots,
// avatars, the gamepad keyboard) answer as Steam does when the feature is unavailable.

namespace Steamworks
{
    public static class SteamAPI
    {
        private static bool initialized;
        private static uint appId;

        internal static uint AppId => appId;

        /// <summary>The game's app id, as RestartAppIfNecessary hands it over (PEAK: 3527290)</summary>
        public static bool RestartAppIfNecessary(AppId_t unOwnAppID)
        {
            appId = (uint)unOwnAppID;
            return false;
        }

        public static bool Init()
        {
            if (appId == 0) appId = 3527290;
            var backend = SteamBackend.Current;
            backend.JoinRequested += (lobby, friend) => CallbackDispatcher.Post(new GameLobbyJoinRequested_t
            {
                m_steamIDLobby = new CSteamID(lobby),
                m_steamIDFriend = new CSteamID(friend),
            });
            backend.LobbyChat += SteamMatchmaking.Received;
            try
            {
                initialized = backend.Initialize(appId);
            }
            catch (Exception e)
            {
                SteamBackend.Log($"[SteamShim] SteamAPI.Init: the backend failed: {e}");
                initialized = false;
            }
            SteamBackend.Log($"[SteamShim] SteamAPI.Init: {initialized} ({backend.GetType().Name}, app {appId})");
            return initialized;
        }

        public static bool IsSteamRunning() => initialized;

        public static void RunCallbacks() => CallbackDispatcher.RunFrame();

        public static void Shutdown()
        {
            if (!initialized) return;
            initialized = false;
            SteamBackend.Current.Shutdown();
        }
    }

    public static class SteamClient
    {
        public static void SetWarningMessageHook(SteamAPIWarningMessageHook_t pFunction) { }
    }

    public static class DllCheck
    {
        public static bool Test() => true;
    }

    public static class Packsize
    {
        public static bool Test() => true;
    }

    public static class SteamUser
    {
        private static readonly Dictionary<uint, uint> Tickets = new Dictionary<uint, uint>();
        private static uint nextTicket = 1;

        public static CSteamID GetSteamID() => new CSteamID(SteamBackend.Current.SteamId);

        public static bool BLoggedOn() => SteamBackend.Current.LoggedOn;

        /// <summary>The session ticket Photon's Steam authentication takes (PEAK: SteamPhotonAuthManager)</summary>
        public static HAuthTicket GetAuthSessionTicket(byte[] pTicket, int cbMaxTicket, out uint pcbTicket, ref SteamNetworkingIdentity pSteamNetworkingIdentity)
        {
            var ticket = SteamBackend.Current.GetAuthSessionTicket(out var backendHandle);
            if (ticket == null || ticket.Length == 0 || ticket.Length > cbMaxTicket)
            {
                pcbTicket = 0;
                SteamBackend.Log($"[SteamShim] GetAuthSessionTicket: no ticket ({ticket?.Length ?? 0} bytes)");
                return HAuthTicket.Invalid;
            }
            Array.Copy(ticket, pTicket, ticket.Length);
            pcbTicket = (uint)ticket.Length;
            var handle = nextTicket++;
            Tickets[handle] = backendHandle;
            return (HAuthTicket)handle;
        }

        public static void CancelAuthTicket(HAuthTicket hAuthTicket)
        {
            if (Tickets.TryGetValue((uint)hAuthTicket, out var backendHandle))
            {
                Tickets.Remove((uint)hAuthTicket);
                SteamBackend.Current.CancelAuthTicket(backendHandle);
            }
        }

        /// <summary>For Epic Online Services' Steam login (PEAK: SteamIdentityProvider), which the Quest build does not
        /// start: answered as a failed request</summary>
        public static SteamAPICall_t RequestEncryptedAppTicket(byte[] pDataToInclude, int cbDataToInclude)
        {
            var call = CallbackDispatcher.NewCall();
            CallbackDispatcher.PostResult(call, new EncryptedAppTicketResponse_t { m_eResult = EResult.k_EResultFail }, ioFailure: false);
            return call;
        }

        public static bool GetEncryptedAppTicket(byte[] pTicket, int cbMaxTicket, out uint pcbTicket)
        {
            pcbTicket = 0;
            return false;
        }
    }

    public static class SteamFriends
    {
        public static string GetPersonaName() => SteamBackend.Current.PersonaName ?? "";

        public static bool SetRichPresence(string pchKey, string pchValue) => SteamBackend.Current.SetRichPresence(pchKey, pchValue);

        public static void ClearRichPresence() => SteamBackend.Current.ClearRichPresence();

        /// <summary>The Steam overlay's invite dialog: there is no overlay on the headset (friends join through the
        /// Steam friends list, or by the room code)</summary>
        public static void ActivateGameOverlayInviteDialog(CSteamID steamIDLobby) =>
            SteamBackend.Log($"[SteamShim] no overlay: invite dialog for lobby {steamIDLobby} not shown");

        /// <summary>0: no avatar (the game then keeps its placeholder)</summary>
        public static int GetMediumFriendAvatar(CSteamID steamIDFriend) => 0;
    }

    public static class SteamMatchmaking
    {
        private sealed class ChatEntry
        {
            public ulong Lobby, User;
            public byte[] Data;
        }

        private static readonly object Gate = new object();
        private static readonly List<ChatEntry> Chat = new List<ChatEntry>();

        public static SteamAPICall_t CreateLobby(ELobbyType eLobbyType, int cMaxMembers)
        {
            var call = CallbackDispatcher.NewCall();
            SteamBackend.Current.CreateLobby(eLobbyType, cMaxMembers, (result, lobby) =>
            {
                var created = new LobbyCreated_t { m_eResult = result, m_ulSteamIDLobby = lobby };
                CallbackDispatcher.PostResult(call, created);
                CallbackDispatcher.Post(created);
                // Steam enters the creator into the lobby right after
                if (result == EResult.k_EResultOK)
                    CallbackDispatcher.Post(Entered(lobby, EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess));
            });
            return call;
        }

        public static SteamAPICall_t JoinLobby(CSteamID steamIDLobby)
        {
            var call = CallbackDispatcher.NewCall();
            var lobby = (ulong)steamIDLobby;
            SteamBackend.Current.JoinLobby(lobby, response =>
            {
                var entered = Entered(lobby, response);
                CallbackDispatcher.PostResult(call, entered);
                CallbackDispatcher.Post(entered);
            });
            return call;
        }

        private static LobbyEnter_t Entered(ulong lobby, EChatRoomEnterResponse response) => new LobbyEnter_t
        {
            m_ulSteamIDLobby = lobby,
            m_EChatRoomEnterResponse = (uint)response,
        };

        public static void LeaveLobby(CSteamID steamIDLobby)
        {
            lock (Gate) Chat.RemoveAll(c => c.Lobby == (ulong)steamIDLobby);
            SteamBackend.Current.LeaveLobby((ulong)steamIDLobby);
        }

        public static bool RequestLobbyData(CSteamID steamIDLobby)
        {
            var lobby = (ulong)steamIDLobby;
            return SteamBackend.Current.RequestLobbyData(lobby, ok => CallbackDispatcher.Post(new LobbyDataUpdate_t
            {
                m_ulSteamIDLobby = lobby,
                m_ulSteamIDMember = lobby,
                m_bSuccess = (byte)(ok ? 1 : 0),
            }));
        }

        public static string GetLobbyData(CSteamID steamIDLobby, string pchKey) =>
            SteamBackend.Current.GetLobbyData((ulong)steamIDLobby, pchKey) ?? "";

        public static bool SetLobbyData(CSteamID steamIDLobby, string pchKey, string pchValue) =>
            SteamBackend.Current.SetLobbyData((ulong)steamIDLobby, pchKey, pchValue);

        public static int GetNumLobbyMembers(CSteamID steamIDLobby) =>
            SteamBackend.Current.GetLobbyMembers((ulong)steamIDLobby).Count;

        public static CSteamID GetLobbyMemberByIndex(CSteamID steamIDLobby, int iMember)
        {
            var members = SteamBackend.Current.GetLobbyMembers((ulong)steamIDLobby);
            return iMember >= 0 && iMember < members.Count ? new CSteamID(members[iMember]) : CSteamID.Nil;
        }

        public static bool SendLobbyChatMsg(CSteamID steamIDLobby, byte[] pvMsgBody, int cubMsgBody)
        {
            var data = new byte[Math.Max(0, Math.Min(cubMsgBody, pvMsgBody?.Length ?? 0))];
            if (data.Length > 0) Array.Copy(pvMsgBody, data, data.Length);
            return SteamBackend.Current.SendLobbyChatMsg((ulong)steamIDLobby, data);
        }

        /// <summary>A chat message from the backend: kept for GetLobbyChatEntry, announced as LobbyChatMsg_t</summary>
        internal static void Received(ulong lobby, ulong user, byte[] data)
        {
            uint id;
            lock (Gate)
            {
                Chat.Add(new ChatEntry { Lobby = lobby, User = user, Data = data });
                id = (uint)(Chat.Count - 1);
            }
            CallbackDispatcher.Post(new LobbyChatMsg_t
            {
                m_ulSteamIDLobby = lobby,
                m_ulSteamIDUser = user,
                m_eChatEntryType = (byte)EChatEntryType.k_EChatEntryTypeChatMsg,
                m_iChatID = id,
            });
        }

        public static int GetLobbyChatEntry(CSteamID steamIDLobby, int iChatID, out CSteamID pSteamIDUser, byte[] pvData, int cubData, out EChatEntryType peChatEntryType)
        {
            ChatEntry entry = null;
            lock (Gate)
                if (iChatID >= 0 && iChatID < Chat.Count) entry = Chat[iChatID];
            if (entry == null || entry.Lobby != (ulong)steamIDLobby)
            {
                pSteamIDUser = CSteamID.Nil;
                peChatEntryType = EChatEntryType.k_EChatEntryTypeInvalid;
                return 0;
            }
            pSteamIDUser = new CSteamID(entry.User);
            peChatEntryType = EChatEntryType.k_EChatEntryTypeChatMsg;
            var n = Math.Min(entry.Data.Length, Math.Min(cubData, pvData.Length));
            Array.Copy(entry.Data, pvData, n);
            return n;
        }
    }

    public static class SteamUserStats
    {
        public static SteamAPICall_t RequestUserStats(CSteamID steamIDUser)
        {
            var call = CallbackDispatcher.NewCall();
            SteamBackend.Current.RequestUserStats(result =>
            {
                var received = new UserStatsReceived_t
                {
                    m_nGameID = SteamAPI.AppId,
                    m_eResult = result,
                    m_steamIDUser = steamIDUser,
                };
                CallbackDispatcher.PostResult(call, received);
                CallbackDispatcher.Post(received);
            });
            return call;
        }

        public static bool GetStat(string pchName, out int pData) => SteamBackend.Current.GetStat(pchName, out pData);

        public static bool SetStat(string pchName, int nData) => SteamBackend.Current.SetStat(pchName, nData);

        public static bool GetAchievement(string pchName, out bool pbAchieved) => SteamBackend.Current.GetAchievement(pchName, out pbAchieved);

        public static bool SetAchievement(string pchName) => SteamBackend.Current.SetAchievement(pchName);

        public static bool StoreStats()
        {
            var ok = SteamBackend.Current.StoreStats();
            CallbackDispatcher.Post(new UserStatsStored_t
            {
                m_nGameID = SteamAPI.AppId,
                m_eResult = ok ? EResult.k_EResultOK : EResult.k_EResultFail,
            });
            return ok;
        }
    }

    public static class SteamUtils
    {
        public static AppId_t GetAppID() => new AppId_t(SteamAPI.AppId);

        public static bool IsSteamInBigPictureMode() => false;

        public static bool IsSteamRunningOnSteamDeck() => false;

        /// <summary>Steam's on-screen keyboard: not on the headset (the game then uses its own text field)</summary>
        public static bool ShowGamepadTextInput(EGamepadTextInputMode eInputMode, EGamepadTextInputLineMode eLineInputMode, string pchDescription, uint unCharMax, string pchExistingText) => false;

        public static bool GetEnteredGamepadTextInput(out string pchText, uint cchText)
        {
            pchText = "";
            return false;
        }

        public static bool DismissGamepadTextInput() => false;

        public static bool GetImageSize(int iImage, out uint pnWidth, out uint pnHeight)
        {
            pnWidth = pnHeight = 0;
            return false;
        }

        public static bool GetImageRGBA(int iImage, byte[] pubDest, int nDestBufferSize) => false;
    }

    public static class SteamScreenshots
    {
        public static void TriggerScreenshot() { }
    }
}
