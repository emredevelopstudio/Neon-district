using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Additive 3D inventory on top of the unchanged 5A.2 partial graph. All
/// transitions are structural candidates: they are NOT approved AI manoeuvres.
/// Legacy edges are not renamed or mutated; ports attach to a position on an edge.
/// </summary>
public static class NeonPhase5A3RoadGraph
{
    public enum Layer { Ground, Residential, Mountain, Motorway, Bridge }
    public enum AttachmentKind { TwoWay, Entrance, Exit }
    public sealed class Node
    {
        public readonly string Id; public readonly Vector3 Position; public readonly Layer Layer; public readonly bool ClosedEnd;
        internal Node(string id,Vector3 p,Layer layer,bool closed=false){Id=id;Position=p;Layer=layer;ClosedEnd=closed;}
    }
    public sealed class Road
    {
        public readonly string Id; public readonly Layer Layer; public readonly float Width;
        public readonly IReadOnlyList<Vector3> Centerline; public readonly bool OneWay;
        internal Road(string id,Layer layer,float width,bool oneWay,Vector3[] points)
        {Id=id;Layer=layer;Width=width;OneWay=oneWay;Centerline=Array.AsReadOnly(points);}
    }
    public sealed class Lane
    {
        public readonly string Id,RoadId,StartNodeId,EndNodeId;public readonly float Width;
        public readonly IReadOnlyList<Vector3> Centerline;
        internal Lane(string id,string road,string a,string b,float width,Vector3[] points)
        {Id=id;RoadId=road;StartNodeId=a;EndNodeId=b;Width=width;Centerline=Array.AsReadOnly(points);}
    }
    public sealed class AxisAttachment
    {
        public readonly string Id,NewNodeId,LegacyAnchorNodeId,LegacyRoadId,NewRoadId;
        public readonly Vector3 PortPosition,LegacyAxisPosition;public readonly float LegacyFraction;
        public readonly AttachmentKind Kind;
        /// <summary>Right-hand legacy approach/exit heading; zero for older two-way references.</summary>
        public Vector3 RequiredLegacyHeading
        {
            get
            {
                if(!NewRoadId.Contains(":ramp:"))return Vector3.zero;
                float side=PortPosition.z>NeonPhase5A3Highway.CenterZ(PortPosition.x)?1:-1;
                return Vector3.forward*side*(Kind==AttachmentKind.Exit?1:-1);
            }
        }
        public bool IsValidatedTrafficRule=>false;
        internal AxisAttachment(string id,string n,string a,string road,string source,Vector3 port,Vector3 axis,float fraction,AttachmentKind kind)
        {Id=id;NewNodeId=n;LegacyAnchorNodeId=a;LegacyRoadId=road;NewRoadId=source;PortPosition=port;LegacyAxisPosition=axis;LegacyFraction=fraction;Kind=kind;}
    }
    public sealed class TransitionCandidate
    {
        public readonly string Id,FromNodeId,ToNodeId,FromLaneId,ToLaneId,Description;
        public bool IsValidatedTrafficRule=>false;
        internal TransitionCandidate(string id,string from,string to,string description,string fromLane,string toLane){Id=id;FromNodeId=from;ToNodeId=to;Description=description;FromLaneId=fromLane;ToLaneId=toLane;}
    }
    public sealed class LaneChangeCandidate
    {
        public readonly string Id,FromLaneId,ToLaneId,StartNodeId,EndNodeId;
        public readonly IReadOnlyList<Vector3> Samples;
        public bool IsValidatedTrafficRule=>false;
        internal LaneChangeCandidate(string id,string from,string to,string a,string b,Vector3[] samples)
        {Id=id;FromLaneId=from;ToLaneId=to;StartNodeId=a;EndNodeId=b;Samples=Array.AsReadOnly(samples);}
    }
    public sealed class BridgeCrossing
    {
        public readonly string Id,UpperReferenceNodeId,LowerReferenceNodeId,LegacyRoadId;
        public readonly Vector3 Upper,Lower;
        public bool HasDirectConnection=>false;
        internal BridgeCrossing(string id,string u,string l,string road,Vector3 a,Vector3 b)
        {Id=id;UpperReferenceNodeId=u;LowerReferenceNodeId=l;LegacyRoadId=road;Upper=a;Lower=b;}
    }
    internal sealed class Station
    { public string NodeId;public float Fraction;public Station(string id,float t){NodeId=id;Fraction=t;} }
    public sealed class Graph
    {
        public readonly NeonPhase5A2WorldRoadGraph.Graph Legacy;
        public readonly IReadOnlyList<Node> Nodes;public readonly IReadOnlyList<Road> Roads;public readonly IReadOnlyList<Lane> Lanes;
        public readonly IReadOnlyList<AxisAttachment> Attachments;public readonly IReadOnlyList<TransitionCandidate> Candidates;
        public readonly IReadOnlyList<BridgeCrossing> Crossings;
        public readonly IReadOnlyList<LaneChangeCandidate> LaneChanges;
        private readonly Dictionary<string,List<string>> adjacency;
        public bool HasValidatedTrafficRules=>false;
        public string Coverage=>"5A.2 partial legacy plus 5A.3 residential, mountain and motorway geometry. Reachability includes unvalidated candidate turns; workshop/city omissions remain. Bridge references do not connect levels.";
        internal Graph(Composer c)
        {
            Legacy=c.Legacy;Nodes=c.Nodes.AsReadOnly();Roads=c.Roads.AsReadOnly();Lanes=c.Lanes.AsReadOnly();
            Attachments=c.Attachments.AsReadOnly();Candidates=c.Candidates.AsReadOnly();Crossings=c.Crossings.AsReadOnly();
            LaneChanges=c.LaneChanges.AsReadOnly();adjacency=c.MakeAdjacency();
        }
        /// <summary>Structural reachability ONLY, including candidate turns/merges without traffic or collision validation.</summary>
        public bool CanReachIncludingUnvalidatedTurns(string from,string to)
        {
            if(string.IsNullOrEmpty(from)||string.IsNullOrEmpty(to))return false;
            var valid=new HashSet<string>();foreach(var n in Legacy.Nodes)valid.Add(n.Id);foreach(var n in Nodes){if(n.ClosedEnd&&(n.Id==from||n.Id==to))return false;valid.Add(n.Id);}
            if(!valid.Contains(from)||!valid.Contains(to))return false;
            var q=new Queue<string>();var seen=new HashSet<string>();q.Enqueue(from);seen.Add(from);
            while(q.Count>0){string n=q.Dequeue();if(n==to)return true;if(!adjacency.TryGetValue(n,out List<string> next))continue;foreach(string k in next)if(seen.Add(k))q.Enqueue(k);}
            return false;
        }
    }
    internal sealed class Composer
    {
        public readonly NeonPhase5A2WorldRoadGraph.Graph Legacy=NeonPhase5A2WorldRoadGraph.Build();
        public readonly List<Node> Nodes=new List<Node>();public readonly List<Road> Roads=new List<Road>();public readonly List<Lane> Lanes=new List<Lane>();
        public readonly List<LaneChangeCandidate> LaneChanges=new List<LaneChangeCandidate>();
        public readonly List<AxisAttachment> Attachments=new List<AxisAttachment>();public readonly List<TransitionCandidate> Candidates=new List<TransitionCandidate>();public readonly List<BridgeCrossing> Crossings=new List<BridgeCrossing>();
        public readonly Dictionary<string,List<Station>> LaneStations=new Dictionary<string,List<Station>>();
        private readonly HashSet<string> nodeIds=new HashSet<string>(),roadIds=new HashSet<string>(),laneIds=new HashSet<string>();
        public void AddNode(string id,Vector3 p,Layer layer,bool closed=false)
        {if(!nodeIds.Add(id))throw new InvalidOperationException("Duplicate node: "+id);Nodes.Add(new Node(id,p,layer,closed));}
        public void AddRoad(string id,Layer layer,float width,bool oneWay,Vector3[] samples)
        {if(!roadIds.Add(id)||samples.Length<2)throw new InvalidOperationException("Invalid road: "+id);Roads.Add(new Road(id,layer,width,oneWay,samples));}
        public void AddLane(string id,string road,string a,string b,float width,Vector3[] samples)
        {if(!laneIds.Add(id)||samples.Length<2||!nodeIds.Contains(a)||!nodeIds.Contains(b))throw new InvalidOperationException("Invalid lane: "+id);Lanes.Add(new Lane(id,road,a,b,width,samples));}
        public void Candidate(string id,string a,string b,string description,string fromLane=null,string toLane=null){Candidates.Add(new TransitionCandidate(id,a,b,description,fromLane,toLane));}
        public NeonPhase5A2WorldRoadGraph.Road FindAxis(Vector3 p,out float fraction)
        {
            NeonPhase5A2WorldRoadGraph.Road found=null;fraction=0f;
            foreach(var road in Legacy.Roads)
            {
                if(road.Origin!=NeonPhase5A2WorldRoadGraph.Source.LegacyAxis)continue;
                Vector3 a=road.Centerline[0],b=road.Centerline[road.Centerline.Count-1],d=b-a;
                float t=Vector3.Dot(p-a,d)/d.sqrMagnitude;if(t<-.00001f||t>1.00001f)continue;
                if(Vector3.Distance(a+Mathf.Clamp01(t)*d,p)>.01f)continue;
                if(found==null||string.CompareOrdinal(road.Id,found.Id)<0){found=road;fraction=Mathf.Clamp01(t);}
            }
            if(found==null)throw new InvalidOperationException("No legacy axis for port "+p);return found;
        }
        public void Attach(string id,string newNode,string newRoad,Vector3 actualPort,Vector3 axisPosition,AttachmentKind kind)
        {
            var road=FindAxis(axisPosition,out float t);string axisNode=id+":axis";
            AddNode(axisNode,axisPosition,Layer.Ground);
            Attachments.Add(new AxisAttachment(id,newNode,axisNode,road.Id,newRoad,actualPort,axisPosition,t,kind));
            if(kind!=AttachmentKind.Exit)Candidate(id+":in",axisNode,newNode,"Legacy axis to new road; turn and lane transition not validated.");
            if(kind!=AttachmentKind.Entrance)Candidate(id+":out",newNode,axisNode,"New road to legacy axis; turn and lane transition not validated.");
        }
        public void AddStation(string lane,string node,float fraction)
        {if(!LaneStations.TryGetValue(lane,out List<Station> list))LaneStations.Add(lane,list=new List<Station>());list.Add(new Station(node,fraction));}
        private static void Link(Dictionary<string,List<string>> a,string from,string to)
        {if(!a.TryGetValue(from,out List<string> list))a.Add(from,list=new List<string>());if(!list.Contains(to))list.Add(to);}
        public Dictionary<string,List<string>> MakeAdjacency()
        {
            var a=new Dictionary<string,List<string>>();var legacyRoads=new Dictionary<string,NeonPhase5A2WorldRoadGraph.Road>();
            foreach(var r in Legacy.Roads)legacyRoads.Add(r.Id,r);
            foreach(var lane in Legacy.Lanes)
            {
                var stations=new List<Station>();var road=legacyRoads[lane.RoadId];
                bool forward=lane.StartNodeId==road.StartNodeId;
                foreach(var p in Attachments)if(p.LegacyRoadId==lane.RoadId&&(p.RequiredLegacyHeading==Vector3.zero||Vector3.Dot(p.RequiredLegacyHeading,(lane.Centerline[lane.Centerline.Count-1]-lane.Centerline[0]).normalized)>.9f))stations.Add(new Station(p.LegacyAnchorNodeId,forward?p.LegacyFraction:1f-p.LegacyFraction));
                stations.Sort((x,y)=>x.Fraction.CompareTo(y.Fraction));string current=lane.StartNodeId;
                foreach(var s in stations){Link(a,current,s.NodeId);current=s.NodeId;}Link(a,current,lane.EndNodeId);
            }
            foreach(var lane in Lanes)
            {
                string current=lane.StartNodeId;
                if(LaneStations.TryGetValue(lane.Id,out List<Station> stations))
                {stations.Sort((x,y)=>x.Fraction.CompareTo(y.Fraction));foreach(var s in stations){Link(a,current,s.NodeId);current=s.NodeId;}}
                Link(a,current,lane.EndNodeId);
            }
            foreach(var c in Candidates)Link(a,c.FromNodeId,c.ToNodeId);
            return a;
        }
    }
    private static Vector3[] Copy(IReadOnlyList<Vector3> p){var a=new Vector3[p.Count];for(int i=0;i<a.Length;i++)a[i]=p[i];return a;}
    private static float Smooth(float t){t=Mathf.Clamp01(t);return t*t*(3f-2f*t);}
    /// <summary>Candidate ramp centerline reproduces highway mesh strip parameters; revalidate if its generator changes.</summary>
    public static Vector3 RampPoint(float axis,int side,bool before,float t)
    {
        return NeonAutobahnConnections.Point(axis,side,before,t);
    }
    public static Graph Build()
    {
        var c=new Composer();AddResidential(c);AddMountain(c);AddHighway(c);AddCrossings(c);return new Graph(c);
    }
    private static void AddResidential(Composer c)
    {
        var net=NeonPhase5A3ResidentialRoads.Network;
        foreach(var n in net.Nodes)c.AddNode(n.Id,n.Position,Layer.Residential);
        foreach(var r in net.Roads)c.AddRoad(r.Id,Layer.Residential,r.Width,r.OneWay,Copy(r.Centerline));
        foreach(var l in net.Lanes)c.AddLane(l.Id,l.RoadId,l.StartNodeId,l.EndNodeId,NeonPhase5ARoadNetwork.LaneWidth,Copy(l.Centerline));
        foreach(var m in net.Movements)c.Candidate("p5a3:res:turn:"+m.IncomingLaneId+":"+m.OutgoingLaneId,m.NodeId,m.NodeId,"Residential lane turn candidate; not approved.",m.IncomingLaneId,m.OutgoingLaneId);
        foreach(var n in net.Nodes)if(n.Kind==NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort)
        {
            Vector3 p=n.Position,axis=p;
            if(n.Id.EndsWith(":w",StringComparison.Ordinal))axis.x=-2000f;
            else if(n.Id.EndsWith(":e",StringComparison.Ordinal))axis.x=-1000f;
            else if(n.Id.EndsWith(":s",StringComparison.Ordinal))axis.z=1000f;
            else if(n.Id.EndsWith(":n",StringComparison.Ordinal))axis.z=2000f;
            else throw new InvalidOperationException("Unknown residential port "+n.Id);
            string road=null;foreach(var r in net.Roads)if(r.StartNodeId==n.Id||r.EndNodeId==n.Id){road=r.Id;break;}
            if(road==null)throw new InvalidOperationException("No road at residential port "+n.Id);
            c.Attach("p5a3:attach:res:"+n.Id.Substring(n.Id.LastIndexOf(':')+1),n.Id,road,p,axis,AttachmentKind.TwoWay);
        }
    }
    private static Vector3 MountainEdge(float x)
    {
        var p=NeonPhase5A3MountainRoad.Centerline;
        for(int i=1;i<p.Count;i++)if((p[i-1].x<=x&&p[i].x>=x)||(p[i-1].x>=x&&p[i].x<=x))
        {float dx=p[i].x-p[i-1].x;if(Mathf.Abs(dx)>.001f)return Vector3.Lerp(p[i-1],p[i],(x-p[i-1].x)/dx);}
        throw new InvalidOperationException("Mountain edge not found "+x);
    }
    private static void AddMountain(Composer c)
    {
        const string a="p5a3:mountain:node:west",b="p5a3:mountain:node:east";
        c.AddNode(a,NeonPhase5A3MountainRoad.Start,Layer.Mountain);c.AddNode(b,NeonPhase5A3MountainRoad.End,Layer.Mountain);
        c.AddRoad(NeonPhase5A3MountainRoad.Id,Layer.Mountain,NeonPhase5A3MountainRoad.Width,false,Copy(NeonPhase5A3MountainRoad.Centerline));
        c.AddLane(NeonPhase5A3MountainRoad.Id+":f",NeonPhase5A3MountainRoad.Id,a,b,3.5f,NeonPhase5A3MountainRoad.GetLane(true));
        c.AddLane(NeonPhase5A3MountainRoad.Id+":r",NeonPhase5A3MountainRoad.Id,b,a,3.5f,NeonPhase5A3MountainRoad.GetLane(false));
        c.Attach("p5a3:attach:mountain:w",a,NeonPhase5A3MountainRoad.Id,MountainEdge(3007f),NeonPhase5A3MountainRoad.Start,AttachmentKind.TwoWay);
        c.Attach("p5a3:attach:mountain:e",b,NeonPhase5A3MountainRoad.Id,MountainEdge(3993f),NeonPhase5A3MountainRoad.End,AttachmentKind.TwoWay);
    }
    private static void AddHighway(Composer c)
    {
        const float start=NeonPhase5A3Highway.StartX,end=NeonPhase5A3Highway.EndX;
        foreach(int side in new[]{-1,1})
        {
            bool east=side<0;string direction=east?"east":"west",roadId="p5a3:motorway:"+direction;
            int count=Mathf.CeilToInt((end-start)/10f)+1;var center=new Vector3[count];
            for(int i=0;i<count;i++){float x=Mathf.Lerp(east?start:end,east?end:start,i/(float)(count-1));center[i]=new Vector3(x,NeonPhase5A3Highway.HighwayY(x),NeonPhase5A3Highway.CenterZ(x)+side*(1f+NeonPhase5A3Highway.Edge)*.5f);}
            c.AddRoad(roadId,Layer.Motorway,10.75f,true,center);
            for(int k=0;k<2;k++)
            {
                string laneId=roadId+":lane:"+k,a=laneId+":start",b=laneId+":end";var samples=new Vector3[count];
                for(int i=0;i<count;i++){float x=Mathf.Lerp(east?start:end,east?end:start,i/(float)(count-1));samples[i]=NeonPhase5A3Highway.LanePoint(x,side,k);}
                c.AddNode(a,samples[0],Layer.Motorway);c.AddNode(b,samples[count-1],Layer.Motorway);
                Vector3 pa=samples[0],pb=samples[count-1];
                c.Attach(laneId+":terminal:start",a,roadId,pa,new Vector3(east?-4000f:4000f,NeonOpenWorldRoads.RoadHeight,pa.z),AttachmentKind.Entrance);
                c.Attach(laneId+":terminal:end",b,roadId,pb,new Vector3(east?4000f:-4000f,NeonOpenWorldRoads.RoadHeight,pb.z),AttachmentKind.Exit);
                c.AddLane(laneId,roadId,a,b,3.75f,samples);
            }
        }
        foreach(int side in new[]{-1,1})for(int x=-3500;x<=3500;x+=500)for(int source=0;source<2;source++)
        {
            bool east=side<0;string road="p5a3:motorway:"+(east?"east":"west"),from=road+":lane:"+source,to=road+":lane:"+(1-source);
            string id="p5a3:change:"+(east?"east":"west")+":"+x+":"+source,a=id+":from",b=id+":to";
            var points=new Vector3[33];for(int i=0;i<points.Length;i++)points[i]=NeonAutobahnConnections.ChangeLane(x,side,source,i/32f);
            c.AddNode(a,points[0],Layer.Motorway);c.AddNode(b,points[32],Layer.Motorway);
            c.AddStation(from,a,(east?points[0].x-start:end-points[0].x)/(end-start));c.AddStation(to,b,(east?points[32].x-start:end-points[32].x)/(end-start));
            c.Candidate(id,a,b,"Forward-only 160 m same-carriageway lane-change candidate; no AI traffic certification.",from,to);
            c.LaneChanges.Add(new LaneChangeCandidate(id,from,to,a,b,points));
        }
        foreach(float axis in new[]{-2000f,1000f})foreach(int side in new[]{-1,1})foreach(bool before in new[]{true,false})
        {
            bool east=side<0,entry=east?!before:before;string direction=east?"east":"west";
            string name=(axis<0?"west":"east")+":"+direction+":"+(entry?"entry":"exit");
            string roadId="p5a3:motorway:ramp:"+name,laneId=roadId+":lane",from=roadId+":from",to=roadId+":to";
            const int count=181;var samples=new Vector3[count];for(int i=0;i<count;i++)samples[i]=RampPoint(axis,side,before,east?i/(float)(count-1):1f-i/(float)(count-1));
            c.AddNode(from,samples[0],Layer.Motorway);c.AddNode(to,samples[count-1],Layer.Motorway);
            c.AddRoad(roadId,Layer.Motorway,7f,true,(Vector3[])samples.Clone());c.AddLane(laneId,roadId,from,to,3.5f,samples);
            string port=entry?from:to,merge=entry?to:from;Vector3 actual=entry?samples[0]:samples[count-1];
            Vector3 axisPosition=new Vector3(axis,NeonOpenWorldRoads.RoadHeight,actual.z);
            c.Attach("p5a3:attach:ramp:"+name,port,roadId,actual,axisPosition,entry?AttachmentKind.Entrance:AttachmentKind.Exit);
            float x=before?axis-NeonAutobahnConnections.Reach:axis+NeonAutobahnConnections.Reach;string outer="p5a3:motorway:"+direction+":lane:1",station=outer+":merge:"+name;
            c.AddNode(station,NeonPhase5A3Highway.LanePoint(x,side,1),Layer.Motorway);
            c.AddStation(outer,station,east?(x-start)/(end-start):(end-x)/(end-start));
            if(entry)c.Candidate(roadId+":merge",merge,station,"Ramp to outer motorway lane; geometric lane-change trajectory is not validated.",laneId,outer);
            else c.Candidate(roadId+":diverge",station,merge,"Outer motorway lane to ramp; geometric lane-change trajectory is not validated.",outer,laneId);
        }
    }
    private static void AddCrossings(Composer c)
    {
        foreach(float axis in new[]{-3000f,-2000f,-1000f,0f,1000f,2000f,3000f})
        {
            string id="p5a3:bridge:"+axis.ToString("F0",System.Globalization.CultureInfo.InvariantCulture),upper=id+":upper",lower=id+":lower";
            var above=new Vector3(axis,NeonPhase5A3Highway.HighwayY(axis),NeonPhase5A3Highway.CenterZ(axis));
            var below=new Vector3(axis,NeonOpenWorldRoads.RoadHeight,above.z);
            var legacy=c.FindAxis(below,out _);c.AddNode(upper,above,Layer.Bridge);c.AddNode(lower,below,Layer.Ground);
            c.Crossings.Add(new BridgeCrossing(id,upper,lower,legacy.Id,above,below));
        }
    }
}
