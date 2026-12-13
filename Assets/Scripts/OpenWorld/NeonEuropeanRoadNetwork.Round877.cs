#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class NeonEuropeanRoadNetwork
{
    // The literal original 877/Minor768 junction has a10.05m source stem.
    // Repartition only that stem's derived lane caps as ONE transaction; all
    // original Roads, nodes, source points and existing permissions survive.
    static Dictionary<string,NeonVehicleTurnGeometry.Result> RepairOriginal877Stem(
        List<Lane> lanes,IReadOnlyList<Movement> parents,Func<Vector3,bool> supported,Func<Vector2,float> height,CachedRepairReport report)
    {
        const string stem="map:road:7683f2a2bf0b/line:part:9";
        const string circle="map:round:877339a49c9b/ring";
        var output=new Dictionary<string,NeonVehicleTurnGeometry.Result>(StringComparer.Ordinal);
        var byId=new Dictionary<string,Lane>(StringComparer.Ordinal);var laneIndices=new Dictionary<string,int>(StringComparer.Ordinal);
        for(int i=0;i<lanes.Count;i++){byId.Add(lanes[i].Id,lanes[i]);laneIndices.Add(lanes[i].Id,i);}
        if(!byId.TryGetValue(stem+":f:0",out var forward)||!byId.TryGetValue(stem+":r:0",out var reverse)||
           !byId.TryGetValue(circle+":part:0:f:0",out var ring0)||!byId.TryGetValue(circle+":part:1:f:0",out var ring1))return output;
        if(forward.Road.SourceId!="map:road:7683f2a2bf0b/line"||forward.Road.Kind!=RoadKind.Street||forward.Road.OneWay||
           forward.Road.LaneCount!=1||ring0.Road.SourceId!=circle||ring1.Road.SourceId!=circle||ring0.Road.Kind!=RoadKind.Roundabout||ring1.Road.Kind!=RoadKind.Roundabout)return output;
        float length=Length(forward.Road.Points);if(length<10||length>10.1f)return output;
        bool Shared(Lane a,Lane b)=>a.End==b.Start&&Vector3.Distance(a.Road.Points[a.Forward?a.Road.Points.Count-1:0],b.Road.Points[b.Forward?0:b.Road.Points.Count-1])<=.03f;
        if(!Shared(forward,ring1)||!Shared(ring0,reverse)||!Permitted(forward,ring1,false,out _)||!Permitted(ring0,reverse,false,out _))return output;
        var touched=new HashSet<string>(StringComparer.Ordinal){forward.Id,reverse.Id,ring0.Id,ring1.Id};
        var incident=new List<Movement>();foreach(var movement in parents)if(touched.Contains(movement.From.Id)||touched.Contains(movement.To.Id))incident.Add(movement);
        if(incident.Count<6)return output;
        foreach(var movement in incident)if(!movement.From.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)||!movement.To.Road.SourceId.StartsWith("map:",StringComparison.Ordinal))return output;
        var baseForward=Offset(Copy(forward.Road.Points),true,forward.Road.Width*.25f);
        var baseReverse=Offset(Copy(reverse.Road.Points),false,reverse.Road.Width*.25f);
        foreach(var points in new[]{baseForward,baseReverse})for(int i=0;i<points.Length;i++)points[i].y=height(new Vector2(points[i].x,points[i].z));
        bool Certified(Lane a,Lane b,IReadOnlyList<Vector3> points,out float radius)
        {
            radius=0;if(points.Count<2||!PointBitsEqual(points[0],a.Points[a.Points.Count-1])||!PointBitsEqual(points[points.Count-1],b.Points[0]))return false;
            return NeonVehicleTurnGeometry.Radius(points)>=NeonVehicleTurnGeometry.MinimumRadius&&SeamContextCertified(a.Points,b.Points,points,supported,out radius);
        }
        // The Main-side cap leaves enough run for its two existing90degree
        // turns. Zero cap caused the measured V3 guard rejection. The6m
        // circle-side cap supplies the supported original circle approaches.
        foreach(float mainCap in new[]{2.5f,2.75f,3f,3.25f,3.5f})
        {
            if(length-6-mainCap<.5f)continue;
            var f=new Lane(forward.Road,true,forward.Index,Slice(baseForward,mainCap,length-6));
            var r=new Lane(reverse.Road,false,reverse.Index,Slice(baseReverse,6,length-mainCap));
            if(!NeonVehicleTurnGeometry.Supported(f.Points,supported)||!NeonVehicleTurnGeometry.Supported(r.Points,supported))continue;
            Lane Proposed(Lane old)=>old.Id==f.Id?f:old.Id==r.Id?r:byId[old.Id];
            var shapes=new Dictionary<string,NeonVehicleTurnGeometry.Result>(StringComparer.Ordinal);
            var certificates=new List<ClosedNativeSeamRepair>();bool valid=true;
            bool Consider(Lane oldFrom,Lane oldTo,IReadOnlyList<Vector3> parentPoints,bool existingPermission)
            {
                var a=Proposed(oldFrom);var b=Proposed(oldTo);if(a.End!=b.Start||!Permitted(a,b,false,out _))return false;
                NeonVehicleTurnGeometry.Result shape;float radius=0;bool retained=parentPoints!=null&&Certified(a,b,parentPoints,out radius);
                if(retained)shape=new NeonVehicleTurnGeometry.Result{Points=Copy(parentPoints),MinimumRadius=radius,Method="retained physically supported C1-valid parent curve"};
                else
                {
                    if(a.Road.Kind==RoadKind.Motorway||b.Road.Kind==RoadKind.Motorway||a.Road.Kind==RoadKind.Ramp||b.Road.Kind==RoadKind.Ramp)return false;
                    var joint=a.Road.Points[a.Forward?a.Road.Points.Count-1:0];
                    if(!NeonVehicleTurnGeometry.TryCreate(a.Points,b.Points,a.Road.Width,b.Road.Width,supported,height,out shape)||!Certified(a,b,shape.Points,out radius))return false;
                }
                string id=a.Id+">"+b.Id;if(shapes.ContainsKey(id))return true;shapes.Add(id,shape);
                certificates.Add(new ClosedNativeSeamRepair{sourceId=a.Road.SourceId+" -> "+b.Road.SourceId,fromLane=a.Id,toLane=b.Id,
                    sameSource=a.Road.SourceId==b.Road.SourceId,originalClosedSource=a.Road.SourceId==circle,originalShared3DNode=Shared(oldFrom,oldTo),
                    status=retained?"SUPPORTED_RETAINED_PARENT_CURVE":existingPermission?"SUPPORTED_877_GROUP_REBIND":"SUPPORTED_C1_GUIDANCE",method=shape.Method+"; atomic original877 cap repartition",
                    originalTail=oldFrom.Points[oldFrom.Points.Count-1],originalHead=oldTo.Points[0],derivedTail=a.Points[a.Points.Count-1],derivedHead=b.Points[0],
                    fromRebuiltWithinOwnOriginalRoad=a.Road.Id==stem,toRebuiltWithinOwnOriginalRoad=b.Road.Id==stem,
                    fromInset=a.Road.Id==stem?(a.Forward?6:mainCap):0,toInset=b.Road.Id==stem?(b.Forward?mainCap:6):0,
                    minimumRadius=float.IsInfinity(radius)?0:radius});
                return true;
            }
            foreach(var movement in incident)
            {
                if(!byId.TryGetValue(movement.From.Id,out var a)||!byId.TryGetValue(movement.To.Id,out var b)){valid=false;break;}
                if(Consider(a,b,movement.Points,true))continue;
                // The 10m stem cannot hold both ring curves and its two right
                // turns. One of them only leads into this ring, the other is
                // rejected anyway; neither may block the ring altogether.
                bool stemStreetTurn=(movement.From.Road.Id==stem)!=(movement.To.Road.Id==stem)&&movement.From.Road.Kind==RoadKind.Street&&movement.To.Road.Kind==RoadKind.Street;
                if(!stemStreetTurn||movement.Direction!=Turn.Right){valid=false;break;}
            }
            if(!valid||!Consider(forward,ring1,null,false)||!Consider(ring0,reverse,null,false))continue;
            // Commit only after every pre-existing incident permission and both
            // original-node circle connections have valid final endpoint/C1,
            // whole-lane and real-collider wheel-row support certificates.
            lanes[laneIndices[f.Id]]=f;lanes[laneIndices[r.Id]]=r;
            foreach(var pair in shapes)output.Add(pair.Key,pair.Value);
            foreach(var item in certificates){report.closedSeamRepairs.Add(item);if(item.status=="SUPPORTED_C1_GUIDANCE")report.closedSeamsRepaired++;else report.closedSeamsAlreadySupported++;}
            return output;
        }
        return output;
    }
}
#endif
