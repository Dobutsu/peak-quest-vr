using System;
using System.Collections.Generic;
using Peak;
using Portningsbolaget.Platforms;
using Zorro.Core.CLI;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace PeakVR.Standalone
{
    /// <summary>
    /// Marks a method whose body is copied over a game (or PeakVR, or library) method when the patches are baked
    /// (HarmonyBaker --overrides). Same parameters, plus a leading instance parameter for instance targets.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class ReplacesAttribute : Attribute
    {
        public ReplacesAttribute(string type, string method, string platform = "any")
        {
            Type = type;
            Method = method;
            Platform = platform;
        }

        public string Type { get; }
        public string Method { get; }

        /// <summary>Assembly holding the target (default: the mod). The game is "Assembly-CSharp" at bake time.</summary>
        public string Assembly { get; set; } = "com.andrey04o.PeakVR";

        /// <summary>"any", or the bake --platform this applies to ("android")</summary>
        public string Platform { get; }
    }

    /// <summary>
    /// Marks a method that every call to an engine method in the game's assemblies is sent to instead (engine methods
    /// cannot be replaced: Unity builds UnityEngine for the target). Same parameters, plus a leading instance
    /// parameter for instance methods. The body is copied into each calling assembly.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RedirectsCallsAttribute : Attribute
    {
        public RedirectsCallsAttribute(string type, string method, string platform = "any")
        {
            Type = type;
            Method = method;
            Platform = platform;
        }

        public string Type { get; }
        public string Method { get; }
        public string Platform { get; }

        /// <summary>Comma-separated full names of the calling types the redirect is limited to (default: all)</summary>
        public string Callers { get; set; } = "";
    }

    public static class PlatformOverrides
    {
        /// <summary>
        /// The game reads the Multiplayer Play Mode tags (UnityEngine.MultiplayerModule) to pick its network path:
        /// "NoSteam" chose NoMatchmaking and skipped SteamLobbyHandler, SteamAuthTicketService and SteamManager. Since
        /// roadmap B2/B3 the Quest build takes the PC's path through the Steamworks.NET stand-in (tools/SteamShim), so
        /// the player has no tags; the redirect stays because the engine API is an editor tool.
        /// </summary>
        [RedirectsCalls("Unity.Multiplayer.PlayMode.CurrentPlayer", "get_Tags", "android")]
        public static IReadOnlyList<string> CurrentPlayerTags()
        {
            return Array.Empty<string>();
        }

        /// <summary>
        /// Since 3.0 the daily levels are asset bundles in StreamingAssets/maps, which on Android is inside the APK
        /// (a jar: URL that MapBundleService cannot list). The Quest build keeps its Android copies of the bundles
        /// (scripts/transcode_levels.py) in the app's external files folder, where adb can push them:
        /// /sdcard/Android/data/io.peakvr.quest/files/maps
        /// </summary>
        [RedirectsCalls("UnityEngine.Application", "get_streamingAssetsPath", "android", Callers = "MapBundleService,MapBaker")]
        public static string MapBundleRoot()
        {
            return Application.persistentDataPath;
        }

        /// <summary>
        /// The game's graphics settings default low on the Quest (the menu can still change them): no ambient
        /// occlusion, world quality Low. Shadows Low (75 m, one cascade) and textures High (mip limit 1) from 04.11
        /// (sp64-sp65, tasks A1/A2): without shadows the sun lit everything and white clipped (the Airport's floor
        /// checker, the walls), at mip limit 3 the masks of the tile grout were 128 px; the levels' shadows cost
        /// 0-2 ms of GPU, mip limit 1 +131 MB of textures (402 -> 533) and no GPU, mip limit 0 +550 MB and up to
        /// 5 ms in Tropics. The Airport gets mip limit 0 (QuestPerformance.AirportTextures). The render scale stays
        /// with unity-tools/Runtime/QuestPerformance.cs, which also keeps lodBias below Low.
        /// </summary>
        [Replaces("AOSetting", "GetDefaultValue", "android", Assembly = "Assembly-CSharp")]
        public static Zorro.Settings.OffOnMode AODefault(AOSetting self)
        {
            return Zorro.Settings.OffOnMode.OFF;
        }

        [Replaces("ShadowDistanceSettings", "GetDefaultValue", "android", Assembly = "Assembly-CSharp")]
        public static ShadowDistanceSettings.ShadowDistanceQuality ShadowDefault(ShadowDistanceSettings self)
        {
            return ShadowDistanceSettings.ShadowDistanceQuality.Low;
        }

        [Replaces("TextureQualitySetting", "GetDefaultValue", "android", Assembly = "Assembly-CSharp")]
        public static TextureQualitySetting.TextureQuality TextureDefault(TextureQualitySetting self)
        {
            return TextureQualitySetting.TextureQuality.High;
        }

        /// <summary>
        /// "Reduce Camera Bobbing" on by default on the Quest: in a headset the walk's head bob (the character
        /// animator's head moves the VR camera rig) is unbearable. On, the game switches to its no-head-bob animator.
        /// </summary>
        [Replaces("HeadBobSetting", "GetDefaultValue", "android", Assembly = "Assembly-CSharp")]
        public static Zorro.Settings.OffOnMode HeadBobDefault(HeadBobSetting self)
        {
            return Zorro.Settings.OffOnMode.ON;
        }

        [Replaces("LodQuality", "GetDefaultValue", "android", Assembly = "Assembly-CSharp")]
        public static LodQuality.Quality LodDefault(LodQuality self)
        {
            return LodQuality.Quality.Low;
        }

        /// <summary>
        /// HarmonyX compiles a fast invoker with DynamicMethodDefinition (Reflection.Emit), which IL2CPP cannot do.
        /// AccessTools' static constructor builds one, so without this every AccessTools call PeakVR makes at runtime
        /// fails with a TypeInitializationException (seen in the Lethal Company port). Reflection invoke instead.
        /// </summary>
        [Replaces("HarmonyLib.MethodInvoker", "GetHandler", "android", Assembly = "0Harmony")]
        public static HarmonyLib.FastInvokeHandler GetHandler(System.Reflection.MethodInfo methodInfo, bool directBoxValueAccess)
        {
            // A direct method-group delegate (ldftn MethodBase.Invoke), so IL2CPP's linker keeps what it calls
            return methodInfo.Invoke;
        }

        /// <summary>
        /// MonoDetour (PEAKLib's hooking library, in the APK for PEAKLib.UI) installs IL hooks of its own from a module
        /// initializer, which IL2CPP runs at startup: the hook throws there (no runtime code generation), and the
        /// player aborted before the first scene. No MonoDetour hook can work under IL2CPP anyway.
        /// </summary>
        [Replaces("MonoDetour.<ModuleInitialization>F34D4C8E80BA55CF2DF46033D6935630EF80CDE4B828E451B074E18291EB971BE__ModuleInitialization",
            "InitializeModule", "android", Assembly = "com.github.MonoDetour")]
        public static void MonoDetourModuleInitializer()
        {
        }

        /// <summary>
        /// Since 3.0 (crossplay) players publish their platform family (read from Application.platform here), and a
        /// host whose crossplay setting is off kicks players of another family. The Quest build plays with PC
        /// friends, so it reports Windows.
        /// </summary>
        [Replaces("Portningsbolaget.Platforms.PlatformUtility", "InitializePlatform", "android", Assembly = "Platforms")]
        public static void InitializePlatformFamily()
        {
            if (PlatformUtility._initialized)
                return;
            PlatformUtility._currentPlatform = PlatformUtility.PlatformFamily.Windows;
            PlatformUtility._initialized = true;
        }

        /// <summary>
        /// The developer console's commands are found by reading every method of every loaded type for
        /// [ConsoleCommand]; under IL2CPP each MethodInfo goes through the runtime's reflection cache, and the scan held
        /// the main thread for 2.5 minutes at startup on the Quest. There is no console to type into on the headset.
        /// </summary>
        [Replaces("Zorro.Core.CLI.ConsoleHandler", "ScanForConsoleCommands", "android", Assembly = "Zorro.Core.Runtime")]
        public static List<ConsoleCommand> ScanForConsoleCommands()
        {
            return new List<ConsoleCommand>();
        }

        /// <summary>
        /// The console's type parsers, found the same way (every type of every assembly read for [TypeParser]): only
        /// the console's command parsing uses them (ConsoleHandler.TryGetTypeParser), and there are no commands.
        /// Part of the start's first frame (6.6 s, 68 garbage collections, 17.11)
        /// </summary>
        [Replaces("Zorro.Core.CLI.ConsoleHandler", "ScanForTypeParsers", "android", Assembly = "Zorro.Core.Runtime")]
        public static Dictionary<Type, CLITypeParser> ScanForTypeParsers()
        {
            return new Dictionary<Type, CLITypeParser>();
        }

        /// <summary>
        /// Epic Online Services carries the game's moderation (reports, sanctions, appeals) on top of the Steam
        /// identity; EOSSDK and its MemoryWrapper are Windows libraries, and the Quest build has no Steam. Without it
        /// UserManager keeps no online service (Tick already allows that) and reports no sanctions.
        /// </summary>
        [Replaces("Portningsbolaget.Platforms.UserManager", "Initialize", "android", Assembly = "User")]
        public static void InitializeUserManager()
        {
        }

        [Replaces("Portningsbolaget.Platforms.UserManager", "Teardown", "android", Assembly = "User")]
        public static void TeardownUserManager()
        {
        }

        /// <summary>
        /// The game's baked volume lighting (LightVolume) keeps a 3D texture as BC6H rgb and BC4 alpha slices, read
        /// back on the CPU into a Color[] of the whole grid (16 bytes a texel, 21M texels in a 3.0 level) and an
        /// RGBAHalf 3D texture: the Quest ran out of memory. The Android level bundles carry each slice as one RGBA32
        /// texture with the alpha in it (scripts/transcode_levels.py), copied here into an RGBA32 3D texture on the
        /// GPU. The shader samples it the same way (the decompress scalar is 1 in every level).
        /// </summary>
        [Replaces("Peak.CompressableLightMap", "Decompress", "android", Assembly = "LightVolume.Runtime")]
        public static void DecompressLightMap(ref CompressableLightMap self)
        {
            self.DestroyLastLightMap();
            var grid = self.gridRes;
            var map = new Texture3D(grid.x, grid.y, grid.z, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.None)
            {
                name = "LightVolumeBakeTexture",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            map.Apply(false, true);
            var slices = Math.Min(grid.z, self.rgbMapSlices.Length);
            for (var i = 0; i < slices; i++)
                Graphics.CopyTexture(self.rgbMapSlices[i], 0, 0, map, i, 0);
            self.Uncompressed = map;
        }

        /// <summary>
        /// Gameplay reads the light volume on the CPU too (voice obscurance, ambience, wind chill, the navigator), from
        /// the 3D texture. The Android one lives only on the GPU (above); the rgb slices, readable, hold the same texels.
        /// </summary>
        [Replaces("LightVolume", "SamplePosition", "android", Assembly = "LightVolume.Runtime")]
        public static Color SamplePosition(LightVolume self, Vector3 worldPos, bool printDebug)
        {
            var slices = self.lightMapData.rgbMapSlices;
            if (slices == null || slices.Length == 0)
                return Color.clear;
            var coords = self.WorldPosToLightmapCoords(worldPos);
            var slice = slices[Mathf.Clamp((int)coords.z, 0, slices.Length - 1)];
            return slice.GetPixel(Mathf.Clamp((int)coords.x, 0, slice.width - 1), Mathf.Clamp((int)coords.y, 0, slice.height - 1));
        }
    }
}
