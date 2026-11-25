#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// Rebuilds the game's one Korean font asset ("DNFBitBitOTF SDF") as a pre-baked multi-atlas SDF font.
/// Before: a single 1024x1024 atlas, padding 0 (glyph cells touching, no distance-field spread) and full at ~215 glyphs.
/// After: 2048x2048 multi-atlas, 48 pt sampling, padding 6, SDFAA, with ASCII, the 2,350 KS X 1001 Hangul and every
/// Hangul / symbol found in the project's text pre-rendered, and still Dynamic so rare characters (map place names)
/// can be added at runtime. The asset keeps its GUID (moved into Resources) so every reference keeps working.
/// </summary>
public static class KoreanFontBuilder
{
    public const string FontPath = "Assets/Resources/Fonts/DNFBitBitOTF SDF.asset";
    private const string OldPath = "Assets/09.Other/Fonts/DNFBitBitOTF SDF.asset";
    private const string SourceFontPath = "Assets/09.Other/Fonts/DNFBitBitOTF.otf";

    private const int SamplingPointSize = 48;
    private const int Padding = 6;
    private const int AtlasSize = 2048;

    [MenuItem("BabinikuGPS/Fonts/Rebuild Korean Font Atlas")]
    public static void RebuildMenu()
    {
        Debug.Log(Rebuild());
    }

    public static string Rebuild()
    {
        StringBuilder log = new StringBuilder();

        // 1. Move the asset into Resources (GUID kept) so Resources.Load always finds it, even in a build.
        if (!File.Exists(FontPath))
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources/Fonts"))
                AssetDatabase.CreateFolder("Assets/Resources", "Fonts");
            string moveError = AssetDatabase.MoveAsset(OldPath, FontPath);
            if (!string.IsNullOrEmpty(moveError))
                return "move failed: " + moveError;
            log.AppendLine("moved font asset to " + FontPath);
        }

        TMP_FontAsset target = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        Font source = AssetDatabase.LoadAssetAtPath<Font>(SourceFontPath);
        if (target == null || source == null)
            return "missing asset or source font";

        // 2. Character set
        string characters = BuildCharacterSet(log);

        // 3. Build a fresh in-memory font asset with proper settings and fill it
        TMP_FontAsset fresh = TMP_FontAsset.CreateFontAsset(
            source, SamplingPointSize, Padding, GlyphRenderMode.SDFAA, AtlasSize, AtlasSize, AtlasPopulationMode.Dynamic, true);
        if (fresh == null)
            return "CreateFontAsset failed";

        bool allAdded = fresh.TryAddCharacters(characters, out string missing);
        log.AppendLine($"added glyphs: {fresh.characterTable.Count} (requested {characters.Length}); missing in font: {(missing ?? string.Empty).Length}");
        if (!string.IsNullOrEmpty(missing))
            log.AppendLine("missing sample: " + (missing.Length > 60 ? missing.Substring(0, 60) : missing));

        // 4. Replace the old asset's content (and sub-assets) with the fresh data, keeping the asset object / GUID
        UnityEngine.Object[] oldSubAssets = AssetDatabase.LoadAllAssetsAtPath(FontPath);
        for (int i = 0; i < oldSubAssets.Length; i++)
        {
            if (oldSubAssets[i] != null && oldSubAssets[i] != target)
                UnityEngine.Object.DestroyImmediate(oldSubAssets[i], true);
        }

        EditorUtility.CopySerialized(fresh, target);
        target.name = "DNFBitBitOTF SDF";

        Material material = fresh.material;
        material.name = "DNFBitBitOTF Atlas Material";
        AssetDatabase.AddObjectToAsset(material, target);

        Texture2D[] atlases = fresh.atlasTextures;
        for (int i = 0; i < atlases.Length; i++)
        {
            atlases[i].name = "DNFBitBitOTF Atlas " + i;
            AssetDatabase.AddObjectToAsset(atlases[i], target);
        }

