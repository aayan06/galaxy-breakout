// ============================================================================
// WebBuild.cs - Command-line WebGL build for itch.io (Editor only).
// Usage: Unity -batchmode -quit -projectPath . -buildTarget WebGL
//              -executeMethod WebBuild.Build -logFile -
// Ensures Assets/Scenes/Main.unity exists and is the only scene in the build,
// adds the runtime-looked-up shaders to Always Included Shaders (so
// Shader.Find works in the player), disables compression (no server headers
// needed on itch.io) and builds to ~/Developer/Project03_WebBuild.
// ============================================================================
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WebBuild
{
    const string ScenePath = "Assets/Scenes/Main.unity";

    public static void Build()
    {
        // 1. scene
        if (!File.Exists(ScenePath))
        {
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
        }
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

        // 2. shaders the game finds by name at runtime
        AlwaysInclude("Sprites/Default");
        AlwaysInclude("Unlit/Color");
        AlwaysInclude("Legacy Shaders/Particles/Additive");

        // 3. WebGL settings
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
        PlayerSettings.WebGL.decompressionFallback = false;
        PlayerSettings.productName = "Galaxy Breakout"; // WebGL page title
        PlayerSettings.companyName = "Team 7";
        // plainest loading: no Unity splash (allowed on Unity 6 Personal), black splash background
        PlayerSettings.SplashScreen.show = false;
        PlayerSettings.SplashScreen.showUnityLogo = false;
        PlayerSettings.SplashScreen.backgroundColor = Color.black;

        // 4. build
        string outDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Developer", "Project03_WebBuild");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = outDir,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        });

        var sum = report.summary;
        Debug.Log($"[WebBuild] Result: {sum.result}, size: {sum.totalSize / (1024f * 1024f):F1} MB, errors: {sum.totalErrors}, output: {outDir}");
        if (sum.result != BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    static void AlwaysInclude(string shaderName)
    {
        var shader = Shader.Find(shaderName);
        if (shader == null) { Debug.LogWarning("[WebBuild] Shader not found: " + shaderName); return; }
        var gs = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("ProjectSettings/GraphicsSettings.asset");
        var so = new SerializedObject(gs);
        var arr = so.FindProperty("m_AlwaysIncludedShaders");
        for (int i = 0; i < arr.arraySize; i++)
            if (arr.GetArrayElementAtIndex(i).objectReferenceValue == shader) return;
        arr.InsertArrayElementAtIndex(arr.arraySize);
        arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = shader;
        so.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
    }
}
