using System.Collections.Generic;
using UnityEngine;

/// <summary>Plant the existing grass verges beyond the secondary street footways.</summary>
public static class NeonCityStreetGreen
{
    static readonly int[] Axes={-750,-500,-250,250,500,750};
    static readonly Dictionary<Vector2Int,List<NeonCityBuildings.BuildingSite>> sites=new Dictionary<Vector2Int,List<NeonCityBuildings.BuildingSite>>();
    static List<Rect> roads;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){sites.Clear();roads=null;}

    public static List<Matrix4x4> Plan(float minX,float minZ)
    {
        var result=new List<Matrix4x4>();
        if(!NeonCityGreenPlan.Enabled)return result;
        foreach(int axis in Axes)
        {
            if(axis>minX&&axis<minX+1000)Row(true,axis,minZ);
            if(axis>minZ&&axis<minZ+1000)Row(false,axis,minX);
        }
        return result;

        void Row(bool vertical,int axis,float start)
        {
            float offset=(Mathf.Abs(axis)==500?10:5)+6.8f;
            for(int block=0;block<4;block++)for(int slot=0;slot<4;slot++)for(int side=-1;side<=1;side+=2)
            {
                float along=start+block*250+31+slot*62;
                uint hash=NeonForestLayout.Hash(axis*7+side*37,Mathf.RoundToInt(along));
                along+=(NeonForestLayout.Unit(hash)-.5f)*5;
                Vector3 p=vertical?new Vector3(axis+side*offset,0,along):new Vector3(along,0,axis+side*offset);
                if(!Clear(p.x,p.z))continue;
                p.y=OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z);
                float scale=Mathf.Lerp(.72f,.98f,NeonForestLayout.Unit(NeonForestLayout.Hash((int)hash,617)));
                result.Add(Matrix4x4.TRS(p,Quaternion.Euler(0,NeonForestLayout.Unit(hash>>3)*360,0),new Vector3(scale,scale*Mathf.Lerp(.94f,1.06f,NeonForestLayout.Unit(hash>>9)),scale)));
            }
        }
    }

    public static bool Clear(float x,float z)
    {
        if(Mathf.Abs(x)>=990||Mathf.Abs(z)>=990||Mathf.Abs(x)<168&&Mathf.Abs(z)<168)return false;
        if(NeonVegetationReservations.ExactOccupied(x,z,3.4f))return false;
        if(NeonCityGreenPlan.IsPaving(x,z,3.2f)||NeonDowntownPlan.ExcludesGenericGrass(x,z)||NeonWorldExpansionPlan.Occupies(x,z,3.4f))return false;
        if(NeonDestinations.Reserves(x,z,4)||NeonWorldExpansionPlan.Distance(NeonFontanellesHouse.ReservedPlot,x,z)<7)return false;
        foreach(var property in NeonPlayerPropertyCatalog.All)
            if(property.DrivewayMouth.HasValue&&NeonWorldExpansionPlan.Distance(property.DrivewayMouth.Value,x,z)<7)return false;
        foreach(var road in roads??(roads=NeonOpenWorldRoads.GetMapRoadSurfaces()))
            if(NeonWorldExpansionPlan.Distance(road,x,z)<5.4f)return false;
        if(NeonOpenWorldRoads.ConnectorDistance(x,z)<18||NeonPhase5A2RegionalRoads.Distance(x,z)<18||
            NeonPhase5A3Highway.Clearance(x,z)<13||NeonPhase5A3MountainRoad.Distance(x,z)<22)return false;
        var cell=NeonWorldStreamer.Cell(new Vector3(x,0,z));
        if(!sites.TryGetValue(cell,out var buildings))sites.Add(cell,buildings=NeonCityBuildings.GetSites(cell.x,cell.y));
        foreach(var site in buildings)
        {
            Vector2 delta=new Vector2(x,z)-site.center;
            if(Mathf.Abs(delta.x)<site.width*.5f+4&&Mathf.Abs(delta.y)<site.depth*.5f+4)return false;
            bool frontOnX=Mathf.Abs(site.front.x)>.5f;
            float depth=(frontOnX?site.width:site.depth)*.5f;
            float front=Vector2.Dot(delta,site.front),side=Mathf.Abs(delta.x*site.front.y-delta.y*site.front.x);
            float access=site.kind==NeonCityBuildings.BuildingKind.FuelStation?17:
                site.kind==NeonCityBuildings.BuildingKind.ParkingGarage||site.kind==NeonCityBuildings.BuildingKind.Workshop?9:5;
            if(front>depth-1&&front<depth+40&&side<access)return false;
        }
        return true;
    }
}
