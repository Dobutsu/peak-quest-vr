using System.Text.RegularExpressions;

namespace PeakQuest.Builder.Pipeline;

/// <summary>
/// Turns the export into the Unity project for Quest: what scripts/make-project.sh (the VR build, without the original
/// shader copies) and scripts/embed-urp.sh do, in the same order and with the same results. The project is recreated
/// from the export every time; its Library (Unity's import cache, the slow part) is kept.
/// </summary>
public sealed partial class ProjectStep : BuildStep
{
    /// <summary>BepInEx assemblies PeakVR uses at runtime (its plugin base class, logging, config; HarmonyX's
    /// MonoMod and Cecil)</summary>
    private static readonly string[] BepInExAssemblies = ["BepInEx", "MonoMod.Utils", "MonoMod.RuntimeDetour", "Mono.Cecil"];

    /// <summary>SteamKit2 and what it needs that the player does not have</summary>
    private static readonly string[] SteamKitAssemblies = ["SteamKit2", "protobuf-net", "protobuf-net.Core", "System.Collections.Immutable"];

    private const int Parts = 17;
    private int done;

    public override string Id => "project";

    public override string Stamp(BuildContext context, IReadOnlyDictionary<string, string> earlierStamps)
    {
        var pins = context.Kit.Manifest.Downloads;
        return Hashing.Combine(Id, earlierStamps.GetValueOrDefault("export"), BakeStep.OutputHash(context),
            context.Kit.ContentHash, context.Kit.Manifest.Unity.Version, pins.PeakVR.Sha256, pins.BepInEx.Sha256,
            string.Join(',', pins.NuGet.Select(p => p.Sha256)));
    }

    public override bool ResultExists(BuildContext context) =>
        File.Exists(Path.Combine(context.Workspace.Project, "Assets", "PeakQuest", "link.xml"));

