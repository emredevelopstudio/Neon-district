using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class NeonEuropeanRoadNetwork
{
    // One explicitly approved measured public port. Neither circuit crossovers
    // nor any other XZ overlap become routable through this metadata.
    public const string ExactPublicTrackId="map:track:af788974d310/track";
    public const string ExactPublicTrackStreetId="p5a2:axis:v:3000:500.000031:1000";
    public readonly struct ExactRuntimePort
    {
        public readonly string NativeSourceId,ExistingSourceId;
        public readonly Vector3 NativePoint,ExistingPoint;
        public readonly float NativeStation3D,ExistingStation3D;
        public readonly int NativeImportedSegment,ExistingSegment;
        internal ExactRuntimePort(Vector3 nativePoint,Vector3 existingPoint,float nativeStation,float existingStation,int nativeSegment,int existingSegment)
        {NativeSourceId=ExactPublicTrackId;ExistingSourceId=ExactPublicTrackStreetId;NativePoint=nativePoint;ExistingPoint=existingPoint;NativeStation3D=nativeStation;ExistingStation3D=existingStation;NativeImportedSegment=nativeSegment;ExistingSegment=existingSegment;}
    }
    public static IReadOnlyList<ExactRuntimePort> ExactRuntimePorts {get;private set;}=Array.Empty<ExactRuntimePort>();

    static void AddExactMapRoads(List<Spec> specs)
    {
        foreach(var line in NeonExactRoadLayout.Shared.Lines)
        {
            var points=new List<Vector3>();
            for(int i=1;i<line.PointCount;i++)
            {
                Vector2 a=line.PointsXZ[i-1],b=line.PointsXZ[i];
                if(points.Count==0)points.Add(NeonExactRoadWorld.Point(a));
                int steps=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(a,b)/4f));
                for(int s=1;s<=steps;s++)points.Add(NeonExactRoadWorld.Point(s==steps?b:Vector2.Lerp(a,b,s/(float)steps)));
            }
            bool motorway=line.Class==NeonMasterPlan.RoadClass.Motorway;
            var kind=motorway?RoadKind.Motorway:line.Class==NeonMasterPlan.RoadClass.Track?RoadKind.Circuit:
                line.SourceKind=="round"?RoadKind.Roundabout:RoadKind.Street;
            // The authored A7 is two directions, two painted lanes each.
            // All 275 literal original components, including the 20 original
            // closed clover lines, are imported. Their source closure permits
            // same-direction continuation; it does not invent interchange ports.
            bool round=line.SourceKind=="round";
            Add(specs,line.Id,points,line.Width,motorway?2:1,round||line.Id==ExactPublicTrackId,kind,round?0f:motorway?2f:line.Width*.25f,motorway?3.6f:line.Width*.5f);
        }
    }

    readonly struct ExactSegment
    {
        public readonly Spec Road;public readonly int Index;public readonly double Station;public readonly float Length;
        public Vector3 A=>Road.Points[Index];public Vector3 B=>Road.Points[Index+1];
        public ExactSegment(Spec road,int index,double station,float length)
        {Road=road;Index=index;Station=station;Length=length;}
    }
    // The canonical realization is one shared ground-height field. Connect
    // measured exact source crossings only when their actual 3D levels agree.
    // Existing elevated motorways, ramps and circuit crossovers keep their
    // authored traffic contracts. No plan point is moved to create a junction.
    static void SplitAtExactMapJunctions(List<Spec> specs)
    {
        var buckets=new Dictionary<Vector2Int,List<int>>();var segments=new List<ExactSegment>();
        const float cell=64f;
        foreach(var road in specs)
        {
            if(road.Kind==RoadKind.Motorway||road.Kind==RoadKind.Ramp||road.Kind==RoadKind.Circuit||road.Kind==RoadKind.Pit)continue;
            double station=0;
            for(int i=0;i+1<road.Points.Length;i++)
            {
                Vector3 a=road.Points[i],b=road.Points[i+1];float length=Vector3.Distance(a,b);
                double segmentStation=station;station+=length;
                if(length<.0001f)continue;
                int index=segments.Count;segments.Add(new ExactSegment(road,i,segmentStation,length));
                int x0=Mathf.FloorToInt(Mathf.Min(a.x,b.x)/cell),x1=Mathf.FloorToInt(Mathf.Max(a.x,b.x)/cell);
                int z0=Mathf.FloorToInt(Mathf.Min(a.z,b.z)/cell),z1=Mathf.FloorToInt(Mathf.Max(a.z,b.z)/cell);
                for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
                {var key=new Vector2Int(x,z);if(!buckets.TryGetValue(key,out var list))buckets.Add(key,list=new List<int>());list.Add(index);}
            }
        }
        var pairs=new HashSet<ulong>();
        foreach(var list in buckets.Values)for(int i=0;i<list.Count;i++)for(int j=i+1;j<list.Count;j++)
        {
            int first=Math.Min(list[i],list[j]),second=Math.Max(list[i],list[j]);
            if(!pairs.Add(((ulong)(uint)first<<32)|(uint)second))continue;
            var a=segments[first];var b=segments[second];
            if(ReferenceEquals(a.Road,b.Road))continue;
            if(!a.Road.Id.StartsWith("map:",StringComparison.Ordinal)&&!b.Road.Id.StartsWith("map:",StringComparison.Ordinal))continue;
            Vector3 d=a.B-a.A,e=b.B-b.A;
            double cross=(double)d.x*e.z-(double)d.z*e.x;
            if(Math.Abs(cross)<1e-10)continue;
            double bx=(double)b.A.x-a.A.x,bz=(double)b.A.z-a.A.z;
            double t=(bx*e.z-bz*e.x)/cross,u=(bx*d.z-bz*d.x)/cross;
            if(t<0||t>1||u<0||u>1)continue;
            Vector3 p=Vector3.LerpUnclamped(a.A,a.B,(float)t),q=Vector3.LerpUnclamped(b.A,b.B,(float)u);
            if(Mathf.Abs(p.y-q.y)>.03f)continue;
            a.Road.Cuts.Add((float)(a.Station+t*a.Length));b.Road.Cuts.Add((float)(b.Station+u*b.Length));
        }
        if(!NeonMapRebuildMode.Enabled)AddMeasuredExactTrackPort(specs);
    }
    static void AddMeasuredExactTrackPort(List<Spec> specs)
    {
        var native=specs.Find(s=>s.Id==ExactPublicTrackId);
        var existing=specs.Find(s=>s.Id==ExactPublicTrackStreetId);
        if(native==null||existing==null)throw new InvalidOperationException("Explicit exact track port owner is missing");
        if(native.Kind!=RoadKind.Circuit||!native.OneWay||existing.Kind!=RoadKind.Street)
            throw new InvalidOperationException("Explicit exact track port owner/type changed");
        var ports=new List<ExactRuntimePort>();double nativeStation=0;
        for(int i=0;i+1<native.Points.Length;i++)
        {
            Vector3 a=native.Points[i],d=native.Points[i+1]-a;float dl=d.magnitude;
            if(dl<.00001f)continue;double existingStation=0;
            for(int j=0;j+1<existing.Points.Length;j++)
            {
                Vector3 b=existing.Points[j],e=existing.Points[j+1]-b;float el=e.magnitude;
                if(el<.00001f)continue;
                double cross=(double)d.x*e.z-(double)d.z*e.x;
                if(Math.Abs(cross)>1e-10)
                {
                    double bx=(double)b.x-a.x,bz=(double)b.z-a.z;
                    double t=(bx*e.z-bz*e.x)/cross,u=(bx*d.z-bz*d.x)/cross;
                    if(t>=0&&t<=1&&u>=0&&u<=1)
                    {
                        Vector3 p=Vector3.LerpUnclamped(a,a+d,(float)t),q=Vector3.LerpUnclamped(b,b+e,(float)u);
                        // This is an identity/approval assertion, never a snap.
                        // The actual point comes solely from both source segments.
                        if(Vector2.Distance(new Vector2(p.x,p.z),new Vector2(3000f,636.2637f))<.10f)
                        {
                            if(Vector3.Distance(p,q)>.03f)throw new InvalidOperationException("Explicit exact track port no longer shares its actual level");
                            float ns=(float)(nativeStation+t*dl),es=(float)(existingStation+u*el);
                            if(ns<=.05f||ns>=Length(native.Points)-.05f||es<=.05f||es>=Length(existing.Points)-.05f)
                                throw new InvalidOperationException("Explicit exact track port is no longer internal to both retained source lines");
                            bool duplicate=false;foreach(var previous in ports)if(Vector3.Distance(previous.NativePoint,p)<.02f)duplicate=true;
                            if(!duplicate){native.Cuts.Add(ns);existing.Cuts.Add(es);ports.Add(new ExactRuntimePort(p,q,ns,es,i,j));}
                        }
                    }
                }
                existingStation+=el;
            }
            nativeStation+=dl;
        }
        if(ports.Count!=1)throw new InvalidOperationException("Expected exactly one approved native track/public street port, found "+ports.Count);
        ExactRuntimePorts=ports.AsReadOnly();
    }
}
