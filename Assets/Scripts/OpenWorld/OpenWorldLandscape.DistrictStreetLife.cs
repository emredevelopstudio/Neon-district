using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class OpenWorldLandscape
{
    static List<Rect> districtOriginalRoads;
    static void ExpansionStreetLife(Transform parent, NeonWorldExpansionPlan.Cell cell, NeonWorldExpansionPlan.Road road)
    {
        var root = new GameObject("District streetscape " + road.id);
        root.transform.SetParent(parent, false); root.transform.position = road.points[0];
        var metal = new NeonPilotBatch(root.transform, "District lamps signs and cycle stands", NeonCity50Materials.Get("MetalDark"));
        var wood = new NeonPilotBatch(root.transform, "District timber seating", NeonCity40.Material("Wood"));
        var yellow = new NeonPilotBatch(root.transform, "District bus stop signs", Resources.Load<Material>("NeonDistrictExpansion/StopYellow") ?? NeonCity50Materials.Get("PlasterCream"));
        var white = new NeonPilotBatch(root.transform, "District sign faces and lamp lenses", NeonRoadSurface.WhitePaint);
        var leaves = new NeonPilotBatch(root.transform, "District mixed verge shrubs", NeonCity40.Material("Leaf"));
        var near = new List<Renderer>(); var trees = new List<Matrix4x4>();
        var junctionWarp = CreateExpansionJunctionWarp(road);
        float sidewalk = road.alley ? .9f : road.width >= 10 ? 1.7f : 1.4f;
        bool settled = cell.character == NeonWorldExpansionPlan.Character.Urban ||
            cell.character == NeonWorldExpansionPlan.Character.Residential ||
            cell.character == NeonWorldExpansionPlan.Character.Industrial ||
            cell.character == NeonWorldExpansionPlan.Character.Coastal;
        float length = 0f;
        for (int p = 1; p < road.points.Length; p++) length += Vector3.Distance(road.points[p - 1], road.points[p]);
        float spacing = road.alley ? 42f : settled ? 54f : 82f;
        int segment = 1, stationIndex = 0;
        float segmentStart = 0f;
        // Junction splitting and terrain resampling change the number of path
        // points. Measure in metres so short map streets also receive lamps
        // and a denser curve never creates a dense forest of lamp posts.
        for (float station = 22f; station < length - 18f; station += spacing, stationIndex++)
        {
            Vector3 point = StreetscapePoint(road.points, station, ref segment, ref segmentStart);
            int i = stationIndex;
            var across = ExpansionRight(road.points, segment);
            var tangent = Vector3.Cross(Vector3.up, across).normalized;
            int side = ((i + cell.x + cell.z) & 1) == 0 ? 1 : -1;
            Vector3 foot = point + across * side * (road.width * .5f + sidewalk * .65f);
            foot.y += .10f;
            foot = junctionWarp.Warp(foot,.10f);
            if (!StreetscapeClear(cell, foot, .65f)) continue;
            float height = road.alley ? 4.2f : 6.5f;
            metal.Cylinder(foot, foot + Vector3.up * height, .095f, .065f, 7);
            Vector3 arm = -across * side * .85f;
            metal.Cylinder(foot + Vector3.up * height, foot + Vector3.up * height + arm, .065f, .045f, 6);
            metal.Box(foot + Vector3.up * height + arm, new Vector3(.42f, .12f, .70f));
            white.Box(foot + Vector3.up * (height - .065f) + arm, new Vector3(.30f, .018f, .56f));
            // A shared emissive optic supplies the night silhouette. Actual
            // lamp pools use the existing bounded courtyard-light presenter.
            var lamp = new GameObject("District pooled street lamp"); lamp.transform.SetParent(root.transform, false);
            lamp.transform.position = foot + Vector3.up * (height - 3.2f) + arm;
            if (Application.isPlaying) NeonCityLighting.RegisterCourtyardLamp(lamp.transform);
            if (road.alley) continue;
            Vector3 verge = point + across * side * (road.width * .5f + sidewalk + 3.8f);
            verge.y = BaseGroundSurfaceHeight(verge.x, verge.z);
            if (!StreetscapeClear(cell, verge, 3.3f) || Mathf.Abs(verge.y - foot.y) > 1.1f) continue;
            trees.Add(Matrix4x4.TRS(verge, Quaternion.Euler(0, cell.x * 47 + i * 37, 0), Vector3.one * (.48f + i % 3 * .08f)));
            uint seed = NeonForestLayout.Hash(Mathf.RoundToInt(verge.x), Mathf.RoundToInt(verge.z));
            for (int shrub = 0; shrub < 3; shrub++)
            {
                Vector3 p = verge + tangent * (shrub - 1) * 1.25f + across * side * 1.6f;
                p.y = BaseGroundSurfaceHeight(p.x, p.z);
                if (!StreetscapeClear(cell, p, 1.8f)) continue;
                for (int leaf = 0; leaf < 10; leaf++)
                {
                    seed = NeonForestLayout.Hash((int)seed, leaf + shrub * 37);
                    float angle = NeonForestLayout.Unit(seed) * Mathf.PI * 2, level = NeonForestLayout.Unit(seed >> 7);
                    Vector3 normal = new Vector3(Mathf.Cos(angle), .6f, Mathf.Sin(angle)).normalized;
                    leaves.Leaf(p + normal * .33f + Vector3.up * (.15f + level * .65f), normal, .18f);
                }
                // Small verge tufts share the shrub batch and its 240 m LOD.
                // They never add a renderer, collider or Update component.
                for (int blade = 0; blade < 8; blade++)
                {
                    seed = NeonForestLayout.Hash((int)seed, blade + 901);
                    float angle = NeonForestLayout.Unit(seed) * Mathf.PI * 2f;
                    Vector3 grass = p + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (.5f + NeonForestLayout.Unit(seed >> 5));
                    grass.y = BaseGroundSurfaceHeight(grass.x, grass.z) + .015f;
                    leaves.Blade(grass, new Vector3(Mathf.Sin(angle) * .09f, .22f + NeonForestLayout.Unit(seed >> 11) * .17f, Mathf.Cos(angle) * .09f), .035f);
                }
            }
        }
        if (road.masterPlan && !settled && !road.alley)
            ExpansionDelineators(cell, road, length, sidewalk, white, metal);
        // The stop is outside the driving ribbon, near the middle of a loop.
        // Omit it on steep banks, in alleys, and where old parcels reserve access.
        if (!road.alley && !cell.woodland && settled && length >= 140f &&
            road.planClass != nameof(NeonMasterPlan.RoadClass.Main))
        {
            int mid = road.points.Length / 2;
            Vector3 right = ExpansionRight(road.points, mid), forward = Vector3.Cross(Vector3.up, right);
            Vector3 stop = road.points[mid] + right * (road.width * .5f + sidewalk + 1.8f);
            float ground = BaseGroundSurfaceHeight(stop.x, stop.z);
            if (Mathf.Abs(ground - road.points[mid].y) < .3f && StreetscapeClear(cell, stop, 3))
            {
                stop.y = ground + .04f;
                Vector3 sign = stop - forward * 2.3f;
                metal.Cylinder(sign, sign + Vector3.up * 3.15f, .045f, .035f, 7);
                yellow.Box(sign + Vector3.up * 2.85f, new Vector3(.65f, .72f, .045f));
                // A legible geometric H on both sides of the bus-stop board.
                foreach (float z in new[] { -.029f, .029f })
                {
                    foreach (float x in new[] { -.16f, .16f }) metal.Box(sign + new Vector3(x, 2.85f, z), new Vector3(.065f, .43f, .008f));
                    metal.Box(sign + new Vector3(0, 2.85f, z), new Vector3(.36f, .065f, .008f));
                }
                wood.Box(stop + Vector3.up * .48f, new Vector3(1.8f, .11f, .47f));
                wood.Box(stop + new Vector3(0, .85f, .20f), new Vector3(1.8f, .54f, .09f));
                foreach (float side in new[] { -.67f, .67f }) metal.Box(stop + new Vector3(side, .23f, 0), new Vector3(.09f, .46f, .38f));
                // A real existing scanned prop, with its own distance culling.
                NeonCityStreetAssets.Place("MetalBin", root.transform, stop + forward * 1.7f, Quaternion.identity, .025f);
            }
        }
        void Add(MeshRenderer renderer) { if (renderer != null) near.Add(renderer); }
        Add(metal.Finish()); Add(wood.Finish()); Add(yellow.Finish(false)); Add(leaves.Finish(false));
        var optics = white.Finish(false);
        if (optics != null)
        {
            NeonCityLighting.RegisterEmissive(optics, new Color(.76f, .76f, .70f), new Color(2.1f, 1.95f, 1.64f));
            near.Add(optics);
        }
        if (near.Count > 0)
        {
            var lod = root.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.035f, near.ToArray()) });
            lod.RecalculateBounds();
            // A whole street batch can be 200 m wide. Derive its threshold
            // from that extent, otherwise a tiny threshold keeps bins and
            // leaves visible kilometres away despite their intended LOD.
            float cutoff=Mathf.Clamp(lod.size/(1.1547f*240f),.01f,.85f);
            lod.SetLODs(new[]{new LOD(cutoff,near.ToArray())});
        }
        if (Application.isPlaying) NeonNaturePresentation.RegisterCityTreeInstances(root.transform, trees, true);
    }

    static Vector3 StreetscapePoint(Vector3[] points, float station, ref int segment, ref float segmentStart)
    {
        while (segment < points.Length - 1)
        {
            float span = Vector3.Distance(points[segment - 1], points[segment]);
            if (segmentStart + span >= station) break;
            segmentStart += span;
            segment++;
        }
        float length = Vector3.Distance(points[segment - 1], points[segment]);
        return Vector3.Lerp(points[segment - 1], points[segment], Mathf.Clamp01((station - segmentStart) / Mathf.Max(.001f, length)));
    }

    static void ExpansionDelineators(NeonWorldExpansionPlan.Cell cell, NeonWorldExpansionPlan.Road road,
        float length, float sidewalk, NeonPilotBatch white, NeonPilotBatch dark)
    {
        int segment = 1;
        float segmentStart = 0f;
        for (float station = 30f; station < length - 22f; station += 40f)
        {
            Vector3 point = StreetscapePoint(road.points, station, ref segment, ref segmentStart);
            Vector3 across = ExpansionRight(road.points, segment);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 foot = point + across * side * (road.width * .5f + sidewalk + .8f);
                float ground = BaseGroundSurfaceHeight(foot.x, foot.z);
                // Elevated retaining walls use the continuous guardrail built
                // with the road. Do not leave posts floating on that bank.
                if (Mathf.Abs(point.y - ground) > .65f || !StreetscapeClear(cell, foot, .4f)) continue;
                foot.y = ground;
                white.Box(foot + Vector3.up * .51f, new Vector3(.14f, 1.02f, .14f));
                dark.Box(foot + Vector3.up * .80f, new Vector3(.145f, .23f, .145f));
            }
        }
    }

    static bool StreetscapeClear(NeonWorldExpansionPlan.Cell cell, Vector3 p, float radius)
    {
        foreach(var surface in districtOriginalRoads??(districtOriginalRoads=NeonOpenWorldRoads.GetMapRoadSurfaces()))
            if(NeonWorldExpansionPlan.Distance(surface,p.x,p.z)<radius)return false;
        if(NeonOpenWorldRoads.ConnectorDistance(p.x,p.z)<radius+8||
            NeonPhase5A2RegionalRoads.Distance(p.x,p.z)<radius+8||
            NeonPhase5AIntegration.RoadClearance(p.x,p.z)<radius+2||
            NeonPhase5A3ResidentialRoads.Clearance(p.x,p.z)<radius+2||
            NeonPhase5A3Highway.Clearance(p.x,p.z)<radius+3||
            NeonPhase5A3MountainRoad.Distance(p.x,p.z)<radius+13)return false;
        foreach (var existing in cell.existing)
            if (NeonWorldExpansionPlan.Distance(existing, p.x, p.z) < radius) return false;
        foreach (var plot in cell.plots)
        {
            if (NeonWorldExpansionPlan.Distance(plot.bounds, p.x, p.z) < radius) return false;
            Vector3 end = NeonWorldExpansionPlan.DriveEnd(plot), d = end - plot.entry; d.y = 0;
            Vector3 delta = p - plot.entry; delta.y = 0;
            float t = Mathf.Clamp01(Vector3.Dot(delta, d) / Mathf.Max(.001f, d.sqrMagnitude));
            if ((delta - d * t).sqrMagnitude < (radius + 3) * (radius + 3)) return false;
        }
        // Furniture of any street must stay off the master-plan carriageways.
        if (NeonWorldExpansionPlan.MasterPlanRoadsEnabled && NeonWorldExpansionPlan.PlanRoadClearance(p.x, p.z) < radius + .1f) return false;
        return !NeonDestinations.Reserves(p.x, p.z, radius) && !NeonRingSite.Contains(p, radius + 5) &&
            !NeonSuzukaSite.Contains(p, radius + 5) &&
            !(NeonMotorsportTurningHead.Enabled && NeonMotorsportTurningHead.Contains(p.x, p.z, radius + 3));
    }
}
