using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Builds Assets/00.Scenes/ConsentScene.unity (camera, EventSystem, ConsentGate) and registers it as the first
/// build scene, ahead of MainScene. Re-runnable: the scene is rewritten and the build list reset each time.
/// Batch: -executeMethod ConsentSceneBuilder.BuildBatch
/// </summary>
public static class ConsentSceneBuilder
{
    public const string ConsentScenePath = "Assets/00.Scenes/ConsentScene.unity";
    public const string MainScenePath = "Assets/00.Scenes/MainScene.unity";

    [MenuItem("BabinikuGPS/Scenes/Build Consent Scene")]
    public static void Build()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject cameraGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        cameraGo.tag = "MainCamera";
        Camera camera = cameraGo.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.07f, 0.09f, 0.14f, 1f);

        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        new GameObject("ConsentGate", typeof(ConsentGate));

        if (!EditorSceneManager.SaveScene(scene, ConsentScenePath))
            throw new InvalidOperationException("Could not save " + ConsentScenePath);

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(ConsentScenePath, true),
            new EditorBuildSettingsScene(MainScenePath, true)
        };
        AssetDatabase.SaveAssets();
    }

    public static void BuildBatch()
    {
        int exitCode = 1;
        try
        {
            Build();
            exitCode = 0;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        EditorApplication.Exit(exitCode);
    }
}