    public override async Task RunAsync(BuildContext context, CancellationToken ct)
    {
        done = 0;
        var workspace = context.Workspace;
        var kit = context.Kit;
        context.RequireUnity();
        var project = workspace.Project;
        var assets = Path.Combine(project, "Assets");

        Report(context, null, "download");
        var bepInExCore = await context.ThirdParty.BepInExCoreAsync(ct);
        var peakLibCore = await context.ThirdParty.NuGetLibAsync("peakmodding.peaklib.core", ct);
        var peakLibUi = await context.ThirdParty.NuGetLibAsync("peakmodding.peaklib.ui", ct);
        var monoDetour = await context.ThirdParty.NuGetLibAsync("monodetour", ct);
        var peakVRRelease = await context.ThirdParty.PeakVRReleaseAsync(ct);

        Step(context, "copy");
        RecreateFromExport(workspace);
        FileOps.WriteText(Path.Combine(project, "ProjectSettings", "ProjectVersion.txt"),
            $"m_EditorVersion: {kit.Manifest.Unity.Version}\n" +
            $"m_EditorVersionWithRevision: {kit.Manifest.Unity.Version} ({kit.Manifest.Unity.Changeset})\n");
        EnableParallelImport(project);

        // Texture arrays and 3D textures: their slices
        await Script(context, ct, "fix_texture_arrays.py", project);

        // Baked game assemblies, same file names: the export's .meta (and every reference to the DLL) stays. The game's
        // own only; PeakVR and 0Harmony go with the mod's runtime below
        Step(context, "baked");
        var plugins = Path.Combine(assets, "Plugins");
        foreach (var dll in Directory.EnumerateFiles(workspace.Baked, "*.dll").Order(StringComparer.Ordinal))
        {
            var target = Path.Combine(plugins, Path.GetFileName(dll));
            if (File.Exists(target))
                FileOps.CopyFile(dll, target);
        }

        // PeakVR and its runtime (Android only): our bootstrap (starts the plugin without BepInEx's chainloader),
        // BepInEx for the plugin base class, logging and config, HarmonyX (with the IL2CPP-safe invoker baked in) for
        // PeakVR's AccessTools calls, PEAKLib.UI with what it references (MonoDetour)
        Step(context, "peakvr");
        var mod = Path.Combine(plugins, "PeakVR");
        FileOps.CopyFile(Path.Combine(workspace.Baked, "com.andrey04o.PeakVR.dll"), Path.Combine(mod, "com.andrey04o.PeakVR.dll"));
        FileOps.CopyFile(Path.Combine(workspace.Baked, "0Harmony.dll"), Path.Combine(mod, "0Harmony.dll"));
        FileOps.CopyFile(kit.BootstrapDll, Path.Combine(mod, "PeakVR.Bootstrap.dll"));
        foreach (var name in BepInExAssemblies)
            FileOps.CopyFile(Path.Combine(bepInExCore, name + ".dll"), Path.Combine(mod, name + ".dll"));
        FileOps.CopyFile(Path.Combine(peakLibCore, "com.github.PEAKModding.PEAKLib.Core.dll"),
            Path.Combine(mod, "com.github.PEAKModding.PEAKLib.Core.dll"));
        FileOps.CopyFile(Path.Combine(peakLibUi, "com.github.PEAKModding.PEAKLib.UI.dll"),
            Path.Combine(mod, "com.github.PEAKModding.PEAKLib.UI.dll"));
        foreach (var dll in Directory.EnumerateFiles(monoDetour, "com.github.MonoDetour.*.dll").Order(StringComparer.Ordinal))
            FileOps.CopyFile(dll, Path.Combine(mod, Path.GetFileName(dll)));
        // The bake's MonoDetour (with the Android overrides) over the package's
        FileOps.CopyFile(Path.Combine(workspace.Baked, "com.github.MonoDetour.dll"), Path.Combine(mod, "com.github.MonoDetour.dll"));
        var managedMeta = File.ReadAllText(Path.Combine(kit.UnityTools, "Plugins", "android-managed.meta.template"));
        foreach (var dll in Directory.EnumerateFiles(mod, "*.dll").Order(StringComparer.Ordinal))
            WriteMeta(dll + ".meta", managedMeta, $"peakquest-peakvr:{Path.GetFileName(dll)}");

        // PeakVR's asset bundle (sprites, controller model, shaders), rebuilt for Android; the bootstrap extracts it
        // from the APK
        await Script(context, ct, "transcode_levels.py", Path.Combine(peakVRRelease, "peakvr"),
            Path.Combine(assets, "StreamingAssets", "PeakVR", "peakvr"), "--jobs", "4");

        // Package DLLs -> packages (Unity 6 URP stack, XR)
        await Script(context, ct, "package_swap.py", project, "--vr");
        // Unity reserves Assembly-CSharp* for its own compiled scripts
        await Script(context, ct, "rename_game_assemblies.py", [project,
            .. new[] { "com.andrey04o.PeakVR.dll", "PeakVR.Bootstrap.dll", "com.github.PEAKModding.PEAKLib.Core.dll",
                "com.github.PEAKModding.PEAKLib.UI.dll" }.Select(n => Path.Combine(mod, n))]);

        // Not auto-referenced: PEAK.Game declares global types (Rotate...) that shadow Unity's in the packages' own code.
        // DLLs still reach each other by assembly name, and the build takes them all
        foreach (var meta in Directory.EnumerateFiles(plugins, "*.dll.meta"))
        {
            var text = File.ReadAllText(meta);
            var explicitly = ExplicitlyReferencedRegex().Replace(text, "  isExplicitlyReferenced: 1");
            if (explicitly != text)
                FileOps.WriteText(meta, explicitly);
        }

        await ApplySteamAsync(context, plugins, ct);

        // libopus for Photon Voice
        Step(context, "opus");
        var native = Path.Combine(plugins, "Android", "arm64-v8a");
        FileOps.CopyFile(kit.Opus, Path.Combine(native, "libopus_egpv.so"));
        WriteMeta(Path.Combine(native, "libopus_egpv.so.meta"),
            File.ReadAllText(Path.Combine(kit.UnityTools, "Plugins", "android-arm64.meta.template")), "peakquest-native:libopus_egpv");

        await PortShadersAsync(context, project, ct);
        await RewriteShadersAsync(context, project, ct);

        // Editor and runtime scripts
        Step(context, "scripts");
        var peakQuest = Path.Combine(assets, "PeakQuest");
        FileOps.CopyFiles(Path.Combine(kit.UnityTools, "Editor"), "*.cs", Path.Combine(peakQuest, "Editor"));
        FileOps.CopyFiles(Path.Combine(kit.UnityTools, "Runtime"), "*.cs", Path.Combine(peakQuest, "Runtime"));
        // Our own shaders (no dummy of the game's to replace), in Resources so the build keeps them for Shader.Find
        FileOps.CopyFiles(Path.Combine(kit.UnityTools, "Resources"), "*.shader", Path.Combine(peakQuest, "Resources"));
        // Far versions of foliage meshes (QuestPerformance.IvyFar), from the export's own meshes
        await Script(context, ct, "far_meshes.py", project);
        FileOps.CopyFiles(Path.Combine(kit.UnityTools, "EditorXR"), "*.cs", Path.Combine(peakQuest, "Editor"));
        FileOps.CopyFiles(Path.Combine(kit.UnityTools, "RuntimeXR"), "*.cs", Path.Combine(peakQuest, "Runtime"));
        // URP embedded with the port's hooks (patches/urp)
        await Script(context, ct, "embed_urp.py", project);
        // Last: ResultExists looks for it
        FileOps.CopyFile(Path.Combine(kit.UnityTools, "RuntimeXR", "link.xml"), Path.Combine(peakQuest, "link.xml"));
        Report(context, 1, "done");
    }

