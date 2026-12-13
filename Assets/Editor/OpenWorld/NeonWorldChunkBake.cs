#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in bake of disposable generator output. Never rewrites existing content.
// Scenes and meshes are persistent project assets; source gameplay scene is untouched.
public static class NeonWorldChunkBake
{
    public const string OutputRoot = "Assets/OpenWorld/Baked";
    public const string ScenesFolder = OutputRoot + "/Scenes";
    private const string MeshFolder = OutputRoot + "/Meshes";
    private const string MaterialFolder = OutputRoot + "/Materials";
    public const string ManifestPath = OutputRoot + "/BakeManifest.json";
    private const string RoadSource = "Assets/Scripts/OpenWorld/NeonOpenWorldRoads.cs";
    private const string LandscapeSource = "Assets/Scripts/OpenWorld/OpenWorldLandscape.cs";
    private const string CityBuildingsSource = "Assets/Scripts/OpenWorld/NeonCityBuildings.cs";
    private const string ShowcaseDistrictSource = "Assets/Scripts/OpenWorld/NeonShowcaseDistrict.cs";
    private const string Phase2LightingSource = "Assets/Scripts/OpenWorld/NeonCityLighting.cs";
    private const string ShowcaseRoadSource = "Assets/Scripts/OpenWorld/NeonShowcaseStreetDetails.cs";
    private const string CityRoadDetailsSource = "Assets/Scripts/OpenWorld/NeonCityRoadDetails.cs";
    private const string TreesSource = "Assets/Scripts/OpenWorld/OpenWorldTrees.cs";
    private const string BakeSource = "Assets/Editor/OpenWorld/NeonWorldChunkBake.cs";

    [Serializable]
    private sealed class BakeManifest
    {
        public int version;
        public string roadsSha256;
        public string landscapeSha256;
        public string bakeSha256;
        public string treesSha256;
        public string cityBuildingsSha256;
        public string cityRoadDetailsSha256;
        public string showcaseRoadSha256;
        public string showcaseDistrictSha256;
        public string phase2LightingSha256;
    }

    private static string HashFile(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Generator source missing", path);
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }
    private static BakeManifest CurrentManifest() => new BakeManifest {
        version = 1, roadsSha256 = HashFile(RoadSource),
        landscapeSha256 = HashFile(LandscapeSource), bakeSha256 = HashFile(BakeSource), treesSha256 = HashFile(TreesSource), cityBuildingsSha256 = HashFile(CityBuildingsSource), cityRoadDetailsSha256 = HashFile(CityRoadDetailsSource), showcaseRoadSha256 = HashFile(ShowcaseRoadSource), showcaseDistrictSha256 = HashFile(ShowcaseDistrictSource), phase2LightingSha256 = HashFile(Phase2LightingSource)
    };
    private static bool SameManifest(BakeManifest a, BakeManifest b) =>
        a != null && b != null && a.version == 1 && b.version == 1 &&
        String.Equals(a.roadsSha256, b.roadsSha256, StringComparison.OrdinalIgnoreCase) &&
        String.Equals(a.landscapeSha256, b.landscapeSha256, StringComparison.OrdinalIgnoreCase) &&
        String.Equals(a.bakeSha256, b.bakeSha256, StringComparison.OrdinalIgnoreCase) &&
        String.Equals(a.treesSha256, b.treesSha256, StringComparison.OrdinalIgnoreCase) &&
        String.Equals(a.cityBuildingsSha256, b.cityBuildingsSha256, StringComparison.OrdinalIgnoreCase) &&
        String.Equals(a.cityRoadDetailsSha256, b.cityRoadDetailsSha256, StringComparison.OrdinalIgnoreCase) &&
        String.Equals(a.showcaseRoadSha256, b.showcaseRoadSha256, StringComparison.OrdinalIgnoreCase) &&
        String.Equals(a.showcaseDistrictSha256, b.showcaseDistrictSha256, StringComparison.OrdinalIgnoreCase) &&
        String.Equals(a.phase2LightingSha256, b.phase2LightingSha256, StringComparison.OrdinalIgnoreCase);

    public static void ValidateBakeManifest()
    {
        if (!File.Exists(ManifestPath))
            throw new InvalidOperationException("Bake is stale or incomplete: source hash manifest is missing: " + ManifestPath);
        BakeManifest stored;
        try { stored = JsonUtility.FromJson<BakeManifest>(File.ReadAllText(ManifestPath)); }
        catch (Exception e) { throw new InvalidOperationException("Bake manifest is unreadable; rebake to a new folder.", e); }
        if (!SameManifest(stored, CurrentManifest()))
            throw new InvalidOperationException("Bake is stale: road, landscape, or bake generator source changed; rebake to a new folder.");
    }
    public static string ScenePath(int x, int z) => $"{ScenesFolder}/Chunk_{x:D2}_{z:D2}.unity";

