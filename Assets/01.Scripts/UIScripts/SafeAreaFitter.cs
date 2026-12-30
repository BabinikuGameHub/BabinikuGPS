using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Keeps its RectTransform inside Screen.safeArea (status bar, camera cutout, gesture bar) and follows
/// fold/unfold and resolution changes. MainScene gets a safe-area root under MainCanvus at load time.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(RectTransform))]
public class SafeAreaFitter : MonoBehaviour
{
    public const string RootName = "SafeAreaRoot";
    private const string MainCanvasName = "MainCanvus";
    private const string FullBleedName = "RedFrame";

    // Replaced by tests; batchmode reports no insets.
    internal static System.Func<Rect> ReadSafeArea = () => Screen.safeArea;

    private Rect _area;
    private int _width;
    private int _height;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == MainCanvasName && root.transform.Find(RootName) == null)
                WrapCanvasChildren(root.transform);
        }
    }

    // Moves every child except the full-screen background frame under a new safe-area rect, keeping their order.
    internal static void WrapCanvasChildren(Transform canvas)
    {
        List<Transform> children = new List<Transform>();
        foreach (Transform child in canvas)
        {
            if (child.name != FullBleedName)
                children.Add(child);
        }
        if (children.Count == 0)
            return;

        int index = children[0].GetSiblingIndex();
        GameObject go = new GameObject(RootName, typeof(RectTransform));
        go.layer = canvas.gameObject.layer;
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(canvas, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        foreach (Transform child in children)
            child.SetParent(rect, false);
        rect.SetSiblingIndex(index);
        go.AddComponent<SafeAreaFitter>();
    }

    internal static void Apply(RectTransform rect, Rect area, int width, int height)
    {
        if (width <= 0 || height <= 0)
            return;
        rect.anchorMin = new Vector2(Mathf.Clamp01(area.xMin / width), Mathf.Clamp01(area.yMin / height));
        rect.anchorMax = new Vector2(Mathf.Clamp01(area.xMax / width), Mathf.Clamp01(area.yMax / height));
    }

    private void OnEnable()
    {
        _width = 0;
        Refresh();
    }

    private void Update() => Refresh();

    private void Refresh()
    {
        Rect area = ReadSafeArea();
        if (area == _area && Screen.width == _width && Screen.height == _height)
            return;
        _area = area;
        _width = Screen.width;
        _height = Screen.height;
        Apply((RectTransform)transform, area, _width, _height);
    }
}