    /// <summary>A fresh copy of the export, with the previous Library moved back in</summary>
    private static void RecreateFromExport(Workspace workspace)
    {
        if (Directory.Exists(workspace.Library))
        {
            FileOps.DeleteDirectory(workspace.LibraryKeep);
            Directory.Move(workspace.Library, workspace.LibraryKeep);
        }
        FileOps.DeleteDirectory(workspace.Project);
        FileOps.CopyDirectory(workspace.ExportedProject, workspace.Project);
        // An interrupted earlier run may have left the Library waiting here as well
        if (Directory.Exists(workspace.LibraryKeep))
            Directory.Move(workspace.LibraryKeep, workspace.Library);
    }

    /// <summary>
    /// Parallel Import (Project Settings → Editor → Asset Pipeline): textures and models import in worker processes
    /// instead of one at a time. The export keeps Unity's default, off.
    /// </summary>
    private static void EnableParallelImport(string project)
    {
        var settings = Path.Combine(project, "ProjectSettings", "EditorSettings.asset");
        var text = File.ReadAllText(settings);
        var parallel = Regex.Replace(text, @"(?m)^(  m_RefreshImportMode:) \d+$", "$1 1");
        if (parallel == text && !text.Contains("  m_RefreshImportMode: 1", StringComparison.Ordinal))
            Log.Warn("EditorSettings.asset has no m_RefreshImportMode; assets import one at a time");
        FileOps.WriteText(settings, parallel);
    }

    /// <summary>
    /// tools/SteamShim in place of Steamworks.NET (whose steam_api64 does not exist on Android), same file name and so
    /// the export's .meta; SteamKit2 and what it needs as Android-only plugins, with the two IL fixes IL2CPP on Android
    /// needs (tools/Il2CppFixes). link.xml keeps them whole.
    /// </summary>
    private async Task ApplySteamAsync(BuildContext context, string plugins, CancellationToken ct)
    {
        Step(context, "steam");
        var steam = context.Kit.SteamDir;
        FileOps.CopyFile(Path.Combine(steam, "com.rlabrecque.steamworks.net.dll"),
            Path.Combine(plugins, "com.rlabrecque.steamworks.net.dll"));
        var steamKit = Path.Combine(plugins, "SteamKit");
        var managedMeta = File.ReadAllText(Path.Combine(context.Kit.UnityTools, "Plugins", "android-managed.meta.template"));
        foreach (var name in SteamKitAssemblies)
        {
            FileOps.CopyFile(Path.Combine(steam, name + ".dll"), Path.Combine(steamKit, name + ".dll"));
            WriteMeta(Path.Combine(steamKit, name + ".dll.meta"), managedMeta, $"peakquest-steamkit:{name}");
        }
        // IL2CPP on Android lacks Process.StartTime (SteamKit2) and custom modifiers (protobuf-net)
        await context.Tools.RunAsync("il2cpp-fixes",
            [Path.Combine(steamKit, "SteamKit2.dll"), Path.Combine(steamKit, "protobuf-net.dll")],
            "Could not adapt SteamKit2 for Android", ct);
    }