    // Batch mode starts with an untouched untitled scene which blocks additive
    // scene creation. Replace only a clean batch startup scene; interactive
    // untitled scenes and all dirty scenes are left intact.
    public static void PrepareSceneContext()
    {
        bool hasUntitled = false;
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (string.IsNullOrEmpty(SceneManager.GetSceneAt(i).path)) hasUntitled = true;
        if (!hasUntitled) return;
        if (!Application.isBatchMode)
            throw new InvalidOperationException("Save or close untitled scenes before baking; no scene was discarded.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Cannot replace a dirty scene before baking; save it first.");
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
    }
    [MenuItem("Neon District/Open World/Chunk-Szenen einmalig vorberechnen")]
    public static void Bake()
    {
        // Phase 2 emissive registrations are runtime-only. A baked scene would lose the day/night binding.
        if (File.Exists(Phase2LightingSource))
            throw new InvalidOperationException("Phase 2 baking is disabled until baked day/night materials and LODs have been validated. The procedural world remains available.");
        if (Directory.Exists(OutputRoot) || AssetDatabase.IsValidFolder(OutputRoot))
            throw new InvalidOperationException("Bake refused: output already exists, including any manual edits: " + OutputRoot);
        var asphalt = NeonRoadSurface.Shared;
        var grass = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat");
        var bark = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvTreeBark.mat");
        var foliage = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvFoliage.mat");
        var brick = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/brick_wall_001.mat");
        var window = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvWindow.mat");
        var concrete = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/concrete_wall_001.mat");
        var dark = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvCharcoal.mat");
        var accent = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvAccent.mat");
        var marking = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvRoadWhite.mat");
        if (asphalt == null || grass == null || bark == null || foliage == null || brick == null || window == null || concrete == null || dark == null || accent == null || marking == null) throw new InvalidOperationException("Existing road materials are missing.");
        BakeManifest sourceAtStart = CurrentManifest();
        PrepareSceneContext();
        AssetDatabase.CreateFolder("Assets/OpenWorld", "Baked");
        AssetDatabase.CreateFolder(OutputRoot, "Scenes");
        AssetDatabase.CreateFolder(OutputRoot, "Meshes");
        AssetDatabase.CreateFolder(OutputRoot, "Materials");
        var materials = new Dictionary<Material, Material>();
        Scene previous = SceneManager.GetActiveScene();
        int count = 0;
        try
        {
            for (int z = 0; z < 10; z++) for (int x = 0; x < 10; x++)
            {
                EditorUtility.DisplayProgressBar("Open World Bake", $"Chunk {x}, {z}", count / 100f);
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                try
                {
                    var holder = new GameObject("Baked Chunk");
                    SceneManager.MoveGameObjectToScene(holder, scene);
                    var road = NeonOpenWorldRoads.BuildChunk(holder.transform, x, z, asphalt, marking);
                    var landscape = OpenWorldLandscape.Generate(holder.transform, x, z, grass, bark, foliage, brick, window);
                    if (OpenWorldLandscape.IsCityChunk(x, z)) NeonCityBuildings.Build(holder.transform, x, z, brick, concrete, window, dark, accent);
                    var meshCopies = new Dictionary<Mesh, Mesh>();
                    int index = 0;
                    foreach (var filter in holder.GetComponentsInChildren<MeshFilter>(true))
                    {
                        Mesh source = filter.sharedMesh;
                        if (source == null) continue;
                        if (!meshCopies.TryGetValue(source, out Mesh asset))
                        {
                            asset = UnityEngine.Object.Instantiate(source);
                            asset.name = source.name;
                            string path = $"{MeshFolder}/Chunk_{x:D2}_{z:D2}_{index++:D2}.asset";
                            AssetDatabase.CreateAsset(asset, path);
                            meshCopies.Add(source, asset);
                        }
                        filter.sharedMesh = asset;
                    }
                    foreach (var collider in holder.GetComponentsInChildren<MeshCollider>(true))
                        if (collider.sharedMesh != null && meshCopies.TryGetValue(collider.sharedMesh, out Mesh asset))
                            collider.sharedMesh = asset;
                    foreach (var renderer in holder.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var assigned = renderer.sharedMaterials;
                        for (int i = 0; i < assigned.Length; i++)
                        {
                            Material source = assigned[i];
                            if (source == null || AssetDatabase.Contains(source)) continue;
                            if (!materials.TryGetValue(source, out Material asset))
                            {
                                asset = new Material(source) { name = source.name };
                                AssetDatabase.CreateAsset(asset, $"{MaterialFolder}/Material_{materials.Count:D2}.mat");
                                materials.Add(source, asset);
                            }
                            assigned[i] = asset;
                        }
                        renderer.sharedMaterials = assigned;
                    }
                    // Destroying these components frees only their original generated meshes.
                    // Cloned asset meshes are now assigned to every filter/collider.
                    foreach (var owner in holder.GetComponentsInChildren<NeonRoadMeshLifetime>(true)) UnityEngine.Object.DestroyImmediate(owner);
                    foreach (var owner in holder.GetComponentsInChildren<OpenWorldGeneratedMesh>(true)) UnityEngine.Object.DestroyImmediate(owner);
                    // Road is active when async load completes; terrain and props are enabled
                    // separately by the runtime loader in later frames.
                    foreach (Transform child in landscape.transform) child.gameObject.SetActive(false);
                    road.name = "Road";
                    landscape.name = "Landscape";
                    if (!EditorSceneManager.SaveScene(scene, ScenePath(x, z)))
                        throw new IOException("Could not save scene: " + ScenePath(x, z));
                    count++;
                }
                finally { if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
            }
            AssetDatabase.SaveAssets();
            if (!SameManifest(sourceAtStart, CurrentManifest()))
                throw new InvalidOperationException("Generator source changed during baking; output is incomplete and no manifest was written.");
            File.WriteAllText(ManifestPath, JsonUtility.ToJson(sourceAtStart, true));
            AssetDatabase.ImportAsset(ManifestPath, ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("Open World bake completed: " + count + " scenes in " + OutputRoot);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
    }
}
#endif