        // Latin-extended letters (a-umlaut etc., foreign place names) are not in the pixel font: fall back to LiberationSans
        TMP_FontAsset liberation = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        if (liberation != null)
            target.fallbackFontAssetTable = new List<TMP_FontAsset> { liberation };
        else
            log.AppendLine("LiberationSans SDF fallback not found");

        // 5. Make sure the baked glyphs survive a build (the creation default clears dynamic data on build)
        SerializedObject so = new SerializedObject(target);
        SerializedProperty clear = so.FindProperty("m_ClearDynamicDataOnBuild");
        if (clear != null)
            clear.boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(target);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        TMP_FontAsset check = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        log.AppendLine($"result: mode={check.atlasPopulationMode} multiAtlas={check.isMultiAtlasTexturesEnabled} atlases={check.atlasTextures.Length} " +
                       $"glyphs={check.glyphTable.Count} chars={check.characterTable.Count} padding={check.atlasPadding} size={check.atlasWidth}x{check.atlasHeight} " +
                       $"renderMode={check.atlasRenderMode} point={check.faceInfo.pointSize} allAdded={allAdded}");
        return log.ToString();
    }

    /// <summary>ASCII + KS X 1001 Hangul + every Hangul and symbol that appears in the project's text sources.</summary>
    private static string BuildCharacterSet(StringBuilder log)
    {
        HashSet<char> set = new HashSet<char>();

        for (char c = ' '; c <= '~'; c++)
            set.Add(c);

        foreach (char c in "·…—–‘’“”←→↑↓△▲▼▽○●◎■□◆◇※×÷±°℃♡♥★☆✓✔✕✖①②③④⑤⑥⑦⑧⑨⑩")
            set.Add(c);

        // Compatibility Jamo (ㄱ-ㅎ, ㅏ-ㅣ) used in casual text
        for (char c = 'ㄱ'; c <= 'ㅣ'; c++)
            set.Add(c);

        int ksx = AddKsx1001Hangul(set);
        log.AppendLine("KS X 1001 Hangul added: " + ksx);

        int harvested = HarvestProjectText(set);
        log.AppendLine("extra characters found in project text: " + harvested);

        List<char> list = new List<char>(set);
        list.Sort();
        return new string(list.ToArray());
    }

    private static int AddKsx1001Hangul(HashSet<char> set)
    {
        int added = 0;
        try
        {
            Encoding euckr = Encoding.GetEncoding(51949);
            byte[] pair = new byte[2];
            for (int hi = 0xB0; hi <= 0xC8; hi++)
            {
                for (int lo = 0xA1; lo <= 0xFE; lo++)
                {
                    pair[0] = (byte)hi;
                    pair[1] = (byte)lo;
                    string s = euckr.GetString(pair);
                    if (s.Length == 1 && s[0] >= '가' && s[0] <= '힣')
                    {
                        if (set.Add(s[0]))
                            added++;
                    }
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("EUC-KR not available, relying on project text only: " + e.Message);
        }
        return added;
    }

    private static int HarvestProjectText(HashSet<char> set)
    {
        int before = set.Count;
        Regex nonAscii = new Regex("[^\\u0000-\\u007F]");
        string[] extensions = { "*.cs", "*.asset", "*.prefab", "*.unity", "*.json", "*.txt", "*.md" };
        string root = Application.dataPath;

        foreach (string pattern in extensions)
        {
            foreach (string file in Directory.GetFiles(root, pattern, SearchOption.AllDirectories))
            {
                if (file.Contains("Assets\\Mapbox") || file.Contains("Assets/Mapbox") ||
                    file.Contains("Assets\\TextMesh Pro") || file.Contains("Assets/TextMesh Pro") ||
                    file.Contains("DNFBitBitOTF SDF.asset"))
                {
                    continue;
                }

                string text;
                try { text = File.ReadAllText(file, Encoding.UTF8); }
                catch { continue; }

                foreach (Match m in nonAscii.Matches(text))
                {
                    char c = m.Value[0];
                    // Hangul, Jamo and symbols; skip surrogates and control characters
                    if (!char.IsSurrogate(c) && !char.IsControl(c) && c != '﻿')
                        set.Add(c);
                }
            }
        }

        return set.Count - before;
    }
}
#endif
