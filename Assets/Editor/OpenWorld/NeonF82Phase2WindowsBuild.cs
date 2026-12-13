#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonF82Phase2WindowsBuild
{
    [Serializable] sealed class Lod { public int lod, meshes; public long triangles; public string path, sha256; }
    [Serializable] sealed class Manifest { public Lod[] lods; }
    public const string Output = "Builds/F82Phase2Windows/NeonDistrictOpenWorld.exe";
    public static void RepairImportedTextureCaches()
    {
        string log="";
        var attempted=new System.Collections.Generic.HashSet<string>();
        try
        {
            for(int attempt=0;attempt<100;attempt++)
            {
                try {NeonGltfColorSpaceGuard.Validate();File.WriteAllText("Projektmaterial/F82-Phase2-20261111/WindowsBuild/import-cache-repair.txt",log+"All model texture caches validated. No source texture/model edited.\n");EditorApplication.Exit(0);return;}
                catch(Exception error)
                {
                    var match=Regex.Match(error.Message,@"Cached glTF (?:data texture is still sRGB|color texture is still linear): (.*?) / ");
                    if(!match.Success || !File.Exists(match.Groups[1].Value))throw;
                    string path=match.Groups[1].Value;
                    if(!attempted.Add(path))throw new InvalidOperationException("Reimport cannot fix external texture metadata: "+path,error);
                    log+="Reimport declared model color-space roles: "+path+"\n";
                    AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
                }
            }
            throw new InvalidOperationException("Repeated imported texture cache failures");
        }
        catch(Exception error){File.WriteAllText("Projektmaterial/F82-Phase2-20261111/WindowsBuild/import-cache-repair.txt",log+error);Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static void RefreshUnchangedTerrainMetadata()
    {
        const string path="Assets/Resources/NeonRingTerrain/Manifest.json";
        string evidence="Projektmaterial/F82-Phase2-20261111/WindowsBuild/terrain-cache-check.txt";
        try
        {
            string original=File.ReadAllText(path);
            var manifest=JsonUtility.FromJson<NeonRingTerrainCache.Manifest>(original);
            var generate=typeof(NeonRingTerrainBake).GetMethod("Generate",BindingFlags.Static|BindingFlags.NonPublic);
            var hash=typeof(NeonRingTerrainBake).GetMethod("MeshHash",BindingFlags.Static|BindingFlags.NonPublic);
            string result="Read-only procedural/cache comparison after concurrent world-source import\n";
            for(int z=0;z<3;z++)
            {
                var cached=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/NeonRingTerrain/Chunk9_"+z+".asset");
                var generated=(Mesh)generate.Invoke(null,new object[]{z});
                try
                {
                    string old=(string)hash.Invoke(null,new object[]{cached});
                    string current=(string)hash.Invoke(null,new object[]{generated});
                    result+="chunk9_"+z+" cached="+old+" generated="+current+"\n";
                    if(old!=manifest.meshHashes[z] || old!=current) {File.WriteAllText(evidence,result+"DIFFERENT: no world/cache file changed\n");throw new InvalidOperationException("Current procedural terrain differs; world changes are outside F82 scope");}
                }
                finally{UnityEngine.Object.DestroyImmediate(generated);}
            }
            string before=manifest.sourceHash;manifest.sourceHash=NeonRingTerrainCache.ComputeSourceHash();
            File.WriteAllText("Projektmaterial/F82-Phase2-20261111/WindowsBuild/TerrainManifest-before.json",original);
            File.WriteAllText(path,JsonUtility.ToJson(manifest,true)+"\n");
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            File.WriteAllText(evidence,result+"ALL THREE MESHES EXACT: only sourceHash metadata refreshed\nbefore="+before+"\nafter="+manifest.sourceHash+"\n");
            Debug.Log("F82 BUILD CACHE METADATA PASS: no geometry/material/collider changed");EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void CheckShader()
    {
        var shader = Resources.Load<Shader>("F82GraphicsPhase2/F82Phase2Paint");
        var method = typeof(ShaderUtil).GetMethod("GetSRPBatcherCompatibilityCode", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        string text = "shader=" + shader?.name + "\nerrors=" + ShaderUtil.ShaderHasError(shader) + "\n";
        if (method != null && method.GetParameters().Length == 2)
        {
            int code = (int)method.Invoke(null, new object[] { shader, 0 }); text += "SRPCompatibilityCode=" + code + "\n";
            var reason = typeof(ShaderUtil).GetMethod("GetSRPBatcherCompatibilityIssueReason", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (code != 0 && reason != null) text += "SRPReason=" + reason.Invoke(null,new object[] { shader,0,code }) + "\n";
        }
        foreach (var message in ShaderUtil.GetShaderMessages(shader)) text += message.severity + ": " + message.message + "\n";
        File.WriteAllText("Projektmaterial/F82-Phase2-20261111/shader-compatibility.txt",text);
        Debug.Log("F82 PHASE2 SHADER CHECK " + text); EditorApplication.Exit(0);
    }
    public static void Run()
    {
        string evidence = Path.GetFullPath("Projektmaterial/F82-Phase2-20261111/WindowsBuild"); Directory.CreateDirectory(evidence);
        try
        {
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText("Projektmaterial/F82-Phase2-20261111/phase2-manifest.json"));
            if (manifest?.lods?.Length != 3) throw new InvalidOperationException("Three validated LODs required");
            foreach (var entry in manifest.lods)
            {
                using (var sha = SHA256.Create())
                {
                    string hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(entry.path))).Replace("-", "").ToLowerInvariant();
                    if (hash != entry.sha256) throw new InvalidOperationException("Phase2 mesh changed: " + entry.path);
                }
                var prefab = Resources.Load<GameObject>("F82GraphicsPhase2/f82_lod" + entry.lod);
                if (prefab == null || prefab.GetComponentsInChildren<MeshFilter>(true).Length != entry.meshes) throw new InvalidOperationException("Incomplete GLB import");
            }
            var shader = Resources.Load<Shader>("F82GraphicsPhase2/F82Phase2Paint");
            if (shader == null || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Phase2 paint shader has errors");
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { NeonOpenWorldEditor.ScenePath }, locationPathName = Path.GetFullPath(Output), target = BuildTarget.StandaloneWindows64, options = BuildOptions.CompressWithLz4 });
            File.WriteAllText(Path.Combine(evidence,"build-result.txt"), $"Result={result.summary.result}\nUnity={Application.unityVersion}\nGUID={result.summary.guid}\nOutput={Path.GetFullPath(Output)}\nErrors={result.summary.totalErrors}\nWarnings={result.summary.totalWarnings}\nSeconds={result.summary.totalTime.TotalSeconds}\nBytes={result.summary.totalSize}\n");
            if (result.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Windows Phase2 build failed");
            Debug.Log("F82 PHASE2 WINDOWS BUILD PASS " + Output); EditorApplication.Exit(0);
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(evidence,"build-failed.txt"),error.ToString()); Debug.LogException(error); EditorApplication.Exit(1); }
    }
}
#endif
