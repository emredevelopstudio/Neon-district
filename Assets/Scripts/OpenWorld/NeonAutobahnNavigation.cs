using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Directed player routes over existing road inventories; never registers untested AI movements.</summary>
public sealed class NeonAutobahnNavigation
{
    sealed class Node { public string Id;public Vector3 P;public readonly List<Edge> Next=new List<Edge>(); }
    sealed class Edge { public Node A,B;public List<Vector3> Points;public float Length; }
    sealed class Arm { public string Id,Joint;public Vector3 P,Direction;public int Index;public bool Outer,City; }
    readonly Dictionary<string,Node> nodes=new Dictionary<string,Node>();readonly List<Edge> edges=new List<Edge>();
    readonly List<Vector3> route=new List<Vector3>();readonly List<Arm> incoming=new List<Arm>(),outgoing=new List<Arm>();
    readonly Dictionary<string,List<KeyValuePair<float,string>>> extra=new Dictionary<string,List<KeyValuePair<float,string>>>();
    public IReadOnlyList<Vector3> Route=>route;
    public float Length { get; private set; }
    static string Joint(Vector3 p)=>Mathf.RoundToInt(p.x*100)+","+Mathf.RoundToInt(p.y*100)+","+Mathf.RoundToInt(p.z*100);
    void Station(string lane,float fraction,string id,Vector3 p)
    {AddNode(id,p);if(!extra.TryGetValue(lane,out var list))extra[lane]=list=new List<KeyValuePair<float,string>>();list.Add(new KeyValuePair<float,string>(Mathf.Clamp01(fraction),id));}
    void SurfaceLane(string id,IReadOnlyList<Vector3> points,Vector3 a,Vector3 b,int index=0,bool outer=true,bool city=false)
    {
        float length=PolylineLength(points),trim=city?0f:Mathf.Min(12f,length*.20f)/Mathf.Max(.001f,length);
        var line=Slice(points,trim,1-trim);if(line.Count<2)return;
        string start=id+":nav:start",end=id+":nav:end";AddNode(start,line[0]);AddNode(end,line[line.Count-1]);
        Vector3 da=(points[1]-points[0]).normalized,db=(points[points.Count-1]-points[points.Count-2]).normalized;
        outgoing.Add(new Arm{Id=start,Joint=Joint(a),P=line[0],Direction=da,Index=index,Outer=outer,City=city});
        incoming.Add(new Arm{Id=end,Joint=Joint(b),P=line[line.Count-1],Direction=db,Index=index,Outer=outer,City=city});
        var stations=new List<KeyValuePair<float,string>>{new KeyValuePair<float,string>(0,start),new KeyValuePair<float,string>(1,end)};
        if(extra.TryGetValue(id,out var list))foreach(var st in list)if(st.Key>=trim&&st.Key<=1-trim)stations.Add(new KeyValuePair<float,string>((st.Key-trim)/(1-2*trim),st.Value));
        AddSplitLane(stations,line);
    }
    static bool InCity(Vector3 p)=>Mathf.Abs(p.x)<=1000.01f&&Mathf.Abs(p.z)<=1000.01f;
    public NeonAutobahnNavigation()
    {
        var graph=NeonPhase5A3RoadGraph.Build();var city=NeonDowntown11Graph.Build();
        var sourceNodes=new Dictionary<string,Vector3>();foreach(var n in graph.Legacy.Nodes)sourceNodes[n.Id]=n.Position;
        foreach(var n in graph.Nodes)AddNode(n.Id,n.Position);
        var sourceRoads=new Dictionary<string,NeonPhase5A2WorldRoadGraph.Road>();foreach(var r in graph.Legacy.Roads)sourceRoads[r.Id]=r;
        // Ramp ports split only the legacy lane whose heading matches the actual tangential join.
        foreach(var lane in graph.Legacy.Lanes)
        {
            Vector3 heading=(lane.Centerline[lane.Centerline.Count-1]-lane.Centerline[0]).normalized;
            foreach(var a in graph.Attachments)
            {
                if(a.LegacyRoadId!=lane.RoadId)continue;
                if(a.Id.Contains(":terminal:"))
                {
                    bool east=a.NewRoadId.EndsWith("east",StringComparison.Ordinal),entry=a.Kind==NeonPhase5A3RoadGraph.AttachmentKind.Entrance;
                    float terminalDirection=(east?1:-1)*(entry?1:-1);if(heading.z*terminalDirection<.9f)continue;
                    var r=sourceRoads[lane.RoadId];Vector3 port=a.PortPosition;port.x=a.LegacyAxisPosition.x+terminalDirection*3.5f;port.z+=terminalDirection*(entry?-20:20);
                    Vector3 roadDelta=r.Centerline[r.Centerline.Count-1]-r.Centerline[0];float terminalFraction=Vector3.Dot(port-r.Centerline[0],roadDelta)/roadDelta.sqrMagnitude;
                    string id=a.NewNodeId+":public";Station(lane.Id,lane.StartNodeId==r.StartNodeId?terminalFraction:1-terminalFraction,id,port);
                    Vector3 travel=Vector3.right*(east?1:-1);if(entry)AddEdge(id,a.NewNodeId,Curve(port,a.PortPosition,heading,travel));else AddEdge(a.NewNodeId,id,Curve(a.PortPosition,port,travel,heading));continue;
                }
                if(!a.Id.StartsWith("p5a3:attach:ramp:",StringComparison.Ordinal))
                {
                    if(a.Kind!=NeonPhase5A3RoadGraph.AttachmentKind.TwoWay)continue;
                    float oldFraction=lane.StartNodeId==sourceRoads[lane.RoadId].StartNodeId?a.LegacyFraction:1-a.LegacyFraction;
                    Station(lane.Id,oldFraction,a.LegacyAnchorNodeId,a.LegacyAxisPosition);continue;
                }
                bool north=a.PortPosition.z>NeonPhase5A3Highway.CenterZ(a.PortPosition.x);float desired=(north?1:-1)*(a.Kind==NeonPhase5A3RoadGraph.AttachmentKind.Exit?1:-1);
                if(heading.z*desired<.9f)continue;
                float f=lane.StartNodeId==sourceRoads[lane.RoadId].StartNodeId?a.LegacyFraction:1-a.LegacyFraction;
                Station(lane.Id,f,a.NewNodeId,a.PortPosition);
            }
        }
        // Resolve the public driveway positions on the measured original surfaces.
        if(!NeonExactPoiLayout.Enabled)
        {
            AddAccessStation(city,new Vector3(-7.75f,.030f,2f),"villa");
            AddAccessStation(city,new Vector3(-8f,.1f,-75f),"werkstatt");
        }
        foreach(var lane in graph.Legacy.Lanes)
        {
            var r=sourceRoads[lane.RoadId];if(InCity(sourceNodes[lane.StartNodeId])&&InCity(sourceNodes[lane.EndNodeId]))continue;
            SurfaceLane(lane.Id,lane.Centerline,sourceNodes[lane.StartNodeId],sourceNodes[lane.EndNodeId]);
        }
        var cn=new Dictionary<string,Vector3>();foreach(var n in city.Nodes)cn[n.Id]=n.Position;
        var cl=new Dictionary<string,NeonDowntown11Graph.Lane>();var maxIndex=new Dictionary<string,int>();
        foreach(var l in city.Lanes){cl[l.Id]=l;string k=l.RoadId+":"+l.FollowsRoadDirection;maxIndex[k]=Mathf.Max(maxIndex.TryGetValue(k,out int old)?old:0,l.IndexFromCenter);}
        var runs=new Dictionary<string,NeonDowntown11Graph.LaneRun>();foreach(var run in city.LaneRuns)runs[run.Id]=run;
        foreach(var turn in city.TurnCandidates)
        {
            var geometry=turn.Geometry;if(geometry==null||!geometry.HasSupportedKinematics)continue;
            var from=runs[turn.FromRunId];var to=runs[turn.ToRunId];Vector3 da=from.End-from.Start,db=to.End-to.Start;
            string a=turn.Id+":gps:in",b=turn.Id+":gps:out";
            Station(from.Id,Vector3.Dot(geometry.Start-from.Start,da)/da.sqrMagnitude,a,geometry.Start);
            Station(to.Id,Vector3.Dot(geometry.End-to.Start,db)/db.sqrMagnitude,b,geometry.End);
            AddEdge(a,b,geometry.Samples);
        }
        foreach(var run in city.LaneRuns)
        {var lane=cl[run.LaneId];SurfaceLane(run.Id,new[]{run.Start,run.End},cn[run.FromNodeId],cn[run.ToNodeId],lane.IndexFromCenter,lane.IndexFromCenter==maxIndex[lane.RoadId+":"+lane.FollowsRoadDirection],true);}
        // Ground intersections connect only at identical surveyed node positions. Grade-separated roads never enter this table.
        foreach(var a in incoming)foreach(var b in outgoing)
        {
            if(a.City&&b.City)continue; // Existing city curves own these manoeuvres.
            if(a.Joint!=b.Joint)continue;float dot=Vector3.Dot(a.Direction,b.Direction);if(dot<-.05f)continue;
            float turn=Vector3.Cross(a.Direction,b.Direction).y;
            if(Mathf.Abs(turn)<.1f){if(a.Index!=b.Index)continue;}
            else if(turn>.1f){if(!a.Outer||!b.Outer)continue;}
            else if(a.Index!=0||b.Index!=0)continue;
            AddEdge(a.Id,b.Id,Curve(a.P,b.P,a.Direction,b.Direction));
        }
        foreach(var n in graph.Nodes)AddNode(n.Id,n.Position);
        foreach(var change in graph.LaneChanges)
        {
            bool east=change.FromLaneId.Contains(":east:");float span=NeonPhase5A3Highway.EndX-NeonPhase5A3Highway.StartX;
            Vector3 a=change.Samples[0],b=change.Samples[change.Samples.Count-1];
            Station(change.FromLaneId,(east?a.x-NeonPhase5A3Highway.StartX:NeonPhase5A3Highway.EndX-a.x)/span,change.StartNodeId,a);
            Station(change.ToLaneId,(east?b.x-NeonPhase5A3Highway.StartX:NeonPhase5A3Highway.EndX-b.x)/span,change.EndNodeId,b);
            AddEdge(change.StartNodeId,change.EndNodeId,change.Samples);
        }
        foreach(var lane in graph.Lanes)
        {
            // Retain the pre-existing residential and mountain inventory routes.
            var stations=new List<KeyValuePair<float,string>>{new KeyValuePair<float,string>(0,lane.StartNodeId),new KeyValuePair<float,string>(1,lane.EndNodeId)};
            bool main=lane.RoadId=="p5a3:motorway:east"||lane.RoadId=="p5a3:motorway:west",east=lane.RoadId=="p5a3:motorway:east";float d=east?1:-1;
            if(main)
            {
                foreach(var n in graph.Nodes)if(n.Id.StartsWith(lane.Id+":merge:",StringComparison.Ordinal))stations.Add(new KeyValuePair<float,string>((east?n.Position.x-NeonPhase5A3Highway.StartX:NeonPhase5A3Highway.EndX-n.Position.x)/(NeonPhase5A3Highway.EndX-NeonPhase5A3Highway.StartX),n.Id));
                if(extra.TryGetValue(lane.Id,out var changes))stations.AddRange(changes);
                // Split by measured arc length; X fractions otherwise create tiny backwards seams on a curve.
                for(int i=0;i<stations.Count;i++)stations[i]=new KeyValuePair<float,string>(ProjectFraction(lane.Centerline,nodes[stations[i].Value].P),stations[i].Value);
            }
            AddSplitLane(stations,lane.Centerline);
        }
        foreach(var c in graph.Candidates)
        {
            bool merge=c.Id.EndsWith(":merge",StringComparison.Ordinal)||c.Id.EndsWith(":diverge",StringComparison.Ordinal);
            bool retained=c.Id.StartsWith("p5a3:attach:res:",StringComparison.Ordinal)||c.Id.StartsWith("p5a3:attach:mountain:",StringComparison.Ordinal);
            if((merge||retained)&&c.FromNodeId!=c.ToNodeId)AddEdge(c.FromNodeId,c.ToNodeId,new[]{nodes[c.FromNodeId].P,nodes[c.ToNodeId].P});
        }
    }
    void AddAccessStation(NeonDowntown11Graph.Snapshot city,Vector3 p,string name)
    {
        // Each lane gets a separate port, avoiding a common node that permits a U-turn.
        foreach(var run in city.LaneRuns)
        {
            Vector3 delta=run.End-run.Start;float t=Vector3.Dot(p-run.Start,delta)/delta.sqrMagnitude;
            if(t<=.15f||t>=.85f||Vector3.Distance(p,run.Start+delta*t)>12f)continue;
            string id="autobahn20:access:"+name+":"+run.Id;Station(run.Id,t,id,run.Start+delta*t);
        }
    }
    static List<Vector3> Curve(Vector3 a,Vector3 b,Vector3 da,Vector3 db)
    {
        float k=Vector3.Distance(a,b)*.48f;var result=new List<Vector3>();for(int i=0;i<=16;i++){float t=i/16f,q=1-t;result.Add(q*q*q*a+3*q*q*t*(a+da*k)+3*q*t*t*(b-db*k)+t*t*t*b);}return result;
    }
    void AddNode(string id,Vector3 p){if(!nodes.ContainsKey(id))nodes[id]=new Node{Id=id,P=p};}
    void AddEdge(string a,string b,IReadOnlyList<Vector3> points)
    {
        var e=new Edge{A=nodes[a],B=nodes[b],Points=new List<Vector3>()};foreach(var p in points)e.Points.Add(p);
        if(e.Points.Count<2)return;
        for(int i=1;i<e.Points.Count;i++)e.Length+=Vector3.Distance(e.Points[i-1],e.Points[i]);
        e.A.Next.Add(e);edges.Add(e);
    }
    static float PolylineLength(IReadOnlyList<Vector3> p){float d=0;for(int i=1;i<p.Count;i++)d+=Vector3.Distance(p[i-1],p[i]);return d;}
    static float ProjectFraction(IReadOnlyList<Vector3> line,Vector3 p)
    {
        float length=PolylineLength(line),station=0,best=float.PositiveInfinity,result=0;
        for(int i=1;i<line.Count;i++)
        {
            Vector3 a=line[i-1],d=line[i]-a;float l=d.magnitude;if(l<.000001f)continue;
            float t=Mathf.Clamp01(Vector3.Dot(p-a,d)/d.sqrMagnitude),distance=(p-a-d*t).sqrMagnitude;
            if(distance<best){best=distance;result=(station+t*l)/length;}station+=l;
        }return result;
    }
    static List<Vector3> Slice(IReadOnlyList<Vector3> p,float start,float end)
    {
        float length=PolylineLength(p),a=Mathf.Clamp01(start)*length,b=Mathf.Clamp01(end)*length,s=0;var result=new List<Vector3>();
        for(int i=1;i<p.Count;i++)
        {
            float n=s+Vector3.Distance(p[i-1],p[i]);
            if(n>=a&&s<=b&&n-s>.00001f)
            {
                var first=Vector3.Lerp(p[i-1],p[i],Mathf.Clamp01((a-s)/(n-s)));if(result.Count==0)result.Add(first);
                result.Add(Vector3.Lerp(p[i-1],p[i],Mathf.Clamp01((b-s)/(n-s))));
            }
            s=n;if(s>b)break;
        }
        return result;
    }
    void AddSplitLane(List<KeyValuePair<float,string>> stations,IReadOnlyList<Vector3> points)
    {
        stations.Sort((a,b)=>a.Key.CompareTo(b.Key));
        for(int i=1;i<stations.Count;i++)
        {
            var a=stations[i-1];var b=stations[i];var line=Slice(points,a.Key,b.Key);
            if(line.Count<2)line=new List<Vector3>{nodes[a.Value].P,nodes[b.Value].P};
            else {line[0]=nodes[a.Value].P;line[line.Count-1]=nodes[b.Value].P;}
            AddEdge(a.Value,b.Value,line);
        }
    }
    Edge Nearest(Vector3 p,out float fraction,Vector3 heading,bool origin=false)
    {
        Edge best=null;float distance=float.PositiveInfinity;fraction=0;
        foreach(var e in edges)
        {
            if(e.Length<.1f||(origin&&e.B.Next.Count==0&&e.B.Id.StartsWith("city",StringComparison.Ordinal)))continue;float s=0;
            for(int i=1;i<e.Points.Count;i++)
            {
                Vector3 a=e.Points[i-1],d=e.Points[i]-a;float l=d.magnitude;if(l<.001f)continue;
                float t=Mathf.Clamp01(Vector3.Dot(p-a,d)/d.sqrMagnitude);Vector3 q=a+d*t;
                if(heading.sqrMagnitude>.1f&&Vector3.Dot(d.normalized,heading.normalized)<.2f)continue;
                float dy=p.y-q.y,dist=(p.x-q.x)*(p.x-q.x)+(p.z-q.z)*(p.z-q.z)+dy*dy*4f;
                if(dist<distance){distance=dist;best=e;fraction=(s+t*l)/e.Length;}s+=l;
            }
        }
        return distance<=100f*100f?best:null;
    }
    struct Pending {public Node Node;public float Cost;public Pending(Node n,float c){Node=n;Cost=c;}}
    static void Push(List<Pending> heap,Pending item)
    {
        int i=heap.Count;heap.Add(item);while(i>0){int parent=(i-1)/2;if(heap[parent].Cost<=item.Cost)break;heap[i]=heap[parent];i=parent;}heap[i]=item;
    }
    static Pending Pop(List<Pending> heap)
    {
        Pending result=heap[0],last=heap[heap.Count-1];heap.RemoveAt(heap.Count-1);if(heap.Count==0)return result;
        int i=0;while(i*2+1<heap.Count){int child=i*2+1;if(child+1<heap.Count&&heap[child+1].Cost<heap[child].Cost)child++;if(last.Cost<=heap[child].Cost)break;heap[i]=heap[child];i=child;}heap[i]=last;return result;
    }
    public bool FindRoute(Vector3 from,Vector3 to)=>FindRoute(from,to,Vector3.zero);
    public bool FindRoute(Vector3 from,Vector3 to,Vector3 heading)
    {
        route.Clear();Length=0;var first=Nearest(from,out float f,heading,true);var last=Nearest(to,out float t,Vector3.zero);if(first==null||last==null)return false;
        if(first==last&&f<=t){route.AddRange(Slice(first.Points,f,t));Measure();return true;}
        var costs=new Dictionary<Node,float>();var previous=new Dictionary<Node,Edge>();var visited=new HashSet<Node>();
        costs[first.B]=first.Length*(1-f);var pending=new List<Pending>();Push(pending,new Pending(first.B,costs[first.B]));bool found=false;
        while(pending.Count>0)
        {
            var item=Pop(pending);Node current=item.Node;if(!visited.Add(current))continue;
            if(current==last.A){found=true;break;}
            foreach(var e in current.Next)
            {
                float d=item.Cost+e.Length;if(!costs.TryGetValue(e.B,out float old)||d<old){costs[e.B]=d;previous[e.B]=e;Push(pending,new Pending(e.B,d));}
            }
        }
        if(!found)return false;
        var chain=new List<Edge>();Node node=last.A;
        while(node!=first.B){if(!previous.TryGetValue(node,out var edge))return false;chain.Add(edge);node=edge.A;}
        chain.Reverse();route.AddRange(Slice(first.Points,f,1));foreach(var e in chain)route.AddRange(e.Points);route.AddRange(Slice(last.Points,0,t));Measure();return true;
    }
    void Measure(){Length=PolylineLength(route);}
}
