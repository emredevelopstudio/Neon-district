using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Directed right-hand traffic contract shared by navigation and future traffic.
/// Imports the existing generators without rebuilding or moving world geometry.
/// Crossings connect only at explicitly authored, same-height junctions. The old
/// 5A inventory remains a structural inventory, never a traffic permission API.
/// Runtime traffic must additionally obey signals, yield and loaded-road clearance.
/// </summary>
public static partial class NeonEuropeanRoadNetwork
{
    public enum RoadKind { Street, Roundabout, Motorway, Ramp, Access, Circuit, Pit }
    public enum Turn { Straight, Left, Right, Merge, Diverge, LaneChange }
    public enum Priority { RightBeforeLeft, Signal, YieldToCirculating, Circulating, MergeYield, PublicRoad, LaneChangeYield }
    public sealed class Road
    {
        public readonly string Id, SourceId, Start, End;
        public readonly RoadKind Kind;
        public readonly float Width, LaneWidth;
        public readonly int LaneCount;
        public readonly bool OneWay;
        public readonly IReadOnlyList<Vector3> Points;
        internal Road(string id, Spec s, Vector3[] p)
        {
            Id=id; SourceId=s.Id; Kind=s.Kind; Width=s.Width; LaneWidth=s.LaneWidth;
            LaneCount=s.Count; OneWay=s.OneWay; Points=Array.AsReadOnly(p);
            Start=SourcePointNode(s,p[0],true); End=SourcePointNode(s,p[p.Length-1],false);
        }
        internal Road(NeonExactNavigationBake.RoadData source)
        {
            Id=source.id;SourceId=source.sourceId;Start=source.start;End=source.end;Kind=source.kind;
            Width=source.width;LaneWidth=source.laneWidth;LaneCount=source.laneCount;OneWay=source.oneWay;
            Points=Array.AsReadOnly((Vector3[])source.points.Clone());
        }
    }
    public sealed class Lane
    {
        public readonly string Id;
        public readonly Road Road;
        public readonly bool Forward;
        public readonly int Index;
        public readonly string Start, End;
        public readonly IReadOnlyList<Vector3> Points;
        public bool EndsAtBarrier => false; // Both Autobahn 2.0 terminals now have physical public-road connections.
        internal Lane(Road road, bool forward, int index, Vector3[] p)
        {
            Road=road; Forward=forward; Index=index; Id=road.Id+(forward?":f:":":r:")+index;
            Start=forward?road.Start:road.End; End=forward?road.End:road.Start; Points=Array.AsReadOnly(p);
        }
    }
    public sealed class Movement
    {
        public readonly Lane From, To;
        public readonly Turn Direction;
        public readonly Priority Rule;
        public readonly IReadOnlyList<Vector3> Points;
        public string Id => From.Id+">"+To.Id;
        public bool YieldToOncoming => Direction==Turn.Left;
        internal Movement(Lane from, Lane to, Turn turn, Priority rule, Vector3[] p)
        { From=from; To=to; Direction=turn; Rule=rule; Points=Array.AsReadOnly(p); }
    }
    public sealed class Network
    {
        public readonly IReadOnlyList<Road> Roads;
        public readonly IReadOnlyList<Lane> Lanes;
        public readonly IReadOnlyList<Movement> Movements;
        internal Network(List<Road> r,List<Lane> l,List<Movement> m)
        { Roads=r.AsReadOnly(); Lanes=l.AsReadOnly(); Movements=m.AsReadOnly(); }
    }
    internal sealed class Spec
    {
        public string Id; public RoadKind Kind; public float Width,LaneWidth,FirstOffset;
        public int Count; public bool OneWay; public Vector3[] Points;
        public OpenWorldLandscape.ExpansionJunctionWarp JunctionWarp;
        public Vector3? PrivateStartNodeReference,PrivateEndNodeReference;
        public readonly List<float> Cuts=new List<float>();
    }
    private const float Y=NeonOpenWorldRoads.RoadHeight;
    private static Network cached;
    public static Network Shared => SharedForCurrentMode();
    private static Vector3 V(float x,float z)=>new Vector3(x,Y,z);
    // Centimetres absorb harmless sin/cos endpoint roundoff; height is part of
    // identity, so an overpass can never become an at-grade intersection.
    private static string Key(Vector3 p)=>Mathf.RoundToInt(p.x*100f)+":"+Mathf.RoundToInt(p.y*100f)+":"+Mathf.RoundToInt(p.z*100f);
    public static Vector3 Right(Vector3 tangent)=>new Vector3(tangent.z,0f,-tangent.x).normalized;
    public static Vector3 Tangent(IReadOnlyList<Vector3> p,bool end)
    {
        if(p==null||p.Count<2)throw new InvalidOperationException("A road tangent requires at least two actual source points");
        Vector3 d=end?p[p.Count-1]-p[p.Count-2]:p[1]-p[0];d.y=0f;return d.normalized;
    }
    public static float Length(IReadOnlyList<Vector3> p)
    { return (float)StationLength(p); }
    public static Vector3 Sample(IReadOnlyList<Vector3> p,float distance)
    { return SampleStation(p,distance); }
    public static Vector3[] Slice(IReadOnlyList<Vector3> p,float from,float to)
    { return SliceStations(p,from,to); }
    private static Vector3[] Copy(IReadOnlyList<Vector3> p)
    { var r=new Vector3[p.Count];for(int i=0;i<r.Length;i++)r[i]=p[i];return r; }
    private static Spec Add(List<Spec> list,string id,IReadOnlyList<Vector3> p,float width,int count=1,bool oneWay=false,RoadKind kind=RoadKind.Street,float first=3.5f,float laneWidth=3.5f)
    {
        var s=new Spec{Id=id,Points=Copy(p),Width=width,Count=count,OneWay=oneWay,Kind=kind,FirstOffset=first,LaneWidth=laneWidth};
        s.Cuts.Add(0f);s.Cuts.Add(Length(p));list.Add(s);return s;
    }
    private static void Line(List<Spec> list,string id,float x,float z,float xx,float zz,float width=14f,int lanes=1)
    { Add(list,id,new[]{V(x,z),V(xx,zz)},width,lanes,false,RoadKind.Street,width==20f?2.5f:width==10f?2.5f:width==8f?2f:3.5f,width==20f?5f:3.5f); }

