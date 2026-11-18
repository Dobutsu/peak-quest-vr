using System.Text;
using System.Text.RegularExpressions;
using PeakQuest.Steam;
using Steamworks;

// Roadmap B2: the Steamworks.NET stand-in (tools/SteamShim) with its SteamKit2 backend, called as PEAK calls it:
// SteamManager.Awake (RestartAppIfNecessary, Init), SteamLobbyHandler (CreateLobby -> LobbyCreated_t, LobbyEnter_t;
// SetLobbyData; RequestLobbyData -> LobbyDataUpdate_t), SteamPhotonAuthManager (GetAuthSessionTicket -> Photon with
// AuthType Steam), SteamRuntimeManager (RequestUserStats -> UserStatsReceived_t). The session is work/steam-session.json
// (tools/PhotonProbe login).
//
//   SteamShimProbe host       all of the above, then leaves the lobby
//   SteamShimProbe join <lobby id>   RequestLobbyData, JoinLobby, asks for the room over lobby chat as a guest does

var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
var work = Path.Combine(root, "work");
SteamBackend.Log = m => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {m}");
CallbackDispatcher.ExceptionHandler = e => Console.WriteLine($"EXCEPTION in a handler: {e}");
SteamBackend.Current = new SteamKitBackend(Path.Combine(work, "steam-session.json"));

var command = args.FirstOrDefault() ?? "host";
var failures = new List<string>();
void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
    if (!ok) failures.Add(what);
}

// Runs SteamAPI.RunCallbacks (SteamManager.Update) until the condition holds or the time is up
bool Pump(Func<bool> done, double seconds)
{
    var until = DateTime.UtcNow.AddSeconds(seconds);
    while (DateTime.UtcNow < until)
    {
        SteamAPI.RunCallbacks();
        if (done()) return true;
        Thread.Sleep(16);
    }
    return done();
}

Check(!SteamAPI.RestartAppIfNecessary(new AppId_t(3527290u)), "RestartAppIfNecessary false");
Check(SteamAPI.Init(), "SteamAPI.Init");
Check(SteamUser.BLoggedOn(), $"logged on as {SteamFriends.GetPersonaName()} ({SteamUser.GetSteamID()})");

LobbyCreated_t? created = null;
LobbyEnter_t? entered = null;
LobbyDataUpdate_t? dataUpdate = null;
UserStatsReceived_t? statsReceived = null;
var chat = new List<(ulong user, byte[] data)>();
var keep = new object[]
{
    Callback<LobbyCreated_t>.Create(p => created = p),
    Callback<LobbyEnter_t>.Create(p => entered = p),
    Callback<LobbyDataUpdate_t>.Create(p => dataUpdate = p),
    Callback<UserStatsReceived_t>.Create(p => statsReceived = p),
    Callback<LobbyChatMsg_t>.Create(p =>
    {
        var buffer = new byte[1024];
        var n = SteamMatchmaking.GetLobbyChatEntry(new CSteamID(p.m_ulSteamIDLobby), (int)p.m_iChatID, out var user, buffer, buffer.Length, out _);
        chat.Add(((ulong)user, buffer.Take(n).ToArray()));
        Console.WriteLine($"     lobby chat from {user}: {n} bytes, type {(n > 0 ? buffer[0] : 0)}");
    }),
};

SteamUserStats.RequestUserStats(SteamUser.GetSteamID());
Check(Pump(() => statsReceived != null, 5) && statsReceived.Value.m_eResult == EResult.k_EResultOK, "RequestUserStats -> UserStatsReceived_t OK");
SteamUserStats.GetStat("MaxHeight", out var height);
Check(SteamUserStats.SetStat("MaxHeight", height) && SteamUserStats.StoreStats(), $"stats: MaxHeight {height}, stored");

