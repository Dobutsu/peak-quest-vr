using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace PeakQuest.Editor
{
    /// <summary>
    /// Batch build of the exported PEAK project for Meta Quest (Android, ARM64, IL2CPP), in two editor runs:
    /// settings changes schedule a domain reload, and BuildPlayer refuses to run until it has happened.
    ///   1. -executeMethod PeakQuest.Editor.QuestBuild.Prepare
    ///   2. -executeMethod PeakQuest.Editor.QuestBuild.BuildApk -apkPath &lt;file&gt; [-developmentBuild]
    ///      [-versionCode &lt;n&gt;]   (Prepare: [-gameVersion &lt;2.6.b&gt;])
    /// scripts/build-apk.sh runs both.
    /// </summary>
    public static class QuestBuild
    {
        private const string PackageName = "io.peakvr.quest";

        public static void Prepare()
        {
            ConfigurePlayer();
            UrpSetup.Apply();
            TmpFontAtlasFix.Apply();
            QuestAudio.Apply();
            QuestTextures.Apply();
            QuestTextures.LogArrays();
            InputActionsSetup.Apply();
            // VR build only: unity-tools/EditorXR is copied in with the XR packages
            InvokeIfPresent("PeakQuest.Editor.QuestXRSetup", "Apply");
            AssetDatabase.SaveAssets();
            EditorApplication.Exit(0);
        }

        public static void BuildApk()
        {
            var apkPath = ArgumentValue("-apkPath") ?? Path.GetFullPath("Builds/peak-quest.apk");
            var development = Environment.GetCommandLineArgs().Contains("-developmentBuild");

            // No -versionName: bundleVersion is the game version (see ConfigurePlayer)
            if (int.TryParse(ArgumentValue("-versionCode"), out var versionCode))
                PlayerSettings.Android.bundleVersionCode = versionCode;

            // The build's name for the main menu's credit line (QuestCredits): "sp62" of peak-quest-v2-sp62.apk
            var apkName = Path.GetFileNameWithoutExtension(apkPath);
            var buildName = apkName.Substring(apkName.LastIndexOf('-') + 1);
            Directory.CreateDirectory("Assets/PeakQuest/Resources");
            File.WriteAllText("Assets/PeakQuest/Resources/PeakQuestBuild.txt", buildName.StartsWith("sp") ? buildName : apkName);
            AssetDatabase.ImportAsset("Assets/PeakQuest/Resources/PeakQuestBuild.txt", ImportAssetOptions.ForceSynchronousImport);

            // PeakVR's bundle, built for Android here; its manifest tells code stripping which types it uses
            var bundleManifest = (string)InvokeIfPresent("PeakQuest.Editor.PeakVRBundles", "Build");

            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Debug.Log($"[QuestBuild] building {scenes.Length} scenes -> {apkPath} (development: {development})");
            Directory.CreateDirectory(Path.GetDirectoryName(apkPath)!);

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = apkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = development ? BuildOptions.Development : BuildOptions.None,
                assetBundleManifestPath = bundleManifest,
            });

            var summary = report.summary;
            Debug.Log($"[QuestBuild] result: {summary.result}, size: {summary.totalSize / (1024 * 1024)} MB, " +
                      $"time: {summary.totalTime}, errors: {summary.totalErrors}, warnings: {summary.totalWarnings}");
            foreach (var step in report.steps)
            foreach (var message in step.messages.Where(m => m.type is LogType.Error or LogType.Exception))
                Debug.Log($"[QuestBuild] error in '{step.name}': {message.content}");
            foreach (var step in report.steps.Where(s => s.duration.TotalSeconds >= 1))
                Debug.Log($"[QuestBuild] step {new string(' ', 2 * step.depth)}{step.name}: {step.duration.TotalSeconds:F0} s");

            EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        private static void ConfigurePlayer()
        {
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            // The subtarget alone did not reach the player build in the Lethal Company port (textures came out ETC2):
            // the Player Settings list is what it reads
            PlayerSettings.Android.textureCompressionFormats = new[] { TextureCompressionFormat.ASTC };

            var android = NamedBuildTarget.Android;
            // AssetRipper 2.0.0 cannot read PlayerSettings of Unity 6000.3, so everything the build needs is set here
            PlayerSettings.companyName = "Landfall";
            PlayerSettings.productName = "PEAK";
            // Application.version is the game version: BuildVersion parses "2.6.b", and its major.minor is the Photon
            // AppVersion, so it must match the PC game's to join friends (scripts/build-apk.sh passes version.txt)
            PlayerSettings.bundleVersion = ArgumentValue("-gameVersion") ?? "2.6.b";
            PlayerSettings.SetApplicationIdentifier(android, PackageName);
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)34;
            // Meta's OpenXR loader and the Quest launcher expect the classic activity
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;

            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.colorSpace = ColorSpace.Linear;

            // The game's assemblies are precompiled and reached through reflection (Photon RPCs, Odin, Zorro settings)
            PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Minimal);
            PlayerSettings.stripEngineCode = false;
            // Package DLLs that stay (Addressables, Localization, Cinemachine...) were built against the game's versions
            PlayerSettings.assemblyVersionValidation = false;

            // The game and PeakVR read input through the Input System (the game's legacy Input calls stay working
            // with "Both"). AssetRipper cannot read the game's PlayerSettings, and the project fell back to the
            // Input Manager only: no Input System device existed on the Quest, not even the controllers
            var playerSettings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            playerSettings.FindProperty("activeInputHandler").intValue = 2;  // Both
            playerSettings.ApplyModifiedPropertiesWithoutUndo();

            PlayerSettings.Android.forceInternetPermission = true;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.SetMobileMTRendering(android, true);
            // The URP draw dispatch ran on the main thread (~40% of its work on Level_79): render jobs take it over
            PlayerSettings.graphicsJobs = !(Environment.GetEnvironmentVariable("PEAKQUEST_URP") ?? "").Contains("nogfxjobs");
            PlayerSettings.gcIncremental = true;
            // MeshColliders of the player's own scenes and Resources (the items) cooked at build time: the game cooked 42
            // item meshes at every start and scene load (~1.3 s of the Pretitle's first frames, 17.11 report)
            PlayerSettings.bakeCollisionMeshes = true;
            // CPU/GPU frame times for diagnostics (FrameTimingManager)
            PlayerSettings.enableFrameTimingStats = true;
            // Shader code stays compressed in chunks, decompressed as variants are needed: without a limit every chunk
            // stays decompressed (URP Lit alone took 82 MB on the Quest in the Lethal Company port)
            PlayerSettings.SetDefaultShaderChunkSizeInMB(4);
            PlayerSettings.SetDefaultShaderChunkCount(4);
        }

        private static object InvokeIfPresent(string typeName, string method)
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(typeName)).FirstOrDefault(t => t != null);
            return type?.GetMethod(method, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
        }

        internal static string ArgumentValue(string name)
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
