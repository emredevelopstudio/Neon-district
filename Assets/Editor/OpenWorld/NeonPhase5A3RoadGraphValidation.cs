#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Batch-only 3D graph, legacy compatibility, and physical port checks.</summary>
public static class NeonPhase5A3RoadGraphValidation
{
    private static readonly List<string> errors=new List<string>();private static int ports,roadChecks,levelChecks;
    private static void Check(bool value,string message){if(!value&&errors.Count<80)errors.Add(message);}
    private static Material Mat(string path){var m=AssetDatabase.LoadAssetAtPath<Material>(path);if(m==null)throw new InvalidOperationException("Missing material "+path);return m;}
    public static void Run()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode required");
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Refusing to discard dirty scenes");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);errors.Clear();ports=roadChecks=levelChecks=0;
        var graph=NeonPhase5A3RoadGraph.Build();var second=NeonPhase5A3RoadGraph.Build();var legacy=NeonPhase5A2WorldRoadGraph.Build();
        Check(graph.Legacy.Nodes.Count==legacy.Nodes.Count&&graph.Legacy.Roads.Count==legacy.Roads.Count&&graph.Legacy.Lanes.Count==legacy.Lanes.Count,"Legacy count changed");
        for(int i=0;i<legacy.Roads.Count;i++)Check(graph.Legacy.Roads[i].Id==legacy.Roads[i].Id,"Legacy road ID changed");
        for(int i=0;i<legacy.Nodes.Count;i++)Check(graph.Legacy.Nodes[i].Id==legacy.Nodes[i].Id,"Legacy node ID changed");
        Check(graph.Nodes.Count==second.Nodes.Count&&graph.Roads.Count==second.Roads.Count&&graph.Lanes.Count==second.Lanes.Count,"Unstable graph sizes");
        for(int i=0;i<graph.Nodes.Count;i++)Check(graph.Nodes[i].Id==second.Nodes[i].Id&&graph.Nodes[i].Position==second.Nodes[i].Position,"Unstable node ID or position");
        Check(graph.Roads.Count==18&&graph.Lanes.Count==28&&graph.Attachments.Count==14&&graph.Crossings.Count==4,"Unexpected coverage");
        Check(!graph.HasValidatedTrafficRules,"Traffic rules must remain unvalidated");
        var ids=new HashSet<string>();var nodes=new Dictionary<string,NeonPhase5A3RoadGraph.Node>();
        foreach(var n in graph.Nodes){Check(ids.Add(n.Id),"Duplicate node "+n.Id);if(!nodes.ContainsKey(n.Id))nodes.Add(n.Id,n);}
        ids.Clear();var roads=new Dictionary<string,NeonPhase5A3RoadGraph.Road>();
        foreach(var r in graph.Roads){Check(ids.Add(r.Id),"Duplicate road "+r.Id);roads[r.Id]=r;Check(r.Centerline.Count>=2&&r.Width>0,"Invalid road "+r.Id);}
        ids.Clear();foreach(var lane in graph.Lanes)
        {
            Check(ids.Add(lane.Id)&&roads.ContainsKey(lane.RoadId)&&nodes.ContainsKey(lane.StartNodeId)&&nodes.ContainsKey(lane.EndNodeId),"Bad lane "+lane.Id);
            Check(lane.Centerline.Count>=2&&lane.Width>0,"Invalid lane samples "+lane.Id);
            if(lane.Id.StartsWith("p5a3:motorway:east:lane:",StringComparison.Ordinal))Check(lane.Centerline[0].x<lane.Centerline[lane.Centerline.Count-1].x,"East lane direction");
            if(lane.Id.StartsWith("p5a3:motorway:west:lane:",StringComparison.Ordinal))Check(lane.Centerline[0].x>lane.Centerline[lane.Centerline.Count-1].x,"West lane direction");
        }
        foreach(var c in graph.Candidates)Check(!c.IsValidatedTrafficRule,"Candidate incorrectly approved "+c.Id);
        foreach(var n in graph.Nodes)if(n.ClosedEnd)Check(!graph.CanReachIncludingUnvalidatedTurns(n.Id,n.Id),"Closed motorway endpoint reachable "+n.Id);
        foreach(var cross in graph.Crossings)
        {
            levelChecks++;Check(!cross.HasDirectConnection&&nodes[cross.UpperReferenceNodeId].Layer==NeonPhase5A3RoadGraph.Layer.Bridge&&nodes[cross.LowerReferenceNodeId].Layer==NeonPhase5A3RoadGraph.Layer.Ground,"Wrong bridge layer "+cross.Id);
            Check(Mathf.Abs(cross.Upper.x-cross.Lower.x)<.001f&&Mathf.Abs(cross.Upper.z-cross.Lower.z)<.001f&&cross.Upper.y-cross.Lower.y>5.9f,"Bridge altitude mismatch "+cross.Id);
            Check(!graph.CanReachIncludingUnvalidatedTurns(cross.UpperReferenceNodeId,cross.LowerReferenceNodeId),"False direct bridge/underpass connection "+cross.Id);
        }
        var mountain=roads[NeonPhase5A3MountainRoad.Id];float peak=float.MinValue;
        foreach(var p in mountain.Centerline)peak=Mathf.Max(peak,p.y);
        Check(peak>89f&&Mathf.Abs(mountain.Centerline[0].y-NeonOpenWorldRoads.RoadHeight)<.001f&&Mathf.Abs(mountain.Centerline[mountain.Centerline.Count-1].y-NeonOpenWorldRoads.RoadHeight)<.001f,"Mountain 3D heights lost");
        foreach(var anchor in graph.Attachments)
        {
            Check(roads.ContainsKey(anchor.NewRoadId)&&nodes.ContainsKey(anchor.NewNodeId)&&nodes.ContainsKey(anchor.LegacyAnchorNodeId),"Broken anchor "+anchor.Id);
            Check(anchor.LegacyFraction>=0f&&anchor.LegacyFraction<=1f&&!anchor.IsValidatedTrafficRule,"Invalid anchor fraction/status "+anchor.Id);
            Check(Mathf.Abs(Vector3.Distance(anchor.PortPosition,anchor.LegacyAxisPosition)-7f)<.05f,"Anchor is not at legacy road edge "+anchor.Id);
        }
        var start=Attachment(graph,"p5a3:attach:ramp:west:east:entry");var finish=Attachment(graph,"p5a3:attach:ramp:east:east:exit");
        var mWest=Attachment(graph,"p5a3:attach:mountain:w");var mEast=Attachment(graph,"p5a3:attach:mountain:e");
        Check(start!=null&&finish!=null&&graph.CanReachIncludingUnvalidatedTurns(start.LegacyAnchorNodeId,finish.LegacyAnchorNodeId),"Missing structural motorway path");
        Check(mWest!=null&&mEast!=null&&graph.CanReachIncludingUnvalidatedTurns(mWest.LegacyAnchorNodeId,mEast.LegacyAnchorNodeId),"Missing structural mountain path");
        foreach(string suffix in new[]{"e","s","n"}){var r=Attachment(graph,"p5a3:attach:res:"+suffix);Check(r!=null&&graph.CanReachIncludingUnvalidatedTurns("p5a3:res:w",r.NewNodeId),"Missing structural residential path "+suffix);}

