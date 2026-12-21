using PeakQuest.Builder.Game;
using PeakQuest.Builder.Setup;

namespace PeakQuest.Builder.Pipeline;

/// <summary>Legacy CLI option. Both values now select the universal APK</summary>
public enum Headset { Quest, Pico }

public sealed class BuildOptions
{
    /// <summary>APK file name in the workspace's build folder, without .apk</summary>
    public string ApkName { get; init; } = "PEAK-Quest";
    /// <summary>Unity development build (-developmentBuild)</summary>
    public bool Development { get; init; }
    /// <summary>Profileable release build with IL2CPP symbols (-profiling)</summary>
    public bool Profiling { get; init; }
    public string VersionName { get; init; } = Platform.BuilderVersion;
    public int VersionCode { get; init; } = VersionCodeOf(Platform.BuilderVersion);
    /// <summary>Run every step even if its inputs did not change</summary>
    public bool Force { get; init; }
    /// <summary>Run only these steps (ids); null: all that are not up to date</summary>
    public IReadOnlySet<string>? Only { get; init; }
    /// <summary>Kept for old CLI invocations; no separate Pico APK is made</summary>
    public Headset Headset { get; init; } = Headset.Quest;
    /// <summary>One APK for Quest and Pico. False only for the CLI's --quest-only test build</summary>
    public bool Universal { get; init; } = true;

    /// <summary>The APK Unity builds (Quest only)</summary>
    public string ApkPath(Workspace workspace) => Path.Combine(workspace.Build, ApkName + ".apk");

    /// <summary>The universal step's APK next to Unity's (PEAK-Quest-1.0.5 -> PEAK-VR-1.0.5)</summary>
    public string UniversalApkPath(Workspace workspace) => Path.Combine(workspace.Build, UniversalApkName(ApkName) + ".apk");

    /// <summary>The final APK, or Unity's for a Quest-only test build</summary>
    public string FinalApkPath(Workspace workspace) => Universal ? UniversalApkPath(workspace) : ApkPath(workspace);

    public static string UniversalApkName(string apkName) =>
        apkName.Contains("Quest", StringComparison.Ordinal) ? apkName.Replace("Quest", "VR", StringComparison.Ordinal) : apkName + "-universal";

    /// <summary>"quest" or "pico", as state.json and the command line spell it</summary>
    public static string HeadsetId(Headset headset) => headset == Headset.Pico ? "pico" : "quest";

    /// <summary>Whether an APK built for <paramref name="builtFor"/> (state.json lastApkHeadset: null = an old Quest
    /// one, "quest", "pico" or "universal") installs on <paramref name="headset"/>; the universal one fits both</summary>
    public static bool ApkFits(string? builtFor, Headset headset) =>
        builtFor == "universal" || (builtFor ?? "quest") == HeadsetId(headset);

    public static Headset ParseHeadset(string? id) => id switch
    {
        null or "quest" => Headset.Quest,
        "pico" => Headset.Pico,
        _ => throw new BuildException($"unknown headset {id}: quest or pico"),
    };

    /// <summary>Android versionCode of a version: 1.2.3 -> 10203 (always growing with releases; 0.0.0 -> 1)</summary>
    public static int VersionCodeOf(string version)
    {
        var parts = version.Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).Concat([0, 0, 0]).Take(3).ToArray();
        return Math.Max(1, parts[0] * 10000 + parts[1] * 100 + parts[2]);
    }
}

/// <summary>Everything a build step works with</summary>
public sealed class BuildContext
{
    public required Workspace Workspace { get; init; }
    public required Kit Kit { get; init; }
    public required GameInstall Game { get; init; }
    /// <summary>Set once Unity is installed (export and bake run without it)</summary>
    public required UnityInstall? Unity { get; set; }
    public required PythonEnv Python { get; init; }
    public required ToolLauncher Tools { get; init; }
    public required ThirdParty ThirdParty { get; init; }
    /// <summary>Java and ovrport checked before Unity, or null for a Quest-only test build</summary>
    public UniversalTools? UniversalTools { get; set; }
    public required BuildState State { get; init; }
    public required BuildOptions Options { get; init; }
    public required IBuildProgress Progress { get; init; }

    /// <summary>The step that is running (downloads report their progress under it)</summary>
    public string CurrentStep { get; set; } = "setup";

    /// <summary>Steps finished during this build (a second pass after Unity's installation does not report them again)</summary>
    public HashSet<string> FinishedThisBuild { get; } = new();

    public UnityInstall RequireUnity() =>
        Unity ?? throw new BuildException("Unity is not installed") { Code = "unity-missing" };

    public Task<ProcessResult> RunScriptAsync(string script, CancellationToken ct, params string[] args) =>
        Python.RunScriptAsync(this, script, args, ct);

    public void SaveState() => State.Save(Workspace.StatePath);
}
