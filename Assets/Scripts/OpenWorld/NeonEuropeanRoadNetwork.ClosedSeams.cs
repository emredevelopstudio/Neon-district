#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class NeonEuropeanRoadNetwork
{
    [Serializable] public sealed class ClosedNativeSeamRepair
    {
        public string sourceId,fromLane,toLane,status,method;
        public bool sameSource,originalClosedSource,originalShared3DNode,fromRebuiltWithinOwnOriginalRoad,toRebuiltWithinOwnOriginalRoad;
        public Vector3 originalTail,originalHead,derivedTail,derivedHead;
        public float fromInset,toInset,minimumRadius;
        public bool roadAndSourcePointsUnchanged=true,actualVehicleDrive=false;
    }
    // Same-direction continuity on originally closed sources, and existing
    // shared original 3D topology joints, including internal source crossings.
    // No new node, opposing lane, motorway transfer, source point or street.
    // A failed original joint stays rejected until real support and curvature
    // permit a bounded derived-lane correction.
    static Dictionary<string,NeonVehicleTurnGeometry.Result> RepairClosedNativeSeams(
        List<Lane> lanes,IReadOnlyList<Road> originalRoads,IReadOnlyList<Movement> parentMovements,Func<Vector3,bool> supported,CachedRepairReport report)
    {
        var result=RepairOriginal877Stem(lanes,parentMovements,supported,NeonExactRoadWorld.Height,report);
        var ranges=new Dictionary<string,(Vector3 Start,Vector3 End)>(StringComparer.Ordinal);
        var originalNodes=new Dictionary<string,List<(string Source,Vector3 Point)>>(StringComparer.Ordinal);
        void RecordOriginalNode(string node,string source,Vector3 point)
        {if(!originalNodes.TryGetValue(node,out var list))originalNodes.Add(node,list=new List<(string,Vector3)>());list.Add((source,point));}
        foreach(var road in originalRoads)
        {
            if(!ranges.TryGetValue(road.SourceId,out var range))range=(road.Points[0],road.Points[road.Points.Count-1]);
            else range.End=road.Points[road.Points.Count-1];ranges[road.SourceId]=range;
            RecordOriginalNode(road.Start,road.SourceId,road.Points[0]);RecordOriginalNode(road.End,road.SourceId,road.Points[road.Points.Count-1]);
        }
        bool OriginalSharedJoint(Lane from,Lane to,Vector3 tail,Vector3 head)
        {
            if(!originalNodes.TryGetValue(from.End,out var arms))return false;
            bool a=false,b=false;foreach(var arm in arms)
            {a|=arm.Source==from.Road.SourceId&&Vector3.Distance(arm.Point,tail)<=.03f;b|=arm.Source==to.Road.SourceId&&Vector3.Distance(arm.Point,head)<=.03f;}
            return a&&b;
        }
        IEnumerable<(float From,float To)> Insets(double maximumFrom,double maximumTo)
        {
            float Bounded(float requested,double maximum)
            {
                float value=(float)Math.Min(requested,maximum);
                // Round toward the retained source interval, never below its
                // unchanged0.5m minimum because a double rounded up tofloat.
                if(value>maximum)value=BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value)-1);
                return value;
            }
            // A 9m two-way street has a 2.25m lane-centre offset.
            // Its inner quarter-turn at radius5 needs7.25m, not the former
            // greedy8m. An authored15m interval can be a fraction shorter in
            // world floats; also try the exact available cap before giving up.
            // Every explicit original lane and its minimum0.5m remain.
            foreach(float d in new[]{3f,5f,6f,6.5f,7f,7.25f,7.5f,8f,1f,2f,.5f,.25f,12f})
            {
                if(d==7.25f)yield return (Bounded(d,maximumFrom),Bounded(d,maximumTo));
                yield return (d,d);
            }
            // A short existing source part must not prevent a longer opposite
            // lane from supplying the supported arc run. Each side retains
            // its own length bound and is never extended beyond its road.
            foreach(float d in new[]{3f,5f,6f,6.5f,7f,7.25f,7.5f,8f,12f})foreach(float small in new[]{0f,.25f,.5f,1f,2f})
            {
                if(d==7.25f){yield return (small,Bounded(d,maximumTo));yield return (Bounded(d,maximumFrom),small);}
                yield return (small,d);yield return (d,small);
            }
        }
        var currentLanes=new Dictionary<string,Lane>(StringComparer.Ordinal);foreach(var lane in lanes)currentLanes.Add(lane.Id,lane);
        var parentById=new Dictionary<string,Movement>(StringComparer.Ordinal);var incident=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
        void RegisterIncident(string id,string from,string to)
        {
            foreach(string laneId in new[]{from,to}){if(!incident.TryGetValue(laneId,out var ids))incident.Add(laneId,ids=new HashSet<string>(StringComparer.Ordinal));ids.Add(id);}
        }
        foreach(var movement in parentMovements){parentById.Add(movement.Id,movement);RegisterIncident(movement.Id,movement.From.Id,movement.To.Id);}
        foreach(string id in result.Keys){int split=id.IndexOf('>');RegisterIncident(id,id.Substring(0,split),id.Substring(split+1));}
        bool Certified(Lane a,Lane b,IReadOnlyList<Vector3> points,out float radius)
        {
            radius=0;if(points.Count<2||!PointBitsEqual(points[0],a.Points[a.Points.Count-1])||!PointBitsEqual(points[points.Count-1],b.Points[0]))return false;
            return NeonVehicleTurnGeometry.Radius(points)>=NeonVehicleTurnGeometry.MinimumRadius&&SeamContextCertified(a.Points,b.Points,points,supported,out radius);
        }
        bool ProtectIncident(Lane newFrom,Lane newTo,out Dictionary<string,NeonVehicleTurnGeometry.Result> updates)
        {
            updates=new Dictionary<string,NeonVehicleTurnGeometry.Result>(StringComparer.Ordinal);var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(string laneId in new[]{newFrom.Id,newTo.Id})if(incident.TryGetValue(laneId,out var members))ids.UnionWith(members);
            Lane Proposed(Lane old)=>old.Id==newFrom.Id?newFrom:old.Id==newTo.Id?newTo:old;
            foreach(string id in ids)
            {
                int split=id.IndexOf('>');string fromId=id.Substring(0,split),toId=id.Substring(split+1);
                if(!currentLanes.TryGetValue(fromId,out var a)||!currentLanes.TryGetValue(toId,out var b))continue;
                IReadOnlyList<Vector3> oldPoints=null;bool wasCertified=result.TryGetValue(id,out var existing);
                if(wasCertified)oldPoints=existing.Points;else if(parentById.TryGetValue(id,out var parent))oldPoints=parent.Points;
                if(oldPoints==null)continue;
                if(!Certified(a,b,oldPoints,out _)){if(wasCertified)return false;continue;}
                var aa=Proposed(a);var bb=Proposed(b);if(Certified(aa,bb,oldPoints,out _))continue;
                // Existing motorway/ramp permissions keep their exact original
                // certified endpoints. This generic correction cannot rewrite
                // a protected A7 merge or its carriageway-side contract.
                if(a.Road.Kind==RoadKind.Motorway||b.Road.Kind==RoadKind.Motorway||a.Road.Kind==RoadKind.Ramp||b.Road.Kind==RoadKind.Ramp)return false;
                Vector3 joint=a.Road.Points[a.Forward?a.Road.Points.Count-1:0];
                if(!Permitted(aa,bb,false,out _)||!NeonVehicleTurnGeometry.TryCreate(aa.Points,bb.Points,a.Road.Width,b.Road.Width,supported,SeamSurfaceHeight(aa,bb,joint),out var replacement)||
                   !Certified(aa,bb,replacement.Points,out _))return false;
                updates[id]=replacement;
            }
            return true;
        }
        var processed=new HashSet<string>(StringComparer.Ordinal);
        var trimmedHeads=new HashSet<string>(StringComparer.Ordinal);var trimmedTails=new HashSet<string>(StringComparer.Ordinal);
        var byStart=new Dictionary<string,List<int>>(StringComparer.Ordinal);
        for(int i=0;i<lanes.Count;i++){string key=lanes[i].Start;if(!byStart.TryGetValue(key,out var list))byStart.Add(key,list=new List<int>());list.Add(i);}
        for(int i=0;i<lanes.Count;i++)
        {
            var from=lanes[i];if(from.Road.Kind==RoadKind.Motorway||from.Road.Kind==RoadKind.Ramp)continue;
            var range=ranges[from.Road.SourceId];bool closed=Vector3.Distance(range.Start,range.End)<=.03f;
            Vector3 sourceTail=from.Road.Points[from.Forward?from.Road.Points.Count-1:0];
            if(!byStart.TryGetValue(from.End,out var candidates))continue;
            foreach(int j in candidates)
            {
                var to=lanes[j];
                if(from.End!=to.Start||to.Road.Kind==RoadKind.Motorway||to.Road.Kind==RoadKind.Ramp)continue;
                bool sameSource=to.Road.SourceId==from.Road.SourceId;
                Vector3 sourceHead=to.Road.Points[to.Forward?0:to.Road.Points.Count-1];
                if(Vector3.Distance(sourceHead,sourceTail)>.03f)continue;
                bool originalJoint=OriginalSharedJoint(from,to,sourceTail,sourceHead);
                if(sameSource)
                {if(!closed||to.Forward!=from.Forward||to.Index!=from.Index)continue;}
                else if(!originalJoint)continue;
                if(!Permitted(from,to,false,out _))continue;
                var height=SeamSurfaceHeight(from,to,sourceTail);
                string id=from.Id+">"+to.Id;if(!processed.Add(id))continue;
                var evidence=new ClosedNativeSeamRepair{sourceId=sameSource?from.Road.SourceId:from.Road.SourceId+" -> "+to.Road.SourceId,sameSource=sameSource,originalClosedSource=closed,originalShared3DNode=originalJoint,fromLane=from.Id,toLane=to.Id,originalTail=from.Points[from.Points.Count-1],originalHead=to.Points[0],status="REJECTED"};
                if(result.ContainsKey(id))continue;
                if(parentById.TryGetValue(id,out var original)&&Certified(from,to,original.Points,out float parentRadius))
                {
                    result[id]=new NeonVehicleTurnGeometry.Result{Points=Copy(original.Points),MinimumRadius=parentRadius,Method="retained physically supported C1-valid parent curve"};RegisterIncident(id,from.Id,to.Id);
                    evidence.status="SUPPORTED_RETAINED_PARENT_CURVE";evidence.method="retained physically supported C1-valid parent curve";evidence.minimumRadius=float.IsInfinity(parentRadius)?0:parentRadius;
                    evidence.derivedTail=evidence.originalTail;evidence.derivedHead=evidence.originalHead;report.closedSeamsAlreadySupported++;report.closedSeamRepairs.Add(evidence);continue;
                }
                bool already=NeonVehicleTurnGeometry.TryCreate(from.Points,to.Points,from.Road.Width,to.Road.Width,supported,height,out var existing)&&SeamContextCertified(from.Points,to.Points,existing.Points,supported,out _);
                if(already)
                {
                    // Keep the certified source-surface height curve itself.
                    // Recomputing later with a flat/null generic callback would
                    // discard the correct elevated Suzuka continuation again.
                    result.Add(id,existing);RegisterIncident(id,from.Id,to.Id);report.closedSeamsAlreadySupported++;
                    evidence.status="SUPPORTED_EXISTING_SOURCE_JOINT";evidence.method=existing.Method;evidence.minimumRadius=float.IsInfinity(existing.MinimumRadius)?0:existing.MinimumRadius;
                    evidence.derivedTail=evidence.originalTail;evidence.derivedHead=evidence.originalHead;report.closedSeamRepairs.Add(evidence);continue;
                }
                Vector3[] CandidateBase(Lane lane,Lane opposite,bool repairTail,out bool rebuilt)
                {
                    rebuilt=false;double originalLength=StationLength(lane.Road.Points),currentLength=StationLength(lane.Points);
                    // Short native stems can be reduced to20% by both cuts.
                    // In addition to the existing Street/Roundabout case,
                    // allow two-way single-lane native Street/Street joints.
                    // Repartition only this lane within its OWN unchanged Road;
                    // all curve, incident-edge, radius and support guards below
                    // still decide whether the candidate may be committed.
                    bool nativeStreetPair=lane.Road.Kind==RoadKind.Street&&opposite.Road.Kind==RoadKind.Street&&
                        lane.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)&&opposite.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)&&
                        lane.Road.SourceId!=opposite.Road.SourceId&&!lane.Road.OneWay&&!opposite.Road.OneWay&&
                        lane.Road.LaneCount==1&&opposite.Road.LaneCount==1&&lane.Index==0&&opposite.Index==0;
                    bool headLocked=trimmedHeads.Contains(lane.Id),tailLocked=trimmedTails.Contains(lane.Id);
                    if(originalJoint&&lane.Road.Kind==RoadKind.Street&&(opposite.Road.Kind==RoadKind.Roundabout||nativeStreetPair)&&
                       lane.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)&&originalLength<=25&&
                       currentLength<originalLength*.95)
                    {
                        var points=Offset(Copy(lane.Road.Points),lane.Forward,lane.Road.Width*.25f+lane.Index*lane.Road.LaneWidth);
                        for(int k=0;k<points.Length;k++)points[k].y=NeonExactRoadWorld.Height(new Vector2(points[k].x,points[k].z));
                        // Restore the end being repaired on a straight native
                        // stem. Keep the already certified opposite cap at its
                        // exact original float coordinates. A previously moved
                        // target cap may only advance, enforced by aMinimum /
                        // bMinimum below and incident transaction certification.
                        // Curved stems retain the former one-end-only policy.
                        if(headLocked||tailLocked)
                        {
                            if(!nativeStreetPair||!ShortStraightLane(points)||!ShortStraightLane(lane.Points))return Copy(lane.Points);
                            bool preserveHead=repairTail&&headLocked,preserveTail=!repairTail&&tailLocked;
                            if(preserveHead||preserveTail)
                            {
                                Vector3 cap=preserveHead?lane.Points[0]:lane.Points[lane.Points.Count-1];
                                if(!OriginalLaneStation(points,cap,out double capStation))return Copy(lane.Points);
                                double total=StationLength(points);
                                points=SliceStations(points,preserveHead?capStation:0,preserveTail?capStation:total);
                                if(points.Length<2)return Copy(lane.Points);
                                if(preserveHead)points[0]=cap;else points[points.Length-1]=cap;
                            }
                        }
                        else if(currentLength>=originalLength*.5)return Copy(lane.Points);
                        if(NeonVehicleTurnGeometry.Supported(points,supported)){rebuilt=true;return points;}
                    }
                    return Copy(lane.Points);
                }
                var fromBase=CandidateBase(from,to,true,out bool rebuiltFrom);Vector3[] toBase;bool rebuiltTo;
                if(ReferenceEquals(from,to)){toBase=fromBase;rebuiltTo=rebuiltFrom;}else toBase=CandidateBase(to,from,false,out rebuiltTo);
                double aLength=StationLength(fromBase),bLength=StationLength(toBase);
                bool repaired=false;
                // Most shared caps keep their existing position. A straight
                // short native stem may need a larger inset for a later inner
                // turn after an outer turn used3m. Permit only monotonic source-
                // local advance; all incident certified curves are transaction-
                // ally rebound below before either lane can be committed.
                bool fromLocked=trimmedTails.Contains(from.Id),toLocked=trimmedHeads.Contains(to.Id);
                double aMinimum=0,bMinimum=0;
                if(fromLocked&&rebuiltFrom)
                    aMinimum=OriginalLaneStation(fromBase,from.Points[from.Points.Count-1],out double oldTail)?aLength-oldTail:double.PositiveInfinity;
                if(toLocked&&rebuiltTo)
                    bMinimum=OriginalLaneStation(toBase,to.Points[0],out double oldHead)?oldHead:double.PositiveInfinity;
                // A bounded source-local trim. Prefer several metres for a
                // gentle seam; tiny existing parts can use a smaller value.
                double aMaximum=rebuiltFrom?Math.Min(8,aLength-.5):fromLocked?0:aLength*.2;
                double bMaximum=rebuiltTo?Math.Min(8,bLength-.5):toLocked?0:bLength*.2;
                foreach(var inset in Insets(aMaximum,bMaximum))
                {
                    float aInset=inset.From,bInset=inset.To;
                    if(aInset<aMinimum-.00001||bInset<bMinimum-.00001||aInset>12||bInset>12||aInset>aMaximum||bInset>bMaximum)continue;
                    Vector3[] a,b;
                    bool same=ReferenceEquals(from,to);
                    if(same)
                    {
                        if(aLength<=aInset+bInset+.1)continue;
                        a=SliceStations(fromBase,bInset,aLength-aInset);b=a;
                    }
                    else
                    {a=SliceStations(fromBase,0,aLength-aInset);b=SliceStations(toBase,bInset,bLength);}
                    if(a.Length<2||b.Length<2)continue;
                    // Reject geometrically impossible candidates before walking
                    // both complete lanes. Every successful candidate still
                    // undergoes exactly the same full lane wheel-row checks.
                    if(!NeonVehicleTurnGeometry.TryCreate(a,b,from.Road.Width,to.Road.Width,supported,height,out var curve))continue;
                    if(!SeamContextCertified(a,b,curve.Points,supported,out float radius))continue;
                    if(!NeonVehicleTurnGeometry.Supported(a,supported)||!NeonVehicleTurnGeometry.Supported(b,supported))continue;
                    var newFrom=new Lane(from.Road,from.Forward,from.Index,a);
                    var newTo=same?newFrom:new Lane(to.Road,to.Forward,to.Index,b);
                    // A trim is transactional across all previously certified
                    // incident shapes and all still-valid original parent edges.
                    // Rebind every affected curve first; otherwise reject this
                    // proposed trim and preserve the untouched lane endpoints.
                    if(!ProtectIncident(newFrom,newTo,out var incidentUpdates))continue;
                    lanes[i]=newFrom;lanes[j]=newTo;from=newFrom;currentLanes[newFrom.Id]=newFrom;currentLanes[newTo.Id]=newTo;
                    foreach(var update in incidentUpdates)
                    {
                        result[update.Key]=update.Value;int split=update.Key.IndexOf('>');string aId=update.Key.Substring(0,split),bId=update.Key.Substring(split+1);RegisterIncident(update.Key,aId,bId);
                        ClosedNativeSeamRepair priorEvidence=null;foreach(var item in report.closedSeamRepairs)if(item.fromLane==aId&&item.toLane==bId){priorEvidence=item;break;}
                        if(priorEvidence==null)
                        {
                            var aLane=currentLanes[aId];var bLane=currentLanes[bId];priorEvidence=new ClosedNativeSeamRepair{sourceId=aLane.Road.SourceId+" -> "+bLane.Road.SourceId,fromLane=aId,toLane=bId,status="SUPPORTED_TRANSACTIONAL_PARENT_REBIND",method=update.Value.Method};
                            if(parentById.TryGetValue(update.Key,out var oldParent)){priorEvidence.originalTail=oldParent.Points[0];priorEvidence.originalHead=oldParent.Points[oldParent.Points.Count-1];}
                            report.closedSeamRepairs.Add(priorEvidence);report.closedSeamsAlreadySupported++;
                        }
                        else if(priorEvidence.status.StartsWith("REJECTED",StringComparison.Ordinal)){priorEvidence.status="SUPPORTED_TRANSACTIONAL_PARENT_REBIND";report.closedSeamsRejected--;report.closedSeamsAlreadySupported++;}
                        priorEvidence.method=update.Value.Method+"; transactional incident rebind";
                        priorEvidence.derivedTail=currentLanes[aId].Points[currentLanes[aId].Points.Count-1];priorEvidence.derivedHead=currentLanes[bId].Points[0];priorEvidence.minimumRadius=float.IsInfinity(update.Value.MinimumRadius)?0:update.Value.MinimumRadius;
                    }
                    trimmedTails.Add(from.Id);trimmedHeads.Add(to.Id);
                    if(same){trimmedHeads.Add(from.Id);trimmedTails.Add(to.Id);}
                    result[id]=curve;RegisterIncident(id,from.Id,to.Id);report.closedSeamsRepaired++;repaired=true;
                    evidence.status="SUPPORTED_C1_GUIDANCE";evidence.method=curve.Method;evidence.fromRebuiltWithinOwnOriginalRoad=rebuiltFrom;evidence.toRebuiltWithinOwnOriginalRoad=rebuiltTo;evidence.fromInset=aInset;evidence.toInset=bInset;evidence.minimumRadius=float.IsInfinity(radius)?0:radius;
                    evidence.derivedTail=a[a.Length-1];evidence.derivedHead=b[0];
                    break;
                }
                if(!repaired){report.closedSeamsRejected++;evidence.method="No bounded existing-node C1 guidance passed radius, final lane context and real wheel-row support";}
                report.closedSeamRepairs.Add(evidence);
            }
        }
        // A later correction at the opposite end can alter a very short
        // lane's endpoint tangent. Recheck every curve against the final lane
        // objects; stale geometry must never become a live movement.
        var finalLanes=new Dictionary<string,Lane>(StringComparer.Ordinal);foreach(var lane in lanes)finalLanes.Add(lane.Id,lane);
        var evidenceById=new Dictionary<string,ClosedNativeSeamRepair>(StringComparer.Ordinal);foreach(var item in report.closedSeamRepairs)evidenceById[item.fromLane+">"+item.toLane]=item;
        foreach(string id in new List<string>(result.Keys))
        {
            var item=evidenceById[id];var from=finalLanes[item.fromLane];var to=finalLanes[item.toLane];var curve=result[id];
            bool matched=PointBitsEqual(curve.Points[0],from.Points[from.Points.Count-1])&&PointBitsEqual(curve.Points[curve.Points.Length-1],to.Points[0]);
            if(matched&&SeamContextCertified(from.Points,to.Points,curve.Points,supported,out _))continue;
            Vector3 sourceJoint=from.Road.Points[from.Forward?from.Road.Points.Count-1:0];
            if(NeonVehicleTurnGeometry.TryCreate(from.Points,to.Points,from.Road.Width,to.Road.Width,supported,SeamSurfaceHeight(from,to,sourceJoint),out var finalCurve)&&
               SeamContextCertified(from.Points,to.Points,finalCurve.Points,supported,out float radius))
            {
                result[id]=finalCurve;item.method=finalCurve.Method+"; final lane context rechecked";
                item.minimumRadius=float.IsInfinity(radius)?0:radius;item.derivedTail=from.Points[from.Points.Count-1];item.derivedHead=to.Points[0];continue;
            }
            result.Remove(id);if(item.status=="SUPPORTED_C1_GUIDANCE")report.closedSeamsRepaired--;else report.closedSeamsAlreadySupported--;
            report.closedSeamsRejected++;item.status="REJECTED_FINAL_LANE_CONTEXT";item.method="Final derived lane endpoints/tangents could not retain certified radius and wheel-row support";
        }
        // A rejection above belongs to the lane context at the moment that
        // joint was visited. Later transactional repairs can move an endpoint
        // or change a short lane's endpoint tangent. Previously only successful
        // curves were revisited, while an early failure permanently suppressed
        // the same joint in the final graph even if its final context now fits.
        // Re-evaluate rejected pairs against the IMMUTABLE final lanes. This
        // pass cannot trim a lane, alter source geometry, loosen a turn rule or
        // accept a curve without the original radius and real wheel-row tests.
        foreach(var pair in evidenceById)
        {
            if(result.ContainsKey(pair.Key)||!pair.Value.status.StartsWith("REJECTED",StringComparison.Ordinal))continue;
            var item=pair.Value;
            var from=finalLanes[item.fromLane];var to=finalLanes[item.toLane];
            if(from.End!=to.Start||!Permitted(from,to,false,out _))continue;
            Vector3 sourceJoint=from.Road.Points[from.Forward?from.Road.Points.Count-1:0];
            if(!NeonVehicleTurnGeometry.TryCreate(from.Points,to.Points,from.Road.Width,to.Road.Width,supported,
                SeamSurfaceHeight(from,to,sourceJoint),out var finalCurve)||
                !SeamContextCertified(from.Points,to.Points,finalCurve.Points,supported,out float radius))continue;
            result.Add(pair.Key,finalCurve);report.closedSeamsRejected--;report.closedSeamsAlreadySupported++;
            item.status="SUPPORTED_FINAL_IMMUTABLE_LANE_CONTEXT";
            item.method=finalCurve.Method+"; previously rejected joint rechecked after all lane changes";
            item.minimumRadius=float.IsInfinity(radius)?0:radius;
            item.derivedTail=from.Points[from.Points.Count-1];item.derivedHead=to.Points[0];
        }
        return result;
    }
    // This is a station partition inside an unchanged short source road,
    // never a connector across nearby roads or a removal of a failing lane.
    static bool ShortStraightLane(IReadOnlyList<Vector3> points)
    {
        if(points.Count<2)return false;
        Vector3 direction=(points[points.Count-1]-points[0]).normalized;
        if(direction.sqrMagnitude<.99f)return false;
        for(int i=1;i<points.Count;i++)
        {
            Vector3 segment=points[i]-points[i-1];
            if(segment.sqrMagnitude>.00000001f&&Vector3.Dot(segment.normalized,direction)<.999999f)return false;
        }
        return true;
    }
    static bool OriginalLaneStation(IReadOnlyList<Vector3> points,Vector3 cap,out double station)
    {
        station=0;double walked=0;float gap=float.PositiveInfinity;
        for(int i=1;i<points.Count;i++)
        {
            Vector3 delta=points[i]-points[i-1];float length=delta.magnitude;
            if(length<=.000001f)continue;
            float t=Mathf.Clamp01(Vector3.Dot(cap-points[i-1],delta)/(length*length));
            float distance=Vector3.Distance(cap,points[i-1]+delta*t);
            if(distance<gap){gap=distance;station=walked+t*length;}
            walked+=length;
        }
        return gap<=.001f;
    }
    static Func<Vector2,float> SeamSurfaceHeight(Lane from,Lane to,Vector3 joint)
    {
        if(from.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)&&to.Road.SourceId.StartsWith("map:",StringComparison.Ordinal))
            return NeonExactRoadWorld.Height;
        var triangles=new List<Vector3[]>();
        // Select by ORIGINAL source station and 3D joint, not global XZ
        // proximity: Suzuka's bridge/crossover cannot change route level.
        foreach(var reference in NeonMapRoadReferences.Visible)
        {
            if(reference.Id!=from.Road.SourceId&&reference.Id!=to.Road.SourceId)continue;
            int best=-1;float gap=float.PositiveInfinity;
            for(int i=1;i<reference.Points.Count;i++)
            {
                var a=reference.Points[i-1];var d=reference.Points[i]-a;
                float t=d.sqrMagnitude>0?Mathf.Clamp01(Vector3.Dot(joint-a,d)/d.sqrMagnitude):0;
                float distance=(joint-a-d*t).sqrMagnitude;if(distance<gap){gap=distance;best=i-1;}
            }
            if(best<0||gap>.03f*.03f)continue;
            int segments=reference.Points.Count-1;bool closed=Vector3.Distance(reference.Points[0],reference.Points[segments])<=.03f;
            for(int i=0;i<segments;i++)
            {
                int delta=Mathf.Abs(i-best);if(closed)delta=Mathf.Min(delta,segments-delta);if(delta>14)continue;
                var a=reference.PhysicalLeft[i];var b=reference.PhysicalLeft[i+1];var c=reference.PhysicalRight[i+1];var d=reference.PhysicalRight[i];
                triangles.Add(new[]{a,b,c});triangles.Add(new[]{a,c,d});
            }
        }
        float LocalY(Vector2 point)
        {
            float nearest=float.PositiveInfinity,y=joint.y;
            void Consider(IReadOnlyList<Vector3> points,bool tail)
            {
                int start=tail?Mathf.Max(1,points.Count-18):1,end=tail?points.Count:Mathf.Min(points.Count,19);
                for(int i=start;i<end;i++)
                {
                    var a=points[i-1];var b=points[i];var d=new Vector2(b.x-a.x,b.z-a.z);
                    float t=d.sqrMagnitude>0?Mathf.Clamp01(Vector2.Dot(point-new Vector2(a.x,a.z),d)/d.sqrMagnitude):0;
                    float distance=(new Vector2(a.x,a.z)+d*t-point).sqrMagnitude;
                    if(distance<nearest){nearest=distance;y=Mathf.Lerp(a.y,b.y,t);}
                }
            }
            Consider(from.Points,true);Consider(to.Points,false);return y;
        }
        return point=>
        {
            float guess=LocalY(point),distance=float.PositiveInfinity,result=guess;
            foreach(var tri in triangles)
            {
                var a=new Vector2(tri[0].x,tri[0].z);var b=new Vector2(tri[1].x,tri[1].z)-a;var c=new Vector2(tri[2].x,tri[2].z)-a;var d=point-a;
                float denominator=b.x*c.y-b.y*c.x;if(Mathf.Abs(denominator)<.000001f)continue;
                float u=(d.x*c.y-d.y*c.x)/denominator,v=(b.x*d.y-b.y*d.x)/denominator;
                if(u<-.00001f||v<-.00001f||u+v>1.00001f)continue;
                float h=tri[0].y+u*(tri[1].y-tri[0].y)+v*(tri[2].y-tri[0].y),delta=Mathf.Abs(h-guess);
                if(delta<distance){distance=delta;result=h;}
            }
            // Outside these source faces the real collider callback still
            // decides support. A finite local height never grants an edge.
            return result;
        };
    }
    static bool SeamContextCertified(IReadOnlyList<Vector3> from,IReadOnlyList<Vector3> to,IReadOnlyList<Vector3> curve,Func<Vector3,bool> supported,out float radius)
    {
        Vector3 origin=curve[0];var local=new List<Vector3>{from[from.Count-2]-origin,from[from.Count-1]-origin};
        for(int i=1;i<curve.Count;i++)if(Vector3.Distance(local[local.Count-1],curve[i]-origin)>.00001f)local.Add(curve[i]-origin);
        if(Vector3.Distance(local[local.Count-1],to[0]-origin)>.00001f)local.Add(to[0]-origin);
        local.Add(to[1]-origin);radius=NeonVehicleTurnGeometry.Radius(local);
        return radius>=NeonVehicleTurnGeometry.MinimumRadius&&NeonVehicleTurnGeometry.Supported(curve,supported);
    }
    static bool TryDriftkaiForecourtCirculation(Lane from,Lane to,Func<Vector3,bool> supported,out NeonVehicleTurnGeometry.Result result,out Turn turn)
    {
        result=null;turn=Turn.Left;
        if(!NeonMapRebuildMode.Enabled||from==null||to==null||supported==null||!ReferenceEquals(from.Road,to.Road)||
            from.Road.SourceId!="access:destination:driftkai"||from.Road.Kind!=RoadKind.Access||from.Road.OneWay||
            !from.Forward||to.Forward||from.Index!=0||to.Index!=0||from.End!=to.Start)return false;
        // Preserve the actual property/parking identity. The literal continuous
        // slab is BuildHarbor local X[-111,128], Z[18,324] at(-1700,-4000).
        // Neither its south fence nor its warehouses/containers near the edges
        // are bypassed by claiming generic terrain or a large radius as asphalt.
        Vector3 parking=from.Road.Points[from.Road.Points.Count-1];
        if(Vector3.Distance(parking,new Vector3(-1700,parking.y,-3947))>.002f||
            Vector3.Distance(to.Road.Points[to.Road.Points.Count-1],parking)>.002f)return false;
        Vector3 start=from.Points[from.Points.Count-1],end=to.Points[0];
        Vector3 incoming=Tangent(from.Points,true),outgoing=Tangent(to.Points,false);
        if(Vector3.Dot(incoming,outgoing)>-.99f)return false;
        double heading=Math.Atan2(incoming.z,incoming.x),finishHeading=Math.Atan2(outgoing.z,outgoing.x);
        double dx=end.x-start.x,dz=end.z-start.z,theta=Math.Atan2(dz,dx);
        double Mod(double a){a%=Math.PI*2;return a<0?a+Math.PI*2:a;}
        double alpha=Mod(heading-theta),beta=Mod(finishHeading-theta);
        // Three tangent circular arcs provide a bulb turn when the parallel
        // entry/exit lane separation is smaller than a car's turning diameter.
        // A semicircle squeezed into that separation would violate the radius.
        foreach(double radius in new[]{6d,7d,8d,10d,12d})foreach(int firstSign in new[]{-1,1})
        {
            double d=Math.Sqrt(dx*dx+dz*dz)/radius;
            double tmp=(6-d*d+2*Math.Cos(alpha-beta)+2*d*(firstSign<0?Math.Sin(alpha)-Math.Sin(beta):-Math.Sin(alpha)+Math.Sin(beta)))/8;
            if(tmp< -1||tmp>1)continue;
            double middle=Mod(Math.PI*2-Math.Acos(tmp));
            double first=firstSign<0?
                Mod(alpha-Math.Atan2(Math.Cos(alpha)-Math.Cos(beta),d-Math.Sin(alpha)+Math.Sin(beta))+middle*.5):
                Mod(-alpha-Math.Atan2(Math.Cos(alpha)-Math.Cos(beta),d+Math.Sin(alpha)-Math.Sin(beta))+middle*.5);
            double last=firstSign<0?Mod(alpha-beta-first+middle):Mod(beta-alpha-first+middle);
            var points=new List<Vector3>{start};double x=start.x,z=start.z,yaw=heading;
            bool inside=true;
            void Arc(double angle,int sign)
            {
                int count=Math.Max(1,(int)Math.Ceiling(angle*radius/.25));double step=angle/count;
                for(int i=0;i<count;i++)
                {
                    double next=yaw+sign*step;
                    x+=radius/sign*(Math.Sin(next)-Math.Sin(yaw));z+=radius/sign*(Math.Cos(yaw)-Math.Cos(next));yaw=next;
                    // Extra margin covers vehicle wheel rows inside the large
                    // already authored empty target forecourt, not a new slab.
                    if(x< -1737||x> -1663||z< -3976||z> -3910)inside=false;
                    points.Add(new Vector3((float)x,parking.y,(float)z));
                }
            }
            Arc(first,firstSign);Arc(middle,-firstSign);Arc(last,firstSign);
            if(!inside||Vector3.Distance(points[points.Count-1],end)>.003f||
                Math.Abs(Math.Atan2(Math.Sin(yaw-finishHeading),Math.Cos(yaw-finishHeading)))>.000001)continue;
            points[points.Count-1]=end;
            if(!SeamContextCertified(from.Points,to.Points,points,supported,out float measuredRadius))continue;
            turn=firstSign<0?Turn.Right:Turn.Left;
            result=new NeonVehicleTurnGeometry.Result{Points=points.ToArray(),MinimumRadius=measuredRadius,Method="exact Driftkai private forecourt tangent three-arc circulation on existing asphalt"};return true;
        }
        return false;
    }
}
#endif
