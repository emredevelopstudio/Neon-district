using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>Height-aware navigation over the shared directed European lanes.
/// Preserves explicit destination-level selection and 3D manoeuvre distances.
/// A path never grants permission to ignore signals or dynamic clearance.</summary>
public sealed class NeonGpsRoute
{
    public enum TargetLevel { Automatic, Ground, Upper }
    public bool DestinationAmbiguous { get; private set; }
    public sealed class RoadInput
    {
        public readonly string StartId, EndId;
        public readonly IReadOnlyList<Vector2> Points;
        public readonly IReadOnlyList<Vector3> Points3D;
        public readonly bool OneWay;
        public readonly string RoadGroup;
        public readonly float SnapPenalty;
        public float CruiseKmh { get; internal set; } = 80f;
        public string Sign { get; internal set; }
        public RoadInput(string startId, string endId, IReadOnlyList<Vector2> points, bool oneWay)
        {
            StartId = startId; EndId = endId; Points = points; OneWay = oneWay;
            if (points != null) { var line = new Vector3[points.Count]; for (int i = 0; i < line.Length; i++) line[i] = new Vector3(points[i].x, NeonOpenWorldRoads.RoadHeight, points[i].y); Points3D = line; }
        }
        public RoadInput(string startId, string endId, IReadOnlyList<Vector3> points, bool oneWay)
        {
            StartId = startId; EndId = endId; Points3D = points; OneWay = oneWay;
            if (points != null) { var line = new Vector2[points.Count]; for (int i = 0; i < line.Length; i++) line[i] = XZ(points[i]); Points = line; }
        }
        public RoadInput(string startId, string endId, IReadOnlyList<Vector3> points, string roadGroup = null, float snapPenalty = 0f)
            : this(startId,endId,points,true) { RoadGroup=roadGroup; SnapPenalty=snapPenalty; }
    }
    private sealed class Node
    {
        public Vector3 Position;
        public readonly List<Edge> Edges = new List<Edge>();
        public Node(Vector3 position) { Position = position; }
    }
    private readonly struct Edge
    {
        public readonly int To;
        public readonly float Metres, Seconds;
        public readonly string Sign;
        public Edge(int to, float metres, float seconds, string sign = null)
        { To = to; Metres = metres; Seconds = seconds; Sign = sign; }
        public float Cost(bool fastest) => fastest ? Seconds : Metres;
    }
    private struct Segment
    {
        public int A, B, Chain, Step; public Vector3 Start, End; public bool OneWay; public float Length;
        public string RoadGroup, LaneId, Sign; public float SnapPenalty, Seconds;
    }
    private struct Snap { public int Segment; public float T, Distance; public Vector3 Point; }
    [StructLayout(LayoutKind.Explicit)] private struct CoordinateBits
    { [FieldOffset(0)] public float Value; [FieldOffset(0)] public int Bits; }
    // The constructed graph contains copied immutable segment values. Cache
    // only this graph's preferred destination projection, never a route or an
    // arrival alternative that depends on current start-lane reachability.
    private bool destinationProjectionCached,destinationProjectionSuccess,destinationProjectionAmbiguous;
    private int destinationXBits,destinationZBits;
    private TargetLevel destinationProjectionLevel;
    private Snap destinationProjection;
    public long DestinationProjectionCacheHits {get;private set;}
    private bool ProjectDestination(Vector2 destination,TargetLevel level,out Snap snap)
    {
        int x=new CoordinateBits{Value=destination.x}.Bits,z=new CoordinateBits{Value=destination.y}.Bits;
        if(destinationProjectionCached&&x==destinationXBits&&z==destinationZBits&&level==destinationProjectionLevel)
        {
            DestinationProjectionCacheHits++;snap=destinationProjection;
            DestinationAmbiguous=destinationProjectionAmbiguous;return destinationProjectionSuccess;
        }
        bool found=Project(new Vector3(destination.x,0f,destination.y),false,level,out snap);
        destinationXBits=x;destinationZBits=z;destinationProjectionLevel=level;
        destinationProjection=snap;destinationProjectionSuccess=found;destinationProjectionAmbiguous=DestinationAmbiguous;destinationProjectionCached=true;
        return found;
    }
    private struct HeapItem { public int Node; public float Distance; public HeapItem(int n, float d) { Node = n; Distance = d; } }
    private readonly List<Node> nodes = new List<Node>();
    private readonly List<Segment> segments = new List<Segment>();
    private readonly List<Vector2> points = new List<Vector2>();
    private readonly List<Vector3> path3D = new List<Vector3>();
    private readonly Dictionary<string, int> endpoints = new Dictionary<string, int>();
    // A remote point is not a road entrance. Keep snapping close enough to
    // reject nearby buildings and open ground rather than inventing a link.
    private const float MaxSnap = 12f;
    private const float SnapCellSize=32f;
    private readonly Dictionary<long,List<int>> snapCells=new Dictionary<long,List<int>>();
    private readonly List<int> longSnapSegments=new List<int>(),snapCandidates=new List<int>();
    private int[] snapMarks,searchMarks,searchPrevious;private int snapGeneration,searchGeneration;
    private float[] searchDistances;private string[] searchSigns;
    private readonly List<HeapItem> searchHeap=new List<HeapItem>();
    private sealed class PolyChain
    {public int[] Nodes;public float[] Metres,Seconds;public string Sign;public bool OneWay;}
    private readonly struct ChainPort
    {public readonly int Chain,Offset,Direction;public ChainPort(int chain,int offset,int direction){Chain=chain;Offset=offset;Direction=direction;}}
    private readonly struct ChainLink
    {public readonly int Previous,Chain,From,To;public ChainLink(int previous,int chain,int from,int to){Previous=previous;Chain=chain;From=from;To=to;}}
    private readonly List<PolyChain> polyChains=new List<PolyChain>();
    private readonly Dictionary<int,List<ChainPort>> endpointPorts=new Dictionary<int,List<ChainPort>>();
    private readonly HashSet<int> endpointNodeIds=new HashSet<int>();
    // Only immutable endpoint nodes and the four query-local interior cuts
    // participate in compressed routing. Compact slots avoid hash lookups on
    // the search hot path; they do not change float additions or heap order.
    private int[] endpointRoutingSlots,compressedLinkMarks,compressedVisitMarks;
    private float[] compressedDistances;
    private List<ChainPort>[] routingPorts;
    private ChainLink[] compressedLinkData;
    private bool[] compressedAmbiguity;
    public long CompressedSearches {get;private set;}
    public long ExactTieFallbacks {get;private set;}
    private bool snapIndexUsable=true;
    public int RoutingNodeCount=>endpointNodeIds.Count;
    public int RoutingChainCount=>polyChains.Count;

