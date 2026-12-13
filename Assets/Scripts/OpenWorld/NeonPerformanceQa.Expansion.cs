using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class NeonPerformanceQa
{
    Site[] ExpansionSites(string[] args,Site[] original)
    {
        bool performance=Array.IndexOf(args,"-neon-expansion-fps")>=0;
        bool roads=Array.IndexOf(args,"-neon-expansion-drive")>=0;
        bool turning=Array.IndexOf(args,"-neon-turning-head-drive")>=0;
        if(!performance&&!roads&&!turning)return original;
        Require(report.apiComparison,"Expansion drives require the normal controller and native comparison settings");
        var result=new List<Site>();
        if(turning)
        {
            Require(NeonMotorsportTurningHead.Enabled,"Physical turning-head fixture requires the completed surface");
            var head=NeonMotorsportTurningHead.Road;var p=head.Centerline;
            Vector3 incoming=(p[0]-p[1]).normalized,right=new Vector3(incoming.z,0,-incoming.x).normalized;
            var path=NeonMotorsportTurningHead.TurnPath(p[0]+right*3.5f,p[0]-right*3.5f);
            var lane=new NeonDistrict.LivingCity.CityWorldTraffic.Lane("turning fixture",path,false);
            var turn=DrivingSite("Wendeplatz-Motorsport",15,d=>lane.Sample(d)+Vector3.up*.82f);
            turn.progress=position=>lane.Project(position,out _);turn.distance=lane.Length-1;result.Add(turn);
        }
        if(performance)
        {
            float y=NeonOpenWorldRoads.RoadHeight+.82f;
            result.Add(DrivingSite("Ausbau-Innenstadt",40,d=>new Vector3(-750+d,y,-753.5f)));
            result.Add(DrivingSite("Ausbau-Wohngebiet",50,d=>new Vector3(-1996.5f,y,1150+d)));
            result.Add(DrivingSite("Ausbau-Landstrasse",70,d=>new Vector3(-3996.5f,y,-4450+d)));
        }
        if(roads&&!turning)
        {
            int index=Array.IndexOf(args,"-neon-expansion-road");
            foreach(var road in NeonWorldExpansionPlan.Roads)
            {
                if(Array.IndexOf(args,"-neon-district-roads-only")>=0&&!road.districtExtension)continue;
                if(index>=0&&road.id!=args[index+1])continue;
                for(int direction=0;direction<2;direction++)
                {
                    var points=new List<Vector3>(road.points);if(direction==1)points.Reverse();
                    float total=NeonEuropeanRoadNetwork.Length(points);float offset=road.width*.25f;
                    Vector3 Route(float distance)
                    {
                        float station=Mathf.Clamp(distance,0,total);
                        Vector3 p=NeonEuropeanRoadNetwork.Sample(points,station),d=NeonEuropeanRoadNetwork.Sample(points,Mathf.Min(total,station+1))-NeonEuropeanRoadNetwork.Sample(points,Mathf.Max(0,station-1));
                        p+=new Vector3(d.z,0,-d.x).normalized*offset;return p+Vector3.up*.82f;
                    }
                    float Progress(Vector3 p)
                    {
                        float best=float.PositiveInfinity,at=0,run=0;
                        for(int i=1;i<points.Count;i++)
                        {
                            Vector3 a=points[i-1],b=points[i],d=b-a;d.y=0;
                            float t=Mathf.Clamp01(((p.x-a.x)*d.x+(p.z-a.z)*d.z)/d.sqrMagnitude),error=new Vector2(p.x-a.x-d.x*t,p.z-a.z-d.z*t).sqrMagnitude;
                            if(error<best){best=error;at=run+t*Vector3.Distance(a,b);}run+=Vector3.Distance(a,b);
                        }
                        return at;
                    }
                    // Include the shared main-road surface and both joins.
                    // Spawn alignment is setup; the measured car crosses each
                    // seam with its original controller and WheelColliders.
                    var site=DrivingSite(road.id.Replace(':','-')+"-"+direction,25,Route);site.progress=Progress;site.distance=total-.5f;site.expansionRoad=road;result.Add(site);
                }
            }
        }
        report.method+=" Expansion route fixture: new alleys and curved neighbourhood streets retain the original controller, collision and 1x simulation. Repositioning is setup only.";
        return result.ToArray();
    }
}