if (command == "host")
{
    // SteamLobbyAPI.CreateLobby (Friends lobby, NetworkingUtilities.MAX_PLAYERS)
    SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, 4);
    Check(Pump(() => created != null && entered != null, 20), "CreateLobby -> LobbyCreated_t, then LobbyEnter_t");
    if (created == null)
        return Finish();
    var lobby = new CSteamID(created.Value.m_ulSteamIDLobby);
    Check(created.Value.m_eResult == EResult.k_EResultOK && lobby != CSteamID.Nil, $"lobby {lobby}: {created.Value.m_eResult}");

    Check(SteamMatchmaking.SetLobbyData(lobby, "PeakVersion", "3.0"), "SetLobbyData PeakVersion");
    Check(SteamMatchmaking.SetLobbyData(lobby, "PhotonRegion", "eu"), "SetLobbyData PhotonRegion");
    Check(SteamMatchmaking.SetLobbyData(lobby, "CurrentScene", "Airport"), "SetLobbyData CurrentScene");
    Check(SteamMatchmaking.GetNumLobbyMembers(lobby) == 1 && SteamMatchmaking.GetLobbyMemberByIndex(lobby, 0) == SteamUser.GetSteamID(),
        "the lobby's one member is us");
    Thread.Sleep(1500);
    dataUpdate = null;
    Check(SteamMatchmaking.RequestLobbyData(lobby), "RequestLobbyData sent");
    Check(Pump(() => dataUpdate != null, 15) && dataUpdate.Value.m_bSuccess == 1, "LobbyDataUpdate_t success");
    Console.WriteLine($"     lobby data as Steam has it: PeakVersion={SteamMatchmaking.GetLobbyData(lobby, "PeakVersion")} " +
                      $"PhotonRegion={SteamMatchmaking.GetLobbyData(lobby, "PhotonRegion")}");
    // The guest's request for the room name: our own message comes back from Steam; PEAK ignores its own
    Check(SteamMatchmaking.SendLobbyChatMsg(lobby, new byte[] { 1 }, 1), "SendLobbyChatMsg");

    if (args.Contains("--wait"))
    {
        // For a second device: lobby id to join, and answers its room request as the host does
        Console.WriteLine($"     waiting 120 s in lobby {lobby} (SteamShimProbe join {lobby} from another account)");
        var answered = 0;
        Pump(() =>
        {
            while (answered < chat.Count)
            {
                var (user, data) = chat[answered++];
                if (data.Length > 0 && data[0] == 1)
                {
                    var room = Encoding.ASCII.GetBytes("probe-room");
                    var reply = new byte[] { 2 }.Concat(BitConverter.GetBytes(room.Length)).Concat(room).ToArray();
                    SteamMatchmaking.SendLobbyChatMsg(lobby, reply, reply.Length);
                    Console.WriteLine($"     answered {user}'s room request");
                }
            }
            return false;
        }, 120);
    }
    SteamMatchmaking.LeaveLobby(lobby);
}
else if (command == "join" && args.Length > 1)
{
    var lobby = new CSteamID(ulong.Parse(args[1]));
    Check(SteamMatchmaking.RequestLobbyData(lobby), "RequestLobbyData sent");
    Check(Pump(() => dataUpdate != null, 15) && dataUpdate.Value.m_bSuccess == 1, "LobbyDataUpdate_t success");
    Console.WriteLine($"     PeakVersion={SteamMatchmaking.GetLobbyData(lobby, "PeakVersion")}");
    SteamMatchmaking.JoinLobby(lobby);
    Check(Pump(() => entered != null, 15) && entered.Value.m_EChatRoomEnterResponse == 1, "JoinLobby -> LobbyEnter_t success");
    Check(SteamMatchmaking.SendLobbyChatMsg(lobby, new byte[] { 1 }, 1), "asked for the room (lobby chat)");
    Check(Pump(() => chat.Any(c => c.data.Length > 0 && c.data[0] == 2), 15), "the host answered with the room");
    SteamMatchmaking.LeaveLobby(lobby);
}

// SteamPhotonAuthManager: the ticket into Photon
var buffer = new byte[1024];
var identity = new SteamNetworkingIdentity();
identity.SetSteamID(SteamUser.GetSteamID());
var handle = SteamUser.GetAuthSessionTicket(buffer, buffer.Length, out var length, ref identity);
Check(handle != HAuthTicket.Invalid && length > 0, $"GetAuthSessionTicket: {length} bytes");
if (length > 0)
{
    var hex = string.Concat(buffer.Take((int)length).Select(b => b.ToString("x2")));
    var settings = File.ReadAllText(Path.Combine(work, "export/ExportedProject/Assets/Resources/PhotonServerSettings.asset"));
    var appId = Regex.Match(settings, @"AppIdRealtime: (\S+)").Groups[1].Value;
    var probe = new PhotonProbe.Probe(null);
    probe.Connect(appId, "3.0", "eu", SteamUser.GetSteamID().m_SteamID.ToString(), SteamFriends.GetPersonaName(), hex);
    var outcome = probe.Run(TimeSpan.FromSeconds(30));
    Check(outcome == PhotonProbe.Probe.Outcome.ConnectedToMaster, $"Photon with the shim's ticket: {outcome} {probe.Failure}");
}
SteamUser.CancelAuthTicket(handle);
GC.KeepAlive(keep);
return Finish();

int Finish()
{
    SteamAPI.Shutdown();
    Console.WriteLine(failures.Count == 0 ? "RESULT: all passed" : $"RESULT: {failures.Count} failed: {string.Join("; ", failures)}");
    return failures.Count == 0 ? 0 : 1;
}
