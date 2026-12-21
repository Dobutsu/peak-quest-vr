using PeakQuest.Builder.Pipeline;
using PeakQuest.Builder.Setup;

namespace PeakQuest.Builder.Tests;

public sealed class UniversalTests
{
    [Theory]
    [InlineData("PEAK-Quest-1.5.0", "PEAK-VR-1.5.0")]
    [InlineData("peak-quest-vr", "peak-quest-vr-universal")]
    public void UniversalApk_IsNamedAfterUnitys(string unity, string universal) =>
        Assert.Equal(universal, BuildOptions.UniversalApkName(unity));

    /// <summary>A universal APK (state.json lastApkHeadset "universal") installs on any headset: install must find it
    /// even when the player flow's own APK name differs (a dev `build --apk-name`, 21.12: "no APK built yet")</summary>
    [Theory]
    [InlineData("universal", Headset.Quest, true)]
    [InlineData("universal", Headset.Pico, true)]
    [InlineData(null, Headset.Quest, true)]
    [InlineData("quest", Headset.Quest, true)]
    [InlineData("quest", Headset.Pico, false)]
    [InlineData("pico", Headset.Quest, false)]
    public void LastApk_FitsHeadset(string? builtFor, Headset headset, bool fits) =>
        Assert.Equal(fits, BuildOptions.ApkFits(builtFor, headset));

    [Fact]
    public void FinalApk_IsTheUniversalOne_UnlessQuestOnly()
    {
        var workspace = new Workspace(Path.Combine(Path.GetTempPath(), "peakquest-universal"));
        var universal = new BuildOptions { ApkName = "PEAK-Quest-1.5.0" };
        var questOnly = new BuildOptions { ApkName = "PEAK-Quest-1.5.0", Universal = false };
        Assert.Equal(Path.Combine(workspace.Build, "PEAK-VR-1.5.0.apk"), universal.FinalApkPath(workspace));
        Assert.Equal(Path.Combine(workspace.Build, "PEAK-Quest-1.5.0.apk"), universal.ApkPath(workspace));
        Assert.Equal(questOnly.ApkPath(workspace), questOnly.FinalApkPath(workspace));
    }

    [Fact]
    public void UniversalStep_IsLastAndAlwaysListed()
    {
        Assert.Equal("universal", BuildPipeline.Steps[^1].Id);
        Assert.Equal("universal", BuilderService.Steps[^1]);
    }

    [Fact]
    public void Kit_PinsJavaAndOvrport()
    {
        var kit = System.Text.Json.JsonSerializer.Deserialize<KitManifest>(
            File.ReadAllText(Path.Combine(RepoRoot(), "builder", "kit.json")), KitManifest.Json)!;
        Assert.NotNull(kit.Downloads.Ovrport);
        Assert.True(kit.Downloads.Java!.Files.ContainsKey("win-x64"));
    }

