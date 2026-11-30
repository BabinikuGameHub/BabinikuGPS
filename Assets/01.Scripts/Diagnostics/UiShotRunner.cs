#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Editor-only: when the environment variable BABINIKU_UISHOTS is set (see Assets/Editor/UiShotBootstrap.cs), plays through the
/// main panels (and the map zoomed out), saves a screenshot of each to Builds/m7-screenshots/<BABINIKU_UISHOTS_DIR or polish2>/ and quits the Editor. Used to check text rendering
/// without a person (or an MCP bridge) driving the Editor.
/// </summary>
public class UiShotRunner : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (System.Environment.GetEnvironmentVariable("BABINIKU_UISHOTS") != "1")
            return;

        GameObject go = new GameObject("UiShotRunner");
        DontDestroyOnLoad(go);
        go.AddComponent<UiShotRunner>();
    }

    private string _dir;

    private IEnumerator Start()
    {
        string sub = System.Environment.GetEnvironmentVariable("BABINIKU_UISHOTS_DIR");
        _dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/m7-screenshots", string.IsNullOrEmpty(sub) ? "polish2" : sub));
        Directory.CreateDirectory(_dir);

        yield return Wait(4f);

        BottomMenuScript menu = FindObjectOfType<BottomMenuScript>();
        CenterPanelScript center = FindObjectOfType<CenterPanelScript>();

        // Give the player every character so the pin picker and dictionary have content (the save is restored afterwards)
        if (GameManager.Instance != null && GachaManager.Instance != null)
        {
            Dictionary<string, int> owned = new Dictionary<string, int>();
            foreach (CharacterSO so in GachaManager.Instance.GetCharacterList())
                owned[so.uniqueID] = 2;
            GameManager.Instance.SetCharacters(owned);
            GameManager.Instance.MarkTutorialCompleted();
        }
        GameObject tutorial = GameObject.Find("TutorialOverlay");
        if (tutorial != null) Destroy(tutorial);

        // Map HUD
        menu.OnMapButtonClick();
        yield return Wait(12f);
        yield return Shot("01_map_hud");

        // Zoomed out: many new place names (country / city labels) appear, which used to break the font
        MapCameraController cam = FindObjectOfType<MapCameraController>();
        if (cam != null)
        {
            foreach (float zoom in new[] { 13f, 9f, 6f })
            {
                cam.SetRenderZoom(zoom, false);
                cam.RefreshTiles();
                yield return Wait(10f);
                yield return Shot("01_map_z" + zoom.ToString("0"));
            }
            cam.ResetCameraPosition();
            yield return Wait(4f);
            yield return Shot("01_map_back");
        }

        // Pin picker (map panel menu button)
        center.ToggleMenu();
        yield return Wait(2f);
        yield return Shot("02_pin_picker");
        center.ToggleMenu();
        yield return Wait(1f);

        // Cafe, then the dictionary (cafe panel menu button)
        menu.OnCafeButtonClick();
        yield return Wait(3f);
        yield return Shot("03_cafe");
        center.ToggleMenu();
        yield return Wait(2f);
        yield return Shot("04_dictionary");
        center.ToggleMenu();
        yield return Wait(1f);

        // Gacha
        menu.OnGachaButtonClick();
        yield return Wait(2f);
        yield return Shot("05_gacha");

        yield return Wait(1f);
        Debug.Log("[UiShotRunner] done: " + _dir);
        UnityEditor.EditorApplication.Exit(0);
    }

    private IEnumerator Wait(float seconds)
    {
        float end = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < end)
            yield return null;
    }

    private IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
        yield return null;
        yield return null;
        Debug.Log("[UiShotRunner] saved " + name);
    }
}
#endif
