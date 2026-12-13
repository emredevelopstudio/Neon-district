using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class NeonEuropeanRoadNetwork
{
    public readonly struct DestinationPort
    {
        public readonly string Id,NativeSource,SurfaceOwner;
        public readonly Vector3 PrivateEndpoint,NativePoint;
        public readonly double NativeStation3D;
        public readonly float CenterlineGap;
        internal DestinationPort(string id,string nativeSource,string owner,Vector3 endpoint,Vector3 point,double station)
        {Id=id;NativeSource=nativeSource;SurfaceOwner=owner;PrivateEndpoint=endpoint;NativePoint=point;NativeStation3D=station;CenterlineGap=Vector3.Distance(endpoint,point);}
    }
    static readonly List<DestinationPort> destinationPorts=new List<DestinationPort>();
    public static IReadOnlyList<DestinationPort> DestinationPorts=>destinationPorts.AsReadOnly();
    static void AddMeasuredDestinationAccess(List<Spec> specs,NeonDestinations.Site site)
    {
        var definition=NeonMapDestinationAccess.Get(site.Id,site.RoadStart,site.RoadEnd);
        var source=Add(specs,site.RoadId,definition.Points,site.EntryHalfWidth*2f,1,false,RoadKind.Access,2.5f,3f);
        void Bind(bool start,NeonExactRoadLayout.Footpoint foot)
        {
            var target=specs.Find(s=>s.Id==foot.Line.Id);if(target==null)throw new InvalidOperationException("Actual destination native source missing: "+foot.Line.Id);
            Vector3 expected=NeonExactRoadWorld.Point(foot.PositionXZ),best=default;double station=0,bestStation=0;float gap=float.PositiveInfinity;
            for(int i=1;i<target.Points.Length;i++)
            {
                Vector3 a=target.Points[i-1],delta=target.Points[i]-a;float length=delta.magnitude;
                float t=length>0?Mathf.Clamp01(Vector3.Dot(expected-a,delta)/(length*length)):0;var q=a+delta*t;float distance=Vector3.Distance(expected,q);
                if(distance<gap){gap=distance;best=q;bestStation=station+(double)t*length;}station+=length;
            }
            if(gap>.03f)throw new InvalidOperationException("Destination port no longer lies on its actual imported native source: "+site.Id+" gap="+gap);
            target.Cuts.Add((float)bestStation);
            if(start)source.PrivateStartNodeReference=best;else source.PrivateEndNodeReference=best;
            destinationPorts.Add(new DestinationPort(site.RoadId,foot.Line.Id,definition.SurfaceOwner,source.Points[start?0:source.Points.Length-1],best,bestStation));
        }
        if(definition.StartPort.HasValue)Bind(true,definition.StartPort.Value);
        if(definition.EndPort.HasValue)Bind(false,definition.EndPort.Value);
    }
    static string SourcePointNode(Spec source,Vector3 point,bool start)
    {
        var reference=start?source.PrivateStartNodeReference:source.PrivateEndNodeReference;
        var original=source.Points[start?0:source.Points.Length-1];
        // Only the specifically registered private endpoint adopts the native
        // junction identity. Its real endpoint geometry remains untouched;
        // Connect must still bridge the measured positions on real asphalt.
        if(reference.HasValue&&PointBitsEqual(point,original))return KeyAt(reference.Value);
        return KeyAt(point);
    }
}
