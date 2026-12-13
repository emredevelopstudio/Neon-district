#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonAutobahnValidation
{
    static int probes,clearance,roofs,ramps,seams;static readonly List<string> errors=new List<string>();
    static void Check(bool value,string text){if(!value&&errors.Count<60)errors.Add(text);}
    static bool Road(Vector3 p)
    {
        foreach(var hit in Physics.RaycastAll(p+Vector3.up*.25f,Vector3.down,.5f))
            if((hit.collider.name.StartsWith("Motorway",StringComparison.Ordinal)||hit.collider.name.StartsWith("Roads ",StringComparison.Ordinal))&&Mathf.Abs(hit.point.y-p.y)<.04f)return true;
        return false;
    }
    public static void Run()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch only");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var root=new GameObject("A7 validation");var shader=Shader.Find("Universal Render Pipeline/Lit");var mat=new Material(shader);
        probes=clearance=roofs=ramps=seams=0;errors.Clear();
        try
        {
            for(int x=1;x<=8;x++)
            {
                var chunk=new GameObject("Chunk "+x);chunk.transform.SetParent(root.transform,false);
                chunk.transform.position=new Vector3(-5000+x*1000,0,2000);
                NeonOpenWorldRoads.BuildChunk(chunk.transform,x,7,mat,mat);
                int count=chunk.GetComponentsInChildren<Transform>(true).Length;
                var roads=chunk.transform.Find("Roads "+x+",7");
                // BuildChunk's parent is the road root; rebuilding the motorway there is idempotent.
                foreach(var owner in chunk.GetComponentsInChildren<NeonPhase5A3HighwayOwner>())
                {
                    int before=owner.transform.parent.childCount;
                    NeonPhase5A3Highway.BuildChunk(owner.transform.parent,x,7,mat,mat,mat);
                    Check(owner.transform.parent.childCount==before,"Duplicate highway chunk "+x);
                }
            }
            Physics.SyncTransforms();
            for(float x=-3992f;x<=3992f;x+=5f)
            foreach(int side in new[]{-1,1})foreach(float offset in new[]{2.1f,3.625f,7.375f,10.8f})
            {
                Vector3 p=new Vector3(x,NeonPhase5A3Highway.HighwayY(x),NeonPhase5A3Highway.CenterZ(x)+side*offset);
                probes++;Check(Road(p),"Missing lane/shoulder at "+p);
                if(offset==3.625f||offset==7.375f)
                {
                    clearance++;
                    foreach(var c in Physics.OverlapBox(p+Vector3.up*1.1f,new Vector3(.4f,.6f,.7f)))
                        Check(c.isTrigger,"Obstacle in lane "+p+" "+c.name);
                }
                Check(OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z)<p.y-.05f,"Terrain intersects pavement "+p);
            }
            foreach(int x in new[]{-3000,-2000,-1000,0,1000,2000,3000})
            foreach(float dx in new[]{-.02f,.02f})foreach(int side in new[]{-1,1})foreach(int lane in new[]{0,1})
            {seams++;Check(Road(NeonPhase5A3Highway.LanePoint(x+dx,side,lane)),"Chunk seam "+x);}
            foreach(var t in NeonAutobahnScenery.Tunnels)
            for(float x=t.Start+.2f;x<t.End;x+=10f)foreach(int side in new[]{-1,1})foreach(int lane in new[]{0,1})
            {
                var p=NeonPhase5A3Highway.LanePoint(x,side,lane);roofs++;
                bool hitRoof=false;foreach(var h in Physics.RaycastAll(p+Vector3.up,Vector3.up,8f))if(h.collider.name.StartsWith("A7 tunnel concrete"))hitRoof=true;
                Check(hitRoof,"Open tunnel roof "+p);
            }
            foreach(float axis in NeonPhase5A3Highway.Junctions)foreach(int side in new[]{-1,1})foreach(bool before in new[]{true,false})
            for(int i=1;i<80;i++)
            {var p=NeonPhase5A3RoadGraph.RampPoint(axis,side,before,i/80f);ramps++;Check(Road(p),"Ramp collider missing "+p);}
            Check(root.GetComponentsInChildren<LODGroup>().Length>0,"Tunnel terrain LOD missing");
            foreach(var f in root.GetComponentsInChildren<MeshFilter>())
            {
                if(!f.name.StartsWith("A7 tunnel concrete"))continue;
                foreach(var n in f.sharedMesh.normals)Check(n.sqrMagnitude>.5f,"Invalid tunnel lighting normal");
            }
            var inventory=NeonPhase5A3RoadGraph.Build();
            foreach(var road in inventory.Roads)
            {
                if(road.Id!="p5a3:motorway:east"&&road.Id!="p5a3:motorway:west")continue;
                var p=road.Centerline[20];
                Check(Mathf.Abs(road.Width-10.75f)<.001f&&Mathf.Abs(Mathf.Abs(p.z-NeonPhase5A3Highway.CenterZ(p.x))-(1f+NeonPhase5A3Highway.Edge)*.5f)<.001f,"Pavement inventory center/width mismatch");
            }
            foreach(int side in new[]{-1,1})
            {
                string id=side<0?"p5a3:motorway:east":"p5a3:motorway:west";
                float z=NeonPhase5A3Highway.CenterZ(-1500f)+side*(1f+NeonPhase5A3Highway.Edge)*.5f;
                Check(NeonRoadTerrainModel.TryGetRoadProfile(-1500f,z,10f,NeonRoadTerrainModel.RoadProfileLayer.MotorwayDeck,id,out var profile)&&Mathf.Abs(profile.Width-10.75f)<.001f&&profile.HorizontalDistance<.01f,"Terrain profile metadata alignment");
            }
            var gps=new NeonAutobahnNavigation();
            Check(gps.FindRoute(NeonPhase5A3Highway.LanePoint(-3500,-1,1),NeonPhase5A3Highway.LanePoint(3500,-1,1))&&gps.Length>6900,"East GPS unavailable");
            Check(gps.FindRoute(NeonPhase5A3Highway.LanePoint(3500,1,1),NeonPhase5A3Highway.LanePoint(-3500,1,1))&&gps.Length>6900,"West GPS unavailable");
            Check(gps.FindRoute(NeonPhase5A3Highway.LanePoint(-500,-1,1),new Vector3(1000,.025f,2000)),"Highway exit GPS unavailable");
            Debug.Log($"AUTOBAHN GEOMETRY {(errors.Count==0?"PASS":"FAIL")}: lanes/shoulders={probes}; clearances={clearance}; roofs={roofs}; ramps={ramps}; seams={seams}; extent=7986m; tunnelLengths=800,280; GPS east/west/exit; errors={errors.Count}; no vehicle drive");
            foreach(var e in errors)Debug.LogError("AUTOBAHN: "+e);
            if(errors.Count>0)throw new InvalidOperationException("Autobahn geometry failed");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(mat);}
    }
    public static void BuildWindows()
    {
        Run();
        string company=PlayerSettings.companyName,product=PlayerSettings.productName;
        try
        {
            // Separate player preference namespace, same existing build target.
            PlayerSettings.companyName="NeonDistrictTests";PlayerSettings.productName="Neon District Autobahn Test";
            Directory.CreateDirectory("Builds/OpenWorldWindows");
            var r=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
            if(r.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Autobahn Windows build "+r.summary.result);
            Debug.Log("AUTOBAHN WINDOWS BUILD PASS: "+r.summary.outputPath+"; isolated test player identity; regular player preferences unchanged");
        }
        finally{PlayerSettings.companyName=company;PlayerSettings.productName=product;}
    }
}
#endif