    public IReadOnlyList<Vector2> Points => points;
    // Every route replacement, including a failed/alternative arrival search,
    // changes this token. Presentation caches never treat the mutable Points
    // list as immutable merely because its object identity/count stayed equal.
    public long PathRevision {get;private set;}
    public IReadOnlyList<Vector3> WorldPoints => path3D;
    public string NextSign { get; private set; }
    public float NextSignDistance { get; private set; }
    public float EstimatedSeconds { get; private set; }
    public float Distance { get; private set; }
    public string Maneuver { get; private set; } = "Geradeaus";
    public float ManeuverDistance { get; private set; }

    public NeonGpsRoute() : this(NeonEuropeanRoadNetwork.Shared) { }
    internal NeonGpsRoute(NeonEuropeanRoadNetwork.Network network) : this(ReadRoads(network)) { }
    // Start time (13.12.2026): this graph costs ~1.5 s and "Spielstand laden" reloads the scene. The road network
    // is cached per process and the graph is only read after construction, so the next scene's map reuses the
    // router with its route state reset to that of a new instance (PathRevision still advances for caches).
    static NeonGpsRoute sceneRouter; static NeonEuropeanRoadNetwork.Network sceneNetwork;
    internal static NeonGpsRoute ForSceneMap()
    {
        var network = NeonEuropeanRoadNetwork.Shared;
        if (sceneRouter == null || !ReferenceEquals(sceneNetwork, network)) { sceneRouter = new NeonGpsRoute(network); sceneNetwork = network; return sceneRouter; }
        var r = sceneRouter;
        unchecked { r.PathRevision++; }
        r.points.Clear(); r.path3D.Clear(); r.Distance = r.EstimatedSeconds = r.NextSignDistance = r.ManeuverDistance = 0f;
        r.NextSign = null; r.Maneuver = "Geradeaus"; r.DestinationAmbiguous = false;
        return r;
    }
    // A small independent graph can also be supplied by the editor validation.
    public NeonGpsRoute(IEnumerable<RoadInput> roads)
    {
        foreach (RoadInput road in roads)
        {
            if (road.Points3D == null || road.Points3D.Count < 2) continue;
            int previous = Endpoint(road.StartId, road.Points3D[0]);
            int chainIndex=polyChains.Count;var chainNodes=new List<int>{previous};var chainMetres=new List<float>();var chainSeconds=new List<float>();
            for (int i = 1; i < road.Points3D.Count; i++)
            {
                int next = i == road.Points3D.Count - 1 ? Endpoint(road.EndId, road.Points3D[i]) : AddNode(road.Points3D[i]);
                Vector3 a = road.Points3D[i - 1], b = road.Points3D[i];
                float length = Vector3.Distance(a, b);
                chainNodes.Add(next);chainMetres.Add(length>.001f?length:0f);chainSeconds.Add(length>.001f?length*3.6f/road.CruiseKmh:0f);
                if (length > .001f)
                {
                    float seconds = length * 3.6f / road.CruiseKmh;
                    string sign = i == 1 ? road.Sign : null;
                    segments.Add(new Segment { A = previous, B = next, Chain=chainIndex,Step=i-1,Start = a, End = b, Length = length, Seconds = seconds,
                        OneWay = road.OneWay, RoadGroup = road.RoadGroup, LaneId = road.StartId, SnapPenalty = road.SnapPenalty, Sign = sign });
                    nodes[previous].Edges.Add(new Edge(next, length, seconds, sign));
                    if (!road.OneWay) nodes[next].Edges.Add(new Edge(previous, length, seconds));
                }
                else if (previous != next)
                {
                    nodes[previous].Edges.Add(new Edge(next, 0f, 0f, i == 1 ? road.Sign : null));
                    if (!road.OneWay) nodes[next].Edges.Add(new Edge(previous, 0f, 0f));
                }
                previous = next;
            }
            var chain=new PolyChain{Nodes=chainNodes.ToArray(),Metres=chainMetres.ToArray(),Seconds=chainSeconds.ToArray(),Sign=road.Sign,OneWay=road.OneWay};polyChains.Add(chain);
            AddChainPort(chain.Nodes[0],new ChainPort(chainIndex,0,1));if(!road.OneWay)AddChainPort(chain.Nodes[chain.Nodes.Length-1],new ChainPort(chainIndex,chain.Nodes.Length-1,-1));
        }
        endpointNodeIds.UnionWith(endpoints.Values);
        PrepareRoutingIndex();
    }
    private static IEnumerable<RoadInput> ReadRoads(NeonEuropeanRoadNetwork.Network network)
    {
        foreach (var lane in network.Lanes)
            yield return new RoadInput(lane.Id + ":in", lane.Id + ":out", lane.Points, lane.Road.SourceId)
                { CruiseKmh = NeonEastLink.CruiseKmh(lane.Road) };
        foreach (var move in network.Movements)
        {
            float speed = Mathf.Min(NeonEastLink.CruiseKmh(move.From.Road), NeonEastLink.CruiseKmh(move.To.Road));
            if (move.Direction == NeonEuropeanRoadNetwork.Turn.Left || move.Direction == NeonEuropeanRoadNetwork.Turn.Right)
                speed = Mathf.Min(speed, 27f);
            yield return new RoadInput(move.From.Id + ":out", move.To.Id + ":in", move.Points, null,
                move.Direction == NeonEuropeanRoadNetwork.Turn.Straight ? 0f : 2f)
                { CruiseKmh = speed, Sign = NeonEastLink.Instruction(move) };
        }
    }
    private static Vector2 XZ(Vector3 p) => new Vector2(p.x,p.z);
    // Keep stable derived-node identities for existing map diagnostics.
    private static string NodeId(Vector2 p) => NeonPhase5A2WorldRoadGraph.NodeId(new Vector3(
        Mathf.Round(p.x*1000f)/1000f,NeonOpenWorldRoads.RoadHeight,Mathf.Round(p.y*1000f)/1000f));
    private int AddNode(Vector3 position) { nodes.Add(new Node(position)); return nodes.Count - 1; }
    private int Endpoint(string id, Vector3 position)
    {
        if (endpoints.TryGetValue(id, out int index)) return index;
        index = AddNode(position); endpoints.Add(id, index); return index;
    }
    private bool ProjectLinear(Vector3 position, bool useHeight, TargetLevel level, out Snap best)
    {
        best = new Snap { Segment = -1, Distance = float.PositiveInfinity };
        float bestScore = float.PositiveInfinity;
        float nearestFlat = float.PositiveInfinity;
        Vector2 flat = XZ(position);
        if (!useHeight)
        {
            foreach (Segment segment in segments)
            {
                Vector2 a = XZ(segment.Start), d = XZ(segment.End) - a;
                if (d.sqrMagnitude < .000001f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(flat - a, d) / d.sqrMagnitude);
                nearestFlat = Mathf.Min(nearestFlat, Vector2.Distance(a + d * t, flat));
            }
        }
        bool ambiguous = false;
        for (int i = 0; i < segments.Count; i++)
        {
            Segment segment = segments[i]; Vector2 start = XZ(segment.Start), d = XZ(segment.End) - start;
            if (d.sqrMagnitude < .000001f) continue;
            float t = Mathf.Clamp01(Vector2.Dot(flat - start, d) / d.sqrMagnitude);
            Vector3 point = Vector3.Lerp(segment.Start, segment.End, t);
            float horizontal = Vector2.Distance(XZ(point), flat), vertical = Mathf.Abs(position.y - point.y);
            if (horizontal > MaxSnap || (useHeight && vertical > 3.5f) || (!useHeight && horizontal > nearestFlat + 3.5f)) continue;
            // A click close to a straight lane should not select a slightly nearer
            // turning connector that requires a remote detour to approach it.
            float score = horizontal + (useHeight ? Mathf.Abs(vertical - .8f) * 1.5f : segment.SnapPenalty);
            if (!useHeight && best.Segment >= 0 && Mathf.Abs(point.y - best.Point.y) > 3f)
            {
                if (level == TargetLevel.Automatic) ambiguous = true;
                else if ((level == TargetLevel.Ground && point.y < best.Point.y) || (level == TargetLevel.Upper && point.y > best.Point.y))
                { bestScore = score; best = new Snap { Segment = i, T = t, Point = point, Distance = horizontal }; }
                continue;
            }
            if (score < bestScore) { bestScore = score; best = new Snap { Segment = i, T = t, Point = point, Distance = horizontal }; }
        }
        if (!useHeight && level == TargetLevel.Automatic && ambiguous) { DestinationAmbiguous = true; return false; }
        return best.Segment >= 0;
    }
    public bool Calculate(Vector2 start, Vector2 destination) => Calculate(new Vector3(start.x, NeonOpenWorldRoads.RoadHeight + .8f, start.y), destination);
    public bool Calculate(Vector3 start, Vector2 destination) => Calculate(start, destination, TargetLevel.Automatic);
    public bool Calculate(Vector3 start, Vector2 destination, TargetLevel level) => CalculateCore(start,destination,level);
    public bool CalculateFastest(Vector3 start, Vector2 destination, TargetLevel level) =>
        CalculateCore(start, destination, level, fastest: true);

