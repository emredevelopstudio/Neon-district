using System.Collections.Generic;
using UnityEngine;

/// <summary>World-space deterministic placement shared by rendering, physics and the placement audit.</summary>
public static class NeonForestLayout
{
    static string expansionKey;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetReservationKey()=>expansionKey=null;
    // The world infill plan can evolve independently of the forest cache.
    // Only changed plans need the cold-load filter; ordinary streaming uses
    // the baked data without repeating placement queries while driving.
    public static string ExpansionReservationKey
    {
        get
        {
            if(expansionKey!=null)return expansionKey+NeonVegetationReservations.ExactReservationSuffix;
            ulong hash=14695981039346656037UL;
            void Add(float value){unchecked{hash^=(uint)Mathf.RoundToInt(value*1000f);hash*=1099511628211UL;}}
            Add(4); // Include independently authored protected road geometry.
            Add(NeonMotorsportTurningHead.Enabled?1:0);
            if(NeonMotorsportTurningHead.Enabled)
            {var c=NeonMotorsportTurningHead.Center;var t=NeonMotorsportTurningHead.Tie;Add(c.x);Add(c.z);Add(t.x);Add(t.z);Add(NeonMotorsportTurningHead.Radius);}
            Add(NeonWorldExpansionPlan.Enabled?1:0);
            if(NeonWorldExpansionPlan.Enabled)
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)
            {
                var cell=NeonWorldExpansionPlan.ForCell(x,z);Add(x);Add(z);Add(cell.roads.Count);Add(cell.plots.Count);
                foreach(var road in cell.roads){Add(road.width);Add(road.points.Length);foreach(var p in road.points){Add(p.x);Add(p.y);Add(p.z);}}
                foreach(var plot in cell.plots){Add(plot.bounds.x);Add(plot.bounds.y);Add(plot.bounds.width);Add(plot.bounds.height);Add(plot.entry.x);Add(plot.entry.z);}
            }
            expansionKey=hash.ToString("x16");return expansionKey+NeonVegetationReservations.ExactReservationSuffix;
        }
    }
    public const float Spacing = 10.5f, TrailHalfWidth = 2.6f;
    [System.Serializable] public struct Tree
    {
        public Vector3 position;
        public float height, width, yaw;
        public int species;
        public Matrix4x4 Matrix => Matrix4x4.TRS(position, Quaternion.Euler(0,yaw,0), new Vector3(height*width,height,height*width));
    }
    // Continuous routes enter from existing roads, form loops and return to a road.
    // They are clipped against protected plots when meshed; trees reserve the complete corridor.
    public static readonly Vector2[][] Trails = {
        new[] { new Vector2(-3000,3240),new Vector2(-3125,3240),new Vector2(-3250,3305),new Vector2(-3380,3460),new Vector2(-3570,3510),new Vector2(-3760,3410),new Vector2(-3850,3220),new Vector2(-3740,3060),new Vector2(-3560,3010),new Vector2(-3380,3130),new Vector2(-3250,3305) },
        new[] { new Vector2(-3570,3510),new Vector2(-3510,3690),new Vector2(-3320,3820),new Vector2(-3080,3830),new Vector2(-3000,3830) },
        new[] { new Vector2(3000,3240),new Vector2(3110,3260),new Vector2(3270,3380),new Vector2(3400,3600),new Vector2(3650,3690),new Vector2(3820,3560),new Vector2(3860,3340),new Vector2(3700,3180),new Vector2(3500,3160),new Vector2(3270,3380) },
        new[] { new Vector2(3400,3600),new Vector2(3280,3790),new Vector2(3100,3820),new Vector2(3000,3820) },
        new[] { new Vector2(-4000,4180),new Vector2(-4130,4220),new Vector2(-4310,4370),new Vector2(-4550,4430),new Vector2(-4700,4290),new Vector2(-4570,4100),new Vector2(-4310,4120),new Vector2(-4130,4220) },
        new[] { new Vector2(-4310,4370),new Vector2(-4230,4590),new Vector2(-4050,4710),new Vector2(-4000,4710) },
        new[] { new Vector2(1000,2360),new Vector2(1160,2380),new Vector2(1310,2520),new Vector2(1540,2550),new Vector2(1740,2410),new Vector2(1630,2220),new Vector2(1380,2180),new Vector2(1160,2380) },
        new[] { new Vector2(1540,2550),new Vector2(1690,2710),new Vector2(1890,2770),new Vector2(2000,2770) }
    };
    static readonly Rect[] trailBounds=BuildTrailBounds();
    static Rect[] BuildTrailBounds()
    {
        var result=new Rect[Trails.Length];
        for(int i=0;i<Trails.Length;i++)
        {
            Vector2 lo=Trails[i][0],hi=lo;foreach(var p in Trails[i]){lo=Vector2.Min(lo,p);hi=Vector2.Max(hi,p);}
            result[i]=Rect.MinMaxRect(lo.x-15,lo.y-15,hi.x+15,hi.y+15);
        }
        return result;
    }
    public static uint Hash(int x,int z)
    {
        unchecked { uint h=(uint)x*374761393u+(uint)z*668265263u+0x8ab731u; h=(h^(h>>13))*1274126177u; return h^(h>>16); }
    }
    public static float Unit(uint hash) => (hash&65535u)/65535f;
    public static bool IsForestChunk(int x,int z)
    {
        // Same district partition as the production landscape generator.
        return OpenWorldLandscape.HasForest(x,z);
    }
    public static bool IsVegetatedChunk(int x,int z) => x>=0&&x<10&&z>=0&&z<10&&!OpenWorldLandscape.IsCityChunk(x,z);
    public static bool OriginalPlotOccupies(float x,float z,float margin)
    {
        int cx=Mathf.FloorToInt((x+5000)/1000),cz=Mathf.FloorToInt((z+5000)/1000);
        if(cx<0||cx>=10||cz<0||cz>=10)return true;
        foreach(var rect in NeonWorldExpansionPlan.ForCell(cx,cz).existing)
            if(x>=rect.xMin-margin&&x<=rect.xMax+margin&&z>=rect.yMin-margin&&z<=rect.yMax+margin)return true;
        return false;
    }
    public static bool Protected(float x,float z,float margin=7f)
    {
        if(Mathf.Abs(x)>4975 || Mathf.Abs(z)>4975 || x*x+z*z<300f*300f)return true;
        if(NeonSuzukaSite.Contains(new Vector3(x,0,z),margin+10f))return true;
        float grid=Mathf.Min(Mathf.Abs(x-Mathf.Round(x/1000)*1000),Mathf.Abs(z-Mathf.Round(z/1000)*1000));
        return grid<22f+margin || NeonOpenWorldRoads.ConnectorDistance(x,z)<22f+margin ||
            NeonPhase5A2RegionalRoads.Distance(x,z)<22f+margin || NeonPhase5AIntegration.RoadClearance(x,z)<margin+7f ||
            NeonPhase5A3Highway.Clearance(x,z)<margin+9f || NeonPhase5A3ResidentialRoads.Clearance(x,z)<margin+7f ||
            NeonPhase5A3MountainRoad.Distance(x,z)<22f+margin || NeonRingSite.InDrivingCorridor(x,z,margin+12f) ||
            OpenWorldLandscape.RegionalFrontageOccupies(x,z,margin) || NeonDestinations.Reserves(x,z,margin) ||
            NeonVegetationReservations.Occupies(x,z,margin) || OriginalPlotOccupies(x,z,margin);
    }
    public static float TrailDistance(float x,float z)
    {
        var p=new Vector2(x,z); float best=float.PositiveInfinity;
        for(int routeIndex=0;routeIndex<Trails.Length;routeIndex++)
        {
            if(!trailBounds[routeIndex].Contains(p))continue;
            var route=Trails[routeIndex];
            for(int i=1;i<route.Length;i++)
            {
                Vector2 d=route[i]-route[i-1]; float t=Mathf.Clamp01(Vector2.Dot(p-route[i-1],d)/d.sqrMagnitude);
                best=Mathf.Min(best,Vector2.Distance(p,route[i-1]+t*d));
            }
        }
        return best;
    }
    public static bool TryTree(int cellX,int cellZ,out Tree tree)
    {
        uint seed=Hash(cellX,cellZ), style=Hash(cellX+7919,cellZ-137);
        float x=(cellX+.26f+.48f*Unit(seed))*Spacing,z=(cellZ+.26f+.48f*Unit(seed>>8))*Spacing;
        tree=default;
        int cx=Mathf.FloorToInt((x+5000)/1000),cz=Mathf.FloorToInt((z+5000)/1000);
        if(!IsVegetatedChunk(cx,cz))return false;
        bool forest=IsForestChunk(cx,cz);
        float grove=Mathf.PerlinNoise(x*.0019f+73.4f,z*.0019f+138.7f);
        float density=Mathf.Lerp(.3f,.94f,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.28f,.66f,grove)));
        // Lowland woods form continuous irregular patches across kilometre
        // seams. Meadows, fields and settlements remain open between them.
        if(!forest)
        {
            float lowland=Mathf.PerlinNoise(x*.00125f+219.6f,z*.00125f+67.1f);
            density=Mathf.SmoothStep(0,.66f,Mathf.InverseLerp(.51f,.71f,lowland))*Mathf.Lerp(.6f,1f,grove);
        }
        // Small meadow clearings, dense stands, and irregular forest margins.
        if(Unit(Hash(cellX-37,cellZ+97))>density || Protected(x,z) || TrailDistance(x,z)<TrailHalfWidth+2.1f)return false;
        float y=OpenWorldLandscape.GroundSurfaceHeight(x,z);
        float dx=OpenWorldLandscape.GroundSurfaceHeight(x+2,z)-OpenWorldLandscape.GroundSurfaceHeight(x-2,z);
        float dz=OpenWorldLandscape.GroundSurfaceHeight(x,z+2)-OpenWorldLandscape.GroundSurfaceHeight(x,z-2);
        if(dx*dx+dz*dz>9f || !float.IsFinite(y))return false;
        bool mountain=forest&&x>1500;
        float variety=Unit(Hash(cellX+473,cellZ+37));
        int species=variety<(mountain?.48f:forest?.29f:.14f)?0:variety<(mountain?.87f:forest?.58f:.27f)?1:2;
        tree=new Tree {position=new Vector3(x,y-.035f,z),height=Mathf.Lerp(species==2?9f:11f,species==2?17f:21f,Unit(style)),
            width=Mathf.Lerp(.96f,1.38f,Unit(style>>7)),yaw=Unit(Hash(cellX-191,cellZ+251))*360f,species=species};
        return true;
    }
    public static List<Tree> Trees(float x0,float z0,float size)
    {
        var result=new List<Tree>();
        for(int z=Mathf.FloorToInt(z0/Spacing)-1;z<=Mathf.CeilToInt((z0+size)/Spacing);z++)
        for(int x=Mathf.FloorToInt(x0/Spacing)-1;x<=Mathf.CeilToInt((x0+size)/Spacing);x++)
            if(TryTree(x,z,out var tree)&&tree.position.x>=x0&&tree.position.x<x0+size&&tree.position.z>=z0&&tree.position.z<z0+size)result.Add(tree);
        return result;
    }
}
