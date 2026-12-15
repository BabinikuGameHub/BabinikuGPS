using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Places Assets/Mapbox/Prefabs/Attribution.prefab in the lower right of the Map screen in MainScene
/// (Mapbox terms: logo + attribution links always visible). Re-runnable: an earlier placement is replaced.
/// Batch: -executeMethod AttributionPlacer.PlaceBatch
/// </summary>
public static class AttributionPlacer
{
    private const string PrefabPath = "Assets/Mapbox/Prefabs/Attribution.prefab";
    private const string MapPanelPath = "MainCanvus/Main/[Panel] Map";
    private const string InstanceName = "Attribution";
    private const float UiScale = 1.5f;      // enlarged so the logo and its (i) button stay readable and tappable on a phone
    private const float EdgeMargin = 12f;
    private const float InfoButtonReach = 47f; // logo right edge to the right edge of its (i) button, in prefab units

    [MenuItem("BabinikuGPS/Scenes/Place Mapbox Attribution")]
    public static void Place()
    {
        var scene = EditorSceneManager.OpenScene(ConsentSceneBuilder.MainScenePath, OpenSceneMode.Single);

        GameObject mapPanel = GameObject.Find(MapPanelPath);
        if (mapPanel == null)
            throw new InvalidOperationException("Not found in MainScene: " + MapPanelPath);

        Transform existing = mapPanel.transform.Find(InstanceName);
        if (existing != null)
            UnityEngine.Object.DestroyImmediate(existing.gameObject);

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
            throw new InvalidOperationException("Missing " + PrefabPath);

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, mapPanel.transform);
        instance.name = InstanceName;
        instance.transform.SetAsLastSibling();

        RectTransform root = (RectTransform)instance.transform;
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;
        root.localScale = Vector3.one;

        RectTransform logo = (RectTransform)root.Find("MapboxLogo");
        logo.anchorMin = logo.anchorMax = new Vector2(1f, 0f);
        logo.localScale = Vector3.one * UiScale;
        float rightInset = EdgeMargin + InfoButtonReach * UiScale + logo.sizeDelta.x * UiScale * (1f - logo.pivot.x);
        float bottomInset = EdgeMargin + logo.sizeDelta.y * UiScale * logo.pivot.y;
        logo.anchoredPosition = new Vector2(-rightInset, bottomInset);

        foreach (string popup in new[] { "GeneralPopup", "TelemetryPopup" })
            root.Find(popup).localScale = Vector3.one * UiScale;

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save MainScene");
    }

    public static void PlaceBatch()
    {
        int exitCode = 1;
        try
        {
            Place();
            exitCode = 0;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        EditorApplication.Exit(exitCode);
    }
}