    /// <summary>
    /// The game's shaders listed in unity-tools/ported-shaders.txt, ported for the Quest from the player's own copy of
    /// the game by scripts/port_shader.py (its compiled Vulkan programs cross-compiled with SPIRV-Cross): generated,
    /// they are the game's code, so neither the repository nor the kit carries them.
    /// </summary>
    private async Task PortShadersAsync(BuildContext context, string project, CancellationToken ct)
    {
        Step(context, "port-shaders");
        var names = File.ReadAllLines(context.Kit.PortedShaderList)
            .Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
        var output = context.Workspace.PortedShaders;
        FileOps.DeleteDirectory(output);
        Directory.CreateDirectory(output);
        if (!OperatingSystem.IsWindows())
            foreach (var tool in Directory.EnumerateFiles(context.Kit.ShaderTools))
                File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                                           UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        var data = Path.Combine(context.Game.Path, "PEAK_Data");
        var finished = 0;
        await Parallel.ForEachAsync(names, new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 8),
            CancellationToken = ct,
        }, async (name, token) =>
        {
            await context.RunScriptAsync("port_shader.py", token, name, "--out", output, "--project", project, "--data", data);
            var n = Interlocked.Increment(ref finished);
            Report(context, Math.Min(0.99, (done - 1 + n / (double)names.Count) / Parts), "project", $"port-shaders {n}/{names.Count}");
        });
    }

    /// <summary>
    /// The shaders rewritten for the Quest (stereo: unity-tools/Shaders and the ported ones), over AssetRipper's dummies of the same file and shader names: the
    /// game's materials bind as they are, and scripts/apk_shaders.py leaves these out. The export declares every colour
    /// property as Vector; property_types.py gives the export's shaders the game's types back.
    /// </summary>
    private async Task RewriteShadersAsync(BuildContext context, string project, CancellationToken ct)
    {
        Step(context, "shaders");
        var source = Path.Combine(context.Kit.UnityTools, "Shaders");
        var shaderDir = Path.Combine(project, "Assets", "Shader");
        var names = new List<string>();
        var shaders = Directory.EnumerateFiles(source, "*.shader")
            .Concat(Directory.EnumerateFiles(context.Workspace.PortedShaders, "*.shader"))
            .OrderBy(Path.GetFileName, StringComparer.Ordinal);
        foreach (var shader in shaders)
        {
            var file = Path.GetFileName(shader);
            // The export's dummies are in Assets/Shader, a few in Assets/Resources/shaders (UI/Procedural UI Image...)
            var target = Path.Combine(shaderDir, file);
            if (!File.Exists(target))
                target = Path.Combine(project, "Assets", "Resources", "shaders", file);
            if (!File.Exists(target))
                throw new BuildException($"The game's export has no shader {file} (a new game version?)") { Code = "export-shader" };
            var text = File.ReadAllText(shader);
            // Includes resolve next to the shader: one outside Assets/Shader names the shared ones by their path
            text = IncludeRegex().Replace(text, "$1Assets/Shader/PeakQuest");
            FileOps.WriteText(target, text);
            var firstLine = text.Split('\n', 2)[0];
            if (ShaderNameRegex().Match(firstLine) is { Success: true } name)
                names.Add(name.Groups[1].Value);
        }
        await Script(context, ct, "property_types.py",
            [.. Directory.EnumerateFiles(shaderDir, "*.shader").Order(StringComparer.Ordinal)]);
        FileOps.CopyFiles(source, "*.hlsl", shaderDir);
        // The rewritten shaders' names, for QuestPerformance to move level bundle materials to them at runtime
        FileOps.WriteText(Path.Combine(project, "Assets", "PeakQuest", "Resources", "PeakQuestRewritten.txt"),
            string.Join('\n', names) + "\n");
    }

    private static void WriteMeta(string path, string template, string guidSeed) =>
        FileOps.WriteText(path, template.Replace("{GUID}", Hashing.Md5Hex(guidSeed)));

    private Task<ProcessResult> Script(BuildContext context, CancellationToken ct, string script, params string[] args)
    {
        Step(context, Path.GetFileNameWithoutExtension(script));
        return context.RunScriptAsync(script, ct, args);
    }

    private void Step(BuildContext context, string detail) =>
        Report(context, Math.Min(0.99, done++ / (double)Parts), "project", detail);

    [GeneratedRegex(@"(?m)^  isExplicitlyReferenced: 0$")]
    private static partial Regex ExplicitlyReferencedRegex();

    [GeneratedRegex(@"(?m)^([ \t]*#include "")PeakQuest")]
    private static partial Regex IncludeRegex();

    [GeneratedRegex(@"^Shader ""([^""]*)""")]
    private static partial Regex ShaderNameRegex();
}
