#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Diagnostic only. Run Export(network) on the same already-built production
// network as ExportGraph, avoiding another expensive 165s network construction.
// No scene, graph, lane or source road is modified; no virtual turns are added.
public static class NeonExactTerminalGpsAudit
{
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Navigation";
    [Serializable] sealed class RouteResult
    {
        public bool calculateSucceeded;public float metres;
        public string maneuver;public Vector3 firstPoint,lastPoint;
    }
    [Serializable] sealed class Terminal
    {
        public string node,sourceId,roadId,incomingLane,outgoingLane;
        public Vector3 sourceEndpoint,inboundEnd,outboundStart;
        public float sourceWidth,authoredEndpointGapXZ;
        public RouteResult homeToInboundEnd,inboundEndToHome,outboundStartToHome;
        public bool actualCarSweepPerformed=false;
    }
    [Serializable] sealed class Report
    {
        public string utc,mapSha256;
        public string scope="Actual NeonGpsRoute.Calculate over the exact production lane/movement polylines, IDs, groups and snap penalties. No invented reverse movement, alternative-start snap or geometry acceptance. Vehicle input lift 0.8m follows the production GPS projection contract; an actual F82 support/sweep test remains separate.";
        public string sourceSemantics="TryAlternativeArrival exists; there is no alternate start-lane projection or reverse maneuver. Wenden is only FindManeuver's annotation on an already calculated path.";
        public bool actualCalculateInvoked=true,virtualEdgesAdded=false,physicalSweepPassed=false;
        public float vehicleInputLift=.8f;
        public List<Terminal> terminals=new List<Terminal>();
    }
    public static void Export(NeonEuropeanRoadNetwork.Network network)
    {
        if(!NeonExactPoiLayout.Enabled)throw new InvalidOperationException("Actual exact POI/network gate required");
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),mapSha256=NeonExactRoadLayout.Shared.SourceMapSha256};
        var arms=new Dictionary<string,HashSet<NeonEuropeanRoadNetwork.Road>>();
        foreach(var road in network.Roads)
        {
            foreach(string node in new[]{road.Start,road.End})
            {if(!arms.TryGetValue(node,out var list))arms.Add(node,list=new HashSet<NeonEuropeanRoadNetwork.Road>());list.Add(road);}
        }
        var inputs=new List<NeonGpsRoute.RoadInput>();
        foreach(var lane in network.Lanes)inputs.Add(new NeonGpsRoute.RoadInput(lane.Id+":in",lane.Id+":out",lane.Points,lane.Road.SourceId));
        foreach(var move in network.Movements)inputs.Add(new NeonGpsRoute.RoadInput(move.From.Id+":out",move.To.Id+":in",move.Points,null,move.Direction==NeonEuropeanRoadNetwork.Turn.Straight?0f:2f));
        // Calculate(), unlike CalculateFastest(), uses geometric edge length;
        // the speed/sign-only fields do not change these reachability calls.
        var gps=new NeonGpsRoute(inputs);Vector3 home=NeonExactPoiLayout.HomeAccessPoints[0]+Vector3.up*report.vehicleInputLift;
        var visited=new HashSet<string>();
        foreach(var road in network.Roads)
        {
            if(!road.SourceId.StartsWith("map:",StringComparison.Ordinal)||road.Kind!=NeonEuropeanRoadNetwork.RoadKind.Street||road.OneWay)continue;
            foreach(string node in new[]{road.Start,road.End})
            {
                if(arms[node].Count!=1||!visited.Add(node))continue;
                Vector3 end=node==road.Start?road.Points[0]:road.Points[road.Points.Count-1];
                NeonEuropeanRoadNetwork.Lane inbound=null,outbound=null;
                foreach(var lane in network.Lanes)if(lane.Road==road)
                {if(lane.End==node)inbound=lane;if(lane.Start==node)outbound=lane;}
                if(inbound==null||outbound==null)throw new InvalidOperationException("Two-way source terminal lacks an actual incoming/outgoing lane: "+road.Id);
                NeonExactRoadLayout.Line source=null;foreach(var line in NeonExactRoadLayout.Shared.Lines)if(line.Id==road.SourceId){source=line;break;}
                if(source==null)throw new InvalidOperationException("Source line missing for terminal "+road.Id);
                var xz=new Vector2(end.x,end.z);float sourceGap=Mathf.Min(Vector2.Distance(xz,source.PointsXZ[0]),Vector2.Distance(xz,source.PointsXZ[source.PointCount-1]));
                var record=new Terminal{node=node,sourceId=road.SourceId,roadId=road.Id,incomingLane=inbound.Id,outgoingLane=outbound.Id,sourceEndpoint=end,sourceWidth=source.Width,authoredEndpointGapXZ=sourceGap,
                    inboundEnd=inbound.Points[inbound.Points.Count-1],outboundStart=outbound.Points[0]};
                record.homeToInboundEnd=Calculate(gps,home,record.inboundEnd);
                record.inboundEndToHome=Calculate(gps,record.inboundEnd+Vector3.up*report.vehicleInputLift,home);
                record.outboundStartToHome=Calculate(gps,record.outboundStart+Vector3.up*report.vehicleInputLift,home);
                report.terminals.Add(record);
            }
        }
        report.terminals.Sort((a,b)=>StringComparer.Ordinal.Compare(a.node,b.node));
        Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/Terminal-GPS-Echte-Calculate-Ergebnisse.json",JsonUtility.ToJson(report,true));
        Debug.Log("EXACT TERMINAL GPS DIAGNOSTIC terminals="+report.terminals.Count+" milliseconds="+watch.ElapsedMilliseconds+"; no physical turn/sweep acceptance");
    }
    static RouteResult Calculate(NeonGpsRoute gps,Vector3 start,Vector3 destination)
    {
        bool pass=gps.Calculate(start,new Vector2(destination.x,destination.z),NeonGpsRoute.TargetLevel.Ground);
        return new RouteResult{calculateSucceeded=pass,metres=gps.Distance,maneuver=gps.Maneuver,
            firstPoint=pass&&gps.WorldPoints.Count>0?gps.WorldPoints[0]:default,
            lastPoint=pass&&gps.WorldPoints.Count>0?gps.WorldPoints[gps.WorldPoints.Count-1]:default};
    }
}
#endif
