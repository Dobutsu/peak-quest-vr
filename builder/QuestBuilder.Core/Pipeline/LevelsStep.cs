using System.Text.RegularExpressions;

namespace PeakQuest.Builder.Pipeline;

/// <summary>
/// Android copies of the game's level bundles (PEAK_Data/StreamingAssets/maps/levels&lt;A&gt;-&lt;B&gt;.assetbundle, ~2 GB
/// each, seven in 3.1), made without Unity by scripts/transcode_levels.py: target platform, renamed assemblies, ASTC
/// textures. They do not go into the APK: the installation pushes them to the headset's
/// /sdcard/Android/data/io.peakvr.quest/files/maps, where the game's MapBundleService looks (PlatformOverrides).
/// Each bundle is done once per input and converter: a stopped build resumes with the next bundle, and a builder
/// update that leaves the converter alone converts nothing again.
/// </summary>
public sealed partial class LevelsStep : BuildStep
{
    public const string Script = "transcode_levels.py";

    public override string Id => "levels";

    public override string Stamp(BuildContext context, IReadOnlyDictionary<string, string> earlierStamps) =>
        Hashing.Combine([Id, .. context.Game.LevelBundles().Select(b => BundleStamp(context, b))]);

    public override bool ResultExists(BuildContext context) =>
        context.Game.LevelBundles().All(b => File.Exists(OutputPath(context.Workspace, b)));

    /// <summary>The Android copy's file name: MapBundleService lists "*Levels*.assetBundle", which on Android is case
    /// sensitive (levels0-31.assetbundle -> Levels0-31.assetBundle)</summary>
    public static string OutputName(string bundle)
    {
        var name = Path.GetFileNameWithoutExtension(bundle);
        return "Levels" + name["levels".Length..] + ".assetBundle";
    }

    public static string OutputPath(Workspace workspace, string bundle) => Path.Combine(workspace.Levels, OutputName(bundle));

    /// <summary>The Android copies to push, in the game's order</summary>
    public static IReadOnlyList<string> Outputs(BuildContext context) =>
        context.Game.LevelBundles().Select(b => OutputPath(context.Workspace, b)).ToList();

    public override async Task RunAsync(BuildContext context, CancellationToken ct)
    {
        var bundles = context.Game.LevelBundles();
        if (bundles.Count == 0)
            throw new BuildException("The game has no level bundles (PEAK_Data/StreamingAssets/maps): an incomplete " +
                                     "installation? Let Steam verify the game's files") { Code = "levels-missing" };
        Directory.CreateDirectory(context.Workspace.Levels);
        // Each worker holds a batch of decoded textures; with every core the bundle and its copy (~4 GB) and the
        // workers stayed under 12 GB on the Mac
        var jobs = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
        for (var i = 0; i < bundles.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var bundle = bundles[i];
            var output = OutputPath(context.Workspace, bundle);
            var marker = output + ".stamp";
            var stamp = BundleStamp(context, bundle);
            if (File.Exists(output) && File.Exists(marker) && File.ReadAllText(marker).Trim() == stamp)
                continue;
            FileOps.DeleteFile(marker);
            var index = i;
            Report(context, i / (double)bundles.Count, "levels", $"{i + 1}/{bundles.Count}");
            await ProcessRunner.RunCheckedAsync(new ProcessSpec
            {
                FileName = context.Python.PythonExe,
                Arguments = [Path.Combine(context.Kit.Scripts, Script), bundle, output, "--jobs", jobs.ToString()],
                WorkingDirectory = context.Workspace.Root,
                Environment = new Dictionary<string, string?>
                {
                    ["PYTHONUTF8"] = "1",
                    ["PYTHONIOENCODING"] = "utf-8",
                    ["PYTHONDONTWRITEBYTECODE"] = "1",
                    ["PYTHONHOME"] = null,
                    ["PYTHONPATH"] = null,
                },
                LogPrefix = $"[levels {OutputName(bundle)}] ",
            }, $"Could not convert {Path.GetFileName(bundle)}", line =>
            {
                if (TexturesRegex().Match(line) is { Success: true } m && int.Parse(m.Groups[2].Value) > 0)
                    Report(context, (index + int.Parse(m.Groups[1].Value) / double.Parse(m.Groups[2].Value)) / bundles.Count,
                        "levels", $"{index + 1}/{bundles.Count}");
            }, ct);
            File.WriteAllText(marker, stamp);
        }
        // Copies of bundles the game no longer has
        var wanted = bundles.Select(OutputName).ToHashSet(StringComparer.Ordinal);
        foreach (var old in Directory.EnumerateFiles(context.Workspace.Levels, "Levels*.assetBundle"))
            if (!wanted.Contains(Path.GetFileName(old)))
            {
                FileOps.DeleteFile(old);
                FileOps.DeleteFile(old + ".stamp");
            }
    }

    /// <summary>A bundle's input: its size and time (hashing 2 GB each would take too long; Steam updates change both)
    /// and the converter with the Python packages it runs on</summary>
    private static string BundleStamp(BuildContext context, string bundle)
    {
        var info = new FileInfo(bundle);
        return Hashing.Combine(Path.GetFileName(bundle), info.Length.ToString(), info.LastWriteTimeUtc.Ticks.ToString(),
            Hashing.Sha256File(Path.Combine(context.Kit.Scripts, Script)), Hashing.Sha256File(context.Kit.PythonLock));
    }

    [GeneratedRegex(@"^\s*(\d+)/(\d+) textures")]
    private static partial Regex TexturesRegex();
}
