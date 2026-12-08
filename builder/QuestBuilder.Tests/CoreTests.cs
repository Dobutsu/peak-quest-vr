using System.Text;
using PeakQuest.Builder.Pipeline;
using PeakQuest.Builder.Quest;
using PeakQuest.Builder.Updates;

namespace PeakQuest.Builder.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly string temp = Directory.CreateTempSubdirectory("peakquest-tests").FullName;

    public void Dispose() => Directory.Delete(temp, recursive: true);

    [Fact]
    public void Shaders_GeneratedOnesAreNotInTheRepository()
    {
        var tools = Path.Combine(RepoRoot(), "unity-tools");
        var handWritten = Directory.EnumerateFiles(Path.Combine(tools, "Shaders"), "*.shader")
            .Select(f => (File: f, Text: File.ReadAllText(f))).ToList();
        Assert.DoesNotContain(handWritten, s => s.Text.Contains("by scripts/port_shader.py"));
        var ported = File.ReadAllLines(Path.Combine(tools, "ported-shaders.txt"))
            .Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
        Assert.Equal(ported.Count, ported.Distinct().Count());
        var names = handWritten.Select(s => s.Text.Split('"')[1]).ToHashSet();
        Assert.Empty(ported.Where(names.Contains));
    }

    [Fact]
    public void Levels_NamesAndVersion()
    {
        Assert.Equal("Levels0-31.assetBundle", LevelsStep.OutputName("levels0-31.assetbundle"));
        Assert.True(Game.GameInstall.IsLevelData("PEAK_Data/StreamingAssets/maps/levels0-31.assetbundle"));
        Assert.False(Game.GameInstall.IsLevelData("PEAK_Data/StreamingAssets/aa/catalog.json"));
        File.WriteAllText(Path.Combine(temp, "version.txt"), "3.1.0--logFile\n55f91cd1d\n");
        var game = new Game.GameInstall(temp);
        Assert.Equal("3.1.0--logFile", game.Version());
        Assert.Equal("3.1.0", game.DisplayVersion());
        Assert.Equal("55f91cd1d", game.BuildHash());
    }

    [Fact]
    public void Levels_WorkersFollowFreeMemory()
    {
        const long gb = 1L << 30;
        // The Mac (no free memory figure): half the cores
        Assert.Equal(5, LevelsStep.Jobs(10, new MemoryStatus(32 * gb, null, null, null)));
        Assert.Equal(8, LevelsStep.Jobs(32, new MemoryStatus(64 * gb, null, null, null)));
        // Issue #1: 4 cores, 8 GB, little free and a small page file: one worker, and a warning
        var weak = new MemoryStatus(8 * gb, 3 * gb, 9 * gb, 3 * gb);
        Assert.Equal(1, LevelsStep.Jobs(4, weak));
        Assert.NotNull(LevelsStep.MemoryWarning(weak));
        // Plenty free: the cores decide
        var strong = new MemoryStatus(32 * gb, 24 * gb, 40 * gb, 30 * gb);
        Assert.Equal(4, LevelsStep.Jobs(8, strong));
        Assert.Null(LevelsStep.MemoryWarning(strong));
        // Free RAM, but a full commit limit: the commit limit decides
        Assert.Equal(1, LevelsStep.Jobs(16, new MemoryStatus(32 * gb, 24 * gb, 12 * gb, LevelsStep.MainProcessBytes)));
        // 8 GB with 5 GB free: two workers on four cores
        Assert.Equal(2, LevelsStep.Jobs(4, new MemoryStatus(8 * gb, 5 * gb, 16 * gb, 10 * gb)));
    }

    [Fact]
    public void Levels_OutOfMemoryHasItsOwnCode()
    {
        var spec = new ProcessSpec { FileName = "python", Arguments = ["transcode_levels.py"] };
        var memory = new MemoryStatus(8L << 30, 1L << 30, 9L << 30, 1L << 30);
        var oom = LevelsStep.Failure("levels0-31.assetbundle",
            new ProcessResult(LevelsStep.OutOfMemoryExitCode, ["OUT OF MEMORY: MemoryError: "]), memory, spec);
        Assert.Equal("levels-memory", oom.Code);
        // A MemoryError the script could not catch (exit code 1) is still out of memory
        var uncaught = LevelsStep.Failure("levels0-31.assetbundle",
            new ProcessResult(1, ["  File \"EndianBinaryWriter.py\", line 37, in write", "MemoryError"]), memory, spec);
        Assert.Equal("levels-memory", uncaught.Code);
        var other = LevelsStep.Failure("levels0-31.assetbundle", new ProcessResult(1, ["KeyError: 'lightMapData'"]),
            memory, spec);
        Assert.Null(other.Code);
        Assert.Contains("exit code 1", other.Message);
    }

    [Theory]
    [InlineData("1.2.3", 10203)]
    [InlineData("1.0.0", 10000)]
    [InlineData("0.0.0", 1)]
    [InlineData("dev", 1)]
    [InlineData("2.10.5", 21005)]
    public void VersionCode_GrowsWithReleases(string version, int code) =>
        Assert.Equal(code, BuildOptions.VersionCodeOf(version));

    [Fact]
    public async Task UnityLogTail_ReportsTheLatestLineAndHowLongAgo()
    {
        var log = Path.Combine(temp, "unity-build.log");
        File.WriteAllText(log,
            "2026-10-09T22:21:38.161Z|0x0203493f80|first line\n" +
            "2026-10-09T22:21:39.000Z|0x0203493f80|Starting: java -classpath gradle-wrapper.jar\n\n" +
            "a partial line without its end");
        var lines = new List<string>();
        (string Line, TimeSpan Quiet)? latest = null;
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(3.5));
        var tail = UnityBuildStep.TailAsync(log, new Watcher(lines), (line, quiet) => latest = (line, quiet), stop.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tail);

        Assert.Equal(["first line", "Starting: java -classpath gradle-wrapper.jar", ""], lines);
        Assert.NotNull(latest);
        Assert.Equal("Starting: java -classpath gradle-wrapper.jar", latest.Value.Line);
        Assert.InRange(latest.Value.Quiet, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3.5));
    }

    private sealed class Watcher(List<string> lines) : UnityBuildStep.IUnityLogWatcher
    {
        public void OnLine(string line) => lines.Add(line);
        public void OnTick() { }
    }

    [Fact]
    public void PluginGuids_MatchTheBashPipeline()
    {
        // The GUIDs scripts/make-project.sh wrote (`printf '...' | md5 -q`): the project and its Library stay the same
        Assert.Equal("2981204f899adfac81554c2191f4e392", Hashing.Md5Hex("peakquest-peakvr:com.andrey04o.PeakVR.dll"));
        Assert.Equal("be6798f863ffde42cc74fc03f1978328", Hashing.Md5Hex("peakquest-steamkit:SteamKit2"));
        Assert.Equal("db8ca77d8a85af13826d941843d6b352", Hashing.Md5Hex("peakquest-native:libopus_egpv"));
    }

    [Fact]
    public void Signing_AcceptsOnlyTheRightKeyAndBytes()
    {
        var (privateKey, publicKey) = ReleaseSigning.GenerateKey();
        var (_, otherPublicKey) = ReleaseSigning.GenerateKey();
        var data = Encoding.UTF8.GetBytes("{\"version\":\"1.0.1\"}");
        var signature = ReleaseSigning.Sign(data, privateKey);

        Assert.True(ReleaseSigning.Verify(data, signature, publicKey));
        Assert.Equal(publicKey, ReleaseSigning.PublicKeyOf(privateKey));
        Assert.False(ReleaseSigning.Verify(data, signature, otherPublicKey));
        Assert.False(ReleaseSigning.Verify(Encoding.UTF8.GetBytes("{\"version\":\"9.9.9\"}"), signature, publicKey));
        Assert.False(ReleaseSigning.Verify(data, "not base64!", publicKey));
    }

    [Theory]
    [InlineData("1.0.1", "1.0.0", true)]
    [InlineData("1.10.0", "1.9.9", true)]
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("0.9.0", "1.0.0", false)]
    [InlineData("garbage", "1.0.0", false)]
    public void IsNewer_ComparesVersionsNumerically(string candidate, string current, bool newer) =>
        Assert.Equal(newer, ReleaseManifest.IsNewer(candidate, current));

    [Fact]
    public void ReleaseManifest_ReadsWhatReleaseCommandsWrite()
    {
        const string json = """
            {
              "version": "1.0.1",
              "published": "2026-10-10T12:00:00Z",
              "notes": { "ru": "Исправления", "en": "Fixes" },
              "builder": { "win-x64": { "url": "PeakQuestBuilder-1.0.1-win-x64.zip", "sha256": "ab", "size": 42 } }
            }
            """;
        var manifest = ReleaseManifest.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal("1.0.1", manifest.Version);
        Assert.Equal("Исправления", manifest.NotesFor("ru"));
        Assert.Equal("Fixes", manifest.NotesFor("de"));
        Assert.Equal(42, manifest.Builder["win-x64"].Size);
    }

    [Fact]
    public void Adb_ParsesDevicesAndStates()
    {
        var devices = Adb.ParseDevices(
        [
            "* daemon not running; starting now at tcp:5037",
            "* daemon started successfully",
            "List of devices attached",
            "2G0YC5ZG8F0123       device usb:1-1 product:eureka model:Quest_3 device:eureka transport_id:2",
            "192.168.1.16:5555    unauthorized transport_id:3",
            "",
        ]);

        Assert.Equal(2, devices.Count);
        Assert.True(devices[0].Ready);
        Assert.True(devices[0].IsQuest);
        Assert.Equal("Quest 3", devices[0].Model);
        Assert.True(devices[1].Unauthorized);
        Assert.False(devices[1].Ready);
    }

    [Theory]
    [InlineData("[ 1234/5678  12s] C_Android_arm64 Library/Bee/artifacts/x.o", true)]
    [InlineData("[291/296    0s] Csc Library/Bee/artifacts/1300b0aP.dag/Assembly-CSharp.dll", true)]
    [InlineData("Start importing Assets/x.prefab", false)]
    public void BeeSteps_AreRecognized(string line, bool match) =>
        Assert.Equal(match, UnityBuildStep.BeeStepRegex().IsMatch(line));

    [Theory]
    [InlineData("2026-10-09T22:21:43.268Z|0x0203493f80|Start importing ProjectSettings/TagManager.asset", "Start importing ProjectSettings/TagManager.asset")]
    [InlineData("2026-10-09T22:21:43.268Z|0x0203493f80|[ 323/16996  0s] CopyFiles x", "[ 323/16996  0s] CopyFiles x")]
    [InlineData("[QuestBuild] result: Succeeded", "[QuestBuild] result: Succeeded")]
    [InlineData("a|0x1|b", "a|0x1|b")]
    public void UnityLogTimestamps_AreStripped(string line, string expected) =>
        Assert.Equal(expected, UnityBuildStep.WithoutTimestamp(line));

    [Fact]
    public void Kit_ReadsTheManifestTemplate()
    {
        var kitDir = Path.Combine(temp, "kit");
        Directory.CreateDirectory(kitDir);
        File.Copy(Path.Combine(RepoRoot(), "builder", "kit.json"), Path.Combine(kitDir, "kit.json"));

        var kit = Kit.Load(kitDir);

        Assert.Equal("6000.3.15f1", kit.Manifest.Unity.Version);
        Assert.Equal("1.6.0", kit.Manifest.Downloads.PeakVR.Version);
        Assert.Contains(kit.Manifest.Downloads.NuGet, p => p.Id == "peakmodding.peaklib.ui" && p.Lib == "lib/netstandard2.1");
        Assert.True(kit.Manifest.Downloads.AssetRipper.Files.ContainsKey("win-x64"));
        Assert.True(kit.Manifest.Downloads.Uv.Files.ContainsKey("win-x64"));
        Assert.NotEmpty(kit.Manifest.TestedGames);
        Assert.All(kit.Manifest.Downloads.NuGet, p => Assert.Equal(64, p.Sha256.Length));
    }

    [Fact]
    public void WorkspaceProblems_AreReported()
    {
        Assert.Equal("workspace-not-ascii", AppSettings.WorkspaceProblem(Path.Combine(temp, "Сборка"), null));
        var game = Path.Combine(temp, "PEAK");
        Assert.Equal("workspace-in-game", AppSettings.WorkspaceProblem(Path.Combine(game, "build"), game));
        Assert.Null(AppSettings.WorkspaceProblem(Path.Combine(temp, "PeakQuest"), game));
    }

    [Fact]
    public void BuildState_SurvivesARoundTripAndDamage()
    {
        var path = Path.Combine(temp, "state.json");
        var state = new BuildState { GamePath = "/games/PEAK", DownloadsAccepted = true };
        state.Stamps["export"] = "abc";
        state.Save(path);

        var loaded = BuildState.Load(path);
        Assert.Equal("/games/PEAK", loaded.GamePath);
        Assert.True(loaded.DownloadsAccepted);
        Assert.Equal("abc", loaded.Stamps["export"]);

        File.WriteAllText(path, "{ broken");
        Assert.Null(BuildState.Load(path).GamePath);
    }

    [Fact]
    public async Task UpdateSource_ReadsALocalFolder()
    {
        var release = Path.Combine(temp, "release");
        Directory.CreateDirectory(release);
        var zip = Path.Combine(release, "PeakQuestBuilder-99.0.0-win-x64.zip");
        File.WriteAllText(zip, "zip");
        var rid = Platform.Rid;
        File.WriteAllText(Path.Combine(release, "latest.json"),
            $$"""{ "version": "99.0.0", "published": "2026-10-10T00:00:00Z", "notes": {}, "builder": { "{{rid}}": { "url": "PeakQuestBuilder-99.0.0-win-x64.zip", "sha256": "{{Hashing.Sha256File(zip)}}", "size": 3 } } }""");

        var source = UpdateSource.Resolve(release)!;
        var manifest = await source.CheckAsync(CancellationToken.None);

        Assert.NotNull(manifest);
        var downloaded = await source.DownloadAsync(manifest, Path.Combine(temp, "downloads"), null, CancellationToken.None);
        Assert.Equal("zip", File.ReadAllText(downloaded));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "builder")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
