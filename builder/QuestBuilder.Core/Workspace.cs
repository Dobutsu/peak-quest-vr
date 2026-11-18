namespace PeakQuest.Builder;

/// <summary>
/// The builder's working folder. The layout is the one the Mac checkout has always used under work/, so our own builds
/// (QuestBuilder.Cli --dev) keep their exported project and Unity Library.
/// </summary>
public sealed class Workspace
{
    public Workspace(string root)
    {
        Root = Path.GetFullPath(root);
    }

    public string Root { get; }

    /// <summary>AssetRipper's export of the game (ExportedProject/, AuxiliaryFiles/)</summary>
    public string Export => Path.Combine(Root, "export", "PEAK");
    /// <summary>A copy of the game without its level bundles (14 GB), which AssetRipper exports; deleted after</summary>
    public string ExportInput => Path.Combine(Root, "export", "game-nomaps");
    public string ExportedProject => Path.Combine(Export, "ExportedProject");

    /// <summary>Android copies of the game's level bundles (Levels&lt;A&gt;-&lt;B&gt;.assetBundle), pushed to the headset</summary>
    public string Levels => Path.Combine(Root, "levels");

    /// <summary>Game assemblies with PeakVR's patches baked in</summary>
    public string Baked => Path.Combine(Root, "baked", "all-android");
    public string Staging => Path.Combine(Root, "baked", "quest-staging");

    public string Project => Path.Combine(Root, "unity", "PEAKQuest");
    public string Library => Path.Combine(Project, "Library");

    /// <summary>The game's shaders ported for the Quest from this copy of the game (ProjectStep, scripts/port_shader.py)</summary>
    public string PortedShaders => Path.Combine(Root, "unity", "ported-shaders");
    /// <summary>Where the Library waits while the project is recreated from the export</summary>
    public string LibraryKeep => Path.Combine(Root, "unity", ".Library-keep");

    public string Build => Path.Combine(Root, "build");
    /// <summary>ovrport's workspace (the pico step): its libraries and the key it signs Pico APKs with, kept so that a
    /// new APK installs over the old one</summary>
    public string Ovrport => Path.Combine(Root, "pico", "ovrport-ws");
    public string Logs => Path.Combine(Root, "logs");
    /// <summary>Downloaded tools: AssetRipper, uv, Python and its packages</summary>
    public string Tools => Path.Combine(Root, "tools");
    /// <summary>Downloaded third-party releases the build uses: PeakVR, BepInEx, NuGet packages</summary>
    public string Deps => Path.Combine(Root, "deps");
    /// <summary>Downloaded archives</summary>
    public string Downloads => Path.Combine(Root, "downloads");

    public string StatePath => Path.Combine(Root, "state.json");
    public string KitRoot => Path.Combine(Root, "kit");

    /// <summary>Backups of the headset's data made when reinstalling or removing the game: the player's saves</summary>
    public string Backups => Path.Combine(Root, "backups");

    /// <summary>
    /// Everything the builder puts in the workspace, which removal deletes; not <see cref="Backups"/>, and nothing the
    /// player keeps there (a workspace may be an existing folder)
    /// </summary>
    public IEnumerable<string> OwnedEntries =>
        new[] { "export", "levels", "baked", "unity", "build", "pico", "logs", "tools", "deps", "downloads", "kit", "packages" }
            .Select(name => Path.Combine(Root, name))
            .Concat([StatePath]);

    public void Create()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Logs);
    }
}
