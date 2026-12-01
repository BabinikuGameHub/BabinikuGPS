using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// Development-build / Editor diagnostics for text rendering. Logs every loaded TMP font asset's atlas count, glyph count and
/// atlas fill, collects "character not found" warnings, and saves the atlas textures as PNG to
/// persistentDataPath/font-diag/. Dump happens 60 s after start, then on a 4-finger touch (or F9 in the Editor).
/// </summary>
public class FontDiagnostics : MonoBehaviour
{
    private const float FirstDumpSeconds = 60f;

    private readonly HashSet<string> _missing = new HashSet<string>();
    private int _missingWarnings;
    private bool _firstDumpDone;
    private bool _touchLatch;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (!(Application.isEditor || Debug.isDebugBuild))
            return;

        GameObject go = new GameObject("FontDiagnostics");
        DontDestroyOnLoad(go);
        go.AddComponent<FontDiagnostics>();
    }

    private void OnEnable()
    {
        Application.logMessageReceived += OnLog;
    }

    private void OnDisable()
    {
        Application.logMessageReceived -= OnLog;
    }

    private void OnLog(string condition, string stackTrace, LogType type)
    {
        if (type != LogType.Warning || condition == null || !condition.Contains("was not found in"))
            return;

        _missingWarnings++;
        if (_missing.Count < 300)
            _missing.Add(condition.Length > 160 ? condition.Substring(0, 160) : condition);
    }

    private bool _threeLatch;
    private static bool _mobileShader;

    private static void ToggleShader()
    {
        _mobileShader = !_mobileShader;
        Shader shader = Shader.Find(_mobileShader ? "TextMeshPro/Mobile/Distance Field" : "TextMeshPro/Distance Field");
        if (shader == null)
        {
            Debug.LogWarning("[FontDiagnostics] shader not in build");
            return;
        }
        foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
        {
            if (font != null && font.material != null && !font.material.shader.name.Contains("Overlay"))
                font.material.shader = shader;
        }
        foreach (TMP_Text text in FindObjectsOfType<TMP_Text>())
            text.SetAllDirty();
        Debug.Log("[FontDiagnostics] UI font shader: " + shader.name);
    }

    private GUIStyle _apiStyle;

    // Graphics API tag (bottom-left), so a device screenshot proves which API the build actually ran on
    private void OnGUI()
    {
        if (_apiStyle == null)
        {
            _apiStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 90) };
            _apiStyle.normal.textColor = Color.white;
        }
        float h = _apiStyle.fontSize * 1.6f;
        GUI.Label(new Rect(8f, Screen.height - h - 4f, Screen.width * 0.6f, h), "API=" + SystemInfo.graphicsDeviceType, _apiStyle);
    }

    private void Update()
    {
        if (!_firstDumpDone && Time.realtimeSinceStartup > FirstDumpSeconds)
        {
            _firstDumpDone = true;
            Dump("auto-60s");
        }

        bool fourFingers = Input.touchCount >= 4;
        if (fourFingers && !_touchLatch)
            Dump("four-finger-touch");
        _touchLatch = fourFingers;

        // 3-finger touch (device only): flip every font material between the full and the Mobile SDF shader, to
        // check on the phone whether the Mobile shader is what breaks the UI text
        bool threeFingers = Input.touchCount == 3;
        if (threeFingers && !_threeLatch && !Application.isEditor) // in the Editor this would rewrite the font asset
            ToggleShader();
        _threeLatch = threeFingers;

        if (Input.GetKeyDown(KeyCode.F9))
            Dump("F9");
    }

    public static string Dump(string reason)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"Font diagnostics ({reason}) at {System.DateTime.Now:HH:mm:ss}, platform {Application.platform}, GPU {SystemInfo.graphicsDeviceType}");

        string dir = Path.Combine(Application.persistentDataPath, "font-diag");
        try { Directory.CreateDirectory(dir); } catch { }

        TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
        foreach (TMP_FontAsset font in fonts)
        {
            if (font == null)
                continue;

            int atlases = font.atlasTextures != null ? font.atlasTextures.Length : 0;
            int glyphs = font.glyphTable != null ? font.glyphTable.Count : 0;
            int chars = font.characterTable != null ? font.characterTable.Count : 0;
            sb.AppendLine($"- {font.name}: mode={font.atlasPopulationMode} multiAtlas={font.isMultiAtlasTexturesEnabled} atlases={atlases} " +
                          $"glyphs={glyphs} chars={chars} atlas={font.atlasWidth}x{font.atlasHeight} padding={font.atlasPadding} render={font.atlasRenderMode}");

            // Fill per atlas: lowest free row estimated from glyph rects
            int[] maxRow = new int[Mathf.Max(1, atlases)];
            if (font.glyphTable != null)
            {
                foreach (var g in font.glyphTable)
                {
                    int idx = Mathf.Clamp(g.atlasIndex, 0, maxRow.Length - 1);
                    int bottom = g.glyphRect.y + g.glyphRect.height;
                    if (bottom > maxRow[idx]) maxRow[idx] = bottom;
                }
            }
            for (int i = 0; i < atlases; i++)
            {
                Texture2D tex = font.atlasTextures[i];
                if (tex == null)
                    continue;
                sb.AppendLine($"    atlas[{i}] {tex.width}x{tex.height} {tex.format} filledRows~{maxRow[i]}/{tex.height}");
                SaveAtlas(tex, Path.Combine(dir, $"{Sanitize(font.name)}_atlas{i}.png"), sb);
            }
        }

        var self = FindObjectOfType<FontDiagnostics>();
        if (self != null)
        {
            sb.AppendLine($"missing-glyph warnings so far: {self._missingWarnings} ({self._missing.Count} distinct)");
            foreach (string m in self._missing)
                sb.AppendLine("  " + m);
        }

        string text = sb.ToString();
        Debug.Log(text);
        try { File.WriteAllText(Path.Combine(dir, "summary.txt"), text); } catch { }
        return text;
    }

    private static void SaveAtlas(Texture2D tex, string path, StringBuilder sb)
    {
        try
        {
            if (!tex.isReadable)
            {
                sb.AppendLine("    (not readable, PNG skipped)");
                return;
            }

            Color32[] px = tex.GetPixels32();
            Texture2D rgba = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
            Color32[] outPx = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                byte a = px[i].a;
                outPx[i] = new Color32(a, a, a, 255);
            }
            rgba.SetPixels32(outPx);
            rgba.Apply();
            File.WriteAllBytes(path, rgba.EncodeToPNG());
            Destroy(rgba);
            sb.AppendLine("    saved " + path);
        }
        catch (System.Exception e)
        {
            sb.AppendLine("    PNG failed: " + e.Message);
        }
    }

    private static string Sanitize(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name.Replace(' ', '_');
    }
}
