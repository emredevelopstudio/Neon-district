using System.Collections.Generic;
using UnityEngine;

public static partial class NeonDowntownPlan
{
    public sealed class Forecourt
    {
        public NeonCityBuildings.BuildingSite site;
        public Rect bounds, mouth;
        public Vector2 start, end, front;
        public bool drive, cafe;
        public string label;
    }

    private static IReadOnlyList<Rect> pavementMouths;

    // Original mouths stay byte-for-byte the same Rect values and order. City
    // planning sees only GetBaseSites through the existing protection inventory;
    // this getter is deliberately not called from that planning pass itself.
    public static IReadOnlyList<Rect> PavementMouths
    {
        get
        {
            var original=NeonWorldExpansionPlan.AlleyMouths;
            if(!Enabled)return original;
            if(pavementMouths!=null)return pavementMouths;
            for(int z=4;z<=5;z++)for(int x=4;x<=5;x++)ForCell(x,z);
            var merged=new List<Rect>(original.Count+64);
            foreach(var mouth in original)merged.Add(mouth);
            for(int z=4;z<=5;z++)for(int x=4;x<=5;x++)
                foreach(var block in ForCell(x,z))foreach(var court in block.courts)
                    if(court.drive)merged.Add(court.mouth);
            pavementMouths=merged.AsReadOnly();
            return pavementMouths;
        }
    }

    private static void PlanForecourts(List<Block> blocks,List<NeonCityBuildings.BuildingSite> original,
        NeonWorldExpansionPlan.Cell accepted,List<Rect> occupied)
    {
        foreach(var site in original)
        {
            // The old pilot and villa neighbourhood already own their authored
            // courts. Fuel outside those protected areas gets its own apron.
            if(NeonCity40Architecture.IsLegacyPilot(site)||NeonCity40Architecture.IsVillaNeighbourhood(site))continue;
            bool onX=Mathf.Abs(site.front.x)>.99f&&Mathf.Abs(site.front.y)<.01f;
            bool onZ=Mathf.Abs(site.front.y)>.99f&&Mathf.Abs(site.front.x)<.01f;
            if(!onX&&!onZ)continue;
            Block owner=null;
            foreach(var block in blocks)if(block.bounds.Contains(site.center)){owner=block;break;}
            if(owner==null)continue;
            bool drive=site.kind==NeonCityBuildings.BuildingKind.FuelStation;
            int seed=unchecked(Mathf.RoundToInt(site.center.x)*17+Mathf.RoundToInt(site.center.y)*31);
            float width=drive?24f:14f+4f*((seed&0x7fffffff)%3);
            float halfBody=(onX?site.width:site.depth)*.5f;
            Vector2 face=site.center+site.front*halfBody;
            Vector2 start=face+site.front*.02f;
            float shortest=50.001f;
            Forecourt selected=null;
            foreach(var road in baseRoads)
            {
                if(onX?road.width>=road.height:road.height>=road.width)continue;
                float axis=onX?road.center.x:road.center.y;
                // AddAxis supplies these six streets with the measured footway
                // band road edge +0.1..2m. The rural perimeter has no such band;
                // the central avenue has a separate, wider authored footway.
                float abs=Mathf.Abs(axis);
                if(Mathf.Abs(abs-250f)>.01f&&Mathf.Abs(abs-500f)>.01f&&Mathf.Abs(abs-750f)>.01f)continue;
                float along=onX?site.center.y:site.center.x;
                float low=onX?road.yMin:road.xMin,high=onX?road.yMax:road.xMax;
                if(along-width*.5f<low+1f||along+width*.5f>high-1f)continue;
                float boundary=onX?(site.front.x>0?road.xMin:road.xMax):(site.front.y>0?road.yMin:road.yMax);
                Vector2 edge=onX?new Vector2(boundary,site.center.y):new Vector2(site.center.x,boundary);
                float distance=Vector2.Dot(edge-face,site.front);
                if(distance<3f||distance>50f||distance>=shortest)continue;
                Vector2 end=edge-site.front*(drive?0f:1.9f);
                if(Vector2.Dot(end-start,site.front)<1f)continue;
                Rect bounds=ForecourtStrip(start,end,width);
                Rect mouth=drive?ForecourtStrip(edge-site.front*4.5f,edge+site.front,6.2f):default;
                if(!ForecourtClear(bounds,site,original,accepted,occupied))continue;
                if(drive&&!ForecourtMouthClear(mouth,road,site,original,accepted,occupied))continue;
                shortest=distance;
                selected=new Forecourt{site=site,bounds=bounds,mouth=mouth,start=start,end=end,front=site.front,
                    drive=drive,label=drive?"NEON FUEL":string.Empty};
            }
            if(selected==null)
            {
                owner.decisions.Add(site.center+": street forecourt omitted; existing road/parcel/access clearance wins.");
                continue;
            }
            var district=NeonCity40Architecture.DowntownDistrictAt(site.center);
            bool leisure=district==NeonCity40Architecture.DowntownDistrict.Shopping||
                         district==NeonCity40Architecture.DowntownDistrict.Entertainment;
            bool cafeKind=site.kind==NeonCityBuildings.BuildingKind.Shop||
                          site.kind==NeonCityBuildings.BuildingKind.Commercial||
                          site.kind==NeonCityBuildings.BuildingKind.Apartments;
            bool alreadyCafe=false;foreach(var court in owner.courts)if(court.cafe){alreadyCafe=true;break;}
            selected.cafe=leisure&&cafeKind&&!alreadyCafe;
            if(selected.cafe)
            {
                int name=(seed&0x7fffffff)%3;
                selected.label=district==NeonCity40Architecture.DowntownDistrict.Shopping
                    ?(name==0?"MARKT CAFE":name==1?"BUCH & CAFE":"STADTBISTRO")
                    :(name==0?"NACHTWERK":name==1?"DISTRICT BAR":"CAFE NEON");
            }
            owner.courts.Add(selected);
            occupied.Add(Grow(selected.bounds,.5f));
            if(selected.drive)occupied.Add(Grow(selected.mouth,.25f));
            owner.decisions.Add(site.center+(selected.drive
                ?": accepted fuel apron to existing asphalt; 6.2m checked footway/kerb opening."
                :": accepted street-facing paved court to measured municipal sidewalk.")+
                (selected.cafe?" One bounded cafe frontage: "+selected.label+".":string.Empty));
        }
    }

