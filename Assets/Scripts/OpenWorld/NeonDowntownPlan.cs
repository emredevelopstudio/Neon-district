using System;
using System.Collections.Generic;
using UnityEngine;

// Infill is a second pass over the accepted road/parcel plan. In particular it
// cannot cause a formerly accepted alley or map-road connection to disappear.
public static partial class NeonDowntownPlan
{
    static readonly bool referenceRequested=Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-downtown-before")>=0;
    public static bool Enabled => NeonWorldExpansionPlan.Enabled &&
        (!NeonSaveSystem.IsDiagnosticRun || !referenceRequested);
    public sealed class Infill
    {
        public NeonCityBuildings.BuildingSite site;
        public Rect access;
        public Vector2 door, street;
    }
    public sealed class Block
    {
        public int x, z, originalBuildings;
        public Rect bounds;
        public readonly List<Infill> additions = new List<Infill>();
        public readonly List<string> decisions = new List<string>();
        public Rect garden;
        public Vector2[] gardenWalk;
        public readonly List<Rect> gardenAccess=new List<Rect>();
        public readonly List<Forecourt> courts=new List<Forecourt>();
        public readonly List<ServicePad> servicePads=new List<ServicePad>();
        public string district => NeonCity40Architecture.DowntownDistrictAt(bounds.center).ToString();
    }
    static readonly Dictionary<Vector2Int, List<Block>> cells = new Dictionary<Vector2Int, List<Block>>();
    // Published immutable plans are also read by the existing grass worker.
    static readonly Block[][] published=new Block[4][];
    static List<Rect> baseRoads;
    public static Rect Bounds(NeonCityBuildings.BuildingSite s) => new Rect(s.center - new Vector2(s.width,s.depth)*.5f,new Vector2(s.width,s.depth));
    static Rect Grow(Rect r,float amount) => Rect.MinMaxRect(r.xMin-amount,r.yMin-amount,r.xMax+amount,r.yMax+amount);

    public static IReadOnlyList<Block> ForCell(int x,int z)
    {
        var key = new Vector2Int(x,z);
        if (!cells.TryGetValue(key,out var result))
        {
            result = Plan(x,z,NeonCityBuildings.GetBaseSites(x,z));
            cells.Add(key,result);
            if(NeonCityBuildings.IsCityChunk(x,z))
                System.Threading.Volatile.Write(ref published[(z-4)*2+x-4],result.ToArray());
        }
        return result;
    }
    public static void AddSites(List<NeonCityBuildings.BuildingSite> sites,int x,int z)
    {
        foreach(var block in ForCell(x,z)) foreach(var addition in block.additions) sites.Add(addition.site);
    }
    public static bool IsInfill(NeonCityBuildings.BuildingSite site)
    {
        int x=Mathf.FloorToInt((site.center.x+5000f)/1000f),z=Mathf.FloorToInt((site.center.y+5000f)/1000f);
        if(!NeonCityBuildings.IsCityChunk(x,z)) return false;
        foreach(var block in ForCell(x,z))foreach(var addition in block.additions)
            if((addition.site.center-site.center).sqrMagnitude<.01f)return true;
        return false;
    }

