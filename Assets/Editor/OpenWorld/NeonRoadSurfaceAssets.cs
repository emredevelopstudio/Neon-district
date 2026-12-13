#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class NeonRoadSurfaceAssets : IPreprocessBuildWithReport
{
    public const string Folder = "Assets/Resources/NeonRoads";
    public const string SourceFolder = "Assets/NeonNatureSources/asphalt_pit_lane/";
    public const string AssetPath = "Assets/Resources/NeonAutobahn20/Asphalt.mat";
    public const string ReportFolder = "Projektmaterial/EinheitlicherAsphalt";
    public int callbackOrder => -900;
    public void OnPreprocessBuild(BuildReport report) { ValidateMaterial(); }

    [MenuItem("Neon District/Roads/Prepare common asphalt")]
    public static void Prepare()
    {
        Directory.CreateDirectory(ReportFolder);
        AssetDatabase.Refresh();
        Material material = ConfigureMaterial();
        // Replace only material GUID references in the existing YAML. Saving the
        // complete scene would also serialize newly added foreign car/camera
        // defaults, which do not belong to the asphalt change.
        string originalScene = File.ReadAllText(NeonOpenWorldEditor.ScenePath);
        string updatedScene = originalScene;
        string sharedGuid = AssetDatabase.AssetPathToGUID(AssetPath);
        foreach (string oldPath in new[] { "Assets/NeonDistrictPrototype/Materials/Asphalt.mat", "Assets/NeonDistrictPrototype/Materials/EnvAsphalt.mat",
            "Assets/NeonDistrictPrototype/MaterialsV3/asphalt_02.mat", "Assets/NeonDistrictPrototype/MaterialsV4/asphalt_02.mat",
            "Assets/Resources/NeonCity40/Asphalt.mat", "Assets/Resources/NeonCity50/Asphalt.mat",
            "Assets/Resources/Workshop42/asphalt_02.mat" })
        {
            string oldGuid = AssetDatabase.AssetPathToGUID(oldPath);
            if (!string.IsNullOrEmpty(oldGuid)) updatedScene = updatedScene.Replace("guid: " + oldGuid, "guid: " + sharedGuid);
        }
        if (updatedScene != originalScene) { File.WriteAllText(NeonOpenWorldEditor.ScenePath, updatedScene); AssetDatabase.ImportAsset(NeonOpenWorldEditor.ScenePath); }
        var scene = EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        var streamer = UnityEngine.Object.FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null) throw new InvalidOperationException("Existing world streamer missing");
        streamer.roadMaterial = material;
        int rebound = NeonRoadSurface.BindLegacyScene(scene);
        RefreshIdenticalTerrainManifest();
        ValidateMaterial();
        Debug.Log("COMMON ASPHALT PREPARED: shared material with Poly Haven Asphalt Pit Lane PBR maps; world repeat=" + NeonRoadSurface.MetresPerTile + "; scene legacy references=" + rebound);
    }

    public static Material ConfigureMaterial()
    {
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "/RoadAsphaltWorld.shader");
        if (shader == null) throw new InvalidOperationException("Shared asphalt shader missing");
        Texture2D albedo = ExistingMap(SourceFolder + "asphalt_pit_lane_diff_4k.jpg", false, true);
        Texture2D normal = ExistingMap(SourceFolder + "AsphaltPitLaneBalancedNormal.png", true, false);
        Texture2D mask = ExistingMap(SourceFolder + "road_UnityMask.png", false, false);
        Material material = AssetDatabase.LoadAssetAtPath<Material>(AssetPath);
        if (material == null) throw new IOException("Existing Autobahn asphalt asset missing; refusing a replacement copy");
        material.shader = shader;
        material.SetTexture("_BaseMap", albedo);
        material.SetTexture("_BumpMap", normal);
        material.SetTexture("_MetallicGlossMap", mask);
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_MetresPerTile", NeonRoadSurface.MetresPerTile);
        material.SetFloat("_BumpScale", 1.15f);
        material.SetFloat("_Smoothness", .8f);
        material.SetFloat("_AlbedoGain", .60f);
        material.SetFloat("_AlbedoContrast", 1.95f);
        material.SetFloat("_Saturation", .12f);
        material.SetFloat("_PaintMode", 0f);
        material.SetFloat("_DepthBias", 0f);
        material.enableInstancing = true;
        material.shaderKeywords = Array.Empty<string>();
        material.SetTextureScale("_BaseMap",Vector2.one);
        RemoveUnusedTextures(material);
        EditorUtility.SetDirty(material);
        ConfigurePaint(material, Folder + "/WhitePaint.mat", new Color(.64f,.635f,.62f));
        ConfigurePaint(material, Folder + "/YellowPaint.mat", new Color(.64f,.60f,.05f));
        // Existing serialized assets remain valid even before the presentation
        // component substitutes the canonical white material on streamed meshes.
        foreach (string path in new[] { "Assets/NeonDistrictPrototype/Materials/EnvRoadWhite.mat",
            "Assets/Resources/NeonCity40/RoadPaint.mat", "Assets/Resources/NeonCity50/RoadPaint.mat",
            "Assets/Resources/NeonNature/RoadPaint.mat" })
            ConfigurePaint(material, path, new Color(.64f,.635f,.62f));
        AssetDatabase.SaveAssets();
        return material;
    }

    static void ConfigurePaint(Material asphalt, string path, Color pigment)
    {
        Material paint=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(paint==null) { paint=new Material(asphalt); AssetDatabase.CreateAsset(paint,path); }
        else paint.CopyPropertiesFromMaterial(asphalt);
        paint.shader=asphalt.shader;
        // Preserve the accepted white/yellow paint, including exposed chips,
        // while adjusting only the unpainted asphalt base exposure.
        paint.SetFloat("_AlbedoGain", .95f);
        paint.SetFloat("_PaintMode",1f); paint.SetFloat("_PaintWear",0f);
        paint.SetColor("_PaintColor",pigment); paint.SetFloat("_DepthBias",-1f);
        paint.renderQueue=2001; paint.enableInstancing=true;
        RemoveUnusedTextures(paint);
        EditorUtility.SetDirty(paint);
    }

    static void RemoveUnusedTextures(Material material)
    {
        // Shader changes retain obsolete serialized texture references. Release
        // the old concrete, macro and second aggregate maps rather than loading
        // unused 4K textures alongside the three coherent scan maps at runtime.
        var serialized=new SerializedObject(material);
        var textures=serialized.FindProperty("m_SavedProperties.m_TexEnvs");
        for(int i=textures.arraySize-1;i>=0;i--)
            if(!material.HasProperty(textures.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue))
                textures.DeleteArrayElementAtIndex(i);
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    static Texture2D ExistingMap(string path, bool normal, bool srgb)
    {
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (texture == null || importer == null) throw new InvalidOperationException("Existing PBR source missing: " + path);
        TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        var platform=importer.GetPlatformTextureSettings("Standalone");
        var format=normal?TextureImporterFormat.BC5:TextureImporterFormat.BC7;
        if (importer.textureType != type || importer.sRGBTexture != srgb || importer.wrapMode != TextureWrapMode.Repeat ||
            !importer.mipmapEnabled || importer.streamingMipmaps || importer.anisoLevel != 16 || importer.maxTextureSize != 4096 ||
            importer.filterMode != FilterMode.Trilinear || importer.mipMapBias != -.25f || !platform.overridden || platform.format != format || platform.maxTextureSize != 4096)
        {
            importer.textureType = type;
            importer.sRGBTexture = srgb;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 16;
            importer.maxTextureSize=4096; importer.streamingMipmaps=false;
            importer.filterMode=FilterMode.Trilinear; importer.mipMapBias=-.25f;
            importer.textureCompression=TextureImporterCompression.CompressedHQ;
            platform.overridden=true; platform.maxTextureSize=4096;
            platform.format=format; platform.compressionQuality=100;
            importer.SetPlatformTextureSettings(platform);
            importer.SaveAndReimport();
        }
        return texture;
    }

    public static void ValidateMaterial()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(AssetPath);
        if (material == null || material != NeonRoadSurface.Shared || material.shader == null || material.shader.name != NeonRoadSurface.ShaderName)
            throw new InvalidOperationException("Public-road material reference is not canonical");
        foreach (var message in ShaderUtil.GetShaderMessages(material.shader))
            if (message.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                throw new InvalidOperationException("Shared asphalt shader: " + message.message);
        foreach (var pair in new[] { new[] { "_BaseMap", "asphalt_pit_lane_diff_4k.jpg" }, new[] { "_BumpMap", "AsphaltPitLaneBalancedNormal.png" }, new[] { "_MetallicGlossMap", "road_UnityMask.png" } })
            if (AssetDatabase.GetAssetPath(material.GetTexture(pair[0])) != SourceFolder + pair[1])
                throw new InvalidOperationException("Duplicate or changed PBR source: " + pair[0]);
        Color tint = material.GetColor("_BaseColor");
        // Colour is authored once on the existing shared asset. A central tint
        // adjustment must propagate everywhere without introducing variants.
        if (!float.IsFinite(tint.r) || !float.IsFinite(tint.g) || !float.IsFinite(tint.b) ||
            Math.Abs(material.GetFloat("_MetresPerTile") - NeonRoadSurface.MetresPerTile) > .00001f ||
            Math.Abs(material.GetFloat("_BumpScale")-1.15f)>.00001f || Math.Abs(material.GetFloat("_Smoothness")-.8f)>.00001f)
            throw new InvalidOperationException("Invalid shared Autobahn tint or changed PBR/world-scale parameters");
    }

    public static void RefreshIdenticalTerrainManifest()
    {
        const string path = "Assets/Resources/NeonRingTerrain/Manifest.json";
        if (!File.Exists(path)) return;
        string raw = File.ReadAllText(path);
        var manifest = JsonUtility.FromJson<NeonRingTerrainCache.Manifest>(raw);
        string current = NeonRingTerrainCache.ComputeSourceHash();
        if (manifest.sourceHash == current) return;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        Type baker = typeof(NeonRingTerrainBake);
        MethodInfo generate = baker.GetMethod("Generate", flags), hash = baker.GetMethod("MeshHash", flags);
        if (generate == null || hash == null || manifest.meshHashes == null || manifest.meshHashes.Length != 3)
            throw new InvalidOperationException("Terrain identity check unavailable; refusing cache update");
        for (int z = 0; z < 3; z++)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/NeonRingTerrain/Chunk9_" + z + ".asset");
            Mesh fresh = null;
            try
            {
                fresh = (Mesh)generate.Invoke(null, new object[] { z });
                string a = (string)hash.Invoke(null, new object[] { existing });
                string b = (string)hash.Invoke(null, new object[] { fresh });
                if (a != manifest.meshHashes[z] || a != b) throw new InvalidOperationException("Terrain geometry differs at " + z + "; no mesh was replaced");
            }
            finally { if (fresh != null) UnityEngine.Object.DestroyImmediate(fresh); }
        }
        File.WriteAllText(path, raw.Replace(manifest.sourceHash, current));
        AssetDatabase.ImportAsset(path);
        baker.GetMethod("ValidateCore", flags).Invoke(null, null);
        Directory.CreateDirectory(ReportFolder);
        File.WriteAllText(ReportFolder + "/Terrain-Erhaltung.txt", "PASS: three complete terrain mesh identities unchanged; only source manifest updated.\n");
    }

    public static void PrepareAndValidate()
    {
        try
        {
            Prepare();
            NeonRoadSurfaceValidation.Run();
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogError("COMMON ASPHALT VALIDATION FAIL " + error); EditorApplication.Exit(1); }
    }
    public static void BuildWindows()
    {
        try
        {
            ValidateMaterial();
            if (Physics.simulationMode != SimulationMode.FixedUpdate) throw new InvalidOperationException("Production vehicle requires FixedUpdate physics");
            Directory.CreateDirectory(ReportFolder);
            Directory.CreateDirectory("Builds/OpenWorldWindows");
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { NeonOpenWorldEditor.ScenePath },
                locationPathName = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            string sourceCommit="unspecified"; string[] arguments=Environment.GetCommandLineArgs();
            for(int i=0;i+1<arguments.Length;i++)if(arguments[i]=="-neon-asphalt-source-commit")sourceCommit=arguments[i+1];
            string assembly=Path.Combine(Path.GetDirectoryName(report.summary.outputPath),"NeonDistrictOpenWorld_Data/Managed/Assembly-CSharp.dll");
            string assemblyHash=null;
            if(File.Exists(assembly))using(var hash=System.Security.Cryptography.SHA256.Create())using(var stream=File.OpenRead(assembly))assemblyHash=BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
            var proof = new BuildProof { result=report.summary.result.ToString(), output=report.summary.outputPath, sourceCommit=sourceCommit, assemblySha256=assemblyHash,
                unity=Application.unityVersion, bytes=report.summary.totalSize, errors=report.summary.totalErrors,
                warnings=report.summary.totalWarnings, seconds=report.summary.totalTime.TotalSeconds };
            File.WriteAllText(ReportFolder + "/Windows-Build.json", JsonUtility.ToJson(proof, true));
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Windows build failed");
            Debug.Log("COMMON ASPHALT WINDOWS BUILD PASS " + JsonUtility.ToJson(proof));
            EditorApplication.Exit(0);
        }
        catch(Exception error) { Debug.LogError("COMMON ASPHALT WINDOWS BUILD FAIL " + error); EditorApplication.Exit(1); }
    }
    public static void PrepareAndBuildWindows()
    {
        try { Prepare(); NeonRoadSurfaceValidation.BindingsOnly(); }
        catch(Exception error) { Debug.LogError("COMMON ASPHALT PREPARATION FAIL " + error); EditorApplication.Exit(1); return; }
        BuildWindows();
    }
    public static void PrepareAndCheckMaterials()
    {
        try { Prepare(); NeonRoadSurfaceValidation.BindingsOnly(); EditorApplication.Exit(0); }
        catch(Exception error) { Debug.LogError("COMMON ASPHALT MATERIAL CHECK FAIL " + error); EditorApplication.Exit(1); }
    }
    [Serializable] sealed class BuildProof { public string result,output,unity,sourceCommit,assemblySha256; public ulong bytes; public int errors,warnings; public double seconds; }
}
#endif
