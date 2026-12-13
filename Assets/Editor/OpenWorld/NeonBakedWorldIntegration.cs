#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Isolated integration path for measuring the baked streamer against the original.
// No existing scene, Build Settings, or build directory is overwritten.
public static class NeonBakedWorldIntegration
{
    public const string SourceScene = "Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    public const string TestScene = "Assets/OpenWorld/Baked/OpenWorldBakedTest.unity";
    public const string BuildDirectory = "Builds/OpenWorldBakedWindows";
    public const string MainBackup = "Assets/OpenWorld/NeonDistrictOpenWorld.before-baked.unity";
    public const string MainBuildDirectory = "Builds/OpenWorldMainWindows";
    private const string ExpectedMainSha256 = "90EBAE05CDD2C3F5A23C85CEC38E4C892B9AEC923E7CB48709CAA8A4A4A345F5";

    [MenuItem("Neon District/Open World/Baked-Testszene separat anlegen")]
    public static void CreateTestScene()
    {
        ValidateChunks();
        if (File.Exists(TestScene) || AssetDatabase.LoadAssetAtPath<SceneAsset>(TestScene) != null)
            throw new InvalidOperationException("Refusing to overwrite the existing test scene: " + TestScene);
        NeonWorldChunkBake.PrepareSceneContext();
        if (!AssetDatabase.CopyAsset(SourceScene, TestScene))
            throw new IOException("Could not copy main scene to " + TestScene);
        Scene scene = EditorSceneManager.OpenScene(TestScene, OpenSceneMode.Additive);
        try
        {
            var old = new List<NeonWorldStreamer>();
            var cars = new List<PrototypeCarController>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                old.AddRange(root.GetComponentsInChildren<NeonWorldStreamer>(true));
                cars.AddRange(root.GetComponentsInChildren<PrototypeCarController>(true));
            }
            if (old.Count != 1 || cars.Count != 1)
                throw new InvalidOperationException("Expected exactly one procedural streamer and one car in the copied scene.");
            if (old[0].gameObject.GetComponent<NeonBakedWorldStreamer>() != null)
                throw new InvalidOperationException("Copied scene unexpectedly already has a baked streamer.");
            old[0].enabled = false;
            var baked = old[0].gameObject.AddComponent<NeonBakedWorldStreamer>();
            baked.player = cars[0].transform;
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException("Could not save test scene: " + TestScene);
            Debug.Log("Created separate baked test scene: " + TestScene);
        }
        finally { if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
    }

    [MenuItem("Neon District/Open World/Baked-Windows-Testbuild erstellen")]
    public static void BuildWindows()
    {
        ValidateChunks();
        if (!File.Exists(TestScene)) throw new FileNotFoundException("Create the baked test scene first", TestScene);
        if (Directory.Exists(BuildDirectory)) throw new InvalidOperationException("Refusing to overwrite existing build directory: " + BuildDirectory);
        if (Physics.simulationMode != SimulationMode.FixedUpdate) throw new InvalidOperationException("The vehicle requires FixedUpdate physics.");
        var scenes = new List<string> { TestScene };
        for (int z = 0; z < 10; z++) for (int x = 0; x < 10; x++) scenes.Add(NeonWorldChunkBake.ScenePath(x, z));
        Directory.CreateDirectory(BuildDirectory);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = scenes.ToArray(), locationPathName = BuildDirectory + "/NeonDistrictBaked.exe",
            target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Baked Windows test build failed: " + report.summary.result);
        Debug.Log("Baked Windows test build: " + report.summary.outputPath);
    }

