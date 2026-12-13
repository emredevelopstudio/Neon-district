#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonRoadGroundingValidation
{
    const string Folder="Projektmaterial/Strassen-Bodenanschluss";
    public static void Run()
    {
        try{Check();EditorApplication.Exit(0);}catch(Exception e){Debug.LogError(e);EditorApplication.Exit(1);}
    }
    public static void Check()
    {
        Directory.CreateDirectory(Folder);
        var report=new NeonRoadGroundingQa.Report();
        Material road=NeonRoadSurface.Shared,paint=Resources.Load<Material>("NeonCity50/RoadPaint");
        var timer=System.Diagnostics.Stopwatch.StartNew();
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)
        {
            var root=new GameObject("Road ground validation");
            try
            {
                NeonOpenWorldRoads.BuildChunk(root.transform,x,z,road,paint);
                NeonPhase5A3ResidentialRoads.BuildChunk(root.transform,x,z,road,road,paint);
                if(x==NeonPhase5AIntegration.ChunkX&&z==NeonPhase5AIntegration.ChunkZ)
                    NeonPhase5ARoadMeshes.Build(NeonPhase5AIntegration.PilotNetwork,root.transform,road,road,paint,true);
                var original=new Dictionary<Mesh,string>();
                foreach(var source in root.GetComponentsInChildren<MeshFilter>())original[source.sharedMesh]=EditorJsonUtility.ToJson(source.sharedMesh);
                int created=NeonRoadGrounding.Build(root.transform);
                if(created==0||NeonRoadGrounding.Build(root.transform)!=0)throw new InvalidOperationException("Missing or duplicate road beds: "+x+","+z);
                foreach(var source in original)if(source.Value!=EditorJsonUtility.ToJson(source.Key))throw new InvalidOperationException("Original driving/bridge mesh changed");
                NeonRoadGroundingQa.Check(root.transform,report);report.chunks++;
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
        if(report.chunks!=100||report.roadBeds<107||report.horizontalHits<1000)throw new InvalidOperationException("Incomplete world coverage");
        report.passed=true;report.reason="All 100 chunks; geometric edge closure, terrain triangles and refined Ring cells; original meshes/colliders retained; repeat build idempotent. Seconds="+timer.Elapsed.TotalSeconds;
        File.WriteAllText(Folder+"/Editor-QA.json",JsonUtility.ToJson(report,true));
        Debug.Log("ROAD GROUNDING WORLD PASS "+JsonUtility.ToJson(report));
    }
    public static void BuildWindows()
    {
        try
        {
            Check();
            const string output="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},locationPathName=output,target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Folder+"/Windows-Build.txt",$"Result={report.summary.result}\nOutput={Path.GetFullPath(output)}\nErrors={report.summary.totalErrors}\nWarnings={report.summary.totalWarnings}\nSeconds={report.summary.totalTime.TotalSeconds:F2}\n");
            if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Windows build failed");
            Debug.Log("ROAD GROUNDING WINDOWS BUILD PASS");EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogError(e);EditorApplication.Exit(1);}
    }
}
#endif