    [Fact]
    public void Preparation_NeedsTheListedReleaseAndItsLoaders()
    {
        var dir = Directory.CreateTempSubdirectory("peakquest-ovrport").FullName;
        try
        {
            var version = UniversalStep.Instance;
            var index = Path.Combine(dir, "installed.json");
            File.WriteAllText(index, $$"""{"releases":[{"version":"{{version}}"}]}""");
            Assert.False(UniversalPreparation.LibrariesReady(dir, version));
            var lib = Path.Combine(dir, "libraries", version, "lib", "arm64-v8a");
            Directory.CreateDirectory(lib);
            foreach (var name in new[] { "libopenxr_loader.so", "libopenxr_loader_meta.so", "libopenxr_loader_pico.so" })
                File.WriteAllText(Path.Combine(lib, name), "loader");
            Assert.True(UniversalPreparation.LibrariesReady(dir, version));
            // An empty loader (a broken extraction), another release listed, a broken index
            File.WriteAllText(Path.Combine(lib, "libopenxr_loader_pico.so"), "");
            Assert.False(UniversalPreparation.LibrariesReady(dir, version));
            File.WriteAllText(Path.Combine(lib, "libopenxr_loader_pico.so"), "loader");
            File.WriteAllText(index, """{"releases":[{"version":"3.2.2"}]}""");
            Assert.False(UniversalPreparation.LibrariesReady(dir, version));
            File.WriteAllText(index, "{");
            Assert.False(UniversalPreparation.LibrariesReady(dir, version));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData(false, StepStatus.Failed)]
    [InlineData(true, StepStatus.Cancelled)]
    public async Task Preparation_ReportsFailureOrCancellation(bool cancel, StepStatus expected)
    {
        var root = Directory.CreateTempSubdirectory("peakquest-preparation").FullName;
        try
        {
            // A kit without Java: the first stage fails at once, with no download
            var manifest = System.Text.Json.JsonSerializer.Deserialize<KitManifest>(
                File.ReadAllText(Path.Combine(RepoRoot(), "builder", "kit.json")), KitManifest.Json)!;
            File.WriteAllText(Path.Combine(root, "kit.json"), System.Text.Json.JsonSerializer.Serialize(
                manifest with { Downloads = manifest.Downloads with { Java = null } }, KitManifest.Json));
            var progress = new PreparationProgress();
            var task = UniversalPreparation.EnsureAsync(new Workspace(Path.Combine(root, "workspace")),
                Kit.Load(root), progress, new CancellationToken(cancel));
            if (cancel)
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
            else
                Assert.Equal("universal-setup-java", (await Assert.ThrowsAsync<BuildException>(() => task)).Code);
            Assert.Equal(expected, progress.Status);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Preparation_IsListedFirst() => Assert.Equal(UniversalPreparation.StepId, BuilderService.Steps[0]);

    [Fact]
    public void ReleasePatches_ExcludeDebugAndIconLookup()
    {
        const string expected =
            "patch_copy_libraries;patch_copy_ovrplugin_vrapi;patch_fix_min_android_sdk;patch_generate_config;" +
            "patch_remove_localized_names;patch_clean_up_frida;patch_oculus_unity;patch_oculus_unreal;patch_vr_metadata;" +
            "patch_launcher_entry;patch_remove_uses_library;patch_fix_unreal_crash;patch_meta_xr_audio;" +
            "patch_mark_allow_backup";
        Assert.Equal(expected, UniversalStep.Patches);
    }

    private sealed class PreparationProgress : IBuildProgress
    {
        public StepStatus Status { get; private set; }
        public void StepStarted(string step) => Assert.Equal(UniversalPreparation.StepId, step);
        public void StepProgress(string step, double? fraction, string? stage = null, string? detail = null) { }
        public void StepFinished(string step, StepStatus status) => Status = status;
    }

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "builder")))
            dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("repository root");
        return dir;
    }
}

public sealed class CaseTwinTests
{
    private static string Zip(string dir, string name, params string[] entries)
    {
        var path = Path.Combine(dir, name);
        using var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
        foreach (var entry in entries)
            using (var writer = new StreamWriter(zip.CreateEntry(entry).Open()))
                writer.Write(entry);
        return path;
    }

    [Fact]
    public void MissingCaseTwins_FindsTheLostOne()
    {
        var dir = Directory.CreateTempSubdirectory("peakquest-twins").FullName;
        try
        {
            var input = Zip(dir, "in.apk", "res/Dm.xml", "res/dM.xml", "res/ab.xml", "lib/x.so");
            Assert.Equal(["res/dM.xml"], UniversalStep.MissingCaseTwins(input, Zip(dir, "lost.apk", "res/Dm.xml", "res/ab.xml", "lib/x.so", "lib/new.so")));
            Assert.Empty(UniversalStep.MissingCaseTwins(input, Zip(dir, "kept.apk", "res/Dm.xml", "res/dM.xml", "lib/x.so")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
