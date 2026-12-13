using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class NeonEuropeanRoadNetwork
{
    public const string MasterPlanRoundaboutPrefix="masterplan:roundabout:east:";
    static void AddMasterPlanRoundabouts(List<Spec> specs)
    {
        if(!NeonMasterPlanRoundabouts.Enabled)return;
        Vector3 centre=NeonMasterPlanRoundabouts.Center;
        float outer=NeonMasterPlanRoundabouts.PortRadius,radius=NeonMasterPlanRoundabouts.Radius;
        Vector3 Cardinal(int i,float r)
        {
            switch(i&3){case 0:return centre+Vector3.right*r;case 1:return centre+Vector3.forward*r;case 2:return centre+Vector3.left*r;default:return centre+Vector3.back*r;}
        }
        // Replace the real crossroad, including its original navigation lanes.
        // The original axes terminate on the same ±36 m seams as their meshes.
        foreach(var road in specs)
        {
            if(!RoundaboutAxis(road.Points,road.Kind))continue;
            Vector3 a=road.Points[0],d=road.Points[1]-a;
            for(int i=0;i<4;i++)
            {
                Vector3 port=Cardinal(i,outer);float t=Vector3.Dot(port-a,d)/d.sqrMagnitude;
                if(t>0f&&t<1f&&Vector3.Distance(a+d*t,port)<.03f)road.Cuts.Add(t*d.magnitude);
            }
        }
        for(int arm=0;arm<4;arm++)
        {
            Add(specs,MasterPlanRoundaboutPrefix+"spoke:"+arm,new[]{Cardinal(arm,outer),Cardinal(arm,radius)},
                NeonOpenWorldRoads.RoadWidth,1,false,RoadKind.Street,3.5f,3.5f);
            var arc=new Vector3[25];
            for(int sample=0;sample<arc.Length;sample++)
            {
                float angle=(arm+sample/(float)(arc.Length-1))*Mathf.PI*.5f;
                arc[sample]=centre+new Vector3(Mathf.Cos(angle)*radius,0f,Mathf.Sin(angle)*radius);
            }
            arc[0]=Cardinal(arm,radius);arc[arc.Length-1]=Cardinal(arm+1,radius);
            Add(specs,MasterPlanRoundaboutPrefix+"arc:"+arm,arc,NeonMasterPlanRoundabouts.Width,1,true,RoadKind.Roundabout,0f,3.5f);
        }
    }
    static bool RoundaboutAxis(IReadOnlyList<Vector3> points,RoadKind kind)
    {
        if(kind!=RoadKind.Street||points.Count!=2)return false;
        var c=NeonMasterPlanRoundabouts.Center;var a=points[0];var b=points[1];
        if(Mathf.Abs(a.y-c.y)>.03f||Mathf.Abs(b.y-c.y)>.03f)return false;
        return (Mathf.Abs(a.x-c.x)<.03f&&Mathf.Abs(b.x-c.x)<.03f)||
               (Mathf.Abs(a.z-c.z)<.03f&&Mathf.Abs(b.z-c.z)<.03f);
    }
    static bool ReplacedByMasterPlanRoundabout(Road road)
    {
        if(!NeonMasterPlanRoundabouts.Enabled||road.SourceId.StartsWith(MasterPlanRoundaboutPrefix,StringComparison.Ordinal)||!RoundaboutAxis(road.Points,road.Kind))return false;
        Vector3 p=(road.Points[0]+road.Points[road.Points.Count-1])*.5f,c=NeonMasterPlanRoundabouts.Center;
        float outer=NeonMasterPlanRoundabouts.PortRadius-.01f;
        return Mathf.Abs(p.x-c.x)<outer&&Mathf.Abs(p.z-c.z)<outer;
    }
}
