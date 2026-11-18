using System.Text;

namespace PeakQuest.Builder.Game;

/// <summary>The player's PEAK installation (the folder with PEAK.exe and PEAK_Data)</summary>
public sealed class GameInstall
{
    public const uint SteamAppId = 3527290;

    public GameInstall(string path)
    {
        Path = System.IO.Path.GetFullPath(path);
    }

    public string Path { get; }
    public string Data => System.IO.Path.Combine(Path, "PEAK_Data");
    public string Managed => System.IO.Path.Combine(Data, "Managed");
    public string AssemblyCSharp => System.IO.Path.Combine(Managed, "Assembly-CSharp.dll");
    /// <summary>Since 3.0 the daily levels: levels&lt;A&gt;-&lt;B&gt;.assetbundle, ~2 GB each (the levels step makes Android
    /// copies; the export leaves them out)</summary>
    public string MapsFolder => System.IO.Path.Combine(Data, "StreamingAssets", "maps");

    /// <summary>The level bundles, by file name</summary>
    public IReadOnlyList<string> LevelBundles() => Directory.Exists(MapsFolder)
        ? Directory.EnumerateFiles(MapsFolder, "levels*.assetbundle").Order(StringComparer.Ordinal).ToList()
        : [];

    /// <summary>The relative paths the export leaves out (the level bundles: handled by the levels step)</summary>
    public static bool IsLevelData(string relativePath) =>
        relativePath.StartsWith("PEAK_Data/StreamingAssets/maps/", StringComparison.OrdinalIgnoreCase);

    public static bool IsValid(string? path) =>
        !string.IsNullOrEmpty(path) && File.Exists(System.IO.Path.Combine(path, "PEAK_Data", "Managed", "Assembly-CSharp.dll"));

    /// <summary>What is wrong with a folder the player picked, or null if it is a game install</summary>
    public static string? Problem(string path)
    {
        if (!Directory.Exists(path))
            return "folder-missing";
        if (IsValid(path))
            return null;
        // A common mistake: the Steam library or steamapps folder instead of the game's own folder
        var nested = new[] { "PEAK", System.IO.Path.Combine("common", "PEAK"), System.IO.Path.Combine("steamapps", "common", "PEAK") }
            .Select(sub => System.IO.Path.Combine(path, sub)).FirstOrDefault(IsValid);
        return nested is not null ? "folder-parent:" + nested : "folder-not-game";
    }

    /// <summary>SHA-256 of Assembly-CSharp.dll: identifies the game version (kit.json lists the tested ones)</summary>
    public string AssemblyHash() => Hashing.Sha256File(AssemblyCSharp);

    /// <summary>Hash of the game's code (every DLL in Managed): the input of baking</summary>
    public string CodeFingerprint() =>
        Hashing.Directory(Managed, rel => rel.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Cheap fingerprint of all game files but the level bundles (relative path, size, modification time): the input of the export. Hashing
    /// 1.4 GB of data on every start would take too long; Steam updates change sizes and times.
    /// </summary>
    public string DataFingerprint()
    {
        var text = new StringBuilder();
        foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories)
                     .Select(f => (Rel: System.IO.Path.GetRelativePath(Path, f).Replace('\\', '/'), Full: f))
                     .Where(f => !f.Rel.StartsWith("BepInEx/", StringComparison.OrdinalIgnoreCase) &&
                                 // SteamCMD's own bookkeeping next to a game it downloaded (macOS)
                                 !f.Rel.StartsWith("steamapps/", StringComparison.Ordinal) &&
                                 !IsLevelData(f.Rel))
                     .OrderBy(f => f.Rel, StringComparer.Ordinal))
        {
            var info = new FileInfo(file.Full);
            text.Append(file.Rel).Append(' ').Append(info.Length).Append(' ')
                .Append(info.LastWriteTimeUtc.Ticks).Append('\n');
        }
        return Hashing.Sha256(text.ToString());
    }

    /// <summary>Steam's build id of the installed version, if the game sits in a Steam library</summary>
    public string? SteamBuildId()
    {
        var manifest = System.IO.Path.Combine(Path, "..", "..", $"appmanifest_{SteamAppId}.acf");
        // A game SteamCMD downloaded (macOS) keeps its manifest inside, in steamapps/
        var inside = System.IO.Path.Combine(Path, "steamapps", $"appmanifest_{SteamAppId}.acf");
        if (!File.Exists(manifest) && File.Exists(inside))
            manifest = inside;
        try
        {
            return File.Exists(manifest) ? VdfNode.Parse(File.ReadAllText(manifest)).Child("AppState")?.Value("buildid") : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>The game's version as players see it: the first line of version.txt ("3.1.0--logFile" in 3.1; the
    /// build gives the APK the same, since Photon's AppVersion comes from it), or null if it cannot be read</summary>
    public string? Version()
    {
        try
        {
            return File.ReadLines(System.IO.Path.Combine(Path, "version.txt")).FirstOrDefault()?.Trim() is { Length: > 0 } v ? v : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>The version for the window: "3.1.0" of "3.1.0--logFile" (the APK keeps the whole line)</summary>
    public string? DisplayVersion() => Version() is { } v ? v.Split("--")[0] : null;

    /// <summary>The game's build hash, version.txt's second line (55f91cd1d for 3.1)</summary>
    public string? BuildHash()
    {
        try
        {
            return File.ReadLines(System.IO.Path.Combine(Path, "version.txt")).Skip(1).FirstOrDefault()?.Trim();
        }
        catch (IOException)
        {
            return null;
        }
    }
}
