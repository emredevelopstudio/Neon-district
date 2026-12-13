using System.Collections.Generic;
using UnityEngine;

public static partial class OpenWorldLandscape
{
    public readonly struct ExpansionProfile
    {
        public readonly string district;public readonly bool woodland,city;
        public ExpansionProfile(string district,bool woodland,bool city){this.district=district;this.woodland=woodland;this.city=city;}
    }
    public static ExpansionProfile ProfileForExpansion(int x,int z)
    {
        var d=FindDistrict(WorldMin+(x+.5f)*ChunkSize,WorldMin+(z+.5f)*ChunkSize);
        return new ExpansionProfile(d.Name,d.Trees,IsCityChunk(x,z));
    }
    // Mirrors the existing seeded placement and its rejection order. This is
    // a protection inventory; expansion never removes these original plots.
    public static List<Rect> ExistingExpansionFootprints(int cx,int cz)
    {
        var result=new List<Rect>();
        if(IsCityChunk(cx,cz))
        {
            foreach(var site in NeonCityBuildings.GetBaseSites(cx,cz))
                result.Add(new Rect(site.center.x-site.width*.5f,site.center.y-site.depth*.5f,site.width,site.depth));
            return result;
        }
        float x0=WorldMin+cx*ChunkSize,z0=WorldMin+cz*ChunkSize;
        var district=FindDistrict(x0+500,z0+500);if(district.Trees)return result;
        var random=new System.Random(74191+cx*1299709+cz*7919);
        for(int i=0;i<district.Density;i++)
        {
            float x=65+(float)random.NextDouble()*870,z=65+(float)random.NextDouble()*870,wx=x0+x,wz=z0+z;
            if(Mathf.Min(x,1000-x)<70||Mathf.Min(z,1000-z)<70||wx*wx+wz*wz<250*250)continue;
            random.NextDouble();float width=Mathf.Lerp(14,40,(float)random.NextDouble()),depth=Mathf.Lerp(14,45,(float)random.NextDouble());random.NextDouble();
            float radius=Mathf.Sqrt(width*width+depth*depth)*.5f;
            if(NeonOpenWorldRoads.ConnectorDistance(wx,wz)<radius+12||NeonPhase5A2RegionalRoads.Distance(wx,wz)<radius+12||
               NeonPhase5AIntegration.RoadClearance(wx,wz)<radius+5||NeonPhase5A3Highway.Clearance(wx,wz)<radius+10||
               NeonPhase5A3ResidentialRoads.Clearance(wx,wz)<radius+5||NeonPhase5A3MountainRoad.Distance(wx,wz)<radius+20||
               RegionalFrontageOccupies(wx,wz,radius)||NeonDestinations.Reserves(wx,wz,radius))continue;
            result.Add(new Rect(wx-width*.5f,wz-depth*.5f,width,depth));
        }
        NeonExactBuildingLayout.ResolveRegionalFootprints(cx,cz,result);
        return result;
    }
}
