using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Re-initializes the TMP font materials on the device and rebuilds every text: at startup, when the app regains focus,
/// and when the screen size changes (Fold cover/inner screen).
/// Why: on the Galaxy Z Fold 7 the UI text rendered broken / missing with the font asset's material as loaded from the
/// build, while map labels (runtime material instances) on the same atlas were fine. Re-assigning the material's shader
/// at runtime (the FontDiagnostics 3-finger toggle) fixed the text immediately, so we do the same automatically.
/// Skipped in the Editor, where it would only touch the asset and the bug never shows.
/// </summary>
public class FontMaterialRefresher : MonoBehaviour
{
    private int _width;
    private int _height;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (Application.isEditor)
            return;

        GameObject go = new GameObject("FontMaterialRefresher");
        DontDestroyOnLoad(go);
        go.AddComponent<FontMaterialRefresher>();
    }

    private IEnumerator Start()
    {
        // After the first frame, once the scene's texts have been generated
        yield return null;
        Refresh();
    }

    private void Update()
    {
        if (Screen.width != _width || Screen.height != _height)
            Refresh();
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

        // Swap to another shader and back, exactly what fixed it by hand (setting the same shader can be a no-op). The
        // Mobile SDF shader ships through Resources/FontDiagMobileSdf.mat.
        Shader other = Shader.Find("TextMeshPro/Mobile/Distance Field");
        foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
        {
            if (font == null || font.material == null || other == null)
                continue;
            Shader shader = font.material.shader;
            if (shader == other)
                continue;
            font.material.shader = other;
            font.material.shader = shader;
        }

        foreach (TMP_Text text in FindObjectsOfType<TMP_Text>(true))
            text.SetAllDirty();
    }
}
