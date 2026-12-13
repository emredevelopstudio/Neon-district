using System;
using UnityEngine;
#if UNITY_EDITOR
using System.IO;
using System.Security.Cryptography;
using System.Text;
#endif

/// <summary>Owned terrain cache for the three Ring cells; every consumer receives its own disposable mesh.</summary>
public static class NeonRingTerrainCache
{
    public const int FormatVersion = 1;
    public const string ResourceDirectory = "NeonRingTerrain/";
    [Serializable] public sealed class Manifest
    {
        public int version;
        public string sourceHash;
        public string[] meshHashes;
    }
    private static Manifest manifest;
    private static bool checkedManifest;
    public static int CloneCount { get; private set; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() { manifest=null;checkedManifest=false;CloneCount=0; }
    public static bool TryClone(float x0,float z0,out Mesh mesh)
    {
        mesh=null;
        if(!Application.isPlaying || x0!=4000f || z0< -5000f || z0> -3000f)return false;
        int z=Mathf.RoundToInt((z0+5000f)/1000f);
        if(Mathf.Abs(z0-(-5000f+z*1000f))>.001f)return false;
        if(!checkedManifest)
        {
            checkedManifest=true;
            TextAsset data=Resources.Load<TextAsset>(ResourceDirectory+"Manifest");
            if(data!=null)
            {
                try{manifest=JsonUtility.FromJson<Manifest>(data.text);}catch(Exception e){Debug.LogWarning("Neon Ring terrain cache unavailable: "+e.Message);}
                if(manifest!=null && manifest.version!=FormatVersion){Debug.LogWarning("Neon Ring terrain cache version differs; using procedural ground.");manifest=null;}
#if UNITY_EDITOR
                if(manifest!=null && manifest.sourceHash!=ComputeSourceHash())
                {Debug.LogError("Neon Ring terrain cache is stale. Run NeonRingTerrainBake.Bake before using it.");manifest=null;}
#endif
            }
        }
        if(manifest==null)return false;
        Mesh source=Resources.Load<Mesh>(ResourceDirectory+"Chunk9_"+z);
        if(source==null)return false;
        mesh=UnityEngine.Object.Instantiate(source);mesh.name="Open World Ground";CloneCount++;
        Debug.Log("NEON RING TERRAIN CACHE clone=9,"+z+" vertices="+mesh.vertexCount);
        return true;
    }
#if UNITY_EDITOR
    public static readonly string[] SourcePaths={
        "Assets/Scripts/OpenWorld/OpenWorldLandscape.cs",
        "Assets/Scripts/NeonRing/NeonRingSite.cs",
        "Assets/Scripts/NeonRing/NeonRingCircuit.cs",
        "Assets/Scripts/NeonRing/NeonRingGroundVisual.cs",
        "Assets/Resources/NeonRing/GroundBlend.shader",
        "Assets/Scripts/OpenWorld/NeonOpenWorldRoads.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5A2RegionalRoads.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5AIntegration.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5ARoadNetwork.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5A3Highway.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5A3ResidentialRoads.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5A3MountainRoad.cs"
    };
    public static string ComputeSourceHash()
    {
        var text=new StringBuilder("Neon Ring terrain cache format "+FormatVersion+"\n");
        foreach(string path in SourcePaths)text.Append(path).Append('\n').Append(File.ReadAllText(path).Replace("\r\n","\n")).Append('\n');
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-","").ToLowerInvariant();
    }
#endif
}
