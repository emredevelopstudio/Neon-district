using System;
using System.Collections.Generic;
using UnityEngine;

// One deterministic, spatially checked plan for all hundred cells. Existing
// terrain, buildings, POIs, circuits and road geometry remain the authority.
public static partial class NeonWorldExpansionPlan
{
    public const float ForecourtReach=6f;
    public static Vector3 DriveEnd(Plot p)=>p.center+Quaternion.Euler(0,p.yaw,0)*new Vector3(0,.035f,p.depth*.5f+ForecourtReach);
    public enum Character {Urban,Residential,Industrial,Coastal,Woodland,Rural,Mountain}
    [Serializable] public sealed class Road
    {
        public string id;public int cellX,cellZ;public float width;public Vector3[] points;public Rect bounds;
        public bool alley;public float length;public bool districtExtension;
        // Master-plan roads (see NeonWorldExpansionPlan.MasterPlanRoads.cs):
        // ends that are junctions skip footways; clips keep the ribbon off the
        // road it joins (x,y = outward XZ normal, z = offset).
        public bool masterPlan;public string planClass;public bool portStart=true,portEnd=true;public Vector4[] clips;
    }
    [Serializable] public sealed class Plot
    {
        public string id;public Vector3 center;public float yaw,width,depth,height;public int style;
        public Character character;public Rect bounds;public Vector3 entry;
        public Vector3 roadTangent;public float roadGradient;public bool districtExtension;
        public bool suppressCarAccess;
    }
    public sealed class Cell
    {
        public int x,z;public string district;public Character character;public bool woodland;
        public readonly List<Rect> existing=new List<Rect>();
        public readonly List<Road> roads=new List<Road>();public readonly List<Plot> plots=new List<Plot>();
        public string note;
    }
    static Cell[,] cells;
    static List<Road> roads;
    static List<Rect> oldSurfaces;
    static List<Rect> mouths;
    public static int RetainedRoadCount {get;private set;}
    public static int RetainedPlotCount {get;private set;}
    public static IReadOnlyList<Rect> AlleyMouths
    {
        get
        {
            if(!Enabled)return Array.Empty<Rect>();Ensure();if(mouths!=null)return mouths;
            mouths=new List<Rect>();foreach(var road in roads)if(road.alley)
                foreach(int i in new[]{0,road.points.Length-1})
                {
                    var p=road.points[i];bool positive=i==0;
                    mouths.Add(new Rect(p.x-(positive?.10f:14),p.z-road.width*.5f-.25f,14.10f,road.width+.5f));
                }
            // The retained city pavements must also open at new map-road
            // mouths. Otherwise their solid kerbs cross the driving ribbon.
            foreach(var road in roads)if(road.masterPlan)
                foreach(int index in new[]{0,road.points.Length-1})
                {
                    if(index==0?!road.portStart:!road.portEnd)continue;
                    Vector3 point=road.points[index];
                    Vector3 inward=index==0?road.points[1]-point:road.points[index-1]-point;
                    inward.y=0;inward.Normalize();
                    Vector3 side=new Vector3(inward.z,0,-inward.x)*(road.width*.5f+1.5f);
                    Vector3 start=point-inward*2f,end=point+inward*22f;
                    Vector3 lo=Vector3.Min(Vector3.Min(start-side,start+side),Vector3.Min(end-side,end+side));
                    Vector3 hi=Vector3.Max(Vector3.Max(start-side,start+side),Vector3.Max(end-side,end+side));
                    mouths.Add(Rect.MinMaxRect(lo.x,lo.z,hi.x,hi.z));
                }
            return mouths;
        }
    }
    // Activation occurs only at the existing generator integration points.
    static readonly bool enabled=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-world-expansion-reference")<0;
    public static bool Enabled=>enabled;
    public static IReadOnlyList<Road> Roads {get{Ensure();return roads;}}
    public static Cell ForCell(int x,int z){Ensure();return cells[x,z];}
    public static void PrepareExactBuildings(){Ensure();if(NeonExactBuildingLayout.Enabled)NeonExactBuildingLayout.Apply(cells);}
    static void Ensure()
    {
        if(cells!=null)return;
        NeonExactBuildingLayout.BeginLegacyReplay();
        try
        {
        var prepared=new Cell[10,10];oldSurfaces=NeonOpenWorldRoads.GetMapRoadSurfaces();
        roads=new List<Road>();
        // Capture every original footprint before planning any additions.
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)
        {
            var profile=OpenWorldLandscape.ProfileForExpansion(x,z);
            var cell=new Cell{x=x,z=z,district=profile.district,woodland=profile.woodland,character=Classify(profile.district,profile.city)};
            cell.existing.AddRange(OpenWorldLandscape.ExistingExpansionFootprints(x,z));prepared[x,z]=cell;
        }
        cells=prepared;
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)Plan(cells[x,z]);
        RetainedRoadCount=roads.Count;RetainedPlotCount=0;
        foreach(var c in cells)RetainedPlotCount+=c.plots.Count;
        // A second pass sees every accepted parcel, including neighbouring
        // cells. Extending the world never replans the previous additions.
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)
        {
            var c=cells[x,z];if(c.character==Character.Urban||c.roads.Count>0)continue;
            float x0=-5000+x*1000,z0=-5000+z*1000;
            float axis=x==0?x0+1000:x0,side=x==0?-1:1;
            float width=c.character==Character.Industrial?10:c.woodland?7:8;
            TryNeighbourhood(c,x0,z0,axis,side,x*37+z*61,width,1,4);
            if(c.roads.Count>0)c.note="Retained accepted parcels; additional connected neighbourhood street";
        }
        PreviousRoadCount=roads.Count;PreviousPlotCount=0;
        foreach(var c in cells)PreviousPlotCount+=c.plots.Count;
        if(DistrictExtensionEnabled)
        {
            planningDistrictExtension=true;
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)ExtendDistrict(cells[x,z]);
            planningDistrictExtension=false;
        }
        if(MasterPlanRoadsEnabled){RetainInfillRoads();PlanMasterRoads();}
        }
        finally {NeonExactBuildingLayout.EndLegacyReplay();}
        NeonExactBuildingLayout.Apply(cells);
    }
    static Character Classify(string district,bool city)=>city?Character.Urban:district switch
    {"Suburbs"=>Character.Residential,"Industrial" or "Airport" or "Harbor"=>Character.Industrial,"Coast"=>Character.Coastal,
     "Forest"=>Character.Woodland,"Mountains"=>Character.Mountain,_=>Character.Rural};
    static void Plan(Cell cell)
    {
        float x0=-5000+cell.x*1000,z0=-5000+cell.z*1000;
        if(cell.character==Character.Urban)
        {
            for(int bz=0;bz<4;bz++)for(int bx=0;bx<4;bx++)
            {
                float x=x0+bx*250,z=z0+bz*250+125;
                if(((bx+bz+cell.x+cell.z)&1)!=0||Mathf.Max(Mathf.Abs(x+125),Mathf.Abs(z))<620)continue;
                var p=new Vector3[51];for(int i=0;i<p.Length;i++)p[i]=new Vector3(x+i*5,.025f,z);
                if(!ClearRoad(cell,p,6,true))continue;
                var road=MakeRoad(cell,p,6,true);cell.roads.Add(road);roads.Add(road);
                AddPlot(cell,new Vector3(x+115,0,z+18),180,16,13,7.2f,road.points[23],bx+bz,road);
                AddPlot(cell,new Vector3(x+155,0,z-18),0,13,12,6.4f,road.points[31],bx+bz+1,road);
            }
        }
        else
        {
            float axis=cell.x==0?x0+1000:x0,side=cell.x==0?-1:1;
            int seed=cell.x*37+cell.z*61;
            float width=cell.character==Character.Industrial?10:cell.woodland?7:8;
            // Replay the accepted 37-road/365-plot stage before considering
            // any new edge. Already built infill is protected like old content.
            TryNeighbourhood(cell,x0,z0,axis,side,seed,width,0,1);
            // Small road-fronting homes/services also improve cells where a
            // safe interior connection cannot fit around protected content.
            int wanted=cell.woodland?2:4;
            foreach(float station in new[]{z0+180+(seed%4)*21,z0+430,z0+715,z0+865,z0+570})
            {
                if(wanted<=0)break;int before=cell.plots.Count;
                Vector3 center=new Vector3(axis+side*31,0,station);
                AddPlot(cell,center,side>0?270:90,cell.character==Character.Industrial?20:14,14,
                    cell.character==Character.Industrial?7.5f:cell.woodland?4.4f:6.6f,new Vector3(axis+side*8,.025f,station),seed+wanted);
                if(cell.plots.Count>before)wanted--;
            }
            if(cell.plots.Count==0)
            for(int edge=0;edge<2;edge++)
            {
                float cottageAxis=edge==0?axis:cell.x==0?x0:x0+1000;
                float cottageSide=edge==0?side:cell.x==0?1:-1;
                foreach(float station in new[]{z0+225,z0+505,z0+820,z0+380,z0+665})
                {
                    bool connects=false;foreach(var existingRoad in oldSurfaces)
                        if(Distance(existingRoad,cottageAxis,station)<.01f){connects=true;break;}
                    if(!connects)continue;
                    int style=seed+Mathf.RoundToInt(station*.1f);
                    AddPlot(cell,new Vector3(cottageAxis+cottageSide*27,0,station),cottageSide>0?270:90,
                        11+(Math.Abs(style)%2)*2,9,4.4f,new Vector3(cottageAxis+cottageSide*8,.025f,station),style);
                }
                if(cell.plots.Count>0)break;
            }
        }
        cell.note=cell.roads.Count>0?"Connected infill streets and complementary plots":cell.plots.Count>0?"Protected roadside infill; interior road rejected by clearance/grade checks":"Protected terrain/POI; landscape finishing only";
    }
    static void TryNeighbourhood(Cell cell,float x0,float z0,float axis,float side,int seed,float width,int firstPort,int endPort)
    {
        for(int port=firstPort;port<endPort&&cell.roads.Count==0;port++)
        {
            bool vertical=port<2;
            float streetAxis=port==0?axis:port==1?(cell.x==0?x0:x0+1000):port==2?z0:z0+1000;
            float streetSide=port==0?side:port==1?(cell.x==0?1:-1):port==2?1:-1;
            if(streetAxis<=-5000||streetAxis>=5000)continue;
            float alongStart=vertical?z0:x0;
            foreach(float station in new[]{alongStart+350+(seed%3)*60,alongStart+680,alongStart+235})
            {
                float depth=cell.character==Character.Industrial?160:cell.woodland?115:140;
                float span=cell.woodland?120:105;
                var p=new Vector3[81];
                for(int i=0;i<p.Length;i++)
                {
                    float a=i/(float)(p.Length-1)*Mathf.PI;
                    float across=streetAxis+streetSide*depth*Mathf.Sin(a),along=station-span*Mathf.Cos(a);
                    p[i]=vertical?new Vector3(across,0,along):new Vector3(along,0,across);
                }
                if(!ClearRoad(cell,p,width,false,port>0)||!HeightProfile(p,width,streetAxis,vertical))continue;
                var road=MakeRoad(cell,p,width,false);cell.roads.Add(road);roads.Add(road);
                for(int i=12;i<70;i+=12)
                {
                    Vector3 tangent=(p[i+1]-p[i-1]).normalized;Vector3 right=new Vector3(tangent.z,0,-tangent.x).normalized;
                    float across=(width*.5f+22)*((i/12&1)==0?1:-1);
                    Vector3 center=p[i]+right*across;
                    float w=cell.character==Character.Industrial?24:cell.woodland?10:14;
                    AddPlot(cell,center,Quaternion.LookRotation(p[i]-center+Vector3.up*(center.y-p[i].y)).eulerAngles.y,w,cell.woodland?9:14,
                        cell.character==Character.Industrial?8.5f:cell.woodland?4.4f:6.7f,p[i],i+seed,road);
                }
                break;
            }
        }
    }
    static Road MakeRoad(Cell c,Vector3[] p,float width,bool alley)
    {
        var bounds=new Rect(p[0].x,p[0].z,0,0);float minX=p[0].x,maxX=minX,minZ=p[0].z,maxZ=minZ,length=0;
        for(int i=0;i<p.Length;i++){minX=Mathf.Min(minX,p[i].x);maxX=Mathf.Max(maxX,p[i].x);minZ=Mathf.Min(minZ,p[i].z);maxZ=Mathf.Max(maxZ,p[i].z);if(i>0)length+=Vector3.Distance(p[i-1],p[i]);}
        bounds=Rect.MinMaxRect(minX-width,minZ-width,maxX+width,maxZ+width);
        return new Road{id=$"expansion:{c.x}:{c.z}:{c.roads.Count}",cellX=c.x,cellZ=c.z,points=p,width=width,bounds=bounds,alley=alley,length=length};
    }
    static bool Protected(float x,float z,float margin)
    {
        return x*x+z*z<(250+margin)*(250+margin)||NeonDestinations.Reserves(x,z,margin)||
            NeonMotorsportTurningHead.Contains(x,z,margin+3)||
            OpenWorldLandscape.RegionalFrontageOccupies(x,z,margin)||NeonRingSite.Contains(new Vector3(x,0,z),margin+25)||
            NeonPhase5A3Highway.Clearance(x,z)<margin+10||NeonPhase5A3MountainRoad.Distance(x,z)<margin+12;
    }
    static bool ClearRoad(Cell c,Vector3[] p,float width,bool city,bool protectInfill=false)
    {
        for(int i=0;i<p.Length;i++)
        {
            var point=p[i];if(Protected(point.x,point.z,width*.5f+8))return false;
            foreach(var rect in c.existing)if(Distance(rect,point.x,point.z)<width*.5f+7)return false;
            if(protectInfill)
            for(int zz=Mathf.Max(0,c.z-1);zz<=Mathf.Min(9,c.z+1);zz++)
            for(int xx=Mathf.Max(0,c.x-1);xx<=Mathf.Min(9,c.x+1);xx++)
            foreach(var plot in cells[xx,zz].plots)
            {
                if(Distance(plot.bounds,point.x,point.z)<width*.5f+4)return false;
                Vector3 drive=DriveEnd(plot)-plot.entry;drive.y=0;
                Vector3 fromEntry=point-plot.entry;fromEntry.y=0;
                float t=Mathf.Clamp01(Vector3.Dot(fromEntry,drive)/Mathf.Max(.001f,drive.sqrMagnitude));
                if((fromEntry-drive*t).sqrMagnitude<(width*.5f+4)*(width*.5f+4))return false;
            }
            // Only the two planned ports may touch existing road surfaces.
            if(i>6&&i<p.Length-7)
            {
                foreach(var rect in oldSurfaces)if(Distance(rect,point.x,point.z)<width*.5f+2)return false;
                if(NeonOpenWorldRoads.ConnectorDistance(point.x,point.z)<width*.5f+12||NeonPhase5A2RegionalRoads.Distance(point.x,point.z)<width*.5f+12||
                    NeonPhase5AIntegration.RoadClearance(point.x,point.z)<width*.5f+5||NeonPhase5A3ResidentialRoads.Clearance(point.x,point.z)<width*.5f+5)return false;
            }
        }
        return true;
    }
    static bool HeightProfile(Vector3[] p,float width,float axis,bool vertical)
    {
        var lower=new float[p.Length];var distance=new float[p.Length];
        for(int i=0;i<p.Length;i++)
        {
            Vector3 d=p[Mathf.Min(i+1,p.Length-1)]-p[Mathf.Max(0,i-1)];d.y=0;var right=new Vector3(d.z,0,-d.x).normalized;
            float top=float.NegativeInfinity;
            for(int step=-5;step<=5;step++)
            {var q=p[i]+right*(width*.5f*step/5f);top=Mathf.Max(top,OpenWorldLandscape.BaseGroundSurfaceHeight(q.x,q.z));}
            float offset=Mathf.Lerp(.225f,.035f,Mathf.SmoothStep(0,1,Mathf.InverseLerp(10,32,Mathf.Abs((vertical?p[i].x:p[i].z)-axis))));
            lower[i]=top+offset;p[i].y=lower[i];if(i>0)distance[i]=distance[i-1]+Vector2.Distance(new Vector2(p[i].x,p[i].z),new Vector2(p[i-1].x,p[i-1].z));
        }
        // Least upper envelope with a ten-percent maximum longitudinal grade.
        for(int i=1;i<p.Length;i++)p[i].y=Mathf.Max(p[i].y,p[i-1].y-.10f*(distance[i]-distance[i-1]));
        for(int i=p.Length-2;i>=0;i--)p[i].y=Mathf.Max(p[i].y,p[i+1].y-.10f*(distance[i+1]-distance[i]));
        if(Mathf.Abs(p[0].y-.025f)>.01f||Mathf.Abs(p[p.Length-1].y-.025f)>.01f)return false;
        for(int i=0;i<p.Length;i++)if(p[i].y-lower[i]>1.8f)return false;
        p[0].y=p[p.Length-1].y=.025f;return true;
    }
    static void AddPlot(Cell c,Vector3 p,float yaw,float width,float depth,float height,Vector3 entry,int seed,Road accessRoad=null)
    {
        Vector3 roadTangent=Vector3.zero;float roadGradient=0;
        if(accessRoad!=null)
        {
            float best=float.PositiveInfinity;
            for(int i=1;i<accessRoad.points.Length;i++)
            {
                Vector3 a=accessRoad.points[i-1],b=accessRoad.points[i],delta=b-a;delta.y=0;
                float t=Mathf.Clamp01(Vector3.Dot(entry-a,delta)/delta.sqrMagnitude);
                float error=(Vector3.Lerp(a,b,t)-entry).sqrMagnitude;
                if(error<best){best=error;roadTangent=delta.normalized;roadGradient=(b.y-a.y)/delta.magnitude;}
            }
            Vector3 toward=p-entry;toward.y=0;toward.Normalize();entry+=toward*(accessRoad.width*.5f+.4f);
        }
        // Wide forecourts require a gentle cross-fall at curved street mouths.
        // Keep accepted parcels; reject new driveways that could form a raised
        // diagonal lip across the public lane on a steep longitudinal grade.
        if(planningDistrictExtension&&accessRoad!=null&&Mathf.Abs(roadGradient)>.025f)return;
        float r=yaw*Mathf.Deg2Rad;float sx=Mathf.Abs(Mathf.Cos(r))*width+Mathf.Abs(Mathf.Sin(r))*depth;
        float sz=Mathf.Abs(Mathf.Sin(r))*width+Mathf.Abs(Mathf.Cos(r))*depth;
        Vector3 facing=Quaternion.Euler(0,yaw,0)*Vector3.forward;
        Vector3 lotCenter=p+facing*2;
        float lotX=Mathf.Abs(Mathf.Cos(r))*(width+8)+Mathf.Abs(Mathf.Sin(r))*(depth+12);
        float lotZ=Mathf.Abs(Mathf.Sin(r))*(width+8)+Mathf.Abs(Mathf.Cos(r))*(depth+12);
        var bounds=new Rect(lotCenter.x-lotX*.5f,lotCenter.z-lotZ*.5f,lotX,lotZ);
        float x0=-5000+c.x*1000,z0=-5000+c.z*1000;
        if(bounds.xMin<x0+9||bounds.xMax>x0+991||bounds.yMin<z0+9||bounds.yMax>z0+991)return;
        for(int corner=0;corner<5;corner++)
        {
            float x=corner==4?p.x:(corner&1)==0?bounds.xMin:bounds.xMax,z=corner==4?p.z:(corner&2)==0?bounds.yMin:bounds.yMax;
            if(Protected(x,z,5))return;
            foreach(var old in c.existing)if(Distance(old,x,z)<4||old.Overlaps(bounds))return;
            foreach(var road in oldSurfaces)if(road.Overlaps(bounds))return;
        }
        foreach(var plot in c.plots)if(plot.bounds.Overlaps(bounds))return;
        foreach(var road in c.roads)if(PathDistance(road,p.x,p.z)<Mathf.Sqrt(sx*sx+sz*sz)*.5f+road.width*.5f+3)return;
        float min=float.PositiveInfinity,max=float.NegativeInfinity;
        for(int corner=0;corner<4;corner++)
        {float y=OpenWorldLandscape.BaseGroundSurfaceHeight((corner&1)==0?bounds.xMin:bounds.xMax,(corner&2)==0?bounds.yMin:bounds.yMax);min=Mathf.Min(min,y);max=Mathf.Max(max,y);}
        if(max-min>1.6f)return;p.y=max+.04f;
        Vector3 door=p+facing*(depth*.5f+ForecourtReach);
        if(Vector3.Dot(entry-p,facing)<depth*.5f+ForecourtReach+2)return;
        float run=Vector2.Distance(new Vector2(entry.x,entry.z),new Vector2(door.x,door.z));
        if(run<(c.character==Character.Urban?1.5f:3)||
           (Mathf.Abs(p.y+.035f-entry.y)+Mathf.Abs(roadGradient)*2.5f)/run>.10f)return;
        for(int i=1;i<=12;i++)
        {
            var q=Vector3.Lerp(entry,door,i/12f);
            if(OpenWorldLandscape.BaseGroundSurfaceHeight(q.x,q.z)>q.y-.015f)return;
            foreach(var old in c.existing)if(Distance(old,q.x,q.z)<3)return;
            foreach(var plot in c.plots)if(Distance(plot.bounds,q.x,q.z)<3)return;
        }
        if(planningDistrictExtension&&!ClearPriorAccess(c,bounds,entry,door,accessRoad,roadTangent,roadGradient))return;
        c.plots.Add(new Plot{id=$"parcel:{c.x}:{c.z}:{c.plots.Count}",center=p,yaw=yaw,width=width,depth=depth,height=height,style=Math.Abs(seed)%5,character=c.character,bounds=bounds,entry=entry,roadTangent=roadTangent,roadGradient=roadGradient});
    }
    public static float Distance(Rect r,float x,float z)
    {float dx=Mathf.Max(Mathf.Max(r.xMin-x,0),x-r.xMax),dz=Mathf.Max(Mathf.Max(r.yMin-z,0),z-r.yMax);return Mathf.Sqrt(dx*dx+dz*dz);}
    public static float PathDistance(Road road,float x,float z)
    {
        if(!road.bounds.Contains(new Vector2(x,z)))
        {float d=Distance(road.bounds,x,z);if(d>40)return d+road.width;}
        float best=float.PositiveInfinity;
        for(int i=1;i<road.points.Length;i++)
        {Vector3 a=road.points[i-1],d=road.points[i]-a;float t=Mathf.Clamp01(((x-a.x)*d.x+(z-a.z)*d.z)/Mathf.Max(.0001f,d.x*d.x+d.z*d.z));float dx=x-a.x-t*d.x,dz=z-a.z-t*d.z;best=Mathf.Min(best,dx*dx+dz*dz);}
        return Mathf.Sqrt(best);
    }
    public static bool Occupies(float x,float z,float margin)
    {
        if(NeonMasterPlanRoundabouts.Reserves(x,z,margin))return true;
        if(NeonMotorsportTurningHead.Enabled&&NeonMotorsportTurningHead.Contains(x,z,margin+3))return true;
        if(!Enabled)return false;Ensure();int cx=Mathf.Clamp(Mathf.FloorToInt((x+5000)/1000),0,9),cz=Mathf.Clamp(Mathf.FloorToInt((z+5000)/1000),0,9);
        for(int zz=Mathf.Max(0,cz-1);zz<=Mathf.Min(9,cz+1);zz++)for(int xx=Mathf.Max(0,cx-1);xx<=Mathf.Min(9,cx+1);xx++)
        {var c=cells[xx,zz];foreach(var road in c.roads)if(PathDistance(road,x,z)<road.width*.5f+margin+2)return true;foreach(var p in c.plots){if(Distance(p.bounds,x,z)<margin)return true;
            var d=p.center-p.entry;float t=Mathf.Clamp01(((x-p.entry.x)*d.x+(z-p.entry.z)*d.z)/Mathf.Max(.01f,d.x*d.x+d.z*d.z));
            if(new Vector2(x-p.entry.x-t*d.x,z-p.entry.z-t*d.z).sqrMagnitude<(margin+3)*(margin+3))return true;}}
        return false;
    }
}
