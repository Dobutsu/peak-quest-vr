using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace PeakQuest.Editor
{
    /// <summary>
    /// Dynamic TMP font assets that were never populated in the original build (in R.E.P.O.: Noto Sans fallbacks;
    /// in Lethal Company: at least one; checked again for PEAK) had 0x0 atlas textures. AssetRipper either leaves
    /// them out (no atlas at all: TMP cannot add glyphs at runtime, and its pre-build step throws) or, in PEAK, writes
    /// them as 1x1 PNGs under Texture2D/ (Pangolin, the Cyrillic fallback of the menu's fonts; Noto Sans SC/TC,
    /// Binggrae, Tetsubin, LiberationSans' fallback). Such a PNG is an imported texture: QuestTextures makes it ASTC
    /// on Android, TMP cannot write glyphs into a compressed texture, and every glyph from that font came out as a
    /// black box (Russian on the Pico, 16.11). Each gets a fresh empty Alpha8 atlas inside the font asset, like a
    /// newly created font asset has; TMP resizes it on first use. The materials that sampled the old atlas get the
    /// new one.
    /// </summary>
    public static class TmpFontAtlasFix
    {
        public static void Apply()
        {
            var fixedFonts = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:TMP_FontAsset"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                if (font == null || font.atlasPopulationMode != AtlasPopulationMode.Dynamic)
                    continue;
                var atlases = font.atlasTextures;
                var missing = atlases == null || atlases.Length == 0 || atlases.Any(t => t == null);
                // An atlas of its own asset (an imported PNG), empty: only fonts that can render glyphs from their
                // source font, so a dynamic font whose glyphs live only in its atlas (DarumaDropOne) keeps them
                var importedEmpty = !missing && font.sourceFontFile != null
                    && atlases.Any(t => AssetDatabase.GetAssetPath(t) != path)
                    && (font.glyphTable.Count == 0 || atlases.All(t => t.width <= 1));
                if (!missing && !importedEmpty)
                    continue;

                var oldGuids = missing ? new string[0] : atlases
                    .Select(t => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(t)))
                    .Where(g => !string.IsNullOrEmpty(g)).ToArray();
                // 1x1 as TMP's own empty dynamic atlas (Unity 6 refuses 0x0); TMP grows it on the first glyph
                var atlas = new Texture2D(1, 1, TextureFormat.Alpha8, false) { name = $"{font.name} Atlas" };
                AssetDatabase.AddObjectToAsset(atlas, font);
                font.atlasTextures = new[] { atlas };
                if (font.material != null)
                {
                    font.material.SetTexture(ShaderUtilities.ID_MainTex, atlas);
                    EditorUtility.SetDirty(font.material);
                }
                font.ClearFontAssetData(true);
                EditorUtility.SetDirty(font);
                var materials = RepointMaterials(oldGuids, atlas);
                Debug.Log($"[TmpFontAtlasFix] {font.name}: {(missing ? "no atlas" : "imported empty atlas")} -> Alpha8 sub-asset" +
                          (materials > 0 ? $", {materials} materials repointed" : ""));
                fixedFonts++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[TmpFontAtlasFix] empty atlases created for {fixedFonts} dynamic font assets");
        }

        /// <summary>Materials whose _MainTex is one of the old atlas textures (found by GUID in their text) -> the new atlas</summary>
        private static int RepointMaterials(string[] oldGuids, Texture2D atlas)
        {
            if (oldGuids.Length == 0) return 0;
            var n = 0;
            foreach (var matGuid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
            {
                var matPath = AssetDatabase.GUIDToAssetPath(matGuid);
                if (!matPath.EndsWith(".mat")) continue;
                var text = File.ReadAllText(matPath);
                if (!oldGuids.Any(text.Contains)) continue;
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null || !mat.HasProperty(ShaderUtilities.ID_MainTex)) continue;
                var tex = mat.GetTexture(ShaderUtilities.ID_MainTex);
                if (tex == null || !oldGuids.Contains(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(tex)))) continue;
                mat.SetTexture(ShaderUtilities.ID_MainTex, atlas);
                EditorUtility.SetDirty(mat);
                n++;
            }
            return n;
        }
    }
}
