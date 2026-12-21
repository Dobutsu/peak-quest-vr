using PeakQuest.Builder.Pipeline;

namespace PeakQuest.Builder.Tests;

public sealed class HeadsetTests
{
    [Theory]
    [InlineData(null, Headset.Quest)]
    [InlineData("quest", Headset.Quest)]
    [InlineData("pico", Headset.Pico)]
    public void Headsets_Parse(string? id, Headset headset)
    {
        Assert.Equal(headset, BuildOptions.ParseHeadset(id));
        if (id is not null)
            Assert.Equal(id, BuildOptions.HeadsetId(headset));
    }

    [Fact]
    public void UnknownHeadset_IsRefused() => Assert.Throws<BuildException>(() => BuildOptions.ParseHeadset("vive"));

    [Fact]
    public void Kit_PinsJavaAndOvrport()
    {
        var kit = System.Text.Json.JsonSerializer.Deserialize<KitManifest>(
            File.ReadAllText(Path.Combine(RepoRoot(), "builder", "kit.json")), KitManifest.Json)!;
        Assert.NotNull(kit.Downloads.Ovrport);
        Assert.True(kit.Downloads.Java!.Files.ContainsKey("win-x64"));
    }

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "builder")))
            dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("repository root");
        return dir;
    }
}
