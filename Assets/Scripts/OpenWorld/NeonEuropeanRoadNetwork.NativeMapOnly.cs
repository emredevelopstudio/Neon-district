using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class NeonEuropeanRoadNetwork
{
    public readonly struct OriginalReferencePort
    {
        public readonly string FromSource,ToSource;public readonly Vector3 Endpoint,ProjectedOriginalPoint;
        public readonly float Gap,TargetStation3D;
        internal OriginalReferencePort(string from,string to,Vector3 p,Vector3 q,float station)
        {FromSource=from;ToSource=to;Endpoint=p;ProjectedOriginalPoint=q;Gap=Vector3.Distance(p,q);TargetStation3D=station;}
    }
    public static IReadOnlyList<OriginalReferencePort> OriginalReferencePorts {get;private set;}=Array.Empty<OriginalReferencePort>();
    // Root's Build() selects this factory BEFORE invoking any legacy planner.
    // The existing common topology compiler then reads only these Specs.
    static List<Spec> CreateNativeMapOnlySpecs()
    {
        if(!NeonMapRebuildMode.Enabled||!NeonExactPoiLayout.Enabled)throw new InvalidOperationException("Native-only specs require the active rebuilt POI layout, outside original-stock replay");
        var specs=new List<Spec>();AddExactMapRoads(specs);
        if((NeonReferenceWorldRevision.Enabled?NeonExactRoadLayout.Shared.NativeLineCount!=NeonMasterPlan.Load().Lines.Count:NeonExactRoadLayout.Shared.NativeLineCount!=275)||NeonExactRoadLayout.Shared.ExcludedCloverComponentCount!=0||NeonExactRoadLayout.Shared.AdditionLineCount!=0)
            throw new InvalidOperationException("Rebuilt world requires the275 original map components without added roads or excluded circles");
        foreach(var reference in NeonMapRoadReferences.Visible)
        {
            // In the original inventory all four visible records are unclipped;
            // all five clipped records have zero visible segments. A later
            // partial-visibility change requires deliberate source review.
            if(reference.HasDrawClip)throw new InvalidOperationException("Partially visible reference requires exact original segment import review: "+reference.Id);
            bool circuit=reference.Kind==NeonMapRoadReferences.ReferenceKind.Circuit;
            Add(specs,reference.Id,reference.Points,reference.RoadWidth,1,circuit,circuit?RoadKind.Circuit:RoadKind.Access,circuit?0:1.75f,3.5f);
        }
        if(NeonMapRoadReferences.All.Count!=9||NeonMapRoadReferences.Visible.Count!=4)throw new InvalidOperationException("Original reference visibility contract changed");
        // Existing welded pit/service geometry is necessary to enter or leave
        // the original facilities. No custom exit-turn or turning-head added.
        Vector3[] Section(float from,float to,Func<float,Vector3> sample)
        {
            int count=Mathf.Max(1,Mathf.CeilToInt((to-from)/5f));var points=new Vector3[count+1];
            for(int i=0;i<=count;i++)points[i]=sample(Mathf.Lerp(from,to,i/(float)count));return points;
        }
        var ringPit=Add(specs,"private:reference:neon-ring:pit",Section(NeonRingCircuit.PitStart,NeonRingCircuit.PitEnd,NeonRingCircuit.PitPoint),8f,1,false,RoadKind.Pit,1.75f,3.5f);
        var suzukaPit=Add(specs,"private:reference:suzuka:pit",NeonSuzukaCircuit.PitLine,9f,1,true,RoadKind.Pit,0,3.5f);
        var ports=new List<OriginalReferencePort>();
        var ringCircuit=specs.Find(s=>s.Id=="existing:neon-ring:centerline");var ringAccess=specs.Find(s=>s.Id=="existing:neon-ring:access");
        var suzukaCircuit=specs.Find(s=>s.Id=="existing:suzuka:centerline");var suzukaAccess=specs.Find(s=>s.Id=="existing:suzuka:access");
        RegisterOriginalReferenceEndpoint(ringPit,0,ringCircuit,ports);RegisterOriginalReferenceEndpoint(ringPit,ringPit.Points.Length-1,ringCircuit,ports);
        RegisterOriginalReferenceEndpoint(ringAccess,ringAccess.Points.Length-1,ringPit,ports);
        RegisterOriginalReferenceEndpoint(suzukaPit,0,suzukaCircuit,ports);RegisterOriginalReferenceEndpoint(suzukaPit,suzukaPit.Points.Length-1,suzukaCircuit,ports);
        RegisterOriginalReferenceEndpoint(suzukaAccess,suzukaAccess.Points.Length-1,suzukaCircuit,ports);
        OriginalReferencePorts=ports.AsReadOnly();
        Add(specs,"access:home",NeonExactPoiLayout.HomeAccessPoints,8,1,false,RoadKind.Access,1.5f,3f);
        Add(specs,"access:workshop",NeonExactPoiLayout.WorkshopAccessPoints,9,1,false,RoadKind.Access,1.5f,3f);
        Add(specs,"access:fontanelles",NeonExactPoiLayout.FontanellesAccessPoints,8,1,false,RoadKind.Access,1.5f,3f);
        Add(specs,"access:meditation",NeonExactPoiLayout.MeditationAccessPoints,7.8f,1,false,RoadKind.Access,1.5f,3f);
        foreach(var site in NeonDestinations.All)
            AddMeasuredDestinationAccess(specs,site);
        // The original scene already has this 21 m raceway gate apron.
        // Importing its old source does not extend the map or add a street.
        Add(specs,"access:raceway",NeonMapFastTravelTargets.RacewayApron,12f,1,false,RoadKind.Access,3f,3f);
        return specs;
    }
    static void RegisterOriginalReferenceEndpoint(Spec from,int index,Spec target,List<OriginalReferencePort> result)
    {
        if(from==null||target==null)throw new InvalidOperationException("Original physical reference owner missing");
        Vector3 p=from.Points[index],best=default;double station=0,bestStation=0;float gap=float.PositiveInfinity;
        for(int i=1;i<target.Points.Length;i++)
        {
            Vector3 a=target.Points[i-1],d=target.Points[i]-a;float length=d.magnitude;
            float t=length>0?Mathf.Clamp01(Vector3.Dot(p-a,d)/(length*length)):0;Vector3 q=a+d*t;float distance=Vector3.Distance(p,q);
            if(distance<gap){gap=distance;best=q;bestStation=station+(double)t*length;}station+=length;
        }
        if(gap>.03f)throw new InvalidOperationException("Original reference endpoint is not physically on its declared original source: "+from.Id+" -> "+target.Id+" gap="+gap);
        target.Cuts.Add((float)bestStation);result.Add(new OriginalReferencePort(from.Id,target.Id,p,best,(float)bestStation));
    }
}
