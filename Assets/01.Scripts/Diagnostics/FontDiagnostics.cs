using System.Collections.Generic;
using System.IO;
using System.Text;
using BabinikuGPS.Core;
using TMPro;
using UnityEngine;

/// <summary>
/// Development-build / Editor diagnostics for text rendering. Logs every loaded TMP font asset's atlas count, glyph count and
/// atlas fill, collects "character not found" warnings, and saves the atlas textures as PNG to
/// persistentDataPath/font-diag/. Dump happens 60 s after start, then on a 4-finger touch (or F9 in the Editor).
/// Also draws a compact bottom-left readout of graphics API, active UI shader/material isolation, unity_GUIZTestMode
/// (font asset vs UI instance vs global), _ScreenParams sampled during Canvas.willRenderCanvases, and Canvas.scaleFactor.
/// </summary>
public class FontDiagnostics : MonoBehaviour
{
    private const float FirstDumpSeconds = 60f;
    private static readonly int GuiZTestModeId = Shader.PropertyToID("unity_GUIZTestMode");
    private static readonly int ScreenParamsId = Shader.PropertyToID("_ScreenParams");

    private readonly HashSet<string> _missing = new HashSet<string>();
    private int _missingWarnings;
    private bool _firstDumpDone;
    private bool _touchLatch;
    private bool _threeLatch;

