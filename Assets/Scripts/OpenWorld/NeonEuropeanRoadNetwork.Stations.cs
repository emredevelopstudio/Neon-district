using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class NeonEuropeanRoadNetwork
{
    public sealed class StationPartition
    {
        public string SourceId;public double LengthMetres,CoveredMetres,MinimumPartMetres;
        public int ReceivedCuts,Parts,CoalescedCuts;
        public bool StartBitsPreserved,EndBitsPreserved;
    }
    static readonly List<StationPartition> stationPartitions=new List<StationPartition>();
    public static IReadOnlyList<StationPartition> LastStationPartitions=>stationPartitions.AsReadOnly();
    static double StationLength(IReadOnlyList<Vector3> points)
    {
        if(points==null||points.Count<2)throw new InvalidOperationException("Station source requires at least two points");
        double length=0;for(int i=1;i<points.Count;i++)length+=Vector3.Distance(points[i-1],points[i]);return length;
    }
    static Vector3 SampleStation(IReadOnlyList<Vector3> points,double distance)
    {
        double total=StationLength(points);
        if(double.IsNaN(distance)||double.IsInfinity(distance))throw new ArgumentOutOfRangeException(nameof(distance));
        // Length's public float result is an alias for the exact source end,
        // even when its final conversion rounded down by a fraction of a mm.
        if(distance<=0)return points[0];
        if(distance>=total||distance==(double)(float)total)return points[points.Count-1];
        double remaining=distance;
        for(int i=1;i<points.Count;i++)
        {
            double segment=Vector3.Distance(points[i-1],points[i]);
            if(segment<=0)continue;
            if(remaining<=segment)return Vector3.LerpUnclamped(points[i-1],points[i],(float)(remaining/segment));
            remaining-=segment;
        }
        return points[points.Count-1];
    }
    static Vector3[] SliceStations(IReadOnlyList<Vector3> points,double from,double to)
    {
        double total=StationLength(points);
        if(double.IsNaN(from)||double.IsNaN(to)||double.IsInfinity(from)||double.IsInfinity(to)||to<from)
            throw new ArgumentOutOfRangeException(nameof(to),"Source station interval must be finite and ordered");
        if(from==(double)(float)total)from=total;if(to==(double)(float)total)to=total;
        from=Math.Max(0,Math.Min(total,from));to=Math.Max(0,Math.Min(total,to));
        var result=new List<Vector3>{SampleStation(points,from)};double station=0;
        for(int i=1;i<points.Count;i++)
        {
            station+=Vector3.Distance(points[i-1],points[i]);
            if(station>from+.000001&&station<to-.000001&&Vector3.Distance(result[result.Count-1],points[i])>.000001f)result.Add(points[i]);
        }
        Vector3 end=SampleStation(points,to);
        if(Vector3.Distance(result[result.Count-1],end)>.000001f)result.Add(end);
        return result.ToArray();
    }
    static bool PointBitsEqual(Vector3 a,Vector3 b)=>BitsEqual(a.x,b.x)&&BitsEqual(a.y,b.y)&&BitsEqual(a.z,b.z);
    static bool BitsEqual(float a,float b)=>BitConverter.ToInt32(BitConverter.GetBytes(a),0)==BitConverter.ToInt32(BitConverter.GetBytes(b),0);
    static List<double> PartitionStations(IReadOnlyList<Vector3> points,IReadOnlyList<float> sourceCuts,string sourceId,out StationPartition report)
    {
        double total=StationLength(points);
        if(!(total>0)||double.IsInfinity(total)||double.IsNaN(total))throw new InvalidOperationException("Invalid positive source length: "+sourceId);
        var sorted=new List<double>();double tolerance=Math.Abs((double)(float)total-total)+.00001;
        foreach(float value in sourceCuts)
        {
            if(float.IsNaN(value)||float.IsInfinity(value)||value< -tolerance||value>total+tolerance)
                throw new InvalidOperationException("Cut outside actual source station range: "+sourceId+" cut="+value.ToString("R")+" length="+total.ToString("R"));
            sorted.Add(Math.Max(0,Math.Min(total,value)));
        }
        sorted.Sort();var cuts=new List<double>{0};int coalesced=0;
        // Retain the existing 2cm junction de-duplication policy, but merge a
        // tiny terminal remainder into its preceding interval instead of
        // losing the original endpoint or emitting an out-of-range road.
        foreach(double cut in sorted)
        {
            if(cut<=.02||cut>=total-.02||cut-cuts[cuts.Count-1]<=.02){coalesced++;continue;}
            cuts.Add(cut);
        }
        cuts.Add(total);
        report=new StationPartition{SourceId=sourceId,LengthMetres=total,ReceivedCuts=sourceCuts.Count,CoalescedCuts=coalesced,MinimumPartMetres=double.PositiveInfinity};
        return cuts;
    }
    static void AppendSourceParts(Spec source,List<Road> destination)
    {
        var report=WalkSourceParts(source.Points,source.Cuts,source.Id,
            (part,points)=>destination.Add(new Road(source.Id+":part:"+part,source,points)));
        stationPartitions.Add(report);
    }
    static StationPartition WalkSourceParts(IReadOnlyList<Vector3> sourcePoints,IReadOnlyList<float> sourceCuts,string sourceId,Action<int,Vector3[]> emit)
    {
        var cuts=PartitionStations(sourcePoints,sourceCuts,sourceId,out var report);
        for(int i=1;i<cuts.Count;i++)
        {
            double from=cuts[i-1],to=cuts[i];var points=SliceStations(sourcePoints,from,to);
            if(!(to>from)||points.Length<2||!(StationLength(points)>0))
                throw new InvalidOperationException("Positive source interval did not produce a road: "+sourceId+" from="+from.ToString("R")+" to="+to.ToString("R")+" total="+report.LengthMetres.ToString("R"));
            if(i==1)report.StartBitsPreserved=PointBitsEqual(points[0],sourcePoints[0]);
            if(i==cuts.Count-1)report.EndBitsPreserved=PointBitsEqual(points[points.Length-1],sourcePoints[sourcePoints.Count-1]);
            report.MinimumPartMetres=Math.Min(report.MinimumPartMetres,to-from);report.CoveredMetres+=to-from;report.Parts++;
            emit?.Invoke(i-1,points);
        }
        if(!report.StartBitsPreserved||!report.EndBitsPreserved||Math.Abs(report.CoveredMetres-report.LengthMetres)>.0000001)
            throw new InvalidOperationException("Source partition lost original endpoint bits or source coverage: "+sourceId);
        return report;
    }
    public static StationPartition ValidateStationPartitionForAudit(IReadOnlyList<Vector3> points,IReadOnlyList<float> cuts)
    {
        return WalkSourceParts(points,cuts,"qa:station-regression",null);
    }
}
