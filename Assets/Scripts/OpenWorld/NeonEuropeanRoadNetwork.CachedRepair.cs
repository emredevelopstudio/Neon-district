#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class NeonEuropeanRoadNetwork
{
    [Serializable] public sealed class RejectedCachedMovement
    {
        public string id,from,to,status="REJECTED",reason;
        public bool originalEndpointMatch,originalSupported,originalRadiusUnbounded,geometryCertified=false;
        public float originalMinimumRadius;
        public Vector3[] originalPoints;
    }
    [Serializable] public sealed class CurrentCloverPortBinding
    {public string id,loopId;public int loopSegment,a7Segment;public float loopT,a7T,gapMetres,heightDifference;public bool headingMergeOnly;public Vector3 loopPoint,a7Point;}
    [Serializable] public sealed class CachedRepairReport
    {
        public string parentDigest,parentSourceRevision,resultDigest;
        public bool freshCurrentReferenceConstruction;
        public bool editorOnly=true,qaPending=true,nativeSourceXZUnchanged=true,allParentNativeVerticesRetained,actualVehicleDrive=false;
        public int roadsBefore,roadsAfter,lanesBefore,lanesAfter,privatePorts,splitNativeParts,laneCapsInset,arcMovements,laneCentreMovements,retainedOriginalMovements,rejectedNewMovements,a7PortBindings,a7CertifiedMovements,neighbourLoopBindings,otherSourceBandBindings,rejectedOriginalMovements;
        public List<CurrentCloverPortBinding> currentCloverPorts=new List<CurrentCloverPortBinding>();
        public List<string> unresolved=new List<string>();
        public List<RejectedCachedMovement> rejectedMovements=new List<RejectedCachedMovement>();
        public int closedSeamsRepaired,closedSeamsAlreadySupported,closedSeamsRejected;
        public int driftkaiForecourtCirculations,ringFollowingMovements;
        public List<ClosedNativeSeamRepair> closedSeamRepairs=new List<ClosedNativeSeamRepair>();
    }
    // Same strict certification engine, fed only by a transient capture of
    // the network freshly built from this revision in this Editor invocation.
    // No persisted old candidate, old graph digest or stale resource is read.
    public static Network CertifyFreshReferenceNetworkForAudit(Network fresh,string currentSourceRevision,Func<Vector3,bool> supported,out CachedRepairReport report)
    {
        if(!NeonReferenceWorldRevision.Enabled||!NeonExactRoadWorld.AuditForce||fresh==null||supported==null||string.IsNullOrEmpty(currentSourceRevision)||currentSourceRevision.Length!=64)throw new InvalidOperationException("Fresh current reference graph/source/native support required");
        var sources=new HashSet<string>(StringComparer.Ordinal);var native=new HashSet<string>(StringComparer.Ordinal);foreach(var road in fresh.Roads){sources.Add(road.SourceId);if(road.SourceId.StartsWith("map:",StringComparison.Ordinal))native.Add(road.SourceId);}NeonReferenceRoadSourceInventory.RequireObserved(sources,native);
        var transient=NeonExactNavigationBake.Capture(fresh);transient.sourceRevision=currentSourceRevision;transient.networkGeometrySha256=ExactNetworkDigest(fresh);transient.candidateTest=transient.qaPending=true;transient.buildPurpose="candidate-test";
        try{var result=RepairMeasuredCandidateForAudit(transient,transient.networkGeometrySha256,supported,out report);report.freshCurrentReferenceConstruction=true;return result;}
        finally{UnityEngine.Object.DestroyImmediate(transient);}
    }
    // Explicit owned-candidate rebase. It does not load through the runtime
    // cache gate, silently accept stale input pins, or repeat the raw planner.
    // The caller pins the old full point-bit digest and then measures every
    // resulting lane/movement against freshly built actual road colliders.
    public static Network RepairMeasuredCandidateForAudit(NeonExactNavigationBake prior,string expectedParentDigest,Func<Vector3,bool> supported,out CachedRepairReport report)
    {
        if(!NeonExactRoadWorld.AuditForce||!NeonMapRebuildMode.Enabled||prior==null||supported==null)throw new InvalidOperationException("Explicit editor audit force, owned actual candidate and physical support callback required");
        if(!prior.candidateTest||!prior.qaPending||prior.acceptedNavigationAudit||prior.mapSha256!=NeonExactRoadLayout.Shared.SourceMapSha256||
           string.IsNullOrEmpty(expectedParentDigest)||prior.networkGeometrySha256!=expectedParentDigest)
            throw new InvalidOperationException("Only the explicitly pinned QA_PENDING parent graph may be repaired");
        var original=RestoreExactBake(prior);
        report=new CachedRepairReport{parentDigest=expectedParentDigest,parentSourceRevision=prior.sourceRevision,roadsBefore=original.Roads.Count,lanesBefore=original.Lanes.Count};
        var stats=report;
        var roads=new List<Road>(original.Roads);var oldRoads=new HashSet<Road>(roads);destinationPorts.Clear();
        var cloverNodes=new Dictionary<string,List<NeonExactCloverConnections.Definition>>();
        List<Road> FindPrivate(string id)
        {var result=new List<Road>();foreach(var r in roads)if(r.SourceId==id)result.Add(r);if(result.Count==0)throw new InvalidOperationException("Private candidate source missing: "+id);return result;}
        void RenameNode(string oldNode,string newNode)
        {
            if(oldNode==newNode)return;
            for(int i=0;i<roads.Count;i++)
            {var r=roads[i];if(r.Start==oldNode||r.End==oldNode)roads[i]=new Road(CachedRoadData(r,Copy(r.Points),r.Id,r.Start==oldNode?newNode:r.Start,r.End==oldNode?newNode:r.End));}
            if(cloverNodes.TryGetValue(oldNode,out var bindings))
            {cloverNodes.Remove(oldNode);if(!cloverNodes.TryGetValue(newNode,out var target))cloverNodes.Add(newNode,target=new List<NeonExactCloverConnections.Definition>());target.AddRange(bindings);}
        }
        string BindPosition(string sourceId,Vector3 expected,string requestedNode=null)
        {
            Vector3 best=default;Road owner=null;double bestStation=0;float gap=float.PositiveInfinity;
            foreach(var r in roads)if(r.SourceId==sourceId)
            {
                double station=0;for(int i=1;i<r.Points.Count;i++)
                {
                    var a=r.Points[i-1];var d=r.Points[i]-a;float length=d.magnitude,t=length>0?Mathf.Clamp01(Vector3.Dot(expected-a,d)/(length*length)):0;var p=a+d*t;float distance=Vector3.Distance(p,expected);
                    if(distance<gap){gap=distance;best=p;bestStation=station+(double)t*length;owner=r;}station+=length;
                }
            }
            if(owner==null||gap>.03f)throw new InvalidOperationException("Pinned cached native source no longer supports exact measured port: "+sourceId);
            double total=StationLength(owner.Points);
            if(bestStation<=.02){if(requestedNode!=null)RenameNode(owner.Start,requestedNode);return requestedNode??owner.Start;}
            if(bestStation>=total-.02){if(requestedNode!=null)RenameNode(owner.End,requestedNode);return requestedNode??owner.End;}
            string node=requestedNode??("measured-port:"+sourceId+":"+bestStation.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
            var left=CachedRoadData(owner,SliceStations(owner.Points,0,bestStation),owner.Id+":private-port:0",owner.Start,node);
            var right=CachedRoadData(owner,SliceStations(owner.Points,bestStation,total),owner.Id+":private-port:1",node,owner.End);
            int index=roads.IndexOf(owner);roads.RemoveAt(index);roads.Insert(index,new Road(right));roads.Insert(index,new Road(left));stats.splitNativeParts++;
            return node;
        }
        string BindNative(NeonExactRoadLayout.Footpoint foot)=>BindPosition(foot.Line.Id,NeonExactRoadWorld.Point(foot.PositionXZ));
        foreach(var site in NeonDestinations.All)
        {
            var definition=NeonMapDestinationAccess.Get(site.Id,site.RoadStart,site.RoadEnd);
            if(!definition.StartPort.HasValue&&!definition.EndPort.HasValue&&!definition.ReplacePrivateGeometry)continue;
            var parts=FindPrivate(site.RoadId);var previous=parts[0];string start=previous.Start,end=parts[parts.Count-1].End;
            if(definition.StartPort.HasValue){start=BindNative(definition.StartPort.Value);report.privatePorts++;}
            if(definition.EndPort.HasValue){end=BindNative(definition.EndPort.Value);report.privatePorts++;}
            if(!definition.StartPort.HasValue&&!PointBitsEqual(previous.Points[0],definition.Points[0]))start=Key(definition.Points[0]);
            if(!definition.EndPort.HasValue&&!PointBitsEqual(parts[parts.Count-1].Points[parts[parts.Count-1].Points.Count-1],definition.Points[definition.Points.Length-1]))end=Key(definition.Points[definition.Points.Length-1]);
            var data=CachedRoadData(previous,(Vector3[])definition.Points.Clone(),previous.Id,start,end);int index=roads.IndexOf(previous);
            foreach(var part in parts)roads.Remove(part);roads.Insert(index,new Road(data));
        }
        foreach(var port in NeonExactCloverConnections.All)
        {
            Vector3 a=NeonExactCloverConnections.LoopPoint(port),b=NeonExactCloverConnections.A7Point(port);
            report.currentCloverPorts.Add(new CurrentCloverPortBinding{id=port.Id,loopId=port.LoopId,loopSegment=port.LoopSegment,a7Segment=port.A7Segment,loopT=port.LoopT,a7T=port.A7T,gapMetres=Vector3.Distance(a,b),heightDifference=Mathf.Abs(a.y-b.y),headingMergeOnly=port.HeadingMergeOnly,loopPoint=a,a7Point=b});
            if(Mathf.Abs(a.y-b.y)>.03f)throw new InvalidOperationException("Measured clover/A7 port lost its actual common level: "+port.Id);
            string node=BindPosition(NeonExactCloverConnections.A7Id,b);BindPosition(port.LoopId,a,node);
            if(!cloverNodes.TryGetValue(node,out var list))cloverNodes.Add(node,list=new List<NeonExactCloverConnections.Definition>());list.Add(port);report.a7PortBindings++;
        }
        foreach(var port in NeonExactCloverNeighbourPorts.All)
        {
            var a=NeonExactCloverNeighbourPorts.Point(port.First,port.SegmentA,port.TA);var b=NeonExactCloverNeighbourPorts.Point(port.Second,port.SegmentB,port.TB);
            if(Mathf.Abs(a.y-b.y)>.03f)throw new InvalidOperationException("Neighbouring original clover loops lost their common physical level");
            string node=BindPosition(port.First,a);BindPosition(port.Second,b,node);report.neighbourLoopBindings++;
        }
        foreach(var port in NeonExactNativeBandConnections.All)
        {
            var a=NeonExactNativeBandConnections.Point(port.First,port.SegmentA,port.TA);var b=NeonExactNativeBandConnections.Point(port.Second,port.SegmentB,port.TB);
            if(Mathf.Abs(a.y-b.y)>.03f)throw new InvalidOperationException("Measured native band port lost its actual common physical level: "+port.Id);
            string node=BindPosition(port.First,a);BindPosition(port.Second,b,node);report.otherSourceBandBindings++;
        }
        var ends=new Dictionary<string,List<Road>>();foreach(var r in roads){Register(ends,r.Start,r);Register(ends,r.End,r);}
        var retained=new HashSet<Road>(roads);var lanes=new List<Lane>();
        foreach(var lane in original.Lanes)if(retained.Contains(lane.Road))lanes.Add(lane);
        foreach(var r in roads)if(!oldRoads.Contains(r))
        {
            float length=Length(r.Points),a=Cut(r,r.Start,ends),b=Cut(r,r.End,ends),factor=Mathf.Min(1,length*.8f/Mathf.Max(.01f,a+b));
            var path=Slice(r.Points,a*factor,length-b*factor);float first=r.Kind==RoadKind.Motorway?2:r.Kind==RoadKind.Roundabout?0:r.SourceId.StartsWith("map:",StringComparison.Ordinal)?r.Width*.25f:2.5f;
            for(int k=0;k<r.LaneCount;k++)foreach(bool forward in r.OneWay?new[]{true}:new[]{true,false})
            {
                var p=Offset(path,forward,first+k*r.LaneWidth);if(r.SourceId.StartsWith("map:",StringComparison.Ordinal))for(int j=0;j<p.Length;j++)p[j].y=NeonExactRoadWorld.Height(new Vector2(p[j].x,p[j].z));
                lanes.Add(new Lane(r,forward,k,p));
            }
        }
        // A 5cm driven-lane inset avoids exact-cap ray roundoff. Source road
        // endpoints, native map vertices and terminal node IDs remain intact.
        for(int i=0;i<lanes.Count;i++)
        {
            var lane=lanes[i];var r=lane.Road;
            if(!r.SourceId.StartsWith("map:",StringComparison.Ordinal)||r.Kind!=RoadKind.Street||r.Start==r.End)continue;
            bool head=ends[lane.Start].Count==1,tail=ends[lane.End].Count==1;if(!head&&!tail)continue;
            float total=Length(lane.Points);if(total<.15f)continue;
            float startInset=head?ExactTerminalLaneCapInset(lane,true):0,endInset=tail?ExactTerminalLaneCapInset(lane,false):0;
            if(startInset+endInset<.0001f)continue;
            var p=Slice(lane.Points,startInset,total-endInset);
            lanes[i]=new Lane(r,lane.Forward,lane.Index,p);report.laneCapsInset++;
        }
        var closedSeams=RepairClosedNativeSeams(lanes,original.Roads,original.Movements,supported,report);
        var rejectedSeamContexts=new HashSet<string>(StringComparer.Ordinal);foreach(var seam in report.closedSeamRepairs)
            if(seam.status.StartsWith("REJECTED",StringComparison.Ordinal))rejectedSeamContexts.Add(seam.fromLane+">"+seam.toLane);
        var incoming=new Dictionary<string,List<Lane>>();var outgoing=new Dictionary<string,List<Lane>>();foreach(var l in lanes){Register(incoming,l.End,l);Register(outgoing,l.Start,l);}
        var originals=new Dictionary<string,Movement>(StringComparer.Ordinal);foreach(var m in original.Movements)originals.Add(m.Id,m);
        var moves=new List<Movement>();
        foreach(var pair in incoming)if(outgoing.TryGetValue(pair.Key,out var next))foreach(var from in pair.Value)foreach(var to in next)
        {
            // A vehicle arriving at the original Driftkai parking target must
            // be able to leave its large existing paved forecourt. This exact
            // private circulation is independently radius/C1/asphalt certified;
            // it grants no public-road U-turn or same-road shortcut elsewhere.
            if(TryDriftkaiForecourtCirculation(from,to,supported,out var circulation,out var circulationTurn))
            {
                moves.Add(new Movement(from,to,circulationTurn,Priority.PublicRoad,circulation.Points));
                report.driftkaiForecourtCirculations++;report.arcMovements++;continue;
            }
            Turn turn;NeonExactCloverConnections.Definition clover=null;
            bool a7=from.Road.SourceId==NeonExactCloverConnections.A7Id||to.Road.SourceId==NeonExactCloverConnections.A7Id;
            bool oneMotorway=(from.Road.Kind==RoadKind.Motorway)!=(to.Road.Kind==RoadKind.Motorway);
            if(a7&&oneMotorway)
            {
                if(cloverNodes.TryGetValue(pair.Key,out var options))foreach(var option in options)
                {
                    var main=from.Road.Kind==RoadKind.Motorway?from:to;var loop=ReferenceEquals(main,from)?to:from;
                    if(loop.Road.SourceId!=option.LoopId||main.Index!=1||main.Forward!=NeonExactCloverConnections.ForwardSide(option))continue;
                    if(option.HeadingMergeOnly&&Vector3.Dot(Tangent(from.Points,true),Tangent(to.Points,false))<.7f)continue;
                    clover=option;break;
                }
                if(clover==null)continue;turn=to.Road.Kind==RoadKind.Motorway?Turn.Merge:Turn.Diverge;
            }
            else if(!Permitted(from,to,ends[pair.Key].Count==2,out turn))continue;
            string id=from.Id+">"+to.Id;
            Func<Vector3,bool> support=clover==null?supported:(Func<Vector3,bool>)(p=>supported(p)&&NeonExactCloverConnections.CorrectSide(clover,p));
            if(closedSeams.TryGetValue(id,out var seamCurve))
            {moves.Add(new Movement(from,to,turn,Rule(from,to),seamCurve.Points));if(seamCurve.Method=="retained physically supported C1-valid parent curve")report.retainedOriginalMovements++;else report.arcMovements++;if(seamCurve.LaneCentreApproach)report.laneCentreMovements++;continue;}
            if(!rejectedSeamContexts.Contains(id)&&NeonVehicleTurnGeometry.TryCreate(from.Points,to.Points,from.Road.Width,to.Road.Width,support,
                from.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)||to.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)?(Func<Vector2,float>)NeonExactRoadWorld.Height:null,out var curve))
            {
                moves.Add(new Movement(from,to,turn,clover!=null&&turn==Turn.Merge?Priority.MergeYield:Rule(from,to),curve.Points));report.arcMovements++;if(curve.LaneCentreApproach)report.laneCentreMovements++;if(clover!=null)report.a7CertifiedMovements++;continue;
            }
            if(originals.TryGetValue(id,out var old))
            {
                bool sameEndpoints=OriginalCachedMovementEndpointsMatch(old,from,to);
                bool oldSupported=sameEndpoints&&NeonVehicleTurnGeometry.Supported(old.Points,support);
                float oldRadius=NeonVehicleTurnGeometry.Radius(old.Points);
                if(!rejectedSeamContexts.Contains(id)&&sameEndpoints&&oldSupported&&oldRadius>=NeonVehicleTurnGeometry.MinimumRadius)
                {
                    moves.Add(new Movement(from,to,old.Direction,old.Rule,Copy(old.Points)));report.retainedOriginalMovements++;continue;
                }
                if(clover==null&&TryAlongRing(from,to,roads,support,out var ringCurve))
                {moves.Add(new Movement(from,to,turn,Rule(from,to),ringCurve.Points));report.arcMovements++;report.ringFollowingMovements++;continue;}
                // Rejected original evidence stays complete in the report,
                // but cannot remain a drivable GPS/AI permission edge.
                string reason=rejectedSeamContexts.Contains(id)?"Existing original joint failed final C1/lane-context certification":!sameEndpoints?"Measured port changed the lane endpoint; old shape cannot be reused":!oldSupported?"Actual asphalt does not support original centre/wheel rows":"Original curvature violates radius>=4.967m";
                report.rejectedOriginalMovements++;
                report.rejectedMovements.Add(new RejectedCachedMovement{id=id,from=from.Id,to=to.Id,reason=reason,originalEndpointMatch=sameEndpoints,originalSupported=oldSupported,originalMinimumRadius=float.IsInfinity(oldRadius)?0:oldRadius,originalRadiusUnbounded=float.IsPositiveInfinity(oldRadius),originalPoints=Copy(old.Points)});
                report.unresolved.Add(id+": REJECTED original; "+reason);
            }
            else
            {
                report.rejectedNewMovements++;
                report.rejectedMovements.Add(new RejectedCachedMovement{id=id,from=from.Id,to=to.Id,reason="New internal movement has no certified supported radius>=4.967m curve",originalPoints=Array.Empty<Vector3>()});
                report.unresolved.Add(id+": REJECTED new physical movement; no edge added");
            }
        }
        var retainedPoints=new HashSet<(string,int,int,int)>();var sources=new HashSet<string>();var nativeSources=new HashSet<string>();
        (string,int,int,int) Bits(string id,Vector3 p)=>(id,BitConverter.ToInt32(BitConverter.GetBytes(p.x),0),BitConverter.ToInt32(BitConverter.GetBytes(p.y),0),BitConverter.ToInt32(BitConverter.GetBytes(p.z),0));
        foreach(var road in roads)
        {
            if(road.Points.Count<2||Length(road.Points)<=0)throw new InvalidOperationException("Cached repair emitted an empty/nonpositive road: "+road.Id);
            sources.Add(road.SourceId);if(!road.SourceId.StartsWith("map:",StringComparison.Ordinal))continue;nativeSources.Add(road.SourceId);
            foreach(var p in road.Points)retainedPoints.Add(Bits(road.SourceId,p));
        }
        foreach(var road in original.Roads)if(road.SourceId.StartsWith("map:",StringComparison.Ordinal))foreach(var p in road.Points)
            if(!retainedPoints.Contains(Bits(road.SourceId,p)))throw new InvalidOperationException("Cached repair lost an original measured native vertex: "+road.Id);
        if(NeonReferenceWorldRevision.Enabled)NeonReferenceRoadSourceInventory.RequireObserved(sources,nativeSources);
        else if(nativeSources.Count!=275||sources.Count!=291)throw new InvalidOperationException("Cached repair lost an original source identity");
        report.allParentNativeVerticesRetained=true;
        var result=new Network(roads,lanes,moves);report.roadsAfter=roads.Count;report.lanesAfter=lanes.Count;report.resultDigest=ExactNetworkDigest(result);
        return result;
    }
    static bool OriginalCachedMovementEndpointsMatch(Movement original,Lane from,Lane to)
    {return original.Points.Count>=2&&PointBitsEqual(original.Points[0],from.Points[from.Points.Count-1])&&PointBitsEqual(original.Points[original.Points.Count-1],to.Points[0]);}
    // Idempotent across Work -> Main candidate rebases: measure the existing
    // lane cap against its unchanged original source cap. Never remove a new
    // 5cm on every cached audit or progressively shorten a terminal lane.
    static float ExactTerminalLaneCapInset(Lane lane,bool atStart)
    {
        var road=lane.Road;int n=lane.Forward?(atStart?0:road.Points.Count-1):(atStart?road.Points.Count-1:0);
        Vector3 direction=lane.Forward?Tangent(road.Points,!atStart):-Tangent(road.Points,atStart);
        float offset=road.Width*.25f+lane.Index*road.LaneWidth;
        Vector3 originalCap=road.Points[n]+Right(direction)*offset;
        Vector3 inward=atStart?Tangent(lane.Points,false):-Tangent(lane.Points,true);
        float distance=Vector3.Dot(lane.Points[atStart?0:lane.Points.Count-1]-originalCap,inward);
        return distance>=.049f?0:Mathf.Max(0,.05f-distance);
    }
    static NeonExactNavigationBake.RoadData CachedRoadData(Road road,Vector3[] points,string id,string start,string end)
    {return new NeonExactNavigationBake.RoadData{id=id,sourceId=road.SourceId,start=start,end=end,kind=road.Kind,width=road.Width,laneWidth=road.LaneWidth,laneCount=road.LaneCount,oneWay=road.OneWay,points=points};}
}
#endif
