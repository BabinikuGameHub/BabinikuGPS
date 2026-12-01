using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Isolates every UGUI TextMeshProUGUI onto a dedicated runtime UI material using BabinikuGPS/UI/TMP Distance Field
/// (hardcoded ZTest Always, no unconditional clip, camera-independent overlay AA scale).
/// Why: 3D TMPro.TextMeshPro.LoadFontAsset() (TMPro_Private.cs:502,521) stamps unity_GUIZTestMode = 4 (LEqual) onto
/// the shared font asset material whenever MapLabelManager spawns a label slot. Against URP 2D's uncleared backbuffer
/// depth (HDR offscreen RT + FinalBlit DontCare), stock TMP shaders with ZTest [unity_GUIZTestMode] reject Adreno 4x4
/// UBWC depth tiles and depth planes on both Vulkan and OpenGLES3.
/// Never modifies font.material on the ScriptableObject asset, so it is safe in both Editor PlayMode and Player builds.
/// </summary>
public class FontMaterialRefresher : MonoBehaviour
{
    private const float SweepDurationSeconds = 30f;
    private const float SweepIntervalSeconds = 1.5f;

    private int _width;
    private int _height;
    private float _nextSweepTime;
    private float _sweepEndTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        GameObject go = new GameObject("FontMaterialRefresher");
        DontDestroyOnLoad(go);
        go.AddComponent<FontMaterialRefresher>();
    }

    private void Awake()
    {
        _sweepEndTime = Time.realtimeSinceStartup + SweepDurationSeconds;
        _nextSweepTime = Time.realtimeSinceStartup + SweepIntervalSeconds;
        Refresh();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private IEnumerator Start()
    {
        // Sweep once more after frame 1 once Start()-created HUD texts exist.
        yield return null;
        Refresh();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _sweepEndTime = Time.realtimeSinceStartup + SweepDurationSeconds;
        Refresh();
    }

    private void Update()
    {
        if (Screen.width != _width || Screen.height != _height)
        {
            Refresh();
            return;
        }

        float now = Time.realtimeSinceStartup;
        if (now < _sweepEndTime && now >= _nextSweepTime)
        {
            _nextSweepTime = now + SweepIntervalSeconds;
            Refresh();
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus)
            Refresh();
    }

    public void Refresh()
    {
        _width = Screen.width;
        _height = Screen.height;

        TextMeshProUGUI[] texts = FindObjectsOfType<TextMeshProUGUI>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            TextMeshProUGUI text = texts[i];
            if (text == null || text.font == null)
                continue;

            Material baseMat = text.font.material;
            if (baseMat == null)
                continue;

            Material current = text.fontSharedMaterial;
            if (current != null && current != baseMat && UiStyleHelper.IsDedicatedUiMaterial(current))
                continue;

            Material uiMat = UiStyleHelper.GetUiSharedMaterial(text.font);
            if (uiMat == null || current == uiMat)
                continue;

            // Only reassign texts still pointing at the shared font asset material (or null), preserving custom presets.
            if (current == null || current == baseMat)
            {
                text.fontSharedMaterial = uiMat;
                text.SetAllDirty();
            }
        }
    }
}
