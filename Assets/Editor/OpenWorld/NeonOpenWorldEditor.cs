#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class NeonOpenWorldEditor
{
    public const string Original = "Assets/NeonDistrictPrototype/TestDriveV4.unity";
    public const string ScenePath = "Assets/OpenWorld/NeonDistrictOpenWorld.unity";

    [MenuItem("Neon District/Open World/Neue Hauptszene anlegen")]
    public static void CreateScene()
    {
        if (File.Exists(ScenePath))
            throw new InvalidOperationException("Open-world scene already exists. Refusing to overwrite manual edits: " + ScenePath);
        var scene = EditorSceneManager.OpenScene(Original, OpenSceneMode.Single);
        // The old runtime extension searches for an object named Road. Rename
        // only in this copied scene, leaving the source and time trial intact.
        var oldRoad = GameObject.Find("Road");
        var car = UnityEngine.Object.FindFirstObjectByType<PrototypeCarController>();
        if (oldRoad == null || car == null || GameObject.Find("Garage floor") == null)
            throw new InvalidOperationException("The original scene lacks required workshop, road or car objects.");
        oldRoad.name = "Original workshop road";
        car.showTouchControls = false;
        var trial = car.GetComponent<PrototypeTimeTrial>();
        if (trial != null) trial.requireManualStart = true;
        var root = new GameObject("Open World Streaming");
        var streamer = root.AddComponent<NeonWorldStreamer>();
        streamer.player = car.transform;
        streamer.roadMaterial = NeonRoadSurface.Shared;
        streamer.groundMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat");
        streamer.treeBarkMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvTreeBark.mat");
        streamer.treeFoliageMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvFoliage.mat");
        streamer.buildingMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/brick_wall_001.mat");
        streamer.windowMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvWindow.mat");
        streamer.cityConcreteMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/concrete_wall_001.mat");
        streamer.cityDarkMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvCharcoal.mat");
        streamer.cityAccentMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvAccent.mat");
        streamer.markingMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvRoadWhite.mat");
        if (streamer.roadMaterial == null || streamer.groundMaterial == null || streamer.treeBarkMaterial == null || streamer.treeFoliageMaterial == null || streamer.buildingMaterial == null || streamer.windowMaterial == null || streamer.cityConcreteMaterial == null || streamer.cityDarkMaterial == null || streamer.cityAccentMaterial == null || streamer.markingMaterial == null)
            throw new InvalidOperationException("Missing shared road materials.");
        RenderSettings.fogStartDistance = 350f;
        RenderSettings.fogEndDistance = 900f;
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene, ScenePath, true))
            throw new IOException("Could not save open-world scene.");
        AssetDatabase.SaveAssets();
        Debug.Log("Created separate scene " + ScenePath);
    }

    [MenuItem("Neon District/Open World/Windows-Build erstellen")]
    public static void BuildWindows() => BuildWindowsPlayer(BuildOptions.CompressWithLz4HC);

    [MenuItem("Neon District/Open World/Lokalen Entwickler-Build erstellen")]
    public static void BuildDeveloperWindows()
    {
        BuildWindowsPlayer(BuildOptions.CompressWithLz4, new[] { "NEON_LOCAL_DEVELOPER" },
            "Builds/NeonDistrict-Entwickler/NeonDistrictOpenWorld.exe");
        Directory.CreateDirectory(Application.persistentDataPath);
        File.WriteAllText(Path.Combine(Application.persistentDataPath, NeonDeveloperMode.LocalMarkerName), "Neon District");
    }

    public static void BuildWindowsLz4() => BuildWindowsPlayer(BuildOptions.CompressWithLz4);

    public static void BuildWindowsLz4Profiled()
    {
        bool previous = PlayerSettings.enableFrameTimingStats;
        try
        {
            PlayerSettings.enableFrameTimingStats = true;
            BuildWindowsPlayer(BuildOptions.CompressWithLz4);
        }
        finally { PlayerSettings.enableFrameTimingStats = previous; }
    }

    public static void BuildWindowsGraphicsComparison()
    {
        NeonWindowsGraphicsPolicy.Configure();
        BuildWindowsLz4Profiled();
    }

    public static void BuildWindowsRoadReview()
    {
        string company = PlayerSettings.companyName;
        string product = PlayerSettings.productName;
        try
        {
            PlayerSettings.companyName = NeonHandlingRoadReviewRunner.WindowsCompany;
            PlayerSettings.productName = NeonHandlingRoadReviewRunner.WindowsProduct;
            BuildWindowsPlayer(BuildOptions.CompressWithLz4, new[] { "NEON_ROAD_REVIEW_QA" });
        }
        finally
        {
            PlayerSettings.companyName = company;
            PlayerSettings.productName = product;
        }
    }

    private static void BuildWindowsPlayer(BuildOptions compression, string[] defines = null,
        string output = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe")
    {
        NeonWindowsGraphicsPolicy.Configure();
        if (!File.Exists(ScenePath)) throw new FileNotFoundException("Create the open-world scene first", ScenePath);
        if (Physics.simulationMode != SimulationMode.FixedUpdate)
            throw new InvalidOperationException("Vehicle requires FixedUpdate physics simulation.");
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { ScenePath },
            locationPathName = output,
            target = BuildTarget.StandaloneWindows64,
            options = compression,
            // Main-build exports keep the local developer mode (see NeonGrafikBuild.MainBuildDefines).
            extraScriptingDefines = defines ?? NeonGrafikBuild.MainBuildDefines
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Open-world Windows build failed: " + report.summary.result);
        Debug.Log("Open-world Windows build succeeded: " + report.summary.outputPath);
    }
}
#endif




