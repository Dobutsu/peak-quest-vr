using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PeakQuest.Editor
{
    /// <summary>Imports shaders and prints their compile errors, without a build (scripts/check-shaders.sh): a quick
    /// check of the ones scripts/port_shader.py writes. Compiles for the editor's graphics API, so a Vulkan-only
    /// problem can still slip through to the build.</summary>
    internal static class ShaderCheck
    {
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, "-shaders");
            var paths = i >= 0 ? args[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
            var failed = 0;
            foreach (var path in paths)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (shader == null)
                {
                    Debug.Log($"[ShaderCheck] {path}: not a shader");
                    failed++;
                    continue;
                }
                var material = new Material(shader);
                for (var p = 0; p < shader.passCount; p++)
                    ShaderUtil.CompilePass(material, p, true);
                // The on-tile variants too (PeakQuestSceneDepth.hlsl), which the default one never compiles
                foreach (var keyword in new[] { "PEAKQUEST_DEPTH_FETCH", "PEAKQUEST_DEPTH_FETCH_MS" })
                {
                    if (!shader.keywordSpace.keywordNames.Contains(keyword))
                        continue;
                    var variant = new Material(shader);
                    variant.EnableKeyword(keyword);
                    for (var p = 0; p < shader.passCount; p++)
                        ShaderUtil.CompilePass(variant, p, true);
                    Debug.Log($"[ShaderCheck] {shader.name}: {keyword} variant compiled");
                }
                var messages = ShaderUtil.GetShaderMessages(shader);
                var errors = messages.Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error).ToList();
                Debug.Log($"[ShaderCheck] {shader.name}: {(errors.Count == 0 ? "ok" : errors.Count + " errors")}");
                foreach (var m in errors)
                    Debug.Log($"[ShaderCheck]   {m.message} (line {m.line}) {m.messageDetails}");
                if (errors.Count > 0)
                    failed++;
            }
            EditorApplication.Exit(failed == 0 ? 0 : 1);
        }
    }
}
