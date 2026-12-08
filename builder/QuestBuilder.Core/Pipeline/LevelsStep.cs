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

    /// <summary>The script's exit code when memory ran out (OUT_OF_MEMORY in transcode_levels.py)</summary>
    public const int OutOfMemoryExitCode = 3;

    /// <summary>The script's main process at its peak, with some room: 2.9 GB on levels0-31 (phys_footprint on the Mac,
    /// 04.12.2026; before the converter went a file at a time, 43 GB)</summary>
    public const long MainProcessBytes = 7L << 29;

    /// <summary>One worker process at its peak, with some room: 0.25 GB measured (a decoded 4K texture and its mips)</summary>
    public const long WorkerBytes = 1L << 29;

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
            // Before each bundle: what is free now decides how many workers fit
            var memory = SystemMemory.Query();
            var jobs = Jobs(Environment.ProcessorCount, memory);
            Log.Info($"levels {OutputName(bundle)}: {memory}, {jobs} worker(s)");
            if (MemoryWarning(memory) is { } warning)
                Log.Warn(warning);
            var spec = new ProcessSpec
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
            };
            var result = await ProcessRunner.RunAsync(spec, line =>
            {
                if (TexturesRegex().Match(line) is { Success: true } m && int.Parse(m.Groups[2].Value) > 0)
                    Report(context, (index + int.Parse(m.Groups[1].Value) / double.Parse(m.Groups[2].Value)) / bundles.Count,
                        "levels", $"{index + 1}/{bundles.Count}");
            }, ct);
            if (result.ExitCode != 0)
                throw Failure(bundle, result, memory, spec);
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

    /// <summary>Workers for one bundle: half the cores (at most 8), fewer if the free memory (Windows) cannot hold the
    /// main process and that many workers. Never fewer than one: with too little memory the page file has to do</summary>
    public static int Jobs(int processorCount, MemoryStatus memory)
    {
        var jobs = Math.Clamp(processorCount / 2, 1, 8);
        var free = memory.Available ?? memory.Total;
        if (memory.CommitAvailable is { } commit)
            free = Math.Min(free, commit);
        var byMemory = (free - MainProcessBytes) / WorkerBytes;
        return (int)Math.Clamp(byMemory, 1, jobs);
    }

    /// <summary>A warning for the log when converting a bundle may run out of memory, or null</summary>
    public static string? MemoryWarning(MemoryStatus memory)
    {
        var needed = MainProcessBytes + WorkerBytes;
        if (memory.CommitAvailable is { } commit && commit < needed)
            return $"Low memory for the levels: {MemoryStatus.Gb(commit)} GB can still be committed (RAM plus page " +
                   $"file), converting a bundle needs about {MemoryStatus.Gb(needed)} GB. Close other programs or let " +
                   "Windows manage the page file on a disk with free space";
        if (memory.Total < needed)
            return $"Low memory for the levels: {MemoryStatus.Gb(memory.Total)} GB of RAM, converting a bundle needs " +
                   $"about {MemoryStatus.Gb(needed)} GB; it relies on the page file and is slow";
        return null;
    }

    /// <summary>A failed conversion: out of memory gets its own code and advice, anything else the script's output</summary>
    public static BuildException Failure(string bundle, ProcessResult result, MemoryStatus memory, ProcessSpec spec)
    {
        var details = $"{spec}\n{memory}\n{result.TailText}";
        if (result.ExitCode == OutOfMemoryExitCode || result.TailText.Contains("MemoryError", StringComparison.Ordinal))
            return new BuildException($"Not enough memory to convert {Path.GetFileName(bundle)} ({memory}): close other " +
                                      "programs or enlarge the page file, then build again", details) { Code = "levels-memory" };
        return new BuildException($"Could not convert {Path.GetFileName(bundle)} (exit code {result.ExitCode})", details);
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
