#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEngine;

// Complete directed graph audit in O(lanes + movements). The two traversals
// check every new street in both directions without hundreds of GPS searches.
public static class NeonMasterPlanNavigationValidation
{
    const string Output="Projektmaterial/Strassenausbau/Navigation";
    public static void Run()
    {
        try{Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Validate()
    {
        Directory.CreateDirectory(Output);
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var authored=new Dictionary<string,Vector3[]>();
        foreach(var road in NeonWorldExpansionPlan.Roads)if(road.masterPlan)authored.Add(road.id,(Vector3[])road.points.Clone());
        var n=NeonEuropeanRoadNetwork.Shared;
        ExportRoads(n);
        var outgoing=new Dictionary<string,List<string>>();var incoming=new Dictionary<string,List<string>>();
        var bySource=new Dictionary<string,List<NeonEuropeanRoadNetwork.Lane>>();
        var errors=new List<string>();var ids=new HashSet<string>();
        foreach(var lane in n.Lanes)
        {
            if(!ids.Add(lane.Id))errors.Add("Duplicate lane "+lane.Id);
            if(lane.Road.OneWay&&!lane.Forward)errors.Add("Wrong-way lane "+lane.Id);
            foreach(var point in lane.Points)if(!float.IsFinite(point.x)||!float.IsFinite(point.y)||!float.IsFinite(point.z))errors.Add("Non-finite lane geometry "+lane.Id);
            if(!bySource.TryGetValue(lane.Road.SourceId,out var list))bySource.Add(lane.Road.SourceId,list=new List<NeonEuropeanRoadNetwork.Lane>());
            list.Add(lane);
        }
        foreach(var m in n.Movements)
        {
            Add(outgoing,m.From.Id,m.To.Id);Add(incoming,m.To.Id,m.From.Id);
            if(m.From.End!=m.To.Start)errors.Add("Movement jumps height-aware nodes: "+m.Id);
            if(Vector3.Distance(m.Points[0],m.From.Points[m.From.Points.Count-1])>.011f||Vector3.Distance(m.Points[m.Points.Count-1],m.To.Points[0])>.011f)
                errors.Add("Discontinuous movement: "+m.Id);
            foreach(var point in m.Points)if(!float.IsFinite(point.x)||!float.IsFinite(point.y)||!float.IsFinite(point.z))errors.Add("Non-finite movement geometry "+m.Id);
        }
        foreach(var road in NeonWorldExpansionPlan.Roads)
        {
            if(!road.masterPlan)continue;
            if(!authored.TryGetValue(road.id,out var snapshot)||snapshot.Length!=road.points.Length){errors.Add("Warp changed authored road topology "+road.id);continue;}
            for(int i=0;i<snapshot.Length;i++)if(snapshot[i]!=road.points[i])errors.Add("Warp moved authored centreline "+road.id+" point "+i);
        }
        foreach(var road in n.Roads)if(authored.TryGetValue(road.SourceId,out var centerline))
            foreach(var point in road.Points)if(Distance(point,centerline)>.05f)errors.Add("Graph centreline differs from authored source "+road.Id);
        Vector3 villa=new Vector3(0f,NeonOpenWorldRoads.RoadHeight,40f);
        var seeds=new List<string>();
        foreach(var lane in n.Lanes)if(Distance(villa,lane.Points)<8f)seeds.Add(lane.Id);
        if(seeds.Count==0)errors.Add("Villa departure lanes absent");
        var reachable=Traverse(seeds,outgoing);var returns=Traverse(seeds,incoming);
        var csv=new StringBuilder("road;class;metres;lanes;reachableFromVilla;returnToVilla\n");
        int count=0,arrivals=0,departures=0,trafficCount=0;var gps=new NeonGpsRoute();
        var sampled=new HashSet<string>();
        var owner=new GameObject("TEMP shared traffic navigation audit");
        try
        {
            var traffic=owner.AddComponent<CityWorldTraffic>();traffic.AutomaticPopulation=false;traffic.BuildInventory();
            foreach(var road in NeonWorldExpansionPlan.Roads)
            {
                if(!road.masterPlan)continue;count++;
                bool arrive=false,leave=false,allTraffic=true;
                bySource.TryGetValue(road.id,out var lanes);
                if(lanes!=null)foreach(var lane in lanes)
                {
                    arrive|=reachable.Contains(lane.Id);leave|=returns.Contains(lane.Id);
                    var ai=traffic.Lanes.Find(item=>item.Id==lane.Id);
                    if(ai==null||!traffic.UsesPlannedContinuation(ai)||traffic.NextStraight(ai)==null)allTraffic=false;
                }
                else allTraffic=false;
                if(arrive)arrivals++;else errors.Add("Villa cannot reach "+road.id);
                if(leave)departures++;else errors.Add("No return to villa from "+road.id);
                if(allTraffic)trafficCount++;else errors.Add("Missing shared AI continuation on "+road.id);
                csv.AppendLine(FormattableString.Invariant($"{road.id};{road.planClass};{road.length:F2};{lanes?.Count??0};{arrive};{leave}"));
                // Exercise actual GPS projections once per class/chunk as well
                // as exhaustive lane reachability above. These are routes, not
                // a claim of a physical drive through unloaded chunks.
                if(lanes==null||lanes.Count==0||!sampled.Add(road.planClass+":"+road.cellX+":"+road.cellZ))continue;
                Vector3 p=NeonEuropeanRoadNetwork.Sample(lanes[0].Points,NeonEuropeanRoadNetwork.Length(lanes[0].Points)*.5f);
                var level=p.y>NeonOpenWorldRoads.RoadHeight+3f?NeonGpsRoute.TargetLevel.Upper:NeonGpsRoute.TargetLevel.Ground;
                if(!gps.Calculate(villa+Vector3.up*.8f,new Vector2(p.x,p.z),level))errors.Add("GPS arrival snap failed "+road.id);
                if(!gps.Calculate(p+Vector3.up*.8f,new Vector2(villa.x,villa.z),NeonGpsRoute.TargetLevel.Ground))errors.Add("GPS return snap failed "+road.id);
            }
            // Existing destinations and both circuit extensions stay in the
            // same reachable graph. A destination can be reached on either
            // lane; no terminal U-turn permission is invented by this audit.
            foreach(var site in NeonDestinations.All)CheckSite(site.RoadId);
            CheckSite("access:workshop");CheckSite("neon-ring:access");CheckSite("suzuka:access");
            CheckRoundabout(n,gps,errors);
        }
        finally{UnityEngine.Object.DestroyImmediate(owner);}
        void CheckSite(string id)
        {
            bool arrive=false,leave=false;
            if(bySource.TryGetValue(id,out var lanes))foreach(var lane in lanes){arrive|=reachable.Contains(lane.Id);leave|=returns.Contains(lane.Id);}
            if(!arrive||!leave)errors.Add("Destination disconnected: "+id+" arrive="+arrive+" return="+leave);
        }
        if(count==0)errors.Add("No master-plan roads loaded");
        File.WriteAllText(Output+"/Planstrassen.csv",csv.ToString());
        string report=$"MASTER PLAN NAVIGATION {(errors.Count==0?"PASS":"FAIL")}\nPlanPieces={count}\nVillaArrival={arrivals}\nVillaReturn={departures}\nSharedTrafficContinuations={trafficCount}\nGpsRoundTripSamples={sampled.Count}\nLanes={n.Lanes.Count}\nMovements={n.Movements.Count}\nElapsedMs={watch.ElapsedMilliseconds}\nErrors={errors.Count}\nPhysicalDriving=False\n"+string.Join("\n",errors);
        File.WriteAllText(Output+"/Ergebnis.txt",report);Debug.Log(report);
        if(errors.Count>0)throw new InvalidOperationException("Master-plan navigation: "+errors[0]);
    }
    static float Distance(Vector3 p,IReadOnlyList<Vector3> points)
    {
        float best=float.PositiveInfinity;
        for(int i=1;i<points.Count;i++){var d=points[i]-points[i-1];float t=d.sqrMagnitude>.00001f?Mathf.Clamp01(Vector3.Dot(p-points[i-1],d)/d.sqrMagnitude):0;best=Mathf.Min(best,Vector3.Distance(p,points[i-1]+d*t));}
        return best;
    }
    static void Add(Dictionary<string,List<string>> map,string from,string to)
    {if(!map.TryGetValue(from,out var list))map.Add(from,list=new List<string>());list.Add(to);}
    static HashSet<string> Traverse(List<string> seeds,Dictionary<string,List<string>> edges)
    {
        var seen=new HashSet<string>(seeds);var pending=new Queue<string>(seeds);
        while(pending.Count>0)if(edges.TryGetValue(pending.Dequeue(),out var next))foreach(string id in next)if(seen.Add(id))pending.Enqueue(id);
        return seen;
    }
    [Serializable] sealed class RoadExport{public string id,source,kind;public float width;public bool oneWay;public Vector3[] points;}
    [Serializable] sealed class NetworkExport{public RoadExport[] roads;}
    static void ExportRoads(NeonEuropeanRoadNetwork.Network network)
    {
        var rows=new List<RoadExport>();
        foreach(var road in network.Roads)
        {
            var points=new Vector3[road.Points.Count];for(int i=0;i<points.Length;i++)points[i]=road.Points[i];
            rows.Add(new RoadExport{id=road.Id,source=road.SourceId,kind=road.Kind.ToString(),width=road.Width,oneWay=road.OneWay,points=points});
        }
        File.WriteAllText(Output+"/Strassennetz.json",JsonUtility.ToJson(new NetworkExport{roads=rows.ToArray()}));
    }
    static void CheckRoundabout(NeonEuropeanRoadNetwork.Network network,NeonGpsRoute gps,List<string> errors)
    {
        if(!NeonMasterPlanRoundabouts.Enabled)return;
        Vector3 centre=NeonMasterPlanRoundabouts.Center;int arcs=0,entries=0,exits=0;
        string prefix=NeonEuropeanRoadNetwork.MasterPlanRoundaboutPrefix;
        foreach(var road in network.Roads)
        {
            if(road.SourceId.StartsWith(prefix+"arc:",StringComparison.Ordinal))
            {
                arcs++;
                if(!road.OneWay||road.Kind!=NeonEuropeanRoadNetwork.RoadKind.Roundabout)errors.Add("Roundabout must circulate one way "+road.Id);
                for(int i=1;i<road.Points.Count;i++)
                {
                    var a=road.Points[i-1]-centre;var b=road.Points[i]-centre;
                    if(a.x*b.z-a.z*b.x<=0f)errors.Add("Clockwise new roundabout "+road.Id);
                }
            }
            else if(!road.SourceId.StartsWith(prefix,StringComparison.Ordinal))
                foreach(var point in road.Points)if(new Vector2(point.x-centre.x,point.z-centre.z).magnitude<20f&&Mathf.Abs(point.y-centre.y)<.1f)
                    errors.Add("Original road crosses new roundabout island: "+road.Id);
        }
        foreach(var movement in network.Movements)
        {
            if(movement.To.Road.SourceId.StartsWith(prefix+"arc:",StringComparison.Ordinal)&&movement.From.Road.SourceId.StartsWith(prefix+"spoke:",StringComparison.Ordinal))
            {
                entries++;if(movement.Rule!=NeonEuropeanRoadNetwork.Priority.YieldToCirculating)errors.Add("New roundabout entry lacks yield "+movement.Id);
            }
            if(movement.From.Road.SourceId.StartsWith(prefix+"arc:",StringComparison.Ordinal)&&movement.To.Road.SourceId.StartsWith(prefix+"spoke:",StringComparison.Ordinal))exits++;
        }
        if(arcs!=4||entries!=4||exits!=4)errors.Add($"New roundabout coverage arcs={arcs}, entries={entries}, exits={exits}");
        Vector3[] directions={Vector3.right,Vector3.forward,Vector3.left,Vector3.back};
        for(int from=0;from<4;from++)for(int to=0;to<4;to++)
        {
            if(from==to)continue;
            var a=centre+directions[from]*70f+NeonEuropeanRoadNetwork.Right(-directions[from])*3.5f;
            var b=centre+directions[to]*70f+NeonEuropeanRoadNetwork.Right(directions[to])*3.5f;
            if(!gps.Calculate(a+Vector3.up*.8f,new Vector2(b.x,b.z),NeonGpsRoute.TargetLevel.Ground))errors.Add($"New roundabout port route {from}->{to} unavailable");
            foreach(var point in gps.WorldPoints)if(new Vector2(point.x-centre.x,point.z-centre.z).magnitude<21.5f)errors.Add($"Roundabout GPS cuts island {from}->{to} at {point}");
        }
        Vector3 suzuka=NeonSuzukaCircuit.AccessLine[NeonSuzukaCircuit.AccessLine.Count-1];
        if(!gps.Calculate(centre+Vector3.left*70f+Vector3.back*3.5f+Vector3.up*.8f,new Vector2(suzuka.x,suzuka.z),NeonGpsRoute.TargetLevel.Upper))
            errors.Add("New roundabout to Suzuka unavailable");
    }
}
#endif