    public static Network Build()
    {
        motorwayAnchors.Clear();canonicalNodes.Clear();
        stationPartitions.Clear();destinationPorts.Clear();
        List<Spec> specs;
        if(NeonMapRebuildMode.Enabled)specs=CreateNativeMapOnlySpecs();
        else
        {
            specs=new List<Spec>();
            var legacy=NeonPhase5A2WorldRoadGraph.Build();
        foreach(var r in legacy.Roads)
        {
            int lanes=1;float first=3.5f,laneWidth=3.4f;RoadKind kind=RoadKind.Street;
            if(r.Origin==NeonPhase5A2WorldRoadGraph.Source.Pilot)
                foreach(var source in NeonPhase5AIntegration.PilotNetwork.Roads)if(source.Id==r.Id)
                {lanes=source.LanesPerDirection;first=1.7f;if(source.Kind==NeonPhase5ARoadNetwork.RoadKind.Roundabout)kind=RoadKind.Roundabout;break;}
            var points=Copy(r.Centerline);
            // The 7 m asphalt inside either bypass mouth is a junction apron,
            // not an extra dead-end lane pointing into the reserved garage.
            if(r.Origin==NeonPhase5A2WorldRoadGraph.Source.LegacyAxis&&Mathf.Abs(points[0].z)<.01f&&Mathf.Abs(points[points.Length-1].z)<.01f)
            {
                if(Mathf.Abs(points[0].x-93f)<.01f)points[0].x=100f;
                if(Mathf.Abs(points[points.Length-1].x+93f)<.01f)points[points.Length-1].x=-100f;
            }
            Add(specs,r.Id,points,r.Width,lanes,r.OneWay,kind,first,laneWidth);
        }
        // Original scene road closes the deliberate generator exclusion. Keep
        // the horizontal garage reserve absent; its existing bypass is below.
        Line(specs,"city:original-workshop",0,-60,0,70);
        foreach(int axis in new[]{-750,-500,-250,250,500,750})
        {
            float width=Mathf.Abs(axis)==500?20f:10f;int count=width==20f?2:1;
            Line(specs,"city:vertical:"+axis,axis,-1000,axis,1000,width,count);
            Line(specs,"city:horizontal:"+axis,-1000,axis,1000,axis,width,count);
        }
        foreach(int x in new[]{-375,375})Line(specs,"city:infill:"+x,x,250,x,500,10);
        foreach(int x in new[]{-625,625})Line(specs,"city:infill:"+x,x,-500,x,-250,10);
        if(!NeonOpenWorldRoads.RetireWestGarageBypass)Line(specs,"city:bypass:west",-100,0,-100,100);
        Line(specs,"city:bypass:east",100,0,100,155);
        Line(specs,"city:bypass:north",-100,100,100,100);
        Line(specs,"city:residential-link",0,155,100,155,8);
        foreach(var r in NeonPhase5A3ResidentialRoads.Network.Roads)
        {
            var p=new List<Vector3>(r.Centerline);
            ExtendResidential(p,true);ExtendResidential(p,false);
            Add(specs,r.Id,p,r.Width,1,false,RoadKind.Street,1.7f,3.4f);
        }
        Add(specs,NeonPhase5A3MountainRoad.Id,NeonPhase5A3MountainRoad.Centerline,14f);
        AddMotorway(specs);
        // This is the physical raceway entrance apron, not an invented road to
        // the separate elevated race-session scene. Vehicles yield when exiting.
        Add(specs,"access:raceway",new[]{V(2000,650),V(2021,650)},12f,1,false,RoadKind.Access,3f,3f);
        foreach (var site in NeonDestinations.All)
            Add(specs, site.RoadId, new[] { site.RoadStart, site.RoadEnd },
                site.EntryHalfWidth * 2f, 1, false, RoadKind.Access, 2.5f, 3f);
        AddAdditionalRoads(specs);
        AddSuzukaRoads(specs);
        if(NeonMotorsportTurningHead.Enabled)
            Add(specs,NeonMotorsportTurningHead.TurnId,NeonMotorsportTurningHead.GpsLoop,6,1,true,RoadKind.Access,0,3);
        if(NeonWorldExpansionPlan.Enabled)foreach(var road in NeonWorldExpansionPlan.Roads)
        {
            if(NeonExactRoadWorld.Enabled&&road.masterPlan)continue;
            var source=Add(specs,road.id,road.points,road.width,1,false,RoadKind.Street,road.width*.25f,road.width*.5f);
            if(road.masterPlan)source.JunctionWarp=OpenWorldLandscape.CreateExpansionJunctionWarp(road);
        }
        if(NeonExactRoadWorld.Enabled)AddExactMapRoads(specs);
        else AddMasterPlanRoundabouts(specs);
        }
        SplitAtGroundJunctions(specs);
        SplitAtAuthoredCurvePorts(specs);
        if(NeonExactRoadWorld.Enabled){SplitAtExactMapJunctions(specs);PrepareRoundabouts(specs);}
        foreach(var s in specs)if(s.Kind==RoadKind.Street&&s.Count>1)
        {
            s.Cuts.Sort();var stations=new List<float>();
            for(int i=1;i<s.Cuts.Count;i++)if(s.Cuts[i]-s.Cuts[i-1]>=80f)stations.Add((s.Cuts[i]+s.Cuts[i-1])*.5f);
            s.Cuts.AddRange(stations);
        }
        var roads=new List<Road>();
        foreach(var s in specs)
            AppendSourceParts(s,roads);
        // Junction-to-junction parts leaving the 7 x 7 km world are not driven,
        // routed or populated; the road simply ends at its last junction inside.
        roads.RemoveAll(r=>!NeonWorldBounds.Playable(r.Points,2f));
        roads.RemoveAll(ReplacedByMasterPlanRoundabout);
        if(NeonExactRoadWorld.Enabled)roads.RemoveAll(r=>r.Kind==RoadKind.Street&&NeonExactRoundabouts.IsInterior(r.Points));
        var ends=new Dictionary<string,List<Road>>();
        foreach(var r in roads){Register(ends,r.Start,r);Register(ends,r.End,r);}
        var lanesOut=new List<Lane>();
        foreach(var r in roads)
        {
            float length=Length(r.Points),a=Cut(r,r.Start,ends),b=Cut(r,r.End,ends);
            // Small source pieces can be continuations rather than junctions.
            float factor=Mathf.Min(1f,length*.8f/Mathf.Max(.01f,a+b));a*=factor;b*=factor;
            if(NeonExactRoadWorld.Enabled)a=RingEntryCutMetres(r,length,a,b);
            var path=Slice(r.Points,a,length-b);
            if(r.Kind==RoadKind.Motorway)
            {
                // Arc-length cuts can land millimetres before an authored sample.
                // Remove that redundant interior sample before offsetting: changing
                // normals over a tiny segment can otherwise reverse its lane tangent.
                var stable=new List<Vector3>{path[0]};
                for(int j=1;j<path.Length-1;j++)if(Vector3.Distance(stable[stable.Count-1],path[j])>.25f&&Vector3.Distance(path[j],path[path.Length-1])>.25f)stable.Add(path[j]);
                stable.Add(path[path.Length-1]);path=stable.ToArray();
            }
            Spec s=specs.Find(item=>item.Id==r.SourceId);
            if(NeonExactRoadWorld.Enabled&&s.Id.StartsWith("map:",StringComparison.Ordinal))path=WithoutReversedLaneCaps(path,r,s.FirstOffset);
            for(int k=0;k<r.LaneCount;k++)
            {
                Vector3[] LanePoints(bool forward)
                {
                    var points=Offset(path,forward,s.FirstOffset+k*s.LaneWidth);
                    // Only the driven geometry follows the physical stitched
                    // ribbon. Authored centrelines and height-aware node IDs
                    // retain their measured identity for junction topology.
                    if(s.JunctionWarp!=null)for(int j=0;j<points.Length;j++)points[j]=s.JunctionWarp.Warp(points[j],0f);
                    if(NeonExactRoadWorld.Enabled&&s.Id.StartsWith("map:",StringComparison.Ordinal))
                        for(int j=0;j<points.Length;j++)points[j].y=NeonExactRoadWorld.Height(new Vector2(points[j].x,points[j].z));
                    return points;
                }
                lanesOut.Add(new Lane(r,true,k,LanePoints(true)));
                if(!r.OneWay)lanesOut.Add(new Lane(r,false,k,LanePoints(false)));
            }
        }
        var incoming=new Dictionary<string,List<Lane>>();var outgoing=new Dictionary<string,List<Lane>>();
        foreach(var lane in lanesOut){Register(incoming,lane.End,lane);Register(outgoing,lane.Start,lane);}
        var movements=new List<Movement>();
        foreach(var pair in incoming)if(outgoing.TryGetValue(pair.Key,out List<Lane> next))
            foreach(var from in pair.Value)foreach(var to in next)
                if(Permitted(from,to,ends[pair.Key].Count==2,out Turn turn))
                    movements.Add(new Movement(from,to,turn,Rule(from,to),Connect(from,to)));
        return new Network(roads,lanesOut,movements);
    }
    static partial void AddAdditionalRoads(List<Spec> specs);
    private static void ExtendResidential(List<Vector3> p,bool start)
    {
        int i=start?0:p.Count-1;Vector3 v=p[i];
        if(Mathf.Abs(v.x+1993f)<.01f)v.x=-2000f;else if(Mathf.Abs(v.x+1007f)<.01f)v.x=-1000f;
        else if(Mathf.Abs(v.z-1007f)<.01f)v.z=1000f;else if(Mathf.Abs(v.z-1993f)<.01f)v.z=2000f;else return;
        if(start)p.Insert(0,v);else p.Add(v);
    }
    private static void AddMotorway(List<Spec> specs)
    {
        var graph=NeonPhase5A3RoadGraph.Build();
        foreach(var road in graph.Roads)if(road.Layer==NeonPhase5A3RoadGraph.Layer.Motorway)
        {
            bool ramp=road.Id.Contains(":ramp:"),east=road.Id=="p5a3:motorway:east"||(ramp&&road.Id.Split(':')[4]=="east");int side=east?-1:1;
            if(!ramp)
            {
                // The inventory centre includes the hard shoulder. Traffic follows the mean of the actual painted lanes.
                var middle=new Vector3[road.Centerline.Count];for(int i=0;i<middle.Length;i++)middle[i]=(NeonPhase5A3Highway.LanePoint(road.Centerline[i].x,side,0)+NeonPhase5A3Highway.LanePoint(road.Centerline[i].x,side,1))*.5f;
                var main=Add(specs,road.Id,middle,road.Width,2,true,RoadKind.Motorway,-1.875f,3.75f);
                for(float x=NeonPhase5A3Highway.StartX+500;x<NeonPhase5A3Highway.EndX-100;x+=500){SampleAtX(main.Points,x,out float distance);main.Cuts.Add(distance);}continue;
            }
            var p=Copy(road.Centerline);bool entry=road.Id.EndsWith(":entry",StringComparison.Ordinal);int port=entry?0:p.Length-1,merge=entry?p.Length-1:0;
            float axis=p[port].x<0?-2000:1000;RegisterGroundPort(specs,p[port],V(axis,p[port].z));
            Add(specs,road.Id,p,7,1,true,RoadKind.Ramp,0,3.5f);RegisterMotorwayPort(specs,east,p[merge]);
        }
        foreach(int side in new[]{-1,1})foreach(bool entry in new[]{true,false})
        {
            bool east=side<0;float x=entry?(east?NeonPhase5A3Highway.StartX:NeonPhase5A3Highway.EndX):(east?NeonPhase5A3Highway.EndX:NeonPhase5A3Highway.StartX);
            Vector3 motorway=NeonPhase5A3Highway.LanePoint(x,side,1);float direction=(east?1:-1)*(entry?1:-1),axis=entry?(east?-4000:4000):(east?4000:-4000);
            Vector3 ground=V(axis+direction*3.5f,motorway.z+direction*(entry?-20:20)),a=entry?ground:motorway,b=entry?motorway:ground;
            Vector3 ta=entry?Vector3.forward*direction:Vector3.right*(east?1:-1),tb=entry?Vector3.right*(east?1:-1):Vector3.forward*direction;
            float k=Vector3.Distance(a,b)*.48f;var p=new Vector3[33];for(int i=0;i<p.Length;i++){float t=i/32f,u=1-t;p[i]=u*u*u*a+3*u*u*t*(a+ta*k)+3*u*t*t*(b-tb*k)+t*t*t*b;}
            Add(specs,"autobahn20:terminal:"+(east?"east":"west")+(entry?":entry":":exit"),p,7,1,true,RoadKind.Ramp,0,3.5f);
            RegisterMotorwayPort(specs,east,motorway);RegisterGroundPort(specs,ground,V(axis,ground.z));
        }
        // Existing forecourt/apron and the measured public metre, ordered outbound for origin snapping.
        var workshop=NeonExactPoiLayout.Enabled?new List<Vector3>(NeonExactPoiLayout.WorkshopAccessPoints):new List<Vector3>{NeonTuningWorkshop.BayCenter,new Vector3(-30,.09f,-90)};
        if(!NeonExactPoiLayout.Enabled)
        {
            for(int i=1;i<=40;i++){float t=i/40f,u=1-t;workshop.Add(u*u*u*new Vector3(-30,.09f,-90)+3*u*u*t*new Vector3(-22,.09f,-90)+3*u*t*t*new Vector3(-23,.09f,-75)+t*t*t*new Vector3(-15,.09f,-75));}
            workshop.Add(new Vector3(-8,.09f,-75));workshop.Add(V(-7,-75));workshop.Add(V(0,-75));
        }
        Add(specs,"access:workshop",workshop,9,1,false,RoadKind.Access,1.5f,3f);
        if(NeonExactPoiLayout.Enabled)Add(specs,"access:home",NeonExactPoiLayout.HomeAccessPoints,8,1,false,RoadKind.Access,1.5f,3f);
        if(NeonExactPoiLayout.Enabled)
        {
            Add(specs,"access:fontanelles",NeonExactPoiLayout.FontanellesAccessPoints,8,1,false,RoadKind.Access,1.5f,3f);
            Add(specs,"access:meditation",NeonExactPoiLayout.MeditationAccessPoints,7.8f,1,false,RoadKind.Access,1.5f,3f);
        }
    }
    private static void RegisterMotorwayPort(List<Spec> specs,bool east,Vector3 p)
    {
        Spec main=specs.Find(s=>s.Id=="p5a3:motorway:"+(east?"east":"west"));Vector3 centre=SampleAtX(main.Points,p.x,out float station);main.Cuts.Add(station);
        motorwayAnchors.Add(new Anchor{Position=p,Target=centre});motorwayAnchors.Add(new Anchor{Position=centre,Target=centre});
    }
    private static void RegisterGroundPort(List<Spec> specs,Vector3 physical,Vector3 centre)
    {
        motorwayAnchors.Add(new Anchor{Position=physical,Target=centre});motorwayAnchors.Add(new Anchor{Position=centre,Target=centre});
        foreach(var s in specs)
        {
            if(s.Kind==RoadKind.Ramp||s.Kind==RoadKind.Motorway||s.Points.Length!=2)continue;Vector3 a=s.Points[0],d=s.Points[1]-a;
            float t=Vector3.Dot(centre-a,d)/d.sqrMagnitude;if(t>0&&t<1&&Vector3.Distance(a+d*t,centre)<.03f)s.Cuts.Add(t*d.magnitude);
        }
    }
    private struct Anchor { public Vector3 Position,Target; }
    private static readonly List<Anchor> motorwayAnchors=new List<Anchor>();
    private static readonly List<Vector3> canonicalNodes=new List<Vector3>();
    private static string KeyAt(Vector3 p)
    {
        foreach(var anchor in motorwayAnchors)if(Vector3.Distance(p,anchor.Position)<.05f){p=anchor.Target;break;}
        // Arc-length slicing accumulates sub-centimetre floating-point error.
        // Compare authored endpoints with tolerance before assigning identity,
        // rather than dropping a connection at a rounding-cell boundary.
        foreach(Vector3 node in canonicalNodes)if(Vector3.Distance(p,node)<.05f)return Key(node);
        canonicalNodes.Add(p);return Key(p);
    }
    private static Vector3 SampleAtX(Vector3[] p,float x,out float station)
    {
        station=0f;double accumulated=0;
        for(int i=1;i<p.Length;i++)
        {
            float d=Vector3.Distance(p[i-1],p[i]);
            if((x-p[i-1].x)*(x-p[i].x)<=0f){float t=(x-p[i-1].x)/(p[i].x-p[i-1].x);station=(float)(accumulated+d*t);return Vector3.Lerp(p[i-1],p[i],t);}
            accumulated+=d;
        }
        throw new InvalidOperationException("Motorway station outside road");
    }
    private static void SplitAtGroundJunctions(List<Spec> specs)
    {
        // Only straight ground axes are split spatially. Curves, hairpins and
        // overpasses are never connected merely because their X/Z overlaps.
        foreach(var line in specs)
        {
            if(line.Points.Length!=2||line.Kind==RoadKind.Ramp||line.Kind==RoadKind.Motorway)continue;
            Vector3 a=line.Points[0],d=line.Points[1]-a;
            foreach(var other in specs)
            {
                if(other==line||other.Kind==RoadKind.Motorway)continue;
                foreach(int end in new[]{0,other.Points.Length-1})
                {
                    Vector3 p=other.Points[end];float t=Vector3.Dot(p-a,d)/d.sqrMagnitude;
                    if(t>0f&&t<1f&&Vector3.Distance(a+d*t,p)<.03f)line.Cuts.Add(t*d.magnitude);
                }
                if(other.Points.Length!=2||other.Kind==RoadKind.Ramp)continue;
                Vector3 b=other.Points[0],e=other.Points[1]-b;
                float cross=d.x*e.z-d.z*e.x;if(Mathf.Abs(cross)<.001f)continue;
                float t0=((b.x-a.x)*e.z-(b.z-a.z)*e.x)/cross;
                float u=((b.x-a.x)*d.z-(b.z-a.z)*d.x)/cross;
                if(t0>0f&&t0<1f&&u>=0f&&u<=1f&&Mathf.Abs((a+d*t0).y-(b+e*u).y)<.03f)line.Cuts.Add(t0*d.magnitude);
            }
        }
    }
    private readonly struct CurvePort
    {
        public readonly Spec Road; public readonly Vector3 Point;
        public CurvePort(Spec road,Vector3 point){Road=road;Point=point;}
    }
    private static void SplitAtAuthoredCurvePorts(List<Spec> specs)
    {
        // A side road can end on a curved street between its sampled vertices.
        // Import that authored port at its measured 3D station. Merely crossing
        // X/Z paths never creates a junction, including circuit crossovers.
        const float cellSize=64f,tolerance=.045f;
        var ports=new Dictionary<Vector2Int,List<CurvePort>>();
        Vector2Int Cell(Vector3 p)=>new Vector2Int(Mathf.FloorToInt(p.x/cellSize),Mathf.FloorToInt(p.z/cellSize));
        foreach(var road in specs)
        {
            if(road.Kind!=RoadKind.Street&&road.Kind!=RoadKind.Access)continue;
            foreach(int index in new[]{0,road.Points.Length-1})
            {
                var port=new CurvePort(road,road.Points[index]);var key=Cell(port.Point);
                if(!ports.TryGetValue(key,out var list))ports.Add(key,list=new List<CurvePort>());
                list.Add(port);
            }
        }
        foreach(var road in specs)
        {
            if(road.Points.Length<=2||road.Kind!=RoadKind.Street)continue;
            double station=0,total=StationLength(road.Points);
            for(int i=1;i<road.Points.Length;i++)
            {
                Vector3 a=road.Points[i-1],d=road.Points[i]-a;float length=d.magnitude;
                double segmentStation=station;station+=length;
                if(length<.00001f)continue;
                var lo=Cell(Vector3.Min(a,road.Points[i])-new Vector3(tolerance,0,tolerance));
                var hi=Cell(Vector3.Max(a,road.Points[i])+new Vector3(tolerance,0,tolerance));
                for(int z=lo.y;z<=hi.y;z++)for(int x=lo.x;x<=hi.x;x++)
                    if(ports.TryGetValue(new Vector2Int(x,z),out var nearby))foreach(var port in nearby)
                    {
                        if(port.Road==road)continue;
                        float t=Mathf.Clamp01(Vector3.Dot(port.Point-a,d)/(length*length));
                        double cut=segmentStation+(double)t*length;
                        if(cut<=.05f||cut>=total-.05f||(port.Point-a-d*t).sqrMagnitude>tolerance*tolerance)continue;
                        road.Cuts.Add((float)cut);
                    }
            }
        }
    }
    private static void Register<T>(Dictionary<string,List<T>> map,string key,T value)
    { if(!map.TryGetValue(key,out List<T> list))map.Add(key,list=new List<T>());list.Add(value); }
    private static float Cut(Road r,string node,Dictionary<string,List<Road>> ends)
    {
        List<Road> arms=ends[node];
        if(r.Kind==RoadKind.Motorway&&arms.Count<2)return 6f; // existing terminal barriers stay closed
        if(arms.Count<2)return 0f;
        if(r.Kind==RoadKind.Motorway)return 50f;
        if(r.Kind==RoadKind.Ramp)return 0f;
        if(!NeonMapRebuildMode.Enabled&&node==Key(V(0,100)))return 14f; // matches existing signal stop lines and AI StopDistance
        Vector3 Away(Road road)=>road.Start==node?Tangent(road.Points,false):-Tangent(road.Points,true);
        if(arms.Count==2&&arms[0].SourceId==arms[1].SourceId&&r.Kind==RoadKind.Street&&r.LaneCount>1)return 20f;
        if(arms.Count==2&&Vector3.Dot(Away(arms[0]),Away(arms[1]))<-.999f)return 0f;
        float cut=12f;bool authored=true;
        foreach(var arm in arms)
        {
            cut=Mathf.Max(cut,arm.Width*.5f+5f);
            authored&=arm.SourceId.StartsWith("p5a:",StringComparison.Ordinal)||arm.SourceId.StartsWith("p5a3:res:",StringComparison.Ordinal);
        }
        // Match the existing irregular junction envelopes, including acute
        // corners; ordinary rectangular street intersections need shorter cuts.
        if(authored)
        {
            foreach(var arm in arms)cut=Mathf.Max(cut,arm.Width*1.35f);
            for(int i=0;i<arms.Count;i++)for(int j=i+1;j<arms.Count;j++)
            {
                float angle=Vector3.Angle(Away(arms[i]),Away(arms[j]))*Mathf.Deg2Rad;
                if(angle>.08f)cut=Mathf.Max(cut,Mathf.Max(arms[i].Width,arms[j].Width)*.5f/Mathf.Tan(angle*.5f)*1.2f+1f);
            }
        }
        return cut;
    }
    public static Movement FindMovement(Network network,Vector3 junction,Vector3 incoming,Turn turn)
    {
        string node=Key(junction);
        foreach(var m in network.Movements)
            if(m.From.End==node&&m.Direction==turn&&Vector3.Dot(Tangent(m.From.Points,true),incoming)>.99f)return m;
        return null;
    }
    private static Vector3[] Offset(Vector3[] p,bool forward,float offset)
    {
        var points=new Vector3[p.Length];
        for(int i=0;i<p.Length;i++)
        {
            int n=forward?i:p.Length-1-i;
            Vector3 tangent=p[Mathf.Min(p.Length-1,n+1)]-p[Mathf.Max(0,n-1)];if(!forward)tangent=-tangent;
            points[i]=p[n]+Right(tangent)*offset;
        }
        return points;
    }
    private static bool Permitted(Lane from,Lane to,bool midBlock,out Turn turn)
    {
        turn=Turn.Straight;if(from.Road==to.Road)return ExactClosedLaneContinuation(from,to);
        Vector3 a=Tangent(from.Points,true),b=Tangent(to.Points,false);
        float angle=Mathf.Atan2(Vector3.Cross(a,b).y,Vector3.Dot(a,b))*Mathf.Rad2Deg;
        if(Mathf.Abs(angle)>150f)return false; // no U-turn shortcuts or opposite ramps
        if(midBlock&&from.Road.Kind==RoadKind.Street&&from.Road.LaneCount>1&&from.Road.SourceId==to.Road.SourceId&&from.Forward==to.Forward)
        {
            if(from.Index!=to.Index)turn=Turn.LaneChange;
            return true;
        }
        bool fm=from.Road.Kind==RoadKind.Motorway,tm=to.Road.Kind==RoadKind.Motorway;
        if(fm||tm)
        {
            if(fm&&tm)
            {
                if(from.Road.SourceId!=to.Road.SourceId)return false;
                if(from.Index!=to.Index)turn=Turn.LaneChange;
                return true;
            }
            Lane main=fm?from:to;Lane ramp=fm?to:from;
            if(ramp.Road.Kind!=RoadKind.Ramp||main.Index!=main.Road.LaneCount-1)return false;
            bool entry=ramp.Road.SourceId.EndsWith(":entry",StringComparison.Ordinal);
            if(entry!=tm)return false;
            turn=tm?Turn.Merge:Turn.Diverge;return Vector3.Dot(a,b)>.85f;
        }
        turn=angle>25f?Turn.Right:angle< -25f?Turn.Left:Turn.Straight;
        if(turn==Turn.Left&&from.Index!=0)return false;
        if(turn==Turn.Right&&from.Index!=from.Road.LaneCount-1)return false;
        int target=turn==Turn.Left?0:turn==Turn.Right?to.Road.LaneCount-1:Mathf.Min(from.Index,to.Road.LaneCount-1);
        return to.Index==target;
    }
    private static Priority Rule(Lane a,Lane b)
    {
        if(a.Road.SourceId==b.Road.SourceId&&a.Forward==b.Forward&&a.Index!=b.Index)return Priority.LaneChangeYield;
        if(a.Road.Kind==RoadKind.Motorway&&b.Road.Kind==RoadKind.Motorway&&a.Index!=b.Index)return Priority.LaneChangeYield;
        if(b.Road.Kind==RoadKind.Motorway&&a.Road.Kind==RoadKind.Ramp)return Priority.MergeYield;
        if(a.Road.Kind==RoadKind.Roundabout)return Priority.Circulating;
        if(b.Road.Kind==RoadKind.Roundabout)return Priority.YieldToCirculating;
        if(a.Road.Kind==RoadKind.Access)return Priority.PublicRoad;
        if(a.Road.Kind==RoadKind.Ramp&&b.Road.Kind==RoadKind.Street)return Priority.PublicRoad;
        if(!NeonMapRebuildMode.Enabled&&a.End==Key(V(0,100)))return Priority.Signal;
        return Priority.RightBeforeLeft;
    }
    private static Vector3[] Connect(Lane from,Lane to)
    {
        if(ExactClosedLaneContinuation(from,to))return ExactClosedContinuationPoints(from);
        Vector3 a=from.Points[from.Points.Count-1],b=to.Points[0];float distance=Vector3.Distance(a,b);
        if(distance<.02f)return new[]{a,b};
        float handle=distance*.55f;Vector3 ta=Tangent(from.Points,true),tb=Tangent(to.Points,false);
        Vector3 c=a+ta*handle,d=b-tb*handle;
        float cross=ta.x*tb.z-ta.z*tb.x;
        if(Mathf.Abs(cross)>.1f)
        {
            Vector3 delta=b-a;
            float incoming=(delta.x*tb.z-delta.z*tb.x)/cross,outgoing=(ta.x*delta.z-ta.z*delta.x)/cross;
            // Tangent-ray intersection keeps tight turns inside the union of
            // the carriageways instead of cutting across grass or sidewalks.
            if(incoming>0f&&outgoing>0f&&incoming<distance*3f&&outgoing<distance*3f)
            {c=a+ta*incoming;d=b-tb*outgoing;}
        }
        int count=Mathf.Max(4,Mathf.CeilToInt(distance/1.5f));var p=new Vector3[count+1];
        for(int i=0;i<=count;i++)
        {
            float t=i/(float)count,u=1f-t;p[i]=u*u*u*a+3*u*u*t*c+3*u*t*t*d+t*t*t*b;
            if((from.Road.Kind==RoadKind.Motorway||to.Road.Kind==RoadKind.Motorway)&&p[i].x>=NeonPhase5A3Highway.StartX&&p[i].x<=NeonPhase5A3Highway.EndX&&Mathf.Abs(p[i].z-NeonPhase5A3Highway.CenterZ(p[i].x))<=NeonPhase5A3Highway.Edge)
                p[i].y=NeonPhase5A3Highway.HighwayY(p[i].x);
            if(NeonExactRoadWorld.Enabled&&(from.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)||to.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)))
                p[i].y=NeonExactRoadWorld.Height(new Vector2(p[i].x,p[i].z));
        }
        p[0]=a;p[count]=b;
        return p;
    }
}
