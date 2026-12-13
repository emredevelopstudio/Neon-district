#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonDistrictExpansionBuild
{
    public const string Output = "Projektmaterial/Weltausbau-20261109";
    public static void Audit()
    {
        try { NeonWorldExpansionValidation.Validate(); Inventory(); EditorApplication.Exit(0); }
        catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    public static void Build()
    {
        try
        {
            NeonWorldExpansionValidation.Validate();
            Inventory(); NeonWindowsGraphicsPolicy.Configure();
            // Reuse the established targeted import repair and terrain baker;
            // never weaken their validation or rewrite a scene to bypass it.
            try{NeonGltfColorSpaceGuard.Validate();}
            catch(UnityEditor.Build.BuildFailedException)
            {
                typeof(NeonGraphicsPerformanceBuild).GetMethod("RepairStaleModelImports",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
            }
            const string manifestPath="Assets/Resources/NeonRingTerrain/Manifest.json";
            if(File.Exists(manifestPath))
            {
                var manifest=JsonUtility.FromJson<NeonRingTerrainCache.Manifest>(File.ReadAllText(manifestPath));
                if(manifest.sourceHash!=NeonRingTerrainCache.ComputeSourceHash())NeonRingTerrainBake.BakeMenu();
            }
            const string path="Builds/WeltausbauTest/NeonDistrictOpenWorld.exe";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName=path,
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.CompressWithLz4
            });
            Directory.CreateDirectory(Output);
            File.WriteAllText(Output+"/Build.txt",$"Result={report.summary.result}\nErrors={report.summary.totalErrors}\nBytes={report.summary.totalSize}\nPath={Path.GetFullPath(path)}\n");
            if(report.summary.result!=BuildResult.Succeeded||report.summary.totalErrors!=0)throw new InvalidOperationException("District expansion Windows build failed");
            EditorApplication.Exit(0);
        }
        catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    public static void ValidateAndBuild()
    {
        try { NeonDistrictExpansionCollisionAudit.Validate(); Build(); }
        catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    static void Inventory()
    {
        Directory.CreateDirectory(Output);
        var meshes=new StringBuilder("path;vertices;triangles;submeshes;boundsMetres\n");
        var textures=new StringBuilder("path;width;height;format;mipmaps\n");
        var materials=new StringBuilder("path;shader;instancing\n");
        string[] roots={"Assets/Resources/NeonStreetAssets","Assets/Resources/NeonNature","Assets/Resources/NeonForest","Assets/Resources/NeonCity50","Assets/Resources/NeonRegional","Assets/Resources/NeonNaturePilot","Assets/Resources/NeonDistrictExpansion"};
        foreach(var guid in AssetDatabase.FindAssets("t:Mesh",roots))
        {
            string path=AssetDatabase.GUIDToAssetPath(guid);
            foreach(var obj in AssetDatabase.LoadAllAssetsAtPath(path))if(obj is Mesh mesh)
            {
                ulong triangles=0;for(int s=0;s<mesh.subMeshCount;s++)triangles+=mesh.GetIndexCount(s)/3;
                meshes.AppendLine(FormattableString.Invariant($"{path}/{mesh.name};{mesh.vertexCount};{triangles};{mesh.subMeshCount};{mesh.bounds.size}"));
            }
        }
        foreach(var guid in AssetDatabase.FindAssets("t:Texture2D",roots))
        {
            string path=AssetDatabase.GUIDToAssetPath(guid);var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if(tex!=null)textures.AppendLine($"{path};{tex.width};{tex.height};{tex.format};{tex.mipmapCount}");
        }
        foreach(var guid in AssetDatabase.FindAssets("t:Material",roots))
        {
            string path=AssetDatabase.GUIDToAssetPath(guid);var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(mat!=null)materials.AppendLine($"{path};{mat.shader?.name};{mat.enableInstancing}");
        }
        File.WriteAllText(Output+"/Asset-Meshes.csv",meshes.ToString());
        File.WriteAllText(Output+"/Asset-Textures.csv",textures.ToString());
        File.WriteAllText(Output+"/Asset-Materials.csv",materials.ToString());
    }
}
#endif
