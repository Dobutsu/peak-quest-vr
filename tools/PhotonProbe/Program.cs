using System.Text.RegularExpressions;
using PhotonProbe;

// Roadmap B1: can a device without the Steam client (the Quest) get into PEAK's Photon and a PC host's room?
// PEAK 3.0 logs into Photon with a Steam session ticket (SteamPhotonAuthManager); the name server refuses
// AuthType None since then. Steam here is SteamKit2, logged in by QR code with the Steam mobile app.
//
//   PhotonProbe login [--force-qr]          log in by QR, keep the refresh token in work/steam-session.json
//   PhotonProbe friends                     friends playing PEAK now, with their Steam lobby
//   PhotonProbe photon [<room code>]        Steam ticket -> Photon (PEAK's AppId and matchmaking version);
//                                           with a code (host's pause menu) joins that room and leaves at once
//   PhotonProbe anon [<room code>]          the same without Steam (AuthType None), as PEAK 2.x
//   options: --version 3.0 (Application.version's major.minor) --region eu --name QuestProbe
//
// The region comes from the code's first letter, as in MainMenuJoinRoomPage.JoinRoom / Utilities.CodeToRegion.
// The Photon AppId is read from the exported PhotonServerSettings (game data, kept out of git).

string[] regions = ["us", "usw", "ussc", "eu", "au", "za", "asia", "cae", "in", "jp", "sa", "kr", "tr", "ru", "rue"];

var command = args.FirstOrDefault(a => !a.StartsWith("--")) ?? "photon";
var positional = args.Where((a, i) => !a.StartsWith("--") && (i == 0 || !args[i - 1].StartsWith("--"))).Skip(1).ToList();
var code = positional.FirstOrDefault()?.ToUpperInvariant();
// BuildVersion.ToMatchmaking: "3.0.0" -> "3.0"
var version = Option("version") ?? "3.0";
var region = Option("region") ?? (code is null ? "eu" : regions[Math.Clamp(code[0] - 'A', 0, regions.Length - 1)]);

var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
var workDir = Path.Combine(root, "work");
var settingsPath = Path.Combine(workDir, "export/ExportedProject/Assets/Resources/PhotonServerSettings.asset");
var appId = Regex.Match(File.ReadAllText(settingsPath), @"AppIdRealtime: (\S+)").Groups[1].Value;

if (command == "anon")
{
    var anon = new Probe(code);
    // NetworkingUtilities.GetBestUserID without Steam: a random uint kept in PlayerPrefs
    anon.Connect(appId, version, region, ((uint)Random.Shared.Next()).ToString(), Option("name") ?? "QuestProbe");
    return Finish(anon, anon.Run(TimeSpan.FromSeconds(30)));
}

using var steam = new SteamSession(workDir);
if (!await steam.LogOnAsync(args.Contains("--force-qr")))
    return Exit(2, "Steam logon failed");

switch (command)
{
    case "login":
        return Exit(0, $"Steam session saved to {Path.Combine(workDir, "steam-session.json")}");

    case "friends":
    {
        steam.RequestFriendsPresence();
        await Task.Delay(TimeSpan.FromSeconds(4));
        var playing = steam.Friends.Snapshot().Where(f => f.AppId == SteamSession.PeakAppId).OrderBy(f => f.Name).ToList();
        foreach (var f in playing)
            Console.WriteLine($"{f.Name,-32} steamid={f.SteamId} lobby={(f.LobbyId == 0 ? "-" : f.LobbyId)}");
        return Exit(0, $"{playing.Count} friends playing PEAK");
    }

    case "photon":
    {
        var (ticket, hex) = await steam.GetPeakAuthTicketAsync();
        Console.WriteLine($"[steam] auth session ticket for app {SteamSession.PeakAppId}: {ticket.Ticket.Length} bytes");
        using (ticket)
        {
            var probe = new Probe(code);
            if (!probe.Connect(appId, version, region, steam.SteamId!.ConvertToUInt64().ToString(), Option("name") ?? steam.PersonaName, hex))
                return Exit(4, "ConnectUsingSettings refused to start");
            return Finish(probe, probe.Run(TimeSpan.FromSeconds(45)));
        }
    }

    default:
        return Exit(64, $"unknown command '{command}'");
}

string? Option(string key)
{
    var i = Array.IndexOf(args, $"--{key}");
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static int Finish(Probe probe, Probe.Outcome outcome)
{
    Console.WriteLine($"RESULT: {outcome}{(probe.Failure is null ? "" : $" ({probe.Failure})")}");
    return outcome is Probe.Outcome.Failed or Probe.Outcome.Pending ? 1 : 0;
}

static int Exit(int code, string message)
{
    Console.WriteLine(code == 0 ? message : $"ERROR: {message}");
    return code;
}