    static List<Block> Plan(int x,int z,List<NeonCityBuildings.BuildingSite> original)
    {
        var result=new List<Block>();
        if(!NeonCityBuildings.IsCityChunk(x,z))return result;
        baseRoads ??= NeonOpenWorldRoads.GetMapRoadSurfaces();
        var accepted=NeonWorldExpansionPlan.ForCell(x,z);
        var occupied=new List<Rect>();foreach(var site in original)
            occupied.Add(site.kind==NeonCityBuildings.BuildingKind.FuelStation?Grow(Bounds(site),7f):Bounds(site));
        // The complete earlier parcels, forecourts and their accesses win.
        foreach(var plot in accepted.plots)
        {
            occupied.Add(Grow(plot.bounds,3f));
            Vector3 end=NeonWorldExpansionPlan.DriveEnd(plot);
            occupied.Add(Grow(Rect.MinMaxRect(Mathf.Min(end.x,plot.entry.x),Mathf.Min(end.z,plot.entry.z),Mathf.Max(end.x,plot.entry.x),Mathf.Max(end.z,plot.entry.z)),3.5f));
        }
        for(int bz=0;bz<4;bz++)for(int bx=0;bx<4;bx++)
        {
            float xx=-5000+x*1000+bx*250,zz=-5000+z*1000+bz*250;
            var block=new Block{x=Mathf.RoundToInt(xx/250),z=Mathf.RoundToInt(zz/250),bounds=new Rect(xx,zz,250,250)};
            result.Add(block);foreach(var site in original)if(block.bounds.Contains(site.center))block.originalBuildings++;
            if(Mathf.Abs(block.bounds.center.x)<500 && Mathf.Abs(block.bounds.center.y)<500)
            {block.decisions.Add("Authored central neighbourhood, parks and POIs retained; facade pass only.");continue;}
            foreach(var offset in new[]{new Vector2(85,85),new Vector2(165,165),new Vector2(85,165),new Vector2(165,85)})
            {
                Vector2 center=new Vector2(xx,zz)+offset;
                var plot=new Rect(center-new Vector2(13,10),new Vector2(26,20));
                if(!Clear(plot,occupied,accepted,5f)) {block.decisions.Add(center+": retained clearance/parcel/road.");continue;}
                if(block.additions.Count>=2) {block.decisions.Add(center+": open courtyard retained for spacing.");continue;}
                if(!FindAccess(plot,occupied,accepted,out var access,out var front,out var door,out var street))
                {block.decisions.Add(center+": no unobstructed pedestrian street connection.");continue;}
                var district=NeonCity40Architecture.DowntownDistrictAt(center);
                bool commercial=district==NeonCity40Architecture.DowntownDistrict.Shopping||district==NeonCity40Architecture.DowntownDistrict.Entertainment;
                var site=new NeonCityBuildings.BuildingSite{center=center,width=26,depth=20,
                    height=commercial?10.2f:13.2f+((block.x+block.z)&1)*3.2f,
                    kind=commercial?NeonCityBuildings.BuildingKind.Commercial:NeonCityBuildings.BuildingKind.Apartments,front=front};
                block.additions.Add(new Infill{site=site,access=access,door=door,street=street});
                occupied.Add(plot);occupied.Add(Grow(access,.5f));
                block.decisions.Add(center+": accepted serviced courtyard building; original roads retained.");
            }
            // Pocket gardens occupy a checked remaining interior corner, never
            // an unrecorded vacant building parcel or an accepted alley mouth.
            foreach(var offset in new[]{new Vector2(86,164),new Vector2(164,86),new Vector2(84,84),new Vector2(166,166)})
            {
                var garden=new Rect(new Vector2(xx,zz)+offset-new Vector2(7,7),new Vector2(14,14));
                if(!Clear(garden,occupied,accepted,4f))continue;
                if(!GardenAccess(garden,block.bounds,occupied,accepted,out var route,out var access))continue;
                block.garden=garden;block.gardenWalk=route;block.gardenAccess.AddRange(access);
                occupied.Add(garden);foreach(var part in access)occupied.Add(Grow(part,.5f));
                block.decisions.Add(garden.center+": pocket garden connected to existing public sidewalk.");break;
            }
        }
        PlanForecourts(result,original,accepted,occupied);
        PlanServicePads(result,accepted,occupied);
        return result;
    }

    static Rect Corridor(Vector2 a,Vector2 b)
    {
        return Rect.MinMaxRect(Mathf.Min(a.x,b.x)-1.5f,Mathf.Min(a.y,b.y)-1.5f,
            Mathf.Max(a.x,b.x)+1.5f,Mathf.Max(a.y,b.y)+1.5f);
    }
    static bool GardenAccess(Rect garden,Rect block,List<Rect> occupied,NeonWorldExpansionPlan.Cell cell,
        out Vector2[] route,out List<Rect> access)
    {
        access=new List<Rect>();route=null;
        if(FindAccess(garden,occupied,cell,out var direct,out _,out var door,out var street))
        {route=new[]{door,street};access.Add(direct);return true;}
        // A dogleg uses the gap between the two retained perimeter buildings.
        // It never converts a road or crosses an accepted private driveway.
        float spine=block.center.x;
        Vector2 a=new Vector2(spine>garden.center.x?garden.xMax:garden.xMin,garden.center.y);
        Vector2 bend=new Vector2(spine,garden.center.y);
        bool north=garden.center.y>block.center.y;
        float boundary=north?block.yMax:block.yMin;
        if(Mathf.Abs(boundary)>=999.5f)return false; // no assumed footway on the rural perimeter
        foreach(var surface in baseRoads)
        {
            if(surface.width<surface.height||spine<surface.xMin+3||spine>surface.xMax-3||boundary<surface.yMin||boundary>surface.yMax)continue;
            Vector2 end=new Vector2(spine,north?surface.yMin-1.9f:surface.yMax+1.9f);
            Rect first=Corridor(a,bend),second=Corridor(bend,end);
            bool blocked=false;
            foreach(var part in new[]{first,second})
            {
                if(!Clear(part,new List<Rect>(),cell,0,.2f)){blocked=true;break;}
                foreach(var other in occupied)if(Grow(part,.25f).Overlaps(other)){blocked=true;break;}
                if(blocked)break;
            }
            if(blocked)continue;
            route=new[]{a,bend,end};access.Add(first);access.Add(second);return true;
        }
        return false;
    }

