using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildTools
{
    private const string DefaultApkPath = "Builds/BabinikuGPS-dev64.apk";
    private const string ConsentScenePath = "Assets/00.Scenes/ConsentScene.unity";
    private const string MainScenePath = "Assets/00.Scenes/MainScene.unity";
    private const int RequiredTargetSdk = 36; // Google Play target API requirement

    [MenuItem("BabinikuGPS/Build/Android Dev APK (ARM64)")]
    public static void BuildAndroidDevApk()
    {
        string outputPath = ResolveConfiguredPath();
        string selectedPath = EditorUtility.SaveFilePanel(
            "Build Android Development APK", Path.GetDirectoryName(Path.GetFullPath(outputPath)),
            Path.GetFileName(outputPath), "apk");
        if (string.IsNullOrEmpty(selectedPath))
            return;

        bool succeeded = Build(selectedPath, out string error);
        if (succeeded)
            EditorUtility.DisplayDialog("Build complete", "Android development APK created at:\n" + Path.GetFullPath(selectedPath), "OK");
        else
            EditorUtility.DisplayDialog("Build failed", error, "OK");
    }

    public static void BuildAndroidDevApkBatch()
    {
        int exitCode = 1;
        try
        {
            string outputPath = ResolveConfiguredPath();
            bool succeeded = Build(outputPath, out string error);
            if (!succeeded)
                Debug.LogError("Android development APK build failed: " + error);
            else
                exitCode = 0;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }

        EditorApplication.Exit(exitCode);
    }

    private static string ResolveConfiguredPath()
    {
        string outputPath = Environment.GetEnvironmentVariable("BABINIKU_APK_PATH");
        if (string.IsNullOrWhiteSpace(outputPath))
            outputPath = Environment.GetEnvironmentVariable("ZZ_APK_PATH");
        if (string.IsNullOrWhiteSpace(outputPath))
            outputPath = DefaultApkPath;
        return Path.GetFullPath(outputPath);
    }

    private static bool Build(string outputPath, out string error)
    {
        error = null;
        ScriptingImplementation previousBackend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android);
        AndroidArchitecture previousArchitectures = PlayerSettings.Android.targetArchitectures;

        try
        {
            outputPath = Path.GetFullPath(outputPath);
            string directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64; // every supported phone (incl. Fold 7) is 64-bit
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)RequiredTargetSdk;
            if ((int)PlayerSettings.Android.targetSdkVersion < RequiredTargetSdk)
            {
                error = $"Target API {(int)PlayerSettings.Android.targetSdkVersion} is below the required {RequiredTargetSdk}.";
                return false;
            }

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = new[] { ConsentScenePath, MainScenePath }, // consent first: location/telemetry start only after acceptance
                locationPathName = outputPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.Development // no profiler auto-connect or debugger: both slow down launch
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            Debug.Log($"Android development APK: {summary.result}; output={summary.outputPath}; " +
                      $"sizeMB={summary.totalSize / (1024f * 1024f):F1}; errors={summary.totalErrors}; warnings={summary.totalWarnings}");

            if (summary.result != BuildResult.Succeeded)
            {
                error = $"Build result: {summary.result}. Errors: {summary.totalErrors}. See the Unity Console for details.";
                return false;
            }
            return true;
        }
        catch (Exception exception)
        {
            error = exception.ToString();
            Debug.LogException(exception);
            return false;
        }
        finally
        {
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, previousBackend);
            PlayerSettings.Android.targetArchitectures = previousArchitectures;
            AssetDatabase.SaveAssets();
        }
    }
}
