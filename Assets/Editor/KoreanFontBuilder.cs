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
/// Rebuilds the game's one Korean font asset ("ONEMobilePOP SDF", ONE Mobile POP by ONESTORE) and its runtime fallback.
/// Main asset: Static, one atlas (no multi-atlas), 48 pt sampling, padding 6, SDFAA, with ASCII, the 2,350 KS X 1001
/// Hangul and every Hangul / symbol found in the project's text pre-rendered. Nothing ever writes to it at runtime.
/// Rare characters (map place names outside KS X 1001) come from a separate small Dynamic fallback asset, then
/// LiberationSans. The main asset keeps the GUID of the old DNFBitBit asset so every scene/prefab reference keeps
/// working; its material sub-asset object is kept too, so texts that reference the material directly stay linked.
/// Why: the old Dynamic multi-atlas asset rendered wrong / missing glyphs on the phone once glyphs were added at runtime.
/// </summary>
public static class KoreanFontBuilder
{
    public const string FontPath = "Assets/Resources/Fonts/ONEMobilePOP SDF.asset";
    public const string FallbackPath = "Assets/Resources/Fonts/ONEMobilePOP Dynamic SDF.asset";
    private const string SourceFontPath = "Assets/09.Other/Fonts/ONEMobilePOP.ttf";
    private const string LiberationPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

    private const string FullSdfShader = "TextMeshPro/Distance Field";
    private const int SamplingPointSize = 48;
    private const int Padding = 6;
    private const int FallbackAtlasSize = 2048;
    private static readonly Vector2Int[] MainAtlasSizes = { new Vector2Int(4096, 2048), new Vector2Int(4096, 4096) };

    [MenuItem("BabinikuGPS/Fonts/Rebuild Korean Font Atlas")]
    public static void RebuildMenu()
    {
        Debug.Log(Rebuild());
    }

    /// <summary>Entry point for -batchmode -executeMethod KoreanFontBuilder.RebuildBatch</summary>
    public static void RebuildBatch()
    {
        string result = Rebuild();
        Debug.Log("[KoreanFontBuilder] " + result);
        EditorApplication.Exit(result.Contains("FAILED") ? 1 : 0);
    }

    public static string Rebuild()
    {
        StringBuilder log = new StringBuilder();

        TMP_FontAsset target = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        Font source = AssetDatabase.LoadAssetAtPath<Font>(SourceFontPath);
        if (target == null || source == null)
            return "FAILED: missing asset or source font";

        // 1. Character set, limited to what the source font actually has
        string characters = FilterToFont(source, BuildCharacterSet(log), log);

        // 2. Bake into a single atlas: try the smaller size first
        TMP_FontAsset fresh = null;
        foreach (Vector2Int size in MainAtlasSizes)
        {
            TMP_FontAsset attempt = TMP_FontAsset.CreateFontAsset(
                source, SamplingPointSize, Padding, GlyphRenderMode.SDFAA, size.x, size.y, AtlasPopulationMode.Dynamic, false);
            if (attempt == null)
                return "FAILED: CreateFontAsset";
            bool allAdded = attempt.TryAddCharacters(characters, out string _);
            log.AppendLine($"atlas {size.x}x{size.y}: {attempt.characterTable.Count}/{characters.Length} glyphs, allAdded={allAdded}");
            if (allAdded)
            {
                fresh = attempt;
                break;
            }
            UnityEngine.Object.DestroyImmediate(attempt);
        }
        if (fresh == null)
            return "FAILED: character set does not fit one atlas\n" + log;

        fresh.atlasPopulationMode = AtlasPopulationMode.Static;

        // 3. Replace the asset's content, keeping the asset object (GUID) and the material object (fileID)
        Material keptMaterial = null;
        foreach (UnityEngine.Object sub in AssetDatabase.LoadAllAssetsAtPath(FontPath))
        {
            if (sub == null || sub == target)
                continue;
            if (sub is Material m && keptMaterial == null)
                keptMaterial = m;
            else
                UnityEngine.Object.DestroyImmediate(sub, true);
        }

        EditorUtility.CopySerialized(fresh, target);
        target.name = "ONEMobilePOP SDF";

        Texture2D atlas = fresh.atlasTextures[0];
        atlas.name = "ONEMobilePOP Atlas";
        AssetDatabase.AddObjectToAsset(atlas, target);
        SetReadable(atlas, false); // Static: the CPU copy is never needed

        if (keptMaterial == null)
        {
            keptMaterial = new Material(fresh.material);
            AssetDatabase.AddObjectToAsset(keptMaterial, target);
        }
        else
        {
            keptMaterial.shader = fresh.material.shader;
            keptMaterial.CopyPropertiesFromMaterial(fresh.material);
        }
        keptMaterial.name = "ONEMobilePOP Atlas Material";
        // Full SDF shader, not TextMeshPro/Mobile/Distance Field: the Mobile shader's reduced-precision math broke UI
        // text on the phone GPU (map labels on the full shader with the same atlas were fine).
        keptMaterial.shader = Shader.Find(FullSdfShader);
        keptMaterial.SetTexture(ShaderUtilities.ID_MainTex, atlas);
        target.material = keptMaterial;
        target.atlasTextures = new[] { atlas };

        SetClearDynamicDataOnBuild(target, false);

        // 4. Runtime fallback for rare characters, then LiberationSans for Latin-extended letters
        TMP_FontAsset fallback = BuildFallback(source, log);
        List<TMP_FontAsset> fallbacks = new List<TMP_FontAsset>();
        if (fallback != null)
            fallbacks.Add(fallback);
        TMP_FontAsset liberation = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LiberationPath);
        if (liberation != null)
            fallbacks.Add(liberation);
        else
            log.AppendLine("LiberationSans SDF fallback not found");
        target.fallbackFontAssetTable = fallbacks;

