#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Explicit read-only Mono/Unity route probe. Never builds geometry or replaces
// the production shared network; all input points come from the pinned bake.
public static class NeonMapDriveRouteProfile
{
    [Serializable] sealed class Query {public Vector3 start;public bool found;public double milliseconds;public float metres;public int points;public long tieFallbacks;}
    [Serializable] sealed class Result
    {
        public string utc,networkDigest;public Vector3 start,target;public double constructorMilliseconds;
        public int routingNodes,routingChains,mapTrianglePoints,groundTrianglePoints,waterTrianglePoints;public float metres;public Vector3[] points;public int[] pointBits;
        public List<Query> queries=new List<Query>();public bool geometryModified=false,physicalDrive=false;
    }
    public static void Run()
    {
        try
        {
            string[] args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-route-profile-output");
            if(at<0||at+1>=args.Length||!Path.IsPathRooted(args[at+1]))throw new InvalidOperationException("Explicit absolute diagnostic output required");
            var bake=AssetDatabase.LoadAssetAtPath<NeonExactNavigationBake>("Assets/Resources/NeonMap/ExactNavigationBake.asset");
            var network=NeonEuropeanRoadNetwork.RestoreExactBake(bake);string digest=NeonEuropeanRoadNetwork.ExactNetworkDigest(network);
            if(digest!="3ee7d43c5cee2b13a960add7392abb5f4be348b539d824bcb7a10ba3a6dee9a2")throw new InvalidOperationException("Expected the exact measured V4 parent graph");
            var first=Pick(network,new Vector2(0,600));var last=Pick(network,new Vector2(400,-1800));
            var start=NeonEuropeanRoadNetwork.Sample(first.Points,20)+Vector3.up*.8f;var target=NeonEuropeanRoadNetwork.Sample(last.Points,40);
            var inputs=new List<NeonGpsRoute.RoadInput>();
            foreach(var lane in network.Lanes)inputs.Add(new NeonGpsRoute.RoadInput(lane.Id+":in",lane.Id+":out",lane.Points,lane.Road.SourceId));
            foreach(var move in network.Movements)inputs.Add(new NeonGpsRoute.RoadInput(move.From.Id+":out",move.To.Id+":in",move.Points,null,move.Direction==NeonEuropeanRoadNetwork.Turn.Straight?0:2));
            // Calculate (geometric distance) is independent of speed/sign-only
            // metadata, as in the existing exact terminal-GPS fixture.
            var timer=System.Diagnostics.Stopwatch.StartNew();var gps=new NeonGpsRoute(inputs);timer.Stop();
            var result=new Result{utc=DateTime.UtcNow.ToString("o"),networkDigest=digest,start=start,target=target,constructorMilliseconds=timer.Elapsed.TotalMilliseconds,routingNodes=gps.RoutingNodeCount,routingChains=gps.RoutingChainCount};
            Query Measure(Vector3 position)
            {
                long before=gps.ExactTieFallbacks;timer.Restart();bool found=gps.Calculate(position,new Vector2(target.x,target.z),NeonGpsRoute.TargetLevel.Ground);timer.Stop();
                var q=new Query{start=position,found=found,milliseconds=timer.Elapsed.TotalMilliseconds,metres=gps.Distance,points=gps.WorldPoints.Count,tieFallbacks=gps.ExactTieFallbacks-before};result.queries.Add(q);return q;
            }
            if(!Measure(start).found)throw new InvalidOperationException("Original Windows GPS fixture route is unavailable");
            result.metres=gps.Distance;result.points=new Vector3[gps.WorldPoints.Count];result.pointBits=new int[result.points.Length*3];
            for(int i=0;i<result.points.Length;i++){var p=gps.WorldPoints[i];result.points[i]=p;result.pointBits[i*3]=BitConverter.SingleToInt32Bits(p.x);result.pointBits[i*3+1]=BitConverter.SingleToInt32Bits(p.y);result.pointBits[i*3+2]=BitConverter.SingleToInt32Bits(p.z);}
            for(int i=0;i<4;i++)Measure(start);
            var stopped=new Vector3(2.7060022f,.7693064f,641.8645f);for(int i=0;i<5;i++)Measure(stopped);
            float station=0;int next=10;
            for(int i=1;i<result.points.Length&&next<=1000;i++)
            {
                float length=Vector3.Distance(result.points[i-1],result.points[i]);
                while(station+length>=next&&next<=1000){Measure(Vector3.Lerp(result.points[i-1],result.points[i],(next-station)/Mathf.Max(.00001f,length))+Vector3.up*.8f);next+=50;}station+=length;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(args[at+1]));
            bool force=NeonExactRoadWorld.AuditForce;
            try
            {
                NeonExactRoadWorld.AuditForce=true;
                var triangles=new List<Vector2>();
                foreach(var surface in NeonMapRoadReferences.VisibleCorridors)foreach(var face in NeonExactRoadWorld.ClipLegacyMapFace(surface.PolygonXZ))for(int i=1;i+1<face.Length;i++){triangles.Add(face[0]);triangles.Add(face[i]);triangles.Add(face[i+1]);}
                NeonExactRoadWorld.AppendMapTriangles(triangles);NeonExactPrivateAccess.AppendMapTriangles(triangles);
                result.mapTrianglePoints=triangles.Count;
                using(var writer=new BinaryWriter(File.Create(args[at+1]+".maptriangles.bin"))){writer.Write(triangles.Count);foreach(var p in triangles){writer.Write(p.x);writer.Write(p.y);}}
                var plan=NeonMasterPlan.Load();foreach(var fill in plan.Ground)result.groundTrianglePoints+=fill.triangles.Length;foreach(var fill in plan.Waters)result.waterTrianglePoints+=fill.triangles.Length;
            }
            finally{NeonExactRoadWorld.AuditForce=force;}
            File.WriteAllText(args[at+1],JsonUtility.ToJson(result,true));
            Debug.Log("EXACT CITY GPS MONO PROFILE EXPORTED points="+result.points.Length+" metres="+result.metres+" queries="+result.queries.Count);
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    static NeonEuropeanRoadNetwork.Lane Pick(NeonEuropeanRoadNetwork.Network network,Vector2 target)
    {
        NeonEuropeanRoadNetwork.Lane best=null;float score=float.PositiveInfinity;
        foreach(var lane in network.Lanes)
        {
            if(!lane.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)||lane.Road.Kind!=NeonEuropeanRoadNetwork.RoadKind.Street||NeonEuropeanRoadNetwork.Length(lane.Points)<120)continue;
            var p=NeonEuropeanRoadNetwork.Sample(lane.Points,NeonEuropeanRoadNetwork.Length(lane.Points)*.5f);float d=(new Vector2(p.x,p.z)-target).sqrMagnitude;if(d<score){score=d;best=lane;}
        }
        if(best==null)throw new InvalidOperationException("Original QA lane missing");return best;
    }
}
#endif
