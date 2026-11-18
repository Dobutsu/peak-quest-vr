using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace PeakQuest.Editor
{
    /// <summary>
    /// The game's textures on Android as ASTC 6x6 (3.56 bits a pixel). Left to Unity, ASTC means 4x4: 8 bits, as much
    /// as ETC2 RGBA, and the Lethal Company port already sat at the Quest's memory limit. Textures the game keeps
    /// uncompressed stay so.
    /// The slices of the game's baked volume lighting (LightVolume's rgbMapSlices / alphaChannelSlices, BC6H / BC4 in
    /// the game, 8-bit PNGs in the export) are data read back on the CPU (GetPixels) into a 3D texture: linear and
    /// uncompressed on Android.
    /// </summary>
    internal static class QuestTextures
    {
        private const TextureImporterFormat Format = TextureImporterFormat.ASTC_6x6;

        public static void Apply()
        {
            var slices = LightVolumeSlices();
            var slicesChanged = ApplyLightVolumeSlices(slices);
            var changed = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var path in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).Distinct())
                {
                    if (AssetImporter.GetAtPath(path) is not TextureImporter importer) continue;
                    if (slices.ContainsKey(AssetDatabase.AssetPathToGUID(path))) continue;
                    if (importer.textureCompression == TextureImporterCompression.Uncompressed) continue;
                    if (importer.textureType is TextureImporterType.Lightmap or TextureImporterType.DirectionalLightmap or TextureImporterType.SingleChannel)
                        continue;
                    var android = importer.GetPlatformTextureSettings("Android");
                    if (android.overridden && android.format == Format) continue;
                    android.overridden = true;
                    android.format = Format;
                    android.maxTextureSize = importer.maxTextureSize;
                    importer.SetPlatformTextureSettings(android);
                    importer.SaveAndReimport();
                    changed++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            Debug.Log($"[QuestTextures] {changed} textures set to {Format} on Android; light volume slices: {slices.Count} uncompressed ({slicesChanged} changed)");
        }

        /// <summary>The texture arrays and 3D textures as imported (scripts/fix_texture_arrays.py gives them their slices)</summary>
        public static void LogArrays()
        {
            foreach (var path in AssetDatabase.FindAssets("t:Texture2DArray t:Texture3D", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).Distinct())
            {
                var texture = AssetDatabase.LoadMainAssetAtPath(path);
                var size = texture switch
                {
                    Texture2DArray a => $"{a.width}x{a.height}, {a.depth} slices, {a.mipmapCount} mips, {a.format}",
                    Texture3D v => $"{v.width}x{v.height}x{v.depth}, {v.mipmapCount} mips, {v.format}",
                    _ => texture != null ? texture.GetType().Name : "not loaded",
                };
                Debug.Log($"[QuestTextures] {path}: {size}");
            }
        }

        /// <summary>GUID -> Android format of every LightVolume slice the scenes reference</summary>
        private static Dictionary<string, TextureImporterFormat> LightVolumeSlices()
        {
            var result = new Dictionary<string, TextureImporterFormat>();
            var list = new Regex(@"^    (rgbMapSlices|alphaChannelSlices):\n((?:    - \{[^\n]*\}\n)+)", RegexOptions.Multiline);
            var guid = new Regex(@"guid: ([0-9a-f]{32})");
            foreach (var scene in AssetDatabase.FindAssets("t:Scene", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var text = File.ReadAllText(scene);
                if (!text.Contains("rgbMapSlices:")) continue;
                foreach (Match m in list.Matches(text))
                {
                    var format = m.Groups[1].Value == "rgbMapSlices" ? TextureImporterFormat.RGBA32 : TextureImporterFormat.R8;
                    foreach (Match g in guid.Matches(m.Groups[2].Value))
                        result[g.Groups[1].Value] = format;
                }
            }
            return result;
        }

        private static int ApplyLightVolumeSlices(Dictionary<string, TextureImporterFormat> slices)
        {
            var changed = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var (guid, format) in slices)
                {
                    if (AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) is not TextureImporter importer) continue;
                    var android = importer.GetPlatformTextureSettings("Android");
                    if (!importer.sRGBTexture && importer.isReadable && android.overridden && android.format == format) continue;
                    importer.sRGBTexture = false;
                    importer.isReadable = true;
                    android.overridden = true;
                    android.format = format;
                    importer.SetPlatformTextureSettings(android);
                    importer.SaveAndReimport();
                    changed++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            return changed;
        }
    }
}