        EditorUtility.SetDirty(target);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        TMP_FontAsset check = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        log.AppendLine($"result: mode={check.atlasPopulationMode} multiAtlas={check.isMultiAtlasTexturesEnabled} atlases={check.atlasTextures.Length} " +
                       $"glyphs={check.glyphTable.Count} chars={check.characterTable.Count} padding={check.atlasPadding} size={check.atlasWidth}x{check.atlasHeight} " +
                       $"renderMode={check.atlasRenderMode} point={check.faceInfo.pointSize} fallbacks={check.fallbackFontAssetTable.Count}");
        return log.ToString();
    }

    /// <summary>Empty Dynamic asset (single atlas) that only ever receives characters the main asset lacks.</summary>
    private static TMP_FontAsset BuildFallback(Font source, StringBuilder log)
    {
        if (File.Exists(FallbackPath))
            AssetDatabase.DeleteAsset(FallbackPath);

        TMP_FontAsset fallback = TMP_FontAsset.CreateFontAsset(
            source, SamplingPointSize, Padding, GlyphRenderMode.SDFAA, FallbackAtlasSize, FallbackAtlasSize, AtlasPopulationMode.Dynamic, false);
        if (fallback == null)
        {
            log.AppendLine("fallback CreateFontAsset failed");
            return null;
        }

        fallback.name = "ONEMobilePOP Dynamic SDF";
        AssetDatabase.CreateAsset(fallback, FallbackPath);
        fallback.atlasTextures[0].name = "ONEMobilePOP Dynamic Atlas";
        AssetDatabase.AddObjectToAsset(fallback.atlasTextures[0], fallback);
        fallback.material.name = "ONEMobilePOP Dynamic Atlas Material";
        fallback.material.shader = Shader.Find(FullSdfShader);
        AssetDatabase.AddObjectToAsset(fallback.material, fallback);
        SetClearDynamicDataOnBuild(fallback, true); // ships empty, filled on the phone
        EditorUtility.SetDirty(fallback);
        log.AppendLine("fallback created: " + FallbackPath);
        return fallback;
    }

    private static string FilterToFont(Font source, string characters, StringBuilder log)
    {
        FontEngine.InitializeFontEngine();
        if (FontEngine.LoadFontFace(source, SamplingPointSize) != FontEngineError.Success)
            return characters;

        StringBuilder kept = new StringBuilder();
        StringBuilder dropped = new StringBuilder();
        foreach (char c in characters)
        {
            if (FontEngine.TryGetGlyphIndex(c, out uint index) && index != 0)
                kept.Append(c);
            else
                dropped.Append(c);
        }
        log.AppendLine($"characters in font: {kept.Length}; not in font (left to fallbacks): {dropped.Length}" +
                       (dropped.Length > 0 ? " e.g. " + (dropped.Length > 40 ? dropped.ToString(0, 40) : dropped.ToString()) : string.Empty));
        return kept.ToString();
    }

    private static void SetClearDynamicDataOnBuild(TMP_FontAsset font, bool value)
    {
        SerializedObject so = new SerializedObject(font);
        SerializedProperty clear = so.FindProperty("m_ClearDynamicDataOnBuild");
        if (clear != null)
            clear.boolValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetReadable(Texture2D texture, bool readable)
    {
        SerializedObject so = new SerializedObject(texture);
        SerializedProperty prop = so.FindProperty("m_IsReadable");
        if (prop != null)
            prop.boolValue = readable;
        so.ApplyModifiedPropertiesWithoutUndo();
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
                    file.Contains("ONEMobilePOP SDF.asset") || file.Contains("ONEMobilePOP Dynamic SDF.asset"))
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
