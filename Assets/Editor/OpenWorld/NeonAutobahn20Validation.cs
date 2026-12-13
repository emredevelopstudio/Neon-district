#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
public static class NeonAutobahn20Validation
{
    static readonly List<string> errors=new List<string>();static int samples;
    static void Check(bool test,string error){if(!test&&errors.Count<40)errors.Add(error);}
    static bool Road(Vector3 p)
    {
        foreach(var h in Physics.RaycastAll(p+Vector3.up*.15f,Vector3.down,.3f))
            if((h.collider.name.StartsWith("Motorway")||h.collider.name.StartsWith("A7 2.0 connected ramp")||h.collider.name.StartsWith("Roads "))&&Mathf.Abs(p.y-h.point.y)<.045f)return true;
        return false;
    }
    public static void Run()
    {
        errors.Clear();samples=0;EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var root=new GameObject("Autobahn 2.0 acceptance");var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));
        try
        {
            for(int x=1;x<=8;x++){var chunk=new GameObject("Chunk "+x);chunk.transform.SetParent(root.transform,false);chunk.transform.position=new Vector3(-5000+x*1000,0,2000);NeonOpenWorldRoads.BuildChunk(chunk.transform,x,7,mat,mat);
                var owner=chunk.GetComponentInChildren<NeonPhase5A3HighwayOwner>();int count=chunk.GetComponentsInChildren<Transform>().Length;
                NeonPhase5A3Highway.BuildChunk(owner.transform.parent,x,7,mat,mat,mat);Check(count==chunk.GetComponentsInChildren<Transform>().Length,"Duplicate motorway chunk "+x);
            }
            Physics.SyncTransforms();
            foreach(float axis in NeonPhase5A3Highway.Junctions)foreach(int side in new[]{-1,1})foreach(bool before in new[]{true,false})
            {
                Vector3 prev=NeonAutobahnConnections.Driving(axis,side,before,0);float maxGrade=0;
                for(int i=1;i<=360;i++)
                {
                    float u=i/360f;var p=NeonAutobahnConnections.Driving(axis,side,before,u);var d=p-prev;maxGrade=Mathf.Max(maxGrade,Mathf.Abs(d.y)/Mathf.Max(.001f,new Vector2(d.x,d.z).magnitude));prev=p;samples++;
                    Check(Road(p),"Missing ramp support "+axis+" "+side+" "+before+" u="+u+" "+p);
                    if(i<345)foreach(var c in Physics.OverlapBox(p+Vector3.up, new Vector3(.5f,.65f,.5f)))Check(c.isTrigger,"Ramp obstacle "+c.name+" "+p);
                    if(p.y>.04f)Check(OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z)<p.y-.02f,"Terrain intersects ramp "+p);
                }
                Check(maxGrade<.06f,"Ramp grade "+maxGrade);
                var port=NeonAutobahnConnections.Port(axis,side,before);var endTangent=(port-NeonAutobahnConnections.Raw(axis,side,before,.999f)).normalized;
                Check(Mathf.Abs(endTangent.x)<.02f&&Mathf.Abs(endTangent.y)<.001f,"Non-tangent legacy port");
            }
            var gps=new NeonAutobahnNavigation();
            foreach(var from in new[]{new Vector3(-7.8f,.03f,2),new Vector3(-8,.1f,-75),new Vector3(1003.5f,.025f,800)})
            {Check(gps.FindRoute(from,NeonPhase5A3Highway.LanePoint(2800,-1,1)),"No city to motorway GPS "+from);Debug.Log("AUTOBAHN20 GPS outbound "+from+" length="+gps.Length);}
            Check(gps.FindRoute(new Vector3(-7.8f,.03f,2),NeonPhase5A3Highway.LanePoint(2800,-1,0))&&gps.Length<7000,"Inner lane must be reachable via a forward lane change");
            var inventory=NeonPhase5A3RoadGraph.Build();Check(inventory.LaneChanges.Count==60,"Both directions/both lanes need change candidates");
            foreach(var change in inventory.LaneChanges)for(int i=1;i<change.Samples.Count;i++)
            {
                var a=change.Samples[i-1];var b=change.Samples[i];Check((b.x-a.x)*(change.FromLaneId.Contains(":east:")?1:-1)>0,"Backwards lane-change edge");Check(Road(b),"Lane change outside pavement");
            }
            int shortTurns=0;foreach(var turn in NeonDowntown11Graph.Build().TurnCandidates)
            {
                var curve=turn.Geometry;if(curve==null||!curve.HasSupportedKinematics||turn.Kind!=NeonDowntown11Graph.Movement.Straight)continue;
                if(shortTurns++>=4)break;
                Check(gps.FindRoute(curve.Point(.5f),NeonPhase5A3Highway.LanePoint(2800,-1,1),curve.Tangent(.5f)),"GPS snap inside city straight connector "+turn.Id);
            }
            Check(gps.FindRoute(NeonPhase5A3Highway.LanePoint(500,1,1),new Vector3(-7.8f,.03f,2)),"No return GPS");
            Check(gps.FindRoute(NeonPhase5A3Highway.LanePoint(500,-1,1),new Vector3(3996.5f,.025f,-4650)),"No racetrack region GPS");
            Check(gps.FindRoute(NeonPhase5A3Highway.LanePoint(-3500,-1,1),NeonPhase5A3Highway.LanePoint(3500,-1,1))&&gps.Length>6900,"East directed through route");
            Check(gps.FindRoute(NeonPhase5A3Highway.LanePoint(3500,1,1),NeonPhase5A3Highway.LanePoint(-3500,1,1))&&gps.Length>6900,"West directed through route");
            Debug.Log("AUTOBAHN20 GEOMETRY "+(errors.Count==0?"PASS":"FAIL")+" ramp samples="+samples+" errors="+errors.Count);
            foreach(string e in errors)Debug.LogError("AUTOBAHN20 "+e);if(errors.Count>0)throw new InvalidOperationException("Autobahn 2.0 geometry rejected");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(mat);}
    }
    public static void BuildWindows()
    {
        NeonAutobahn20Assets.Create();Run();string company=PlayerSettings.companyName,product=PlayerSettings.productName;
        try
        {
            PlayerSettings.companyName="NeonDistrictTests";PlayerSettings.productName="Neon District Autobahn 2 Test";
            Directory.CreateDirectory("Builds/OpenWorldWindows");var r=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
            if(r.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Autobahn 2.0 build "+r.summary.result);
            Debug.Log("AUTOBAHN20 WINDOWS BUILD PASS "+r.summary.outputPath);
        }
        finally{PlayerSettings.companyName=company;PlayerSettings.productName=product;}
    }
}
#endif
