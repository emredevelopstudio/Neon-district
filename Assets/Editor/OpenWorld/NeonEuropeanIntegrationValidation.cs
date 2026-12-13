#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class NeonEuropeanIntegrationValidation
{
    private const string Folder="Projektmaterial/StrassenIntegration-20261103";
    private static void Require(bool value,string message){if(!value)throw new InvalidOperationException("Road integration: "+message);}
    public static void RunExistingMapChecks()
    {
        bool pass=true;
        foreach(string name in new[]{"NeonGpsRouteValidation","NeonMapRoutingCheck"})
        {
            Type type=Type.GetType(name+", Assembly-CSharp-Editor");if(type==null)continue;
            try{type.GetMethod("Run").Invoke(null,null);Debug.Log("EXISTING MAP CHECK PASS: "+name);}
            catch(Exception e){pass=false;Debug.LogError("EXISTING MAP CHECK FAIL: "+name+" "+e);}
        }
        Require(pass,"existing map regression failed");
    }
    public static void Run()
    {
        Directory.CreateDirectory(Folder);
        RefreshUnchangedRingTerrain();
        CheckGpsApi();
        RunExistingMapChecks();
        NeonEuropeanTrafficValidation.Run();
        File.WriteAllText(Folder+"/Integration-Pruefung.txt","PASS: shared directed lanes, retained 3D GPS API and destination levels, Ring sources, complete traffic regression.\n");
        Debug.Log("EUROPEAN SHARED INTEGRATION PASS");
    }
    private static void CheckGpsApi()
    {
        var levels=new NeonGpsRoute(new[]{
            new NeonGpsRoute.RoadInput("u:a","u:b",new[]{new Vector3(-100,6,0),new Vector3(100,6,0)},false),
            new NeonGpsRoute.RoadInput("g:a","g:b",new[]{new Vector3(0,0,-100),new Vector3(0,0,100)},false)});
        Require(!levels.Calculate(new Vector3(-50,6.8f,0),Vector2.zero)&&levels.DestinationAmbiguous,"overlapping destination must retain level selection");
        Require(levels.Calculate(new Vector3(-50,6.8f,0),Vector2.zero,NeonGpsRoute.TargetLevel.Upper),"upper destination lost");
        Require(!levels.Calculate(new Vector3(-50,6.8f,0),Vector2.zero,NeonGpsRoute.TargetLevel.Ground),"bridge joined to lower road");
        var slope=new NeonGpsRoute(new[]{new NeonGpsRoute.RoadInput("a","b",new[]{Vector3.zero,new Vector3(100,100,0),new Vector3(100,100,100)},false)});
        Require(slope.Calculate(new Vector3(0,.8f,0),new Vector2(100,100))&&Mathf.Abs(slope.ManeuverDistance-Mathf.Sqrt(20000))<.1f,"3D manoeuvre distance regressed");
        Type ring=Type.GetType("NeonRingCircuit, Assembly-CSharp");
        if(ring!=null)
        {
            var access=(System.Collections.Generic.IReadOnlyList<Vector3>)ring.GetProperty("AccessLine").GetValue(null);
            var target=(Vector3)ring.GetMethod("PitPoint").Invoke(null,new object[]{120f});
            var gps=new NeonGpsRoute();
            Require(gps.Calculate(access[0]+new Vector3(0,.8f,30),new Vector2(target.x,target.z),NeonGpsRoute.TargetLevel.Upper),"existing Neon Ring access disconnected");
            Require(typeof(NeonOpenWorldRoads).GetMethod("GetNavigationGroundLines")!=null,"existing source-surface navigation API removed");
        }
        Debug.Log("EUROPEAN GPS COMPATIBILITY PASS: 3D roads, ambiguity, explicit levels, 3D turn distances and existing Ring access");
    }
    [Serializable] private sealed class Manifest { public int version;public string sourceHash;public string[] meshHashes; }
    private static void RefreshUnchangedRingTerrain()
    {
        Type cache=Type.GetType("NeonRingTerrainCache, Assembly-CSharp"),bake=Type.GetType("NeonRingTerrainBake, Assembly-CSharp-Editor");
        if(cache==null||bake==null)return;
        const string path="Assets/Resources/NeonRingTerrain/Manifest.json";
        string raw=File.ReadAllText(path);var data=JsonUtility.FromJson<Manifest>(raw);
        string current=(string)cache.GetMethod("ComputeSourceHash").Invoke(null,null);
        if(data.sourceHash!=current)
        {
            string expected=File.ReadAllText(Folder+"/Terrain-Quellhash-vorher.txt").Trim();
            Require(data.sourceHash==expected,"terrain cache was already changed or stale before this integration");
            var generate=bake.GetMethod("Generate",BindingFlags.Static|BindingFlags.NonPublic);
            var hash=bake.GetMethod("MeshHash",BindingFlags.Static|BindingFlags.NonPublic);
            Require(data.meshHashes!=null&&data.meshHashes.Length==3,"terrain manifest shape");
            for(int z=0;z<3;z++)
            {
                var old=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/NeonRingTerrain/Chunk9_"+z+".asset");
                var generated=(Mesh)generate.Invoke(null,new object[]{z});
                try
                {
                    Require(old!=null&&(string)hash.Invoke(null,new object[]{old})==data.meshHashes[z],"edited existing terrain mesh "+z);
                    Require((string)hash.Invoke(null,new object[]{generated})==data.meshHashes[z],"road integration changed terrain geometry "+z);
                }
                finally{UnityEngine.Object.DestroyImmediate(generated);}
            }
            File.WriteAllText(path,raw.Replace(data.sourceHash,current));
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            File.WriteAllText(Folder+"/Terrain-Erhaltung.txt","PASS: all three terrain meshes identical in vertices/triangles/normals/tangents/UV/colors/bounds; mesh assets untouched; only source hash refreshed.\n");
        }
        bake.GetMethod("ValidateCore",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
    }
}
#endif
