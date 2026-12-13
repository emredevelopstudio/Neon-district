using System;
using UnityEngine;

public static partial class NeonWorldExpansionPlan
{
    // A/B uses the same executable, original scene, settings and accepted plan.
    public static bool DistrictExtensionEnabled => Enabled &&
        Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-district-extension-reference") < 0;
    public static int PreviousRoadCount { get; private set; }
    public static int PreviousPlotCount { get; private set; }
    static bool planningDistrictExtension;

    static bool ClearPriorAccess(Cell cell, Rect bounds, Vector3 entry, Vector3 door, Road accessRoad, Vector3 roadTangent, float roadGradient)
    {
        if(accessRoad!=null&&!DriveMouthMeetsRoad(entry,door,accessRoad,roadTangent,roadGradient))return false;
        float radius=Mathf.Sqrt(bounds.width*bounds.width+bounds.height*bounds.height)*.5f;
        var center=bounds.center;
        if(NeonOpenWorldRoads.ConnectorDistance(center.x,center.y)<radius+12||
            NeonPhase5A2RegionalRoads.Distance(center.x,center.y)<radius+12)return false;
        for(int i=0;i<=12;i++)
        {
            var p=Vector3.Lerp(entry,door,i/12f);
            if(NeonOpenWorldRoads.ConnectorDistance(p.x,p.z)<8||NeonPhase5A2RegionalRoads.Distance(p.x,p.z)<8)return false;
            foreach(var road in cell.roads)
                if(!ReferenceEquals(road,accessRoad)&&PathDistance(road,p.x,p.z)<road.width*.5f+3)return false;
        }
        for(int z=Mathf.Max(0,cell.z-1);z<=Mathf.Min(9,cell.z+1);z++)
            for(int x=Mathf.Max(0,cell.x-1);x<=Mathf.Min(9,cell.x+1);x++)
                foreach(var plot in cells[x,z].plots)
                {
                    if(plot.bounds.Overlaps(bounds))return false;
                    Vector3 end=DriveEnd(plot);
                    int steps=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(plot.entry,end)/2));
                    for(int i=0;i<=steps;i++)
                    {
                        var p=Vector3.Lerp(plot.entry,end,i/(float)steps);
                        if(Distance(bounds,p.x,p.z)<3)return false;
                    }
                    for(int i=0;i<=12;i++)
                    {
                        var p=Vector3.Lerp(entry,door,i/12f);
                        if(Distance(plot.bounds,p.x,p.z)<3)return false;
                    }
                }
        for(int corner=0;corner<4;corner++)
            if(NeonForestLayout.TrailDistance((corner&1)==0?bounds.xMin:bounds.xMax,(corner&2)==0?bounds.yMin:bounds.yMax)<8)return false;
        return true;
    }

    static bool DriveMouthMeetsRoad(Vector3 entry,Vector3 door,Road road,Vector3 tangent,float gradient)
    {
        Vector3 direction=door-entry;direction.y=0;float run=direction.magnitude;direction.Normalize();
        var across=new Vector3(direction.z,0,-direction.x);
        // Check the complete five-metre apron, including its two-metre road
        // overlap, against the actual triangulated curved asphalt ribbon.
        for(float distance=-2;distance<=run+.41f;distance+=.4f)
        {
            float t=Mathf.Clamp01(distance/Mathf.Max(.001f,run));
            Vector3 center=Vector3.Lerp(entry,door,t);
            if(distance<0)center+=direction*distance;
            else if(distance>run)center+=direction*(distance-run);
            foreach(float offset in new[]{-2.5f,-1.25f,0,1.25f,2.5f})
            {
                Vector3 p=center+across*offset;
                p.y+=.014f+Vector3.Dot(across*offset,tangent)*gradient*(1-t);
                for(int i=1;i<road.points.Length;i++)
                {
                    Vector3 a=road.points[i-1],b=road.points[i];
                    var da=road.points[i]-road.points[Mathf.Max(0,i-2)];
                    var db=road.points[Mathf.Min(road.points.Length-1,i+1)]-road.points[i-1];
                    var ra=new Vector3(da.z,0,-da.x).normalized*road.width*.5f;
                    var rb=new Vector3(db.z,0,-db.x).normalized*road.width*.5f;
                    if(RibbonHeight(p,a-ra,b-rb,b+rb,out float height)||RibbonHeight(p,a-ra,b+rb,a+ra,out height))
                        if(Mathf.Abs(p.y-height)>.035f)return false;
                }
            }
        }
        return true;
    }
    static bool RibbonHeight(Vector3 p,Vector3 a,Vector3 b,Vector3 c,out float height)
    {
        float den=(b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z);
        height=0;if(Mathf.Abs(den)<.00001f)return false;
        float u=((b.z-c.z)*(p.x-c.x)+(c.x-b.x)*(p.z-c.z))/den;
        float v=((c.z-a.z)*(p.x-c.x)+(a.x-c.x)*(p.z-c.z))/den;
        if(u<-.0001f||v<-.0001f||u+v>1.0001f)return false;
        height=u*a.y+v*b.y+(1-u-v)*c.y;return true;
    }

    static void ExtendDistrict(Cell cell)
    {
        int beforeRoads = cell.roads.Count, beforePlots = cell.plots.Count;
        int seed = cell.x * 193 + cell.z * 479;
        if (cell.character != Character.Urban)
        {
            // Different edges and asymmetric curves avoid copying a street
            // grid into every district. Each route has TWO original-road ports.
            for (int attempt = 0; attempt < 16 && cell.roads.Count < beforeRoads + 2; attempt++)
            {
                int edge = (attempt + seed) % 4;
                bool vertical = edge < 2;
                float axis = -5000 + (vertical ? cell.x : cell.z) * 1000 + ((edge & 1) == 1 ? 1000 : 0);
                if (axis <= -5000 || axis >= 5000) continue;
                float side = (edge & 1) == 0 ? 1 : -1;
                float start = -5000 + (vertical ? cell.z : cell.x) * 1000;
                float station = start + 185 + ((attempt / 4 * 227 + seed * 17) % 630);
                float depth = (cell.woodland ? 78 : cell.character == Character.Industrial ? 115 : 92) + (seed + attempt * 7) % 31;
                float span = 70 + (seed + attempt * 13) % 29;
                float width = cell.character == Character.Industrial ? 10 : cell.woodland ? 7 : 7.5f;
                var points = new Vector3[81];
                for (int i = 0; i < points.Length; i++)
                {
                    float a = i * Mathf.PI / (points.Length - 1);
                    float across = axis + side * depth * Mathf.Sin(a) * (1 + .12f * Mathf.Sin(2 * a + seed % 3));
                    float along = station - span * Mathf.Cos(a);
                    points[i] = vertical ? new Vector3(across, 0, along) : new Vector3(along, 0, across);
                }
                if (!ClearRoad(cell, points, width, false, true) || !ClearOfInfill(cell, points, width) ||
                    !HeightProfile(points, width, axis, vertical)) continue;
                var road = MakeRoad(cell, points, width, false);
                road.districtExtension = true;
                cell.roads.Add(road); roads.Add(road);
            }
            // Compact groups front the accepted roads; no free-floating houses.
            foreach (var road in cell.roads)
                for (int station = 14; station < road.points.Length - 12; station += 11)
                    for (int side = -1; side <= 1; side += 2)
                        AddDistrictPlot(cell, road, station, side, seed + station * 7 + side);
            // Fill the original public-road edges where an interior road is
            // rightly rejected, including the less-developed east/west edges.
            for (int edge = 0; edge < 4; edge++)
            {
                bool vertical = edge < 2;
                float axis = -5000 + (vertical ? cell.x : cell.z) * 1000 + ((edge & 1) == 1 ? 1000 : 0);
                if (axis <= -5000 || axis >= 5000) continue;
                float side = (edge & 1) == 0 ? 1 : -1;
                float start = -5000 + (vertical ? cell.z : cell.x) * 1000;
                for (int index = 0; index < 7; index++)
                {
                    float at = start + 120 + index * 112 + (seed % 19);
                    Vector3 entry = vertical ? new Vector3(axis + side * 8, .025f, at) : new Vector3(at, .025f, axis + side * 8);
                    bool connected = false;
                    foreach (var surface in oldSurfaces)
                        if (surface.Contains(new Vector2(vertical ? axis : at, vertical ? at : axis))) { connected = true; break; }
                    if (!connected) continue;
                    Vector3 center = vertical ? new Vector3(axis + side * 31, 0, at) : new Vector3(at, 0, axis + side * 31);
                    float yaw = vertical ? side > 0 ? 270 : 90 : side > 0 ? 180 : 0;
                    int count = cell.plots.Count;
                    bool industry = cell.character == Character.Industrial;
                    AddPlot(cell, center, yaw, industry ? 20 : 12 + index % 3 * 2, industry ? 14 : 11,
                        industry ? 7.5f : cell.woodland ? 4.4f : 5.8f + index % 2 * 2.8f, entry, seed + index);
                    MarkNewPlots(cell, count);
                }
            }
        }
        else
        {
            foreach (var road in cell.roads)
                foreach (int at in new[] { 9, 18, 33, 42 })
                    for (int side = -1; side <= 1; side += 2)
                        AddDistrictPlot(cell, road, at, side, seed + at + side);
        }
        if (cell.roads.Count > beforeRoads || cell.plots.Count > beforePlots)
            cell.note = "District extension: connected streets, grouped frontages, gardens and shared-LOD street furniture; physical acceptance recorded separately";
    }

    static void MarkNewPlots(Cell cell, int first)
    {
        for (int i = first; i < cell.plots.Count; i++) cell.plots[i].districtExtension = true;
    }

    static void AddDistrictPlot(Cell cell, Road road, int station, int side, int seed)
    {
        if (station < 1 || station >= road.points.Length - 1) return;
        // A five-metre driveway mouth straddles multiple road segments. The
        // preceding segment alone cannot describe a crest or sag transition.
        for(int i=Mathf.Max(1,station-3);i<=Mathf.Min(road.points.Length-1,station+3);i++)
        {
            var d=road.points[i]-road.points[i-1];
            if(Mathf.Abs(d.y)/Mathf.Max(.001f,new Vector2(d.x,d.z).magnitude)>.025f)return;
        }
        var tangent = road.points[station + 1] - road.points[station - 1]; tangent.y = 0; tangent.Normalize();
        var right = new Vector3(tangent.z, 0, -tangent.x);
        bool industry = cell.character == Character.Industrial, urban = cell.character == Character.Urban;
        float width = industry ? 21 + Math.Abs(seed) % 3 * 3 : urban ? 11 : cell.woodland ? 11 : 12 + Math.Abs(seed) % 3 * 2;
        float depth = urban ? 10 : cell.woodland ? 10 : 13;
        Vector3 center = road.points[station] + right * side * (road.width * .5f + depth * .5f + (urban ? 12 : 19));
        var toward = road.points[station] - center; toward.y = 0;
        int count = cell.plots.Count;
        AddPlot(cell, center, Quaternion.LookRotation(toward).eulerAngles.y, width, depth,
            industry ? 7.8f : urban ? 9.2f : cell.woodland ? 4.4f : 6.4f + Math.Abs(seed) % 2 * 2.7f,
            road.points[station], seed, road);
        MarkNewPlots(cell, count);
    }

    static bool ClearOfInfill(Cell cell, Vector3[] points, float width)
    {
        foreach (var p in points)
        {
            if (NeonForestLayout.TrailDistance(p.x, p.z) < width * .5f + 8) return false;
            // Port exceptions apply to the original straight grid only. A
            // regional curve can approach that grid within the first 20 m.
            if(NeonOpenWorldRoads.ConnectorDistance(p.x,p.z)<width*.5f+13||
                NeonPhase5A2RegionalRoads.Distance(p.x,p.z)<width*.5f+13)return false;
            for (int z = Mathf.Max(0, cell.z - 1); z <= Mathf.Min(9, cell.z + 1); z++)
                for (int x = Mathf.Max(0, cell.x - 1); x <= Mathf.Min(9, cell.x + 1); x++)
                    foreach (var road in cells[x, z].roads)
                        if (PathDistance(road, p.x, p.z) < (width + road.width) * .5f + 5) return false;
        }
        return true;
    }
}