    private static Rect ForecourtStrip(Vector2 start,Vector2 end,float width)
    {
        bool onX=Mathf.Abs(end.x-start.x)>Mathf.Abs(end.y-start.y);
        float half=width*.5f;
        return Rect.MinMaxRect(Mathf.Min(start.x,end.x)-(onX?0f:half),Mathf.Min(start.y,end.y)-(onX?half:0f),
            Mathf.Max(start.x,end.x)+(onX?0f:half),Mathf.Max(start.y,end.y)+(onX?half:0f));
    }

    private static bool ForecourtClear(Rect bounds,NeonCityBuildings.BuildingSite own,
        List<NeonCityBuildings.BuildingSite> original,NeonWorldExpansionPlan.Cell accepted,List<Rect> occupied)
    {
        if(!ForecourtParcelsClear(bounds,own,original,occupied))return false;
        // A normal court stays wholly outside every carriageway. A fuel apron
        // merely touches its target edge; only its separate mouth enters1m.
        foreach(var road in baseRoads)if(bounds.Overlaps(road))return false;
        return ForecourtExpansionRoadsClear(bounds,accepted);
    }

    private static bool ForecourtMouthClear(Rect mouth,Rect target,NeonCityBuildings.BuildingSite own,
        List<NeonCityBuildings.BuildingSite> original,NeonWorldExpansionPlan.Cell accepted,List<Rect> occupied)
    {
        if(!ForecourtParcelsClear(mouth,own,original,occupied))return false;
        foreach(var road in baseRoads)if(!SameForecourtRect(road,target)&&mouth.Overlaps(road))return false;
        return ForecourtExpansionRoadsClear(mouth,accepted);
    }

    private static bool ForecourtParcelsClear(Rect area,NeonCityBuildings.BuildingSite own,
        List<NeonCityBuildings.BuildingSite> original,List<Rect> occupied)
    {
        Rect protectedArea=Grow(area,.25f);
        if(protectedArea.Overlaps(Rect.MinMaxRect(-160,-160,160,160))||protectedArea.Overlaps(NeonFontanellesHouse.ReservedPlot))return false;
        foreach(var other in original)
        {
            if(other.center==own.center)continue;
            float margin=other.kind==NeonCityBuildings.BuildingKind.FuelStation?7f:1f;
            if(protectedArea.Overlaps(Grow(Bounds(other),margin)))return false;
        }
        Rect ownReserved=own.kind==NeonCityBuildings.BuildingKind.FuelStation?Grow(Bounds(own),7f):Bounds(own);
        foreach(var other in occupied)
            if(!SameForecourtRect(other,ownReserved)&&protectedArea.Overlaps(other))return false;
        return true;
    }

    private static bool ForecourtExpansionRoadsClear(Rect area,NeonWorldExpansionPlan.Cell accepted)
    {
        foreach(var road in accepted.roads)for(int i=1;i<road.points.Length;i++)
        {
            Vector3 a=road.points[i-1],b=road.points[i];
            Rect ribbon=Grow(Rect.MinMaxRect(Mathf.Min(a.x,b.x),Mathf.Min(a.z,b.z),Mathf.Max(a.x,b.x),Mathf.Max(a.z,b.z)),road.width*.5f+3f);
            if(area.Overlaps(ribbon))return false;
        }
        return true;
    }

    private static bool SameForecourtRect(Rect a,Rect b)=>
        a.xMin==b.xMin&&a.yMin==b.yMin&&a.width==b.width&&a.height==b.height;
}
