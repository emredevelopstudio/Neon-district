#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Focused directed GPS return and the actual Ring exit-turn collider corridor.</summary>
public static class NeonRingGpsReturnValidation
{
    private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    public static void Run()
    {
        GameObject root=null;Material fallback=null;int status=0;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            root=new GameObject("Ring GPS return validation");
            Material asphalt=AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/asphalt_02.mat");
            Material grass=AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat");
            Require(asphalt!=null&&grass!=null,"Expected terrain or asphalt material missing");
            var track=new GameObject("Ring");track.transform.SetParent(root.transform);
            var ring=track.AddComponent<NeonRingCircuit>();ring.Build(asphalt);
            var environment=track.AddComponent<NeonRingEnvironment>();environment.Build(ring);
            for(int z=0;z<=3;z++)for(int x=8;x<=9;x++)
            {
                var tile=new GameObject("existing world "+x+","+z);tile.transform.SetParent(root.transform);
                OpenWorldLandscape.Generate(tile.transform,x,z,grass);
                NeonOpenWorldRoads.BuildChunk(tile.transform,x,z,asphalt,asphalt);
            }
            Physics.SyncTransforms();
            var network=NeonEuropeanRoadNetwork.Shared;
            var turn=network.Lanes.Single(l=>l.Road.SourceId=="neon-ring:exit-turn"&&l.Forward);
            Require(turn.Road.OneWay&&turn.Road.Kind==NeonEuropeanRoadNetwork.RoadKind.Pit,"Return loop must be directed and pit-only");
            var inbound=network.Movements.FirstOrDefault(m=>m.From.Road.SourceId=="neon-ring:pit:south"&&m.From.Forward&&m.To.Id==turn.Id);
            var outbound=network.Movements.FirstOrDefault(m=>m.From.Id==turn.Id&&m.To.Road.SourceId=="neon-ring:access"&&!m.To.Forward);
            Require(inbound!=null&&outbound!=null,"Directed pit-to-turn-to-exit movements missing");
            var corridor=new List<Vector3>();Append(corridor,inbound.Points);Append(corridor,turn.Points);Append(corridor,outbound.Points);
            ProbeCorridor(corridor);
            var gps=new NeonGpsRoute();Vector3 start=NeonRingCircuit.Point(525f)+Vector3.up*.8f;
            Require(gps.Calculate(start,new Vector2(0f,100f)),"Directed Ring-to-city route unavailable");
            var path=(List<Vector3>)typeof(NeonGpsRoute).GetField("path3D",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(gps);
            Require(path.Count>2&&Mathf.Abs(path[0].y-(start.y-.8f))<1f,"Route start snapped off elevated circuit");
            Vector3 middle=turn.Points[turn.Points.Count/2];
            float nearest=float.PositiveInfinity;foreach(Vector3 p in path)nearest=Mathf.Min(nearest,Vector3.Distance(p,middle));
            Require(nearest<.1f,"Returned route did not use the physical pit turn: "+nearest);
            Require(gps.Calculate(new Vector3(0f,.8f,100f),new Vector2(NeonRingCircuit.Entrance.x,NeonRingCircuit.Entrance.z)),"City-to-Ring entry route regressed");
            // The centreline is equidistant from opposing one-way lanes.
            // Place the car on the physically westbound ground lane instead of
            // asking an orientation-free projection to choose its direction.
            Vector3 groundStart=new Vector3(4450f,.8f,-3996.5f);
            bool groundReturn=gps.Calculate(groundStart,new Vector2(0f,100f));
            if(!groundReturn) DiagnoseGroundReturn(network,groundStart);
            Require(groundReturn,"Ground road-to-city route unavailable");
            path=(List<Vector3>)typeof(NeonGpsRoute).GetField("path3D",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(gps);
            Require(path.Count>2&&Mathf.Abs(path[0].y)<3f,"Ground-road origin snapped to elevated Ring");
            foreach(Vector3 p in path)Require(Vector3.Distance(p,middle)>2f,"Ground-road route jumped through the Ring pit turn");
            Require(!gps.Calculate(new Vector3(0f,100f,100f),new Vector2(0f,100f)),"Unsupported elevated origin snapped to ground");
            Debug.Log("NEON RING GPS RETURN PASS: directed physical pit turn, supported F82-sized corridor, city entry/exit and separate bridge levels");
        }
        catch(Exception e){status=1;Debug.LogError("NEON RING GPS RETURN FAIL "+e);}
        finally{if(root!=null)UnityEngine.Object.DestroyImmediate(root);if(fallback!=null)UnityEngine.Object.DestroyImmediate(fallback);}
        EditorApplication.Exit(status);
    }
    private static void DiagnoseGroundReturn(NeonEuropeanRoadNetwork.Network network,Vector3 origin)
    {
        var roads=new List<NeonGpsRoute.RoadInput>();
        foreach(var lane in network.Lanes)
            if(lane.Road.SourceId!="neon-ring:exit-turn")roads.Add(new NeonGpsRoute.RoadInput(lane.Id+":in",lane.Id+":out",lane.Points,lane.Road.SourceId));
        foreach(var movement in network.Movements)
            if(movement.From.Road.SourceId!="neon-ring:exit-turn"&&movement.To.Road.SourceId!="neon-ring:exit-turn")
                roads.Add(new NeonGpsRoute.RoadInput(movement.From.Id+":out",movement.To.Id+":in",movement.Points,null,movement.Direction==NeonEuropeanRoadNetwork.Turn.Straight?0f:2f));
        var before=new NeonGpsRoute(roads);var current=new NeonGpsRoute();
        foreach(Vector2 target in new[]{new Vector2(0,100),new Vector2(100,155),new Vector2(250,100),new Vector2(0,200),new Vector2(-100,100)})
        {
            bool oldPath=before.Calculate(origin,target),newPath=current.Calculate(origin,target);
            Debug.Log($"RING GROUND DIAG target={target} withoutReturnTurn={oldPath} withReturnTurn={newPath} ambiguous={current.DestinationAmbiguous}");
        }
        var method=typeof(NeonGpsRoute).GetMethod("Project",BindingFlags.NonPublic|BindingFlags.Instance);
        object[] args={origin,true,NeonGpsRoute.TargetLevel.Automatic,null};bool found=(bool)method.Invoke(current,args);
        if(found)
        {
            object snap=args[3];Type type=snap.GetType();int index=(int)type.GetField("Segment").GetValue(snap);
            var segments=(System.Collections.IList)typeof(NeonGpsRoute).GetField("segments",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(current);
            object segment=segments[index];string lane=(string)segment.GetType().GetField("LaneId").GetValue(segment);
            Vector3 point=(Vector3)type.GetField("Point").GetValue(snap);
            Debug.Log($"RING GROUND DIAG originProjected={point} lane={lane}");
        }
        else Debug.Log("RING GROUND DIAG originProjection=false");
    }
    private static void Append(List<Vector3> result,IReadOnlyList<Vector3> points)
    {
        foreach(Vector3 p in points)if(result.Count==0||Vector3.Distance(result[result.Count-1],p)>.001f)result.Add(p);
    }
    private static void ProbeCorridor(List<Vector3> route)
    {
        Require(route.Count>5,"Turn geometry missing");int boxes=0,rays=0;float worstRadius=float.PositiveInfinity;
        for(int i=1;i+1<route.Count;i++)
        {
            Vector3 a=route[i-1],p=route[i],b=route[i+1];
            Vector3 direction=Vector3.ProjectOnPlane(b-a,Vector3.up);
            if(direction.sqrMagnitude<.0001f)continue;
            Quaternion rotation=Quaternion.LookRotation(direction,Vector3.up);
            foreach(var hit in Physics.OverlapBox(p+Vector3.up*1f,new Vector3(1.05f,.8f,2.5f),rotation,~0,QueryTriggerInteraction.Ignore))
                throw new InvalidOperationException("Return turn obstruction at "+i+" position="+p+" collider="+hit.name);
            boxes++;
            foreach(float x in new[]{-.8f,.8f})foreach(float z in new[]{-1.4f,1.4f})
            {
                Vector3 wheel=p+rotation*new Vector3(x,0,z);bool support=false;
                foreach(var hit in Physics.RaycastAll(wheel+Vector3.up*.6f,Vector3.down,1.2f,~0,QueryTriggerInteraction.Ignore))
                    if(hit.collider.GetComponentInParent<NeonRingCircuit>()!=null&&Mathf.Abs(hit.point.y-wheel.y)<.12f)support=true;
                Require(support,"Return turn wheel lacks Ring asphalt at "+i+" wheel="+wheel);rays++;
            }
            float ab=Vector3.Distance(a,p),bc=Vector3.Distance(p,b),ca=Vector3.Distance(b,a);
            float area2=Vector3.Cross(p-a,b-a).magnitude;
            if(area2>.0001f&&ab>.1f&&bc>.1f)worstRadius=Mathf.Min(worstRadius,ab*bc*ca/(2f*area2));
        }
        Debug.Log($"NEON RING GPS RETURN CORRIDOR boxes={boxes} wheelRays={rays} smallestSampleRadius={worstRadius:F2}m");
        Require(boxes>40&&rays==boxes*4,"Return turn probes incomplete");
        Require(worstRadius>=5f,"Return turn too tight for low-speed car: "+worstRadius);
    }
}
#endif
