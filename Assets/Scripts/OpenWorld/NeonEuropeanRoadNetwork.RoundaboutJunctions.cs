using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class NeonEuropeanRoadNetwork
{
    // Lane partition of the authored rings only. No source road, vertex, width,
    // surface or turn rule changes; the collider/radius certification still
    // decides every movement afterwards.
    //
    // Measured on the actual ring (R=26, width 11): an exit needs 6.5 m of ring
    // before its arm, an entry 7 m after it. A ring piece shorter than both
    // runs can never certify the entry at its head and the exit at its tail.
    const float RingGroupMetres=16f,RingGroupEntryMetres=7.5f,RingStationTolerance=.02f;
    readonly struct RingEntryCut
    {
        public readonly string SourceId;public readonly Vector3 Start;public readonly float Metres;
        public RingEntryCut(string sourceId,Vector3 start,float metres){SourceId=sourceId;Start=start;Metres=metres;}
    }
    static readonly List<RingEntryCut> ringEntryCuts=new List<RingEntryCut>();

    static void PrepareRoundabouts(List<Spec> specs)
    {
        ringEntryCuts.Clear();
        foreach(var ring in specs)
        {
            if(ring.Kind!=RoadKind.Roundabout||!ring.OneWay||ring.Points.Length<4||
               Vector3.Distance(ring.Points[0],ring.Points[ring.Points.Length-1])>.03f)continue;
            StartRingAtRealArm(ring);
            GroupCloseRingArms(ring);
        }
    }
    // Interior junction stations, with the same 2 cm policy as PartitionStations.
    static List<float> RingArmStations(Spec ring,out double total,out bool seamIsArm)
    {
        total=StationLength(ring.Points);var sorted=new List<float>(ring.Cuts);sorted.Sort();
        var stations=new List<float>();int atSeam=0;
        foreach(float cut in sorted)
        {
            if(cut<=RingStationTolerance||cut>=total-RingStationTolerance){atSeam++;continue;}
            if(stations.Count==0||cut-stations[stations.Count-1]>RingStationTolerance)stations.Add(cut);
        }
        // Every spec owns two cuts, its own start and end. Any further one
        // proves that a real road meets the ring exactly at its drawn seam.
        seamIsArm=atSeam>2;
        return stations;
    }
    // The authored circle is a polyline that happens to start in the east.
    // Treating that drawing seam as a junction leaves unusable slivers of ring
    // (4 cm to 9 m) next to an arm. Begin the same closed line at an arm.
    static void StartRingAtRealArm(Spec ring)
    {
        var arms=RingArmStations(ring,out double total,out bool seamIsArm);
        if(seamIsArm||arms.Count<2)return;
        int first=0;
        for(int i=0;i<arms.Count;i++)
        {
            double before=i>0?arms[i]-arms[i-1]:arms[0]+total-arms[arms.Count-1];
            if(before>=RingGroupMetres){first=i;break;}
        }
        double start=arms[first];
        var points=new List<Vector3>(SliceStations(ring.Points,start,total));
        var head=SliceStations(ring.Points,0,start);
        for(int i=1;i<head.Length;i++)points.Add(head[i]);
        ring.Points=points.ToArray();ring.Cuts.Clear();
        ring.Cuts.Add(0f);ring.Cuts.Add(Length(ring.Points));
        for(int i=0;i<arms.Count;i++)
            if(i!=first)ring.Cuts.Add((float)(arms[i]>start?arms[i]-start:arms[i]+total-start));
    }
    // Two arms on a piece too short for both runs are one junction: the second
    // arm adopts the first arm's node and the ring is not cut between them.
    // Arm geometry stays untouched; only the node identity is shared.
    static void GroupCloseRingArms(Spec ring)
    {
        var arms=RingArmStations(ring,out double total,out _);
        if(arms.Count<2)return;
        // After StartRingAtRealArm station 0 is an arm. On a ring whose drawn
        // seam already is an arm this holds without any rotation.
        float head=0;Vector3 node=ring.Points[0];float entry=0;
        foreach(float station in arms)
        {
            float gap=station-head;
            if(gap>=RingGroupMetres||total-station<RingGroupMetres)
            {
                RegisterEntry();head=station;node=SampleStation(ring.Points,station);entry=0;continue;
            }
            Vector3 joint=SampleStation(ring.Points,station);
            motorwayAnchors.Add(new Anchor{Position=joint,Target=node});
            ring.Cuts.RemoveAll(cut=>Mathf.Abs(cut-station)<=RingStationTolerance);
            entry=gap+RingGroupEntryMetres;
        }
        RegisterEntry();
        void RegisterEntry(){if(entry>0)ringEntryCuts.Add(new RingEntryCut(ring.Id,node,entry));}
    }
    // The ring lane of a grouped junction starts behind the last entry.
    static float RingEntryCutMetres(Road road,float length,float startCut,float endCut)
    {
        if(road.Kind!=RoadKind.Roundabout)return startCut;
        foreach(var item in ringEntryCuts)
            if(item.SourceId==road.SourceId&&Vector3.Distance(item.Start,road.Points[0])<.05f)
                return Mathf.Max(startCut,Mathf.Min(item.Metres,length-endCut-.5f));
        return startCut;
    }
    // A lane cut can land millimetres before an authored sample. The sideways
    // offset then turns that first segment against the direction of travel and
    // no turn curve can ever join it. Motorways already drop such samples; do
    // the same for other roads, only where the direction is really reversed.
    static Vector3[] WithoutReversedLaneCaps(Vector3[] path,Road road,float firstOffset)
    {
        if(path.Length<3||road.Kind==RoadKind.Motorway)return path;
        bool reversed=false;
        for(int k=0;k<road.LaneCount&&!reversed;k++)
        {
            float offset=firstOffset+k*road.LaneWidth;
            reversed=HasReversedCap(Offset(path,true,offset))||!road.OneWay&&HasReversedCap(Offset(path,false,offset));
        }
        if(!reversed)return path;
        var stable=new List<Vector3>{path[0]};
        for(int i=1;i<path.Length-1;i++)
            if(Vector3.Distance(stable[stable.Count-1],path[i])>.25f&&Vector3.Distance(path[i],path[path.Length-1])>.25f)stable.Add(path[i]);
        stable.Add(path[path.Length-1]);
        return stable.ToArray();
    }
    static bool HasReversedCap(Vector3[] lane)
    {
        int n=lane.Length;
        return Vector3.Dot(lane[1]-lane[0],lane[2]-lane[1])<0f||Vector3.Dot(lane[n-1]-lane[n-2],lane[n-2]-lane[n-3])<0f;
    }
#if UNITY_EDITOR
    // Last resort for a ring exit or entry at a grouped junction: follow the
    // unchanged ring centreline past the neighbouring arm, then use the normal
    // certified turn. The complete path passes the same radius, tangent and
    // real wheel-row checks as every other movement.
    static bool TryAlongRing(Lane from,Lane to,IReadOnlyList<Road> roads,Func<Vector3,bool> supported,out NeonVehicleTurnGeometry.Result result)
    {
        result=null;
        bool exit=from.Road.Kind==RoadKind.Roundabout&&to.Road.Kind==RoadKind.Street;
        bool entry=to.Road.Kind==RoadKind.Roundabout&&from.Road.Kind==RoadKind.Street;
        if(!exit&&!entry)return false;
        var lane=exit?from:to;var ring=lane.Road;Road neighbour=null;
        foreach(var road in roads)
            if(road.SourceId==ring.SourceId&&(exit?road.Start==ring.End:road.End==ring.Start)){neighbour=road;break;}
        if(neighbour==null||ReferenceEquals(neighbour,ring))return false;
        double cap=RingStation(ring.Points,exit?lane.Points[lane.Points.Count-1]:lane.Points[0],out float gap);if(gap>.05f)return false;
        var path=new List<Vector3>();
        if(exit)
        {
            path.AddRange(SliceStations(ring.Points,cap,StationLength(ring.Points)));
            for(int i=1;i<neighbour.Points.Count;i++)path.Add(neighbour.Points[i]);
        }
        else
        {
            path.AddRange(neighbour.Points);var tail=SliceStations(ring.Points,0,cap);
            for(int i=1;i<tail.Length;i++)path.Add(tail[i]);
        }
        double total=StationLength(path);
        for(double run=.5;run<=24&&run<total;run+=.25)
        {
            var follow=exit?SliceStations(path,0,run):SliceStations(path,total-run,total);
            if(follow.Length<2)continue;
            for(int i=0;i<follow.Length;i++)follow[i].y=NeonExactRoadWorld.Height(new Vector2(follow[i].x,follow[i].z));
            if(!NeonVehicleTurnGeometry.TryCreate(exit?follow:from.Points,exit?to.Points:follow,from.Road.Width,to.Road.Width,supported,NeonExactRoadWorld.Height,out var turn))continue;
            var points=new List<Vector3>();
            if(exit){points.AddRange(follow);for(int i=1;i<turn.Points.Length;i++)points.Add(turn.Points[i]);}
            else{points.AddRange(turn.Points);for(int i=1;i<follow.Length;i++)points.Add(follow[i]);}
            points[0]=from.Points[from.Points.Count-1];points[points.Count-1]=to.Points[0];
            float radius=NeonVehicleTurnGeometry.Radius(points);
            if(radius<NeonVehicleTurnGeometry.MinimumRadius||!SeamContextCertified(from.Points,to.Points,points,supported,out _))continue;
            result=new NeonVehicleTurnGeometry.Result{Points=points.ToArray(),MinimumRadius=radius,Method="unchanged ring centreline, then "+turn.Method};
            return true;
        }
        return false;
    }
    static double RingStation(IReadOnlyList<Vector3> points,Vector3 at,out float gap)
    {
        double walked=0,best=0;gap=float.PositiveInfinity;
        for(int i=1;i<points.Count;i++)
        {
            Vector3 a=points[i-1],d=points[i]-a;float length=d.magnitude;if(length<.000001f)continue;
            float t=Mathf.Clamp01(Vector3.Dot(at-a,d)/(length*length)),distance=Vector3.Distance(at,a+d*t);
            if(distance<gap){gap=distance;best=walked+(double)t*length;}
            walked+=length;
        }
        return best;
    }
#endif
}
