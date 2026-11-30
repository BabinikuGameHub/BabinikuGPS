using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

/// <summary>
/// Runtime UI builders. All text in the game (scene, prefabs, runtime UI, map labels) uses ONE font asset:
/// "Fonts/ONEMobilePOP SDF" in Resources (ONE Mobile POP), a Static single-atlas SDF font (ASCII + the 2,350 KS X 1001
/// Hangul + project text, padding 6) that is never written at runtime. Rare characters come from its fallback,
/// "Fonts/ONEMobilePOP Dynamic SDF". Both are rebuilt by BabinikuGPS/Fonts/Rebuild Korean Font Atlas. GetKoreanFont() is the single entry point.
/// </summary>
public static class UiStyleHelper
{
    public const string KoreanFontResourcePath = "Fonts/ONEMobilePOP SDF";

    private static TMP_FontAsset _koreanFont;
    private static Sprite _cachedRoundedSprite;

    public static TMP_FontAsset GetKoreanFont()
    {
        if (_koreanFont != null)
            return _koreanFont;

        // Resources.Load works in builds regardless of which scenes/objects are loaded yet.
        _koreanFont = Resources.Load<TMP_FontAsset>(KoreanFontResourcePath);
        if (_koreanFont != null)
            return _koreanFont;

        Debug.LogError("Korean font asset missing at Resources/" + KoreanFontResourcePath + "; falling back to the TMP default font.");
        return TMP_Settings.defaultFontAsset;
    }

    public static void ApplyKoreanFont(TextMeshProUGUI tmp)
    {
        if (tmp == null)
            return;

        TMP_FontAsset font = GetKoreanFont();
        if (font != null)
            tmp.font = font;
    }

    public static Sprite GetRoundedSprite()
    {
        if (_cachedRoundedSprite != null)
            return _cachedRoundedSprite;

        const int size = 32;
        const int radius = 8;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "UiRoundedRectTex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };

        Color[] pixels = new Color[size * size];
        float innerMin = radius - 0.5f;
        float innerMax = (size - 1) - (radius - 0.5f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float cx = Mathf.Clamp(x, innerMin, innerMax);
                float cy = Mathf.Clamp(y, innerMin, innerMax);
                float dx = x - cx;
                float dy = y - cy;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01((radius - dist) + 0.5f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();

        _cachedRoundedSprite = Sprite.Create(
            tex,
            new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(radius + 2f, radius + 2f, radius + 2f, radius + 2f));
        _cachedRoundedSprite.name = "UiRoundedRectSprite";
        _cachedRoundedSprite.hideFlags = HideFlags.HideAndDontSave;
        return _cachedRoundedSprite;
    }

    public static GameObject CreatePanel(
        string name,
        Transform parent,
        Color color,
        bool raycastTarget = true)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);

        Image img = go.GetComponent<Image>();
        img.sprite = GetRoundedSprite();
        img.type = Image.Type.Sliced;
        img.color = color;
        img.raycastTarget = raycastTarget;
        return go;
    }

    public static TextMeshProUGUI CreateText(
        string name,
        Transform parent,
        string initialText,
        float fontSize,
        Color color,
        TextAlignmentOptions alignment = TextAlignmentOptions.Center,
        bool raycastTarget = false)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        ApplyKoreanFont(tmp);
        tmp.text = initialText;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.enableWordWrapping = true;
        tmp.raycastTarget = raycastTarget;
        return tmp;
    }

    public static Button CreateButton(
        string name,
        Transform parent,
        string label,
        Color backgroundColor,
        Color textColor,
        float fontSize,
        UnityAction onClick,
        out TextMeshProUGUI labelText)
    {
        GameObject go = CreatePanel(name, parent, backgroundColor, raycastTarget: true);
        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = go.GetComponent<Image>();
        ColorBlock colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.95f, 0.95f, 0.95f, 1f);
        colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
        colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.6f);
        btn.colors = colors;

        if (onClick != null)
            btn.onClick.AddListener(onClick);

        labelText = CreateText("Label", go.transform, label, fontSize, textColor, TextAlignmentOptions.Center);
        labelText.enableAutoSizing = true;
        labelText.fontSizeMin = Mathf.Max(14f, fontSize * 0.6f);
        labelText.fontSizeMax = fontSize;

        RectTransform labelRt = labelText.rectTransform;
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.offsetMin = new Vector2(10f, 4f);
        labelRt.offsetMax = new Vector2(-10f, -4f);

        return btn;
    }
}
