#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;

/// <summary>
/// Command-line entry: Unity.exe -projectPath ... -executeMethod UiShotBootstrap.Run
/// Opens the main scene and enters Play Mode with BABINIKU_UISHOTS=1 so UiShotRunner captures the main screens and exits.
/// </summary>
public static class UiShotBootstrap
{
    public static void Run()
    {
        System.Environment.SetEnvironmentVariable("BABINIKU_UISHOTS", "1");
        EditorSceneManager.OpenScene("Assets/00.Scenes/MainScene.unity", OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
}
#endif