    private Vector4 _canvasScreenParams;
    private float _canvasGlobalZTest = UiFontShaderLogic.ZTestUnset;
    private float _canvasScaleFactor = 1f;
    private Canvas _cachedRootCanvas;
    private TextMeshProUGUI _cachedSampleUiText;
    private float _nextSampleRefreshTime;
    private GUIStyle _apiStyle;
    private Texture2D _bgTex;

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
        Canvas.willRenderCanvases += OnWillRenderCanvases;
    }

    private void OnDisable()
    {
        Application.logMessageReceived -= OnLog;
        Canvas.willRenderCanvases -= OnWillRenderCanvases;
    }

    private void OnDestroy()
    {
        if (_bgTex != null)
        {
            Destroy(_bgTex);
            _bgTex = null;
        }
    }

    private void OnWillRenderCanvases()
    {
        _canvasScreenParams = Shader.GetGlobalVector(ScreenParamsId);
        float globalZ = Shader.GetGlobalFloat(GuiZTestModeId);
        _canvasGlobalZTest = globalZ > 0f ? globalZ : UiFontShaderLogic.ZTestUnset;

        if (_cachedRootCanvas == null)
        {
            Canvas canvas = FindObjectOfType<Canvas>();
            if (canvas != null)
                _cachedRootCanvas = canvas.rootCanvas;
        }
        if (_cachedRootCanvas != null)
            _canvasScaleFactor = _cachedRootCanvas.scaleFactor;
    }

    private void OnLog(string condition, string stackTrace, LogType type)
    {
        if (type != LogType.Warning || condition == null || !condition.Contains("was not found in"))
            return;

        _missingWarnings++;
        if (_missing.Count < 300)
            _missing.Add(condition.Length > 160 ? condition.Substring(0, 160) : condition);
    }

    private static void ToggleShader()
    {
        TMP_FontAsset korean = UiStyleHelper.GetKoreanFont();
        Material currentMat = korean != null ? UiStyleHelper.GetUiSharedMaterial(korean) : null;
        if (currentMat == null && korean != null)
            currentMat = korean.material;

        string currentName = currentMat != null && currentMat.shader != null ? currentMat.shader.name : null;
        string nextName = UiFontShaderLogic.NextDebugShaderName(currentName);

        Shader shader = nextName == UiFontShaderLogic.UiOverlaySdfShaderName
            ? UiStyleHelper.GetUiSdfShader()
            : Shader.Find(nextName);
        if (shader == null)
        {
            Debug.LogWarning("[FontDiagnostics] shader not in build: " + nextName);
            return;
        }

        // Update all dedicated UI runtime materials first so UGUI switches without mutating font assets.
        bool updatedUi = false;
        foreach (Material uiMat in UiStyleHelper.GetCachedUiMaterials())
        {
            uiMat.shader = shader;
            updatedUi = true;
        }

        if (!updatedUi && !Application.isEditor)
        {
            foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                if (font != null && font.material != null && font.material.shader != null &&
                    UiFontShaderLogic.ShouldIsolateForOverlayUi(font.material.shader.name))
                {
                    font.material.shader = shader;
                }
            }
        }

        foreach (TextMeshProUGUI text in FindObjectsOfType<TextMeshProUGUI>(true))
            text.SetAllDirty();

        Debug.Log("[FontDiagnostics] UI font shader: " + shader.name);
    }

    private string BuildOverlayReadout()
    {
        TMP_FontAsset korean = UiStyleHelper.GetKoreanFont();
        Material fontMat = korean != null ? korean.material : null;
        float fontZ = ReadZTest(fontMat);

        if (_cachedSampleUiText == null || Time.realtimeSinceStartup >= _nextSampleRefreshTime)
        {
            _nextSampleRefreshTime = Time.realtimeSinceStartup + 1f;
            _cachedSampleUiText = FindObjectOfType<TextMeshProUGUI>();
        }

        Material uiMat = _cachedSampleUiText != null ? _cachedSampleUiText.fontSharedMaterial : null;
        if (uiMat == null && korean != null)
            uiMat = UiStyleHelper.GetUiSharedMaterial(korean);

        string uiShaderName = uiMat != null && uiMat.shader != null ? uiMat.shader.name : null;
        bool isDedicated = UiStyleHelper.IsDedicatedUiMaterial(uiMat);
        float uiZ = ReadZTest(uiMat);

        return UiFontShaderLogic.FormatDiagnosticsOverlay(
            SystemInfo.graphicsDeviceType.ToString(),
            uiShaderName,
            isDedicated,
            fontZ,
            uiZ,
            _canvasGlobalZTest,
            Screen.width,
            Screen.height,
            _canvasScreenParams.x,
            _canvasScreenParams.y,
            _canvasScaleFactor);
    }

    private static float ReadZTest(Material mat)
    {
        // GetFloat on a missing property logs an error, and OnGUI calls this several times a frame.
        if (mat == null || !mat.HasProperty(GuiZTestModeId))
            return UiFontShaderLogic.ZTestUnset;
        float v = mat.GetFloat(GuiZTestModeId);
        return v > 0f ? v : UiFontShaderLogic.ZTestUnset;
    }

    // Bottom-left dev readout: proves graphics API, shader/material isolation, unity_GUIZTestMode, and _ScreenParams in one screenshot.
    private void OnGUI()
    {
        if (_apiStyle == null)
        {
            _bgTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            _bgTex.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.58f));
            _bgTex.Apply();

            _apiStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(14, Screen.height / 95),
                wordWrap = false,
                padding = new RectOffset(6, 6, 3, 3)
            };
            _apiStyle.normal.textColor = Color.white;
            _apiStyle.normal.background = _bgTex;
        }

        string text = BuildOverlayReadout();
        float lineHeight = _apiStyle.fontSize * 1.35f;
        float h = lineHeight * 2f + 10f;
        float w = Mathf.Min(Screen.width - 16f, _apiStyle.fontSize * 34f);
        GUI.Label(new Rect(8f, Screen.height - h - 4f, w, h), text, _apiStyle);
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

        // 3-finger touch (device only): cycle UI materials across UiSdf -> Stock DF -> Mobile SDF for live A/B checks.
        bool threeFingers = Input.touchCount == 3;
        if (threeFingers && !_threeLatch && !Application.isEditor)
            ToggleShader();
        _threeLatch = threeFingers;

        if (Input.GetKeyDown(KeyCode.F9))
            Dump("F9");
    }

    public static string Dump(string reason)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"Font diagnostics ({reason}) at {System.DateTime.Now:HH:mm:ss}, platform {Application.platform}, GPU {SystemInfo.graphicsDeviceType}");

        FontDiagnostics self = FindObjectOfType<FontDiagnostics>();
        if (self != null)
            sb.AppendLine("Overlay readout: " + self.BuildOverlayReadout().Replace("\n", " | "));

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
            string sh = font.material != null && font.material.shader != null ? font.material.shader.name : "null";
            float matZ = ReadZTest(font.material);
            sb.AppendLine($"- {font.name}: mode={font.atlasPopulationMode} multiAtlas={font.isMultiAtlasTexturesEnabled} atlases={atlases} " +
                          $"glyphs={glyphs} chars={chars} atlas={font.atlasWidth}x{font.atlasHeight} padding={font.atlasPadding} render={font.atlasRenderMode} " +
                          $"shader={sh} matZ={matZ}");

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