    // Route along the public lane graph to the curb before entering the parking bay.
    internal bool CalculateLookoutReturn(Vector3 start)
    {
        var bay=NeonFontanellesLookout.ReturnBay;
        if(!Calculate(start,XZ(NeonFontanellesLookout.Street),TargetLevel.Ground))return false;
        float before=Distance;
        Append(bay); EstimatedSeconds+=(Distance-before)/5;
        Maneuver="Geradeaus"; FindManeuver(); return true;
    }

    internal bool CalculateFirstDrive(Vector3 start, Vector2 destination, bool home,
        TargetLevel level=TargetLevel.Ground,bool fastest=false)
    {
        Vector3 local = NeonFontanellesHouse.Local(start);
        bool inDriveway = home && local.x >= -25 && local.x <= -12 && local.z >= -39 && local.z <= 0;
        if (inDriveway)
        {
            unchecked { PathRevision++; }
            path3D.Clear(); points.Clear(); Distance=EstimatedSeconds=NextSignDistance=0;
            NextSign=null; DestinationAmbiguous=false;
            Append(new Vector3(start.x,NeonFirstDrive.Home.y,start.z));
        }
        else
        {
            Vector3 entrance=NeonFirstDrive.Home;
            if (!CalculateCore(start,home ? XZ(entrance) : destination,level,fastest:fastest)) return false;
        }
        if (home)
        {
            var apron=NeonFirstDrive.Driveway;
            int next=1;
            if (inDriveway)
            {
                float best=float.PositiveInfinity;
                for(int i=1;i<apron.Length;i++)
                {
                    Vector3 a=apron[i-1], delta=apron[i]-a;
                    float t=Mathf.Clamp01(Vector3.Dot(local-a,delta)/delta.sqrMagnitude);
                    float d=(local-a-t*delta).sqrMagnitude;
                    if(d<best){best=d;next=i;}
                }
            }
            float before=Distance;
            for(int i=next;i<apron.Length;i++) Append(NeonFontanellesHouse.Point(apron[i]));
            EstimatedSeconds+=(Distance-before)/3;
        }
        Maneuver="Geradeaus"; FindManeuver();
        return true;
    }