    // No Unity API, planning, allocation or mutable dictionary access on the
    // grass worker: only the already published block's constant-size masks.
    public static bool ExcludesGenericGrass(float x,float z)
    {
        if(!Enabled||x<=-1000||x>=1000||z<=-1000||z>=1000)return false;
        int cx=x<0?0:1,cz=z<0?0:1;
        var blocks=System.Threading.Volatile.Read(ref published[cz*2+cx]);if(blocks==null)return false;
        int bx=(int)Math.Floor((x-(cx==0?-1000:0))/250),bz=(int)Math.Floor((z-(cz==0?-1000:0))/250);
        bx=Math.Max(0,Math.Min(3,bx));bz=Math.Max(0,Math.Min(3,bz));
        Block block=blocks[bz*4+bx];
        foreach(var add in block.additions)
            if(Inside(add.access,x,z,.45f)||Inside(Bounds(add.site),x,z,.4f))return true;
        foreach(var part in block.gardenAccess)if(Inside(part,x,z,.45f))return true;
        foreach(var court in block.courts)if(Inside(court.bounds,x,z,.55f))return true;
        foreach(var pad in block.servicePads)if(Inside(pad.bounds,x,z,.55f))return true;
        Rect g=block.garden;if(g.width<=0||!Inside(g,x,z,.5f))return false;
        float dx=x-g.center.x,dz=z-g.center.y;
        return Math.Abs(dx)<1.85f||Math.Abs(dz)<1.85f||
            (dx>=-6.45f&&dx<=-.95f&&dz>=.95f&&dz<=3.65f)||
            (dx>=.95f&&dx<=6.45f&&dz>=-3.65f&&dz<=-.95f);
    }
    static bool Inside(Rect r,float x,float z,float m)=>x>=r.xMin-m&&x<=r.xMax+m&&z>=r.yMin-m&&z<=r.yMax+m;

    static bool Clear(Rect area,List<Rect> occupied,NeonWorldExpansionPlan.Cell cell,float margin,float roadMargin=3f)
    {
        Rect expanded=Grow(area,margin);
        if(expanded.Overlaps(Rect.MinMaxRect(-160,-160,160,160))||expanded.Overlaps(NeonFontanellesHouse.ReservedPlot))return false;
        foreach(var other in occupied)if(expanded.Overlaps(other))return false;
        foreach(var road in baseRoads)if(Grow(road,roadMargin).Overlaps(expanded))return false;
        foreach(var road in cell.roads)for(int i=1;i<road.points.Length;i++)
        {
            Vector3 a=road.points[i-1],b=road.points[i];
            Rect segment=Grow(Rect.MinMaxRect(Mathf.Min(a.x,b.x),Mathf.Min(a.z,b.z),Mathf.Max(a.x,b.x),Mathf.Max(a.z,b.z)),road.width*.5f+roadMargin);
            if(segment.Overlaps(expanded))return false;
        }
        return true;
    }

    static bool FindAccess(Rect plot,List<Rect> occupied,NeonWorldExpansionPlan.Cell cell,out Rect best,out Vector2 front,out Vector2 door,out Vector2 street)
    {
        best=default;front=door=street=default;float shortest=65f;
        var surfaces=new List<KeyValuePair<Rect,float>>();
        foreach(var road in baseRoads)
            if(Mathf.Abs(road.width>road.height?road.center.y:road.center.x)<999.5f)
                surfaces.Add(new KeyValuePair<Rect,float>(road,1.9f));
        foreach(var road in cell.roads)if(road.alley)
        {
            Vector3 a=road.points[0],b=road.points[road.points.Length-1];
            if(Mathf.Abs(a.x-b.x)>.01f&&Mathf.Abs(a.z-b.z)>.01f)continue;
            Rect strip=Grow(Rect.MinMaxRect(Mathf.Min(a.x,b.x),Mathf.Min(a.z,b.z),Mathf.Max(a.x,b.x),Mathf.Max(a.z,b.z)),road.width*.5f);
            surfaces.Add(new KeyValuePair<Rect,float>(strip,.6f));
        }
        foreach(var direction in new[]{Vector2.up,Vector2.down,Vector2.left,Vector2.right})
        {
            bool horizontal=Mathf.Abs(direction.x)>.5f;
            Vector2 start=plot.center+direction*(horizontal?plot.width:plot.height)*.5f;
            foreach(var target in surfaces)
            {
                Rect surface=target.Key;
                if(horizontal?(start.y<=surface.yMin+2||start.y>=surface.yMax-2):(start.x<=surface.xMin+2||start.x>=surface.xMax-2))continue;
                float edge=horizontal?(direction.x>0?surface.xMin-target.Value:surface.xMax+target.Value):(direction.y>0?surface.yMin-target.Value:surface.yMax+target.Value);
                float distance=(edge-(horizontal?start.x:start.y))*(horizontal?direction.x:direction.y);
                if(distance<3||distance>=shortest)continue;
                Vector2 end=start+direction*distance;
                var half=horizontal?new Vector2(0,1.5f):new Vector2(1.5f,0);
                var corridor=Rect.MinMaxRect(Mathf.Min(start.x,end.x)-half.x,Mathf.Min(start.y,end.y)-half.y,Mathf.Max(start.x,end.x)+half.x,Mathf.Max(start.y,end.y)+half.y);
                bool blocked=false;
                foreach(var other in occupied)if(Grow(corridor,.25f).Overlaps(other)){blocked=true;break;}
                if(blocked||!Clear(corridor,new List<Rect>(),cell,0f,.2f))continue;
                shortest=distance;best=corridor;front=direction;door=start;street=end;
            }
        }
        return shortest<65;
    }
}
