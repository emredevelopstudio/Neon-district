#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Explicit bake only: no scene, existing baked world, or Windows player is modified.</summary>
[InitializeOnLoad]
public sealed class NeonRingTerrainBake : IPreprocessBuildWithReport
{
    private const string DirectoryPath="Assets/Resources/NeonRingTerrain";
    private const string ManifestPath=DirectoryPath+"/Manifest.json";
    public int callbackOrder => -800;
    static NeonRingTerrainBake(){EditorApplication.playModeStateChanged+=BeforePlay;}
    private static void BeforePlay(PlayModeStateChange state)
    {
        // Fresh native-map terrain never calls the legacy kilometre cache.
        // Its own source/geometry acceptance governs that different producer.
        if(state!=PlayModeStateChange.ExitingEditMode || NeonMapRebuildMode.Enabled || !File.Exists(ManifestPath))return;
        try{CheckSource();}
        catch(Exception e){EditorApplication.isPlaying=false;Debug.LogError(e.Message);}
    }
    public void OnPreprocessBuild(BuildReport report)
    {
        if(NeonMapRebuildMode.Enabled)return; // Fresh mode never consumes this legacy cache.
        if(!File.Exists(ManifestPath))return; // Missing optional cache keeps the procedural fallback functional.
        try{CheckSource();}catch(Exception e){throw new BuildFailedException(e.Message);}
    }
    private static NeonRingTerrainCache.Manifest ReadManifest()
    {return File.Exists(ManifestPath)?JsonUtility.FromJson<NeonRingTerrainCache.Manifest>(File.ReadAllText(ManifestPath)):null;}
    private static void CheckSource()
    {
        var data=ReadManifest();
        if(data==null || data.version!=NeonRingTerrainCache.FormatVersion || data.sourceHash!=NeonRingTerrainCache.ComputeSourceHash())
            throw new InvalidOperationException("Neon Ring terrain cache is stale. Run NeonRingTerrainBake.Bake; existing world and player builds will not be overwritten.");
        if(data.meshHashes==null || data.meshHashes.Length!=3)
            throw new InvalidOperationException("Neon Ring terrain cache manifest does not list all three owned meshes.");
        for(int z=0;z<3;z++)
        {
            string path=DirectoryPath+"/Chunk9_"+z+".asset";
            Mesh mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(mesh==null || data.meshHashes[z]!=MeshHash(mesh))
                throw new InvalidOperationException("Neon Ring terrain cache is missing or was edited: "+path+". Restore the validated asset or review the edit before rebaking.");
        }
    }
    [MenuItem("Neon District/Neon Ring/Bake owned terrain cache")]
    public static void BakeMenu(){BakeCore();}
    public static void Bake()
    {
        try{BakeCore();EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogError("NEON RING TERRAIN BAKE FAIL "+e);EditorApplication.Exit(1);}
    }
    public static void Validate()
    {
        try{ValidateCore();EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogError("NEON RING TERRAIN CACHE FAIL "+e);EditorApplication.Exit(1);}
    }
    private static Mesh Generate(int z)
    {
        if(Application.isPlaying)throw new InvalidOperationException("Bake and topology comparison require Edit Mode");
        var method=typeof(OpenWorldLandscape).GetMethod("MakeTerrain",BindingFlags.Static|BindingFlags.NonPublic);
        if(method==null)throw new MissingMethodException("OpenWorldLandscape.MakeTerrain");
        return (Mesh)method.Invoke(null,new object[]{4000f,-5000f+1000f*z});
    }
    private static void BakeCore()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play Mode before baking");
        var previous=ReadManifest();
        if(!AssetDatabase.IsValidFolder(DirectoryPath))AssetDatabase.CreateFolder("Assets/Resources","NeonRingTerrain");
        // Preflight all existing meshes before changing any of them. A later
        // edited chunk must not leave an earlier chunk partially rebaked.
        for (int z=0; z<3; z++)
        {
            string path=DirectoryPath+"/Chunk9_"+z+".asset";
            Mesh old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (File.Exists(path) && (old==null || previous==null || previous.meshHashes==null || previous.meshHashes.Length!=3 || previous.meshHashes[z]!=MeshHash(old)))
                throw new InvalidOperationException("Refusing to overwrite an unregistered or edited mesh: "+path);
        }
        var data=new NeonRingTerrainCache.Manifest{version=NeonRingTerrainCache.FormatVersion,sourceHash=NeonRingTerrainCache.ComputeSourceHash(),meshHashes=new string[3]};
        for(int z=0;z<3;z++)
        {
            string path=DirectoryPath+"/Chunk9_"+z+".asset";
            Mesh old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(File.Exists(path) && (old==null || previous==null || previous.meshHashes==null || previous.meshHashes.Length!=3 || previous.meshHashes[z]!=MeshHash(old)))
                throw new InvalidOperationException("Refusing to overwrite an unregistered or edited mesh: "+path);
            Mesh generated=Generate(z);
            try
            {
                data.meshHashes[z]=MeshHash(generated);
                if(old!=null)Debug.Log("NEON RING TERRAIN COLLISION chunk=9,"+z+" identicalToPrevious="+(CollisionHash(old)==CollisionHash(generated))+" hash="+CollisionHash(generated));
                if(old==null){AssetDatabase.CreateAsset(generated,path);old=generated;generated=null;}
                else{EditorUtility.CopySerialized(generated,old);EditorUtility.SetDirty(old);}
                AssetDatabase.SaveAssetIfDirty(old);
            }
            finally{if(generated!=null)UnityEngine.Object.DestroyImmediate(generated);}
        }
        File.WriteAllText(ManifestPath,JsonUtility.ToJson(data,true)+"\n");
        AssetDatabase.ImportAsset(ManifestPath,ImportAssetOptions.ForceSynchronousImport);
        ValidateCore();
    }
    private static void ValidateCore()
    {
        CheckSource();var data=ReadManifest();long bytes=0;
        for(int z=0;z<3;z++)
        {
            string path=DirectoryPath+"/Chunk9_"+z+".asset";
            Mesh source=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(source==null)throw new InvalidOperationException("Missing baked terrain "+path);
            Mesh procedural=Generate(z),clone=null;
            try
            {
                ValidateSmoothNormals(source);
                string expected=MeshHash(procedural);
                if(data.meshHashes==null||data.meshHashes.Length!=3||data.meshHashes[z]!=expected||MeshHash(source)!=expected)
                    throw new InvalidOperationException("Baked mesh differs from procedural collider/render topology at9,"+z);
                clone=UnityEngine.Object.Instantiate(source);
                if(MeshHash(clone)!=expected)throw new InvalidOperationException("Runtime mesh clone differs at9,"+z);
                Debug.Log("NEON RING TERRAIN CACHE PASS chunk=9,"+z+" vertices="+source.vertexCount+" triangles="+source.triangles.Length/3+" hash="+expected);
                bytes+=new FileInfo(path).Length;
            }
            finally{UnityEngine.Object.DestroyImmediate(procedural);if(clone!=null)UnityEngine.Object.DestroyImmediate(clone);}
        }
        Debug.Log("NEON RING TERRAIN BAKE PASS assets=3 bytes="+bytes+" source="+data.sourceHash+" exact vertices/triangles/normals/tangents/UV/colors/bounds and clone validated");
    }
    private static void ValidateSmoothNormals(Mesh mesh)
    {
        var shared=new Dictionary<Vector3,Vector3>();Vector3[] positions=mesh.vertices,normals=mesh.normals;
        if(normals.Length!=positions.Length)throw new InvalidOperationException("Terrain normals are incomplete");
        for(int i=0;i<positions.Length;i++)
        {
            Vector3 normal=normals[i];
            if(float.IsNaN(normal.sqrMagnitude) || Mathf.Abs(normal.sqrMagnitude-1f)>.0001f)
                throw new InvalidOperationException("Terrain normal is not finite and normalized");
            if(shared.TryGetValue(positions[i],out Vector3 other) && !normal.Equals(other))
                throw new InvalidOperationException("Duplicate terrain cell-edge vertices have different normals at "+positions[i]);
            shared[positions[i]]=normal;
        }
    }
    private static string CollisionHash(Mesh mesh)
    {
        using(var memory=new MemoryStream())using(var writer=new BinaryWriter(memory))
        {
            writer.Write(mesh.vertexCount);writer.Write(mesh.subMeshCount);
            foreach(Vector3 p in mesh.vertices){writer.Write(p.x);writer.Write(p.y);writer.Write(p.z);}
            foreach(int index in mesh.triangles)writer.Write(index);
            writer.Flush();using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(memory.ToArray())).Replace("-","").ToLowerInvariant();
        }
    }
    private static string MeshHash(Mesh mesh)
    {
        using(var memory=new MemoryStream())
        using(var writer=new BinaryWriter(memory))
        {
            writer.Write(mesh.vertexCount);writer.Write((int)mesh.indexFormat);writer.Write(mesh.subMeshCount);
            foreach(Vector3 p in mesh.vertices){writer.Write(p.x);writer.Write(p.y);writer.Write(p.z);}
            foreach(Vector3 n in mesh.normals){writer.Write(n.x);writer.Write(n.y);writer.Write(n.z);}
            foreach(Vector4 t in mesh.tangents){writer.Write(t.x);writer.Write(t.y);writer.Write(t.z);writer.Write(t.w);}
            foreach(Vector2 uv in mesh.uv){writer.Write(uv.x);writer.Write(uv.y);}
            Color[] colors=mesh.colors;writer.Write(colors.Length);
            foreach(Color color in colors){writer.Write(color.r);writer.Write(color.g);writer.Write(color.b);writer.Write(color.a);}
            foreach(int index in mesh.triangles)writer.Write(index);
            Bounds b=mesh.bounds;writer.Write(b.center.x);writer.Write(b.center.y);writer.Write(b.center.z);writer.Write(b.size.x);writer.Write(b.size.y);writer.Write(b.size.z);
            writer.Flush();using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(memory.ToArray())).Replace("-","").ToLowerInvariant();
        }
    }
}
#endif