    [MenuItem("Neon District/Open World/Baked-Streaming in Hauptszene integrieren")]
    public static void IntegrateMainScene()
    {
        ValidateChunks();
        if (!File.Exists(SourceScene)) throw new FileNotFoundException("Main scene missing", SourceScene);
        if (File.Exists(MainBackup) || File.Exists(MainBackup + ".meta") || AssetDatabase.LoadAssetAtPath<SceneAsset>(MainBackup) != null)
            throw new InvalidOperationException("Refusing to overwrite an existing scene backup: " + MainBackup);
        using (var sha = SHA256.Create())
        {
            string actual = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(SourceScene))).Replace("-", "");
            if (!String.Equals(actual, ExpectedMainSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Main scene changed since the validated baseline; refusing automatic integration. Actual SHA256: " + actual);
        }
        Scene scene = SceneManager.GetSceneByPath(SourceScene);
        bool openedHere = !scene.IsValid() || !scene.isLoaded;
        if (openedHere)
        {
            NeonWorldChunkBake.PrepareSceneContext();
            scene = SceneManager.GetSceneByPath(SourceScene);
            if (!scene.IsValid() || !scene.isLoaded) scene = EditorSceneManager.OpenScene(SourceScene, OpenSceneMode.Additive);
            else openedHere = false; // PrepareSceneContext opened the source as the batch startup scene.
        }
        if (scene.isDirty)
            throw new InvalidOperationException("Main scene has unsaved changes; refusing integration.");
        NeonWorldStreamer old = null;
        NeonBakedWorldStreamer added = null;
        bool saved = false;
        try
        {
            var oldStreamers = new List<NeonWorldStreamer>();
            var bakedStreamers = new List<NeonBakedWorldStreamer>();
            var cars = new List<PrototypeCarController>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                oldStreamers.AddRange(root.GetComponentsInChildren<NeonWorldStreamer>(true));
                bakedStreamers.AddRange(root.GetComponentsInChildren<NeonBakedWorldStreamer>(true));
                cars.AddRange(root.GetComponentsInChildren<PrototypeCarController>(true));
            }
            if (oldStreamers.Count != 1 || !oldStreamers[0].enabled || bakedStreamers.Count != 0 || cars.Count != 1 || oldStreamers[0].player != cars[0].transform)
                throw new InvalidOperationException("Unexpected main scene state; refusing integration.");
            old = oldStreamers[0];
            if (!AssetDatabase.CopyAsset(SourceScene, MainBackup))
                throw new IOException("Could not create the original scene backup: " + MainBackup);
            old.enabled = false;
            added = old.gameObject.AddComponent<NeonBakedWorldStreamer>();
            added.player = cars[0].transform;
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the main scene; backup remains at " + MainBackup);
            saved = true;
            Debug.Log("Baked streamer integrated. Original scene backup: " + MainBackup);
        }
        finally
        {
            if (!saved)
            {
                if (added != null) UnityEngine.Object.DestroyImmediate(added);
                if (old != null) old.enabled = true;
            }
            if (openedHere && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
        }
    }

    [MenuItem("Neon District/Open World/Hauptszene als Windows-Version bauen")]
    public static void BuildMainWindows()
    {
        ValidateChunks();
        if (!File.Exists(SourceScene)) throw new FileNotFoundException("Main scene missing", SourceScene);
        if (!File.Exists(MainBackup)) throw new InvalidOperationException("Integrate the baked streamer and create its backup first.");
        if (Directory.Exists(MainBuildDirectory)) throw new InvalidOperationException("Refusing to overwrite build directory: " + MainBuildDirectory);
        if (Physics.simulationMode != SimulationMode.FixedUpdate) throw new InvalidOperationException("Vehicle requires FixedUpdate physics.");
        var scene = SceneManager.GetSceneByPath(SourceScene);
        if (scene.IsValid() && scene.isLoaded && scene.isDirty)
            throw new InvalidOperationException("Main scene has unsaved changes; refusing build.");
        var scenes = new List<string> { SourceScene };
        for (int z = 0; z < 10; z++) for (int x = 0; x < 10; x++) scenes.Add(NeonWorldChunkBake.ScenePath(x, z));
        Directory.CreateDirectory(MainBuildDirectory);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = scenes.ToArray(), locationPathName = MainBuildDirectory + "/NeonDistrictOpenWorld.exe",
            target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Main Windows build failed: " + report.summary.result);
        Debug.Log("Open World Windows build: " + report.summary.outputPath);
    }
    private static void ValidateChunks()
    {
        NeonWorldChunkBake.ValidateBakeManifest();
        for (int z = 0; z < 10; z++) for (int x = 0; x < 10; x++)
        {
            string path = NeonWorldChunkBake.ScenePath(x, z);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                throw new FileNotFoundException("Bake every chunk before integration", path);
            for (int meshIndex = 0; meshIndex < 3; meshIndex++)
            {
                string meshPath = $"{NeonWorldChunkBake.OutputRoot}/Meshes/Chunk_{x:D2}_{z:D2}_{meshIndex:D2}.asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(meshPath) == null)
                    throw new FileNotFoundException("A baked road, marking or ground mesh is missing", meshPath);
            }
        }
    }
}
#endif