    internal bool CalculatePrologue(Vector3 start)
    {
        var bay = NeonPrologueData.Destination;
        var entrance = XZ(NeonFirstDrive.Dealer.RoadEnd);
        if (!CalculateFirstDrive(start, entrance, false))
        {
            // At the Fontanelles crossing, a centreline snap can select the
            // private driveway. Use the existing westbound lane beside it.
            if (Vector2.Distance(XZ(start), XZ(NeonPrologueData.LegacyStart)) > 12f ||
                !CalculateFirstDrive(start + Vector3.forward * 2.5f, entrance, false)) return false;
            PrependPrologueApron(start - Vector3.up * .8f);
        }
        float before = Distance;
        Append(bay);
        EstimatedSeconds += (Distance - before) / 5f;
        FindManeuver();
        return true;
    }

    internal bool CalculatePrologueGarage(Vector3 start)
    {
        var garage = XZ(NeonFirstDrive.GarageDoor);
        var lot = NeonUsedCarMarket.Lot;
        if (lot != null && lot.Contains(start) && CalculateFirstDrive(lot.road, garage, true))
        {
            PrependPrologueApron(lot.origin);
            PrependPrologueApron(new Vector3(start.x, lot.origin.y, start.z));
            FindManeuver();
            return true;
        }
        if (CalculateFirstDrive(start, garage, true)) return true;
        // The bays on the east side only snap to the inbound lane. Follow
        // the same existing apron and southbound lane as Martin's convoy.
        if (!NeonPrologueData.OnDeliveryApron(start) ||
            !CalculateFirstDrive(NeonFirstDrive.Dealer.At(-2.5f, 29f, NeonDestinations.RoadY + .8f), garage, true)) return false;
        PrependPrologueApron(NeonFirstDrive.Dealer.At(-2.5f, 38f, NeonDestinations.RoadY));
        PrependPrologueApron(new Vector3(start.x, NeonDestinations.RoadY, start.z));
        FindManeuver();
        return true;
    }

    internal bool CalculateCustomerDelivery(Vector3 start, Vector3 target)
    {
        if (!Calculate(start, XZ(target), TargetLevel.Ground))
        {
            if (!NeonPrologueData.OnDeliveryApron(start) ||
                !Calculate(NeonFirstDrive.Dealer.At(-2.5f, 29f, NeonDestinations.RoadY + .8f), XZ(target), TargetLevel.Ground)) return false;
            PrependPrologueApron(NeonFirstDrive.Dealer.At(-2.5f, 38f, NeonDestinations.RoadY));
            PrependPrologueApron(new Vector3(start.x, NeonDestinations.RoadY, start.z));
        }
        FindManeuver();
        return true;
    }

    private void PrependPrologueApron(Vector3 point)
    {
        float length = Vector3.Distance(point, path3D[0]);
        if (length < .05f) return;
        path3D.Insert(0, point);
        points.Insert(0, XZ(point));
        Distance += length;
        EstimatedSeconds += length / 5f;
        NextSignDistance += length;
    }