        var asphalt=Mat("Assets/NeonDistrictPrototype/MaterialsV4/asphalt_02.mat");var paint=Mat("Assets/NeonDistrictPrototype/Materials/EnvRoadWhite.mat");var concrete=Mat("Assets/NeonDistrictPrototype/MaterialsV4/concrete_wall_001.mat");
        var root=new GameObject("TEMP 3D graph physical ports");
        try
        {
            var chunks=new HashSet<Vector2Int>();
            foreach(var a in graph.Attachments)
            {
                AddChunks(chunks,a.PortPosition);AddChunks(chunks,a.LegacyAxisPosition);
            }
            foreach(var cell in chunks)
            {
                var holder=new GameObject($"Chunk {cell.x:D2}-{cell.y:D2}");holder.transform.SetParent(root.transform,false);
                NeonOpenWorldRoads.BuildChunk(holder.transform,cell.x,cell.y,asphalt,paint);
                NeonPhase5A3ResidentialRoads.BuildChunk(holder.transform,cell.x,cell.y,asphalt,concrete,paint);
            }
            Physics.SyncTransforms();
            foreach(var a in graph.Attachments)
            {
                Vector3 v=a.PortPosition-a.LegacyAxisPosition;v.y=0f;Vector3 newPoint=a.PortPosition+v.normalized*.2f;
                Vector3 oldPoint=(a.PortPosition+a.LegacyAxisPosition)*.5f;ports++;
                Check(Hit(oldPoint,"Roads ",NeonOpenWorldRoads.RoadHeight),"Legacy axis collider missing "+a.Id);
                string prefix=a.NewRoadId==NeonPhase5A3MountainRoad.Id?"Mountain roadway":a.NewRoadId.StartsWith("p5a3:res:",StringComparison.Ordinal)?"Phase 5A road surface":"Motorway carriageways and ramps";
                Check(Hit(newPoint,prefix,a.PortPosition.y),"New road collider missing "+a.Id+" / "+newPoint);
            }
            foreach(var r in graph.Roads)
            {
                if(!r.Id.StartsWith("p5a3:motorway:ramp:",StringComparison.Ordinal))continue;
                Vector3 p=r.Centerline[r.Centerline.Count/2];roadChecks++;Check(Hit(p,"Motorway carriageways and ramps",p.y),"Ramp samples diverged from collider "+r.Id);
            }
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
        Debug.Log($"PHASE5A3 3D GRAPH {(errors.Count==0?"PASS":"FAIL")}: legacyRoads={graph.Legacy.Roads.Count}; roads={graph.Roads.Count}; lanes={graph.Lanes.Count}; nodes={graph.Nodes.Count}; anchors={graph.Attachments.Count}; bridges={graph.Crossings.Count}; portChecks={ports}; rampChecks={roadChecks}; levelChecks={levelChecks}; errors={errors.Count}; structural reachability includes unvalidated turns, no vehicle drive");
        foreach(string e in errors)Debug.LogError("PHASE5A3 3D GRAPH: "+e);
        if(errors.Count>0)throw new InvalidOperationException("3D graph validation failed");
    }
    private static NeonPhase5A3RoadGraph.AxisAttachment Attachment(NeonPhase5A3RoadGraph.Graph g,string id){foreach(var a in g.Attachments)if(a.Id==id)return a;return null;}
    private static void AddChunks(HashSet<Vector2Int> set,Vector3 p)
    {
        // Test both sides of ownership boundaries.
        int x=Mathf.Clamp(Mathf.FloorToInt((p.x+5000f)/1000f),0,9),z=Mathf.Clamp(Mathf.FloorToInt((p.z+5000f)/1000f),0,9);
        for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)if(x+dx>=0&&x+dx<10&&z+dz>=0&&z+dz<10)set.Add(new Vector2Int(x+dx,z+dz));
    }
    private static bool Hit(Vector3 p,string colliderPrefix,float y)
    {
        foreach(var hit in Physics.RaycastAll(new Vector3(p.x,200f,p.z),Vector3.down,400f))
            if(hit.collider!=null&&hit.collider.name.StartsWith(colliderPrefix,StringComparison.Ordinal)&&Mathf.Abs(hit.point.y-y)<.07f)return true;
        return false;
    }
}
#endif
