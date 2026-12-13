using System.Collections.Generic;
using System;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityWorldTraffic
    {
        readonly Dictionary<string,Lane> expansionSuccessors=new Dictionary<string,Lane>();
        static bool IsExpansionFollower(CityWorldTrafficDriver leader,Collider other)
        {
            if(leader.Route==null||leader.Motor==null||!leader.Route.Id.StartsWith("infill-loop:",StringComparison.Ordinal))return false;
            var body=other.attachedRigidbody;
            if(body==null||(body.GetComponent<PrototypeCarController>()==null&&body.GetComponent<CityWorldTrafficDriver>()==null))return false;
            float station=leader.Route.Project(body.position,out float lateral);
            if(lateral>Mathf.Max(2.5f,leader.Motor.Configuration.Width*1.5f)||
                leader.Progress-station<Mathf.Max(3.5f,leader.Motor.Configuration.Length*.75f))return false;
            Vector3 heading=body.transform.forward;heading.y=0;
            return Vector3.Dot(heading.normalized,leader.Route.Tangent(station))>.75f;
        }
        // Continuous neighbourhood patrols use the new street and its existing
        // public-road return. The original traffic inventory stays unchanged.
        void AddExpansionTraffic()
        {
            expansionSuccessors.Clear();
            if(!NeonWorldExpansionPlan.Enabled)return;
            foreach(var road in NeonWorldExpansionPlan.Roads)
            {
                // Master-plan streets join different roads at each end; they
                // are ordinary two-way lanes, not neighbourhood patrol loops.
                if(road.masterPlan){if(!sharedInventoryReady)AddPlanLanes(road);continue;}
                var ring=new List<Vector3>(road.points);
                var first=ring[0];var last=ring[ring.Count-1];
                if(road.alley)
                {
                    ring.Add(last+Vector3.back*125);ring.Add(first+Vector3.back*125);
                }
                ring.Add(first);
                for(int direction=0;direction<2;direction++)
                {
                    if(direction==1)ring.Reverse();
                    var path=new List<Vector3>();int count=ring.Count-1;
                    for(int i=0;i<count;i++)
                    {
                        Vector3 p=ring[i],a=p-ring[(i+count-1)%count],b=ring[(i+1)%count]-p;
                        a.y=b.y=0;a.Normalize();b.Normalize();
                        Vector3 rightA=new Vector3(a.z,0,-a.x),rightB=new Vector3(b.z,0,-b.x);
                        Vector3 bisector=(rightA+rightB).normalized;
                        float offset=road.width*.25f;
                        bool verticalPort=Mathf.Abs(first.x-last.x)<.01f;
                        bool onOriginalRoad=verticalPort?Mathf.Abs(p.x-first.x)<.01f:Mathf.Abs(p.z-first.z)<.01f;
                        if(onOriginalRoad&&!road.alley)offset=3.5f;
                        p+=bisector*(offset/Mathf.Max(.65f,Vector3.Dot(bisector,rightB)));
                        path.Add(p);
                    }
                    path.Add(path[0]);
                    // Reserve both street mouths (and each city corner) with
                    // the existing junction controller instead of treating a
                    // complete neighbourhood as one uninterrupted AI lane.
                    int lastPathPoint=path.Count-1;
                    int[] cuts=road.alley?(direction==0?new[]{0,road.points.Length-1,road.points.Length,road.points.Length+1,lastPathPoint}:new[]{0,1,2,3,lastPathPoint}):
                        direction==0?new[]{0,road.points.Length-1,lastPathPoint}:new[]{0,1,lastPathPoint};
                    var legs=new List<Lane>();
                    for(int part=1;part<cuts.Length;part++)
                    {
                        var segment=path.GetRange(cuts[part-1],cuts[part]-cuts[part-1]+1);
                        var lane=new Lane("infill-loop:"+road.id+":"+direction+":"+part,segment,false);
                        if(lane.Length<18)continue;Lanes.Add(lane);legs.Add(lane);
                    }
                    for(int part=0;part<legs.Count;part++)expansionSuccessors[legs[part].Id]=legs[(part+1)%legs.Count];
                }
            }
        }
        // Right-hand lanes a quarter width off the centreline. Junction ends
        // stop short of the joined road so no car halts on the cross street.
        void AddPlanLanes(NeonWorldExpansionPlan.Road road)
        {
            for(int direction=0;direction<2;direction++)
            {
                var source=new List<Vector3>(road.points);if(direction==1)source.Reverse();
                bool trimStart=direction==0?road.portStart:road.portEnd,trimEnd=direction==0?road.portEnd:road.portStart;
                var lane=new List<Vector3>(source.Count);
                for(int i=0;i<source.Count;i++)
                {
                    Vector3 d=source[Mathf.Min(i+1,source.Count-1)]-source[Mathf.Max(0,i-1)];d.y=0;
                    Vector3 right=new Vector3(d.z,0,-d.x).normalized;
                    lane.Add(source[i]+right*road.width*.25f+Vector3.up*.02f);
                }
                lane=Trim(lane,trimStart?road.width*.5f+NeonOpenWorldRoads.RoadWidth*.5f+2f:0f,trimEnd?road.width*.5f+NeonOpenWorldRoads.RoadWidth*.5f+2f:0f);
                if(lane.Count>=2)AddLane("plan-lane:"+road.id+":"+direction,lane,false);
            }
        }
        static List<Vector3> Trim(List<Vector3> p,float head,float tail)
        {
            float total=0;for(int i=1;i<p.Count;i++)total+=Vector3.Distance(p[i-1],p[i]);
            if(total-head-tail<18f)return new List<Vector3>();
            var result=new List<Vector3>();float run=0;
            for(int i=1;i<p.Count;i++)
            {
                float d=Vector3.Distance(p[i-1],p[i]);float a=run,b=run+d;
                if(b>=head&&a<=total-tail)
                {
                    if(result.Count==0)result.Add(Vector3.Lerp(p[i-1],p[i],Mathf.Clamp01((head-a)/Mathf.Max(.0001f,d))));
                    if(b<=total-tail)result.Add(p[i]);
                    else{result.Add(Vector3.Lerp(p[i-1],p[i],Mathf.Clamp01((total-tail-a)/Mathf.Max(.0001f,d))));break;}
                }
                run=b;
            }
            return result;
        }
    }
}