    private bool CalculateCore(Vector3 start, Vector2 destination, TargetLevel level, Snap? arrival = null, bool fastest = false)
    {
        unchecked{PathRevision++;}
        points.Clear(); path3D.Clear(); Distance = 0f; Maneuver = "Geradeaus"; ManeuverDistance = 0f; DestinationAmbiguous = false;
        EstimatedSeconds = NextSignDistance = 0f; NextSign = null;
        if (!Project(start,true,level,out Snap from)) return false;
        Snap to;
        if(arrival.HasValue)to=arrival.Value;
        else if(!ProjectDestination(destination,level,out to))return false;
        Segment s = segments[from.Segment], t = segments[to.Segment];
        float best = float.PositiveInfinity; int bestEnd = -1;
        float sCost = fastest ? s.Seconds : s.Length, tCost = fastest ? t.Seconds : t.Length;
        if (from.Segment == to.Segment && (!s.OneWay || to.T >= from.T))
            best = Mathf.Abs(to.T - from.T) * sCost;
        var previous=searchPrevious;var previousSign=searchSigns;float directBest=best;
        if(!TryCompressedSearch(from,to,s,t,fastest,ref best,ref bestEnd))
        {
            ExactTieFallbacks++;best=directBest;bestEnd=-1;
        BeginSearch();var dist=searchDistances;
        SeedSearch(s.B,(1f-from.T)*sCost);
        if(!s.OneWay||from.T<=.00001f)SeedSearch(s.A,from.T*sCost);
        while(searchHeap.Count>0)
        {
            var item=DequeueSearch();
            if(item.Distance>SearchDistance(item.Node)+.001f)continue;
            if(item.Distance>best)break;
            if(item.Node==t.A)Consider(item.Node,item.Distance+to.T*tCost,ref best,ref bestEnd);
            if((!t.OneWay||to.T>=.99999f)&&item.Node==t.B)Consider(item.Node,item.Distance+(1f-to.T)*tCost,ref best,ref bestEnd);
            foreach(Edge edge in nodes[item.Node].Edges)
            {
                float candidate=item.Distance+edge.Cost(fastest);if(candidate>=SearchDistance(edge.To))continue;
                searchMarks[edge.To]=searchGeneration;dist[edge.To]=candidate;previous[edge.To]=item.Node;previousSign[edge.To]=edge.Sign;
                EnqueueSearch(new HeapItem(edge.To,candidate));
            }
        }
        }
        if (float.IsPositiveInfinity(best)) return !arrival.HasValue && TryAlternativeArrival(start, destination, level, to, fastest, s.Chain);
        Append(from.Point);
        RecordSign(s.Sign);
        if (bestEnd >= 0)
        {
            var reverse = new List<int>();
            for (int i = bestEnd; i >= 0; i = previous[i]) reverse.Add(i);
            for (int i = reverse.Count - 1; i >= 0; i--)
            {
                if (previous[reverse[i]] >= 0) RecordSign(previousSign[reverse[i]]);
                Append(nodes[reverse[i]].Position);
            }
            if (bestEnd == t.A && to.T > .001f) RecordSign(t.Sign);
        }
        Append(to.Point);
        if (fastest) EstimatedSeconds = best;
        else Distance = best;
        FindManeuver();
        return true;
    }
    private bool TryAlternativeArrival(Vector3 start,Vector2 destination,TargetLevel level,Snap original,bool fastest,int sourceChain)
    {
        Segment nearest=segments[original.Segment];
        // A target between two lanes snaps to a junction movement, which belongs to
        // no road. If that movement cannot be reached, any existing lane or
        // movement within the same snap radius and height may be used instead.
        bool crossing=string.IsNullOrEmpty(nearest.RoadGroup);
        var byLane=new Dictionary<string,Snap>();
        CollectSnapCandidates(destination);
        for(int queryIndex=0;queryIndex<snapCandidates.Count;queryIndex++)
        {
            int i=snapCandidates[queryIndex];Segment s=segments[i];if(crossing?s.Chain==nearest.Chain:s.RoadGroup!=nearest.RoadGroup||s.LaneId==nearest.LaneId)continue;
            // The exhausted search has just visited every reachable lane start.
            if(crossing&&s.Chain!=sourceChain&&!ReachedBySearch(polyChains[s.Chain].Nodes[0]))continue;
            Vector2 a=XZ(s.Start),d=XZ(s.End)-a;if(d.sqrMagnitude<.000001f)continue;
            float t=Mathf.Clamp01(Vector2.Dot(destination-a,d)/d.sqrMagnitude);
            Vector3 point=Vector3.Lerp(s.Start,s.End,t);float distance=Vector2.Distance(XZ(point),destination);
            if(distance>MaxSnap||Mathf.Abs(point.y-original.Point.y)>3f)continue;
            // Prefer driving straight on, exactly like the first destination choice.
            if(crossing)distance+=s.SnapPenalty;
            if(!byLane.TryGetValue(s.LaneId,out Snap previous)||distance<previous.Distance)
                byLane[s.LaneId]=new Snap{Segment=i,T=t,Point=point,Distance=distance};
        }
        var candidates=new List<Snap>(byLane.Values);candidates.Sort((a,b)=>a.Distance.CompareTo(b.Distance));
        // A map click has no arrival heading. Use a nearby reachable lane of
        // that same road and selected height; never invent a graph connection.
        foreach(var candidate in candidates)if(CalculateCore(start,destination,level,candidate,fastest))return true;
        return false;
    }
    private bool ReachedBySearch(int node)
    {int slot=endpointRoutingSlots[node];return slot!=0&&compressedVisitMarks[slot-1]==searchGeneration;}
    private void AddChainPort(int node,ChainPort port)
    {if(!endpointPorts.TryGetValue(node,out var list))endpointPorts.Add(node,list=new List<ChainPort>());list.Add(port);}
    private bool TryCompressedSearch(Snap from,Snap to,Segment source,Segment target,bool fastest,ref float best,ref int bestEnd)
    {
        BeginSearch();CompressedSearches++;
        int Slot(int node)
        {
            int slot=endpointRoutingSlots[node];if(slot!=0)return slot-1;
            int first=routingPorts.Length;
            if(node==source.A)return first;
            if(node==source.B)return first+1;
            if(node==target.A)return first+2;
            if(node==target.B)return first+3;
            throw new InvalidOperationException("Compressed routing encountered an unbound original interior node");
        }
        bool TryLink(int node,out ChainLink link)
        {
            int slot=Slot(node);
            if(compressedLinkMarks[slot]==searchGeneration){link=compressedLinkData[slot];return true;}
            link=default;return false;
        }
        void SeedCompressed(int node,float value)
        {
            int slot=Slot(node);float previous=compressedVisitMarks[slot]==searchGeneration?compressedDistances[slot]:float.PositiveInfinity;
            if(value>=previous)return;
            compressedVisitMarks[slot]=searchGeneration;compressedDistances[slot]=value;
            searchPrevious[node]=-1;searchSigns[node]=null;EnqueueSearch(new HeapItem(node,value));
        }
        float sourceCost=fastest?source.Seconds:source.Length,targetCost=fastest?target.Seconds:target.Length;
        SeedCompressed(source.B,(1f-from.T)*sourceCost);if(!source.OneWay||from.T<=.00001f)SeedCompressed(source.A,from.T*sourceCost);
        void Walk(int node,float distance,ChainPort port)
        {
            var chain=polyChains[port.Chain];int offset=port.Offset,next=port.Direction>0?chain.Nodes.Length-1:0;float candidate=distance;
            if(offset==next)return;
            void CutAt(int cut){if(port.Direction>0){if(cut>offset&&cut<next)next=cut;}else if(cut<offset&&cut>next)next=cut;}
            if(port.Chain==source.Chain){CutAt(source.Step);CutAt(source.Step+1);}
            if(port.Chain==target.Chain){CutAt(target.Step);CutAt(target.Step+1);}
            var costs=fastest?chain.Seconds:chain.Metres;
            // Full immutable chains are the common case. Their explicit array
            // bounds let Mono eliminate redundant range checks. Every original
            // float addition still executes in exactly the original order.
            if(port.Direction>0)
            {
                if(offset==0&&next==costs.Length)for(int i=0;i<costs.Length;i++)candidate+=costs[i];
                else for(int i=offset;i<next;i++)candidate+=costs[i];
            }
            else
            {
                if(offset==costs.Length&&next==0)for(int i=costs.Length-1;i>=0;i--)candidate+=costs[i];
                else for(int i=offset-1;i>=next;i--)candidate+=costs[i];
            }
            int destination=chain.Nodes[next],slot=Slot(destination);float existing=compressedVisitMarks[slot]==searchGeneration?compressedDistances[slot]:float.PositiveInfinity;
            if(candidate>=existing)
            {
                if(candidate==existing&&TryLink(destination,out var old)&&(old.Previous!=node||old.Chain!=port.Chain||old.From!=offset||old.To!=next))compressedAmbiguity[Slot(destination)]=true;
                return;
            }
            compressedVisitMarks[slot]=searchGeneration;compressedDistances[slot]=candidate;
            compressedLinkMarks[slot]=searchGeneration;
            compressedLinkData[slot]=new ChainLink(node,port.Chain,offset,next);compressedAmbiguity[slot]=false;EnqueueSearch(new HeapItem(destination,candidate));
        }
        float selectedGoalQueueDistance=float.NaN;bool ambiguousGoal=false;
        while(searchHeap.Count>0)
        {
            var item=DequeueSearch();int itemSlot=Slot(item.Node);
            float queued=compressedVisitMarks[itemSlot]==searchGeneration?compressedDistances[itemSlot]:float.PositiveInfinity;
            if(item.Distance>queued+.001f)continue;if(item.Distance>best)break;
            if(item.Node==target.A)ConsiderCompressedGoal(item.Node,item.Distance,item.Distance+to.T*targetCost,ref best,ref bestEnd,ref selectedGoalQueueDistance,ref ambiguousGoal);
            if((!target.OneWay||to.T>=.99999f)&&item.Node==target.B)ConsiderCompressedGoal(item.Node,item.Distance,item.Distance+(1f-to.T)*targetCost,ref best,ref bestEnd,ref selectedGoalQueueDistance,ref ambiguousGoal);
            int routingSlot=endpointRoutingSlots[item.Node];
            if(routingSlot!=0)
            {var list=routingPorts[routingSlot-1];if(list!=null)foreach(var port in list)Walk(item.Node,item.Distance,port);}
            else
            {
                int chain=-1,offset=0;
                if(item.Node==source.A){chain=source.Chain;offset=source.Step;}
                else if(item.Node==source.B){chain=source.Chain;offset=source.Step+1;}
                else if(item.Node==target.A){chain=target.Chain;offset=target.Step;}
                else if(item.Node==target.B){chain=target.Chain;offset=target.Step+1;}
                if(chain<0)throw new InvalidOperationException("Routing index encountered an unbound original interior node");
                Walk(item.Node,item.Distance,new ChainPort(chain,offset,1));if(!polyChains[chain].OneWay)Walk(item.Node,item.Distance,new ChainPort(chain,offset,-1));
            }
        }
        if(bestEnd<0)return true;if(ambiguousGoal)return false;
        // Compression can change heap timing at equal-cost joins. Preserve the
        // old route, signs and vertex order by rerunning its exact heap only
        // when a potentially ambiguous merge lies on the chosen path.
        int cursor=bestEnd;while(TryLink(cursor,out var link)){if(compressedAmbiguity[Slot(cursor)])return false;cursor=link.Previous;}
        cursor=bestEnd;
        while(TryLink(cursor,out var path))
        {
            var chain=polyChains[path.Chain];int direction=path.To>path.From?1:-1;
            for(int offset=path.To;offset!=path.From;offset-=direction)
            {
                int node=chain.Nodes[offset],parent=chain.Nodes[offset-direction];searchPrevious[node]=parent;searchSigns[node]=direction>0&&offset==1?chain.Sign:null;
            }
            cursor=path.Previous;
        }
        searchPrevious[cursor]=-1;searchSigns[cursor]=null;return true;
    }
    private static void ConsiderCompressedGoal(int node,float queueDistance,float candidate,ref float best,ref int bestEnd,ref float selectedQueueDistance,ref bool ambiguous)
    {
        if(candidate<best){best=candidate;bestEnd=node;selectedQueueDistance=queueDistance;ambiguous=false;}
        else if(candidate==best&&bestEnd>=0&&node!=bestEnd&&queueDistance==selectedQueueDistance)ambiguous=true;
    }
    private void PrepareRoutingIndex()
    {
        snapMarks=new int[segments.Count];searchMarks=new int[nodes.Count];searchPrevious=new int[nodes.Count];searchDistances=new float[nodes.Count];searchSigns=new string[nodes.Count];
        endpointRoutingSlots=new int[nodes.Count];
        var routingIds=new List<int>(endpointNodeIds);routingIds.Sort();
        routingPorts=new List<ChainPort>[routingIds.Count];
        for(int i=0;i<routingIds.Count;i++)
        {
            int node=routingIds[i];endpointRoutingSlots[node]=i+1;
            if(endpointPorts.TryGetValue(node,out var ports))routingPorts[i]=ports;
        }
        compressedLinkMarks=new int[routingIds.Count+4];compressedLinkData=new ChainLink[routingIds.Count+4];compressedAmbiguity=new bool[routingIds.Count+4];
        compressedVisitMarks=new int[routingIds.Count+4];compressedDistances=new float[routingIds.Count+4];
        for(int i=0;i<segments.Count;i++)
        {
            var a=segments[i].Start;var b=segments[i].End;
            if(!Indexable(a.x)||!Indexable(a.z)||!Indexable(b.x)||!Indexable(b.z)){snapIndexUsable=false;continue;}
            int x0=SnapCell(Mathf.Min(a.x,b.x)),x1=SnapCell(Mathf.Max(a.x,b.x)),z0=SnapCell(Mathf.Min(a.z,b.z)),z1=SnapCell(Mathf.Max(a.z,b.z));
            if((long)(x1-x0+1)*(z1-z0+1)>1024){longSnapSegments.Add(i);continue;}
            for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
            {long key=SnapKey(x,z);if(!snapCells.TryGetValue(key,out var list))snapCells.Add(key,list=new List<int>());list.Add(i);}
        }
    }
    private static bool Indexable(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value)&&Mathf.Abs(value)<100000000f;
    private static int SnapCell(float value)=>(int)Math.Floor(value/SnapCellSize);
    private static long SnapKey(int x,int z)=>((long)x<<32)|(uint)z;
    private void CollectSnapCandidates(Vector2 point)
    {
        snapCandidates.Clear();if(!snapIndexUsable||!Indexable(point.x)||!Indexable(point.y)){for(int i=0;i<segments.Count;i++)snapCandidates.Add(i);return;}
        if(++snapGeneration==0){Array.Clear(snapMarks,0,snapMarks.Length);snapGeneration=1;}
        for(int z=SnapCell(point.y-MaxSnap-.01f);z<=SnapCell(point.y+MaxSnap+.01f);z++)for(int x=SnapCell(point.x-MaxSnap-.01f);x<=SnapCell(point.x+MaxSnap+.01f);x++)
            if(snapCells.TryGetValue(SnapKey(x,z),out var list))foreach(int i in list)if(snapMarks[i]!=snapGeneration){snapMarks[i]=snapGeneration;snapCandidates.Add(i);}
        foreach(int i in longSnapSegments)if(snapMarks[i]!=snapGeneration){snapMarks[i]=snapGeneration;snapCandidates.Add(i);}
        snapCandidates.Sort();
    }
    private bool Project(Vector3 position,bool useHeight,TargetLevel level,out Snap best)
    {
        if(!snapIndexUsable||!Indexable(position.x)||!Indexable(position.z))return ProjectLinear(position,useHeight,level,out best);
        CollectSnapCandidates(XZ(position));best=new Snap{Segment=-1,Distance=float.PositiveInfinity};float bestScore=float.PositiveInfinity,nearestFlat=float.PositiveInfinity;Vector2 flat=XZ(position);
        if(!useHeight)foreach(int index in snapCandidates)
        {
            Segment segment=segments[index];Vector2 a=XZ(segment.Start),d=XZ(segment.End)-a;if(d.sqrMagnitude<.000001f)continue;
            float t=Mathf.Clamp01(Vector2.Dot(flat-a,d)/d.sqrMagnitude);nearestFlat=Mathf.Min(nearestFlat,Vector2.Distance(a+d*t,flat));
        }
        bool ambiguous=false;
        foreach(int i in snapCandidates)
        {
            Segment segment=segments[i];Vector2 start=XZ(segment.Start),d=XZ(segment.End)-start;if(d.sqrMagnitude<.000001f)continue;
            float t=Mathf.Clamp01(Vector2.Dot(flat-start,d)/d.sqrMagnitude);Vector3 point=Vector3.Lerp(segment.Start,segment.End,t);
            float horizontal=Vector2.Distance(XZ(point),flat),vertical=Mathf.Abs(position.y-point.y);
            if(horizontal>MaxSnap||(useHeight&&vertical>3.5f)||(!useHeight&&horizontal>nearestFlat+3.5f))continue;
            float score=horizontal+(useHeight?Mathf.Abs(vertical-.8f)*1.5f:segment.SnapPenalty);
            if(!useHeight&&best.Segment>=0&&Mathf.Abs(point.y-best.Point.y)>3f)
            {
                if(level==TargetLevel.Automatic)ambiguous=true;
                else if((level==TargetLevel.Ground&&point.y<best.Point.y)||(level==TargetLevel.Upper&&point.y>best.Point.y))
                {bestScore=score;best=new Snap{Segment=i,T=t,Point=point,Distance=horizontal};}continue;
            }
            if(score<bestScore){bestScore=score;best=new Snap{Segment=i,T=t,Point=point,Distance=horizontal};}
        }
        if(!useHeight&&level==TargetLevel.Automatic&&ambiguous){DestinationAmbiguous=true;return false;}return best.Segment>=0;
    }
    private void BeginSearch()
    {
        if(++searchGeneration==0){Array.Clear(searchMarks,0,searchMarks.Length);Array.Clear(compressedLinkMarks,0,compressedLinkMarks.Length);Array.Clear(compressedVisitMarks,0,compressedVisitMarks.Length);searchGeneration=1;}
        searchHeap.Clear();
    }
    private float SearchDistance(int node)=>searchMarks[node]==searchGeneration?searchDistances[node]:float.PositiveInfinity;
    private void SeedSearch(int node,float distance)
    {
        if(distance>=SearchDistance(node))return;searchMarks[node]=searchGeneration;searchDistances[node]=distance;searchPrevious[node]=-1;searchSigns[node]=null;EnqueueSearch(new HeapItem(node,distance));
    }
    private void EnqueueSearch(HeapItem item)=>Push(searchHeap,item);
    private HeapItem DequeueSearch()=>Pop(searchHeap);
    private void Append(Vector3 point)
    {
        Vector2 p = XZ(point);
        if (path3D.Count == 0 || (path3D[path3D.Count - 1] - point).sqrMagnitude > .0001f)
        {
            if (path3D.Count > 0) Distance += Vector3.Distance(path3D[path3D.Count - 1], point);
            points.Add(p); path3D.Add(point);
        }
    }

    private void RecordSign(string sign)
    {
        if (sign == null || NextSign != null) return;
        NextSign = sign;
        NextSignDistance = Distance;
    }

    private static void Consider(int node, float candidate, ref float best, ref int bestEnd)
    { if (candidate < best) { best = candidate; bestEnd = node; } }
    private static void Seed(int node, float value, float[] dist, List<HeapItem> heap)
    { if (value < dist[node]) { dist[node] = value; Push(heap, new HeapItem(node, value)); } }
    private static void Push(List<HeapItem> heap, HeapItem item)
    {
        int i = heap.Count; heap.Add(item);
        while (i > 0) { int p = (i - 1) / 2; if (heap[p].Distance <= item.Distance) break; heap[i] = heap[p]; i = p; }
        heap[i] = item;
    }
    private static HeapItem Pop(List<HeapItem> heap)
    {
        HeapItem result = heap[0], last = heap[heap.Count - 1]; heap.RemoveAt(heap.Count - 1);
        if (heap.Count == 0) return result;
        int i = 0;
        while (true)
        {
            int child = i * 2 + 1; if (child >= heap.Count) break;
            if (child + 1 < heap.Count && heap[child + 1].Distance < heap[child].Distance) child++;
            if (last.Distance <= heap[child].Distance) break;
            heap[i] = heap[child]; i = child;
        }
        heap[i] = last; return result;
    }
    private void FindManeuver()
    {
        ManeuverDistance = Distance;
        float travelled = 0f;
        for (int i = 1; i + 1 < points.Count; i++)
        {
            travelled += Vector3.Distance(path3D[i - 1], path3D[i]);
            // Mouse-picked targets can snap a few metres along the cross road
            // at the destination. Do not announce that tiny terminal stub as
            // an upcoming turn kilometres before reaching the target.
            if (Distance - travelled < 15f) continue;
            Vector2 before = DirectionFrom(i, -1), after = DirectionFrom(i, 1);
            if (before.sqrMagnitude < .001f || after.sqrMagnitude < .001f) continue;
            float angle = Vector2.SignedAngle(before, after);
            if (Mathf.Abs(angle) < 35f) continue;
            Maneuver = Mathf.Abs(angle) > 150f ? "Wenden" : angle > 0f ? "Links abbiegen" : "Rechts abbiegen";
            ManeuverDistance = travelled; return;
        }
    }
    private Vector2 DirectionFrom(int index, int step)
    {
        Vector2 origin = points[index], current = origin; float remaining = 20f;
        for (int i = index + step; i >= 0 && i < points.Count; i += step)
        {
            float length = Vector2.Distance(current, points[i]);
            if (length >= remaining && length > .001f) { current = Vector2.Lerp(current, points[i], remaining / length); break; }
            remaining -= length; current = points[i];
        }
        return step < 0 ? (origin - current).normalized : (current - origin).normalized;
    }
}
