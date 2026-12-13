using System.Collections.Generic;
using UnityEngine;

// The public mouth, private road, terrain reservation and map destination all
// derive from the same site. Positive local Z leads away from the public road.
internal static partial class NeonDestinations
{
    internal enum Purpose { Drift, Meeting, Dealer }

    internal sealed class Site
    {
        internal readonly string Id, Name, Sign, Seller;
        internal readonly Purpose Use;
        internal readonly Vector3 Origin;
        internal readonly Rect Yard;
        internal readonly float EntryEnd;
        private readonly string[] originalModels;
        internal string[] Models => Use == Purpose.Dealer && !DealerBaseline ? DealerStock(Id) : originalModels;

        internal Site(string id, string name, string sign, Purpose use, float x, float z,
            Rect yard, float entryEnd, string seller = null, params string[] models)
        {
            Id = id; Name = name; Sign = sign; Use = use; Origin = new Vector3(x, 0f, z);
            Yard = yard; EntryEnd = entryEnd; Seller = seller; originalModels = models;
        }

        internal float EntryHalfWidth => Use == Purpose.Drift ? 8f : 6f;
        internal string RoadId => "access:destination:" + Id;
        internal Vector3 RoadStart => At(0f, 0f, RoadY);
        internal Vector3 RoadEnd => At(0f, EntryEnd, RoadY);
        internal Vector2 GpsTarget => new Vector2(Origin.x + 2.5f, Origin.z + EntryEnd - 2f);
        internal Vector3 At(float x, float z, float y = 0f) => Origin + new Vector3(x, y, z);
        // Only the conflicted showroom moves inside its existing reserved lot.
        // The public map anchor, identity, private entry and yard stay fixed.
        internal Vector3 GalleryOffset => NeonMapRebuildMode.Enabled&&Id=="osttor"?new Vector3(30,0,0):Vector3.zero;
        internal Vector3 ContentAt(float x,float z,float y=0f)=>At(x,z,y)+GalleryOffset;
        internal Vector2Int Cell => NeonWorldStreamer.Cell(At(0f, 50f));
        internal string Marker => Use == Purpose.Drift ? "D" : Use == Purpose.Meeting ? "M" : "A";
        internal Color Accent => Id switch
        {
            "driftkai" => new Color(.98f, .59f, .23f),
            "motortreff" => new Color(.83f, .52f, .97f),
            "westbogen" => new Color(.95f, .78f, .49f),
            "osttor" => new Color(.48f, .73f, .96f),
            _ => new Color(.42f, .92f, .87f)
        };
        internal bool Contains(float x, float z, float margin = 0f) =>
            x >= Origin.x + Yard.xMin - margin && x <= Origin.x + Yard.xMax + margin &&
            z >= Origin.z + Yard.yMin - margin && z <= Origin.z + Yard.yMax + margin;
    }

    internal const float RoadY = NeonOpenWorldRoads.RoadHeight;
    internal static readonly Site Drift = new Site("driftkai", "Driftkai Südhafen", "SÜDHAFEN  /  DRIFTKAI", Purpose.Drift,
        -1700, -4000, Rect.MinMaxRect(-111, 18, 292, 324), 53);
    internal static readonly Site Meeting = new Site("motortreff", "Motortreff Gleis 7", "GLEIS 7  /  MOTOR CLUB", Purpose.Meeting,
        1680, -2000, Rect.MinMaxRect(-79, 16, 79, 139), 47, null,
        "bmw_m5_f90", "nissan_skyline_rb26", "porsche_911_gt2_rs", "audi_r8_v10_gt", "c63_coupe", "bmw");
    internal static readonly Site EastGate = new Site("osttor", "Osttor Performance", "OSTTOR  /  PERFORMANCE", Purpose.Dealer,
        2740, -3000, Rect.MinMaxRect(-53, 15, 53, 102), 41, "David", "audi_r8_v10_gt", "bmw_m4_f82");
    internal static readonly IReadOnlyList<Site> All = System.Array.AsReadOnly(new[]
    {
        Drift, Meeting,
        new Site("westbogen", "Westbogen Automobile", "WESTBOGEN  /  AUTOMOBILE", Purpose.Dealer,
            // Moved from x -3280 / z 1000 (outside the 7 x 7 km world) to the z = 0 road.
            -1680, 0, Rect.MinMaxRect(-53, 15, 53, 102), 41, "Martin", "bmw", "bmw_m4_g82"),
        new Site("stadtblick", "Stadtblick Sportwagen", "STADTBLICK  /  SPORTWAGEN", Purpose.Dealer,
            840, 1000, Rect.MinMaxRect(-53, 15, 53, 102), 41, "Leon", "porsche_911_gt2_rs", "ferrari_laferrari", "lamborghini_svj"),
        EastGate
    });

    internal static bool Reserves(float x, float z, float margin)
    {
        foreach (Site site in All)
            if (site.Contains(x, z, margin + 8f) || IsMouth(site, x, z, margin)) return true;
        return false;
    }

    internal static bool DrivewayMouth(float x, float z)
    {
        foreach (Site site in All)
            if (IsMouth(site, x, z, .9f)) return true;
        return false;
    }

    private static bool IsMouth(Site site, float x, float z, float margin) =>
        Mathf.Abs(x - site.Origin.x) <= site.EntryHalfWidth + 3f + margin &&
        z >= site.Origin.z + 4f - margin && z <= site.Origin.z + site.Yard.yMin + margin ||
        NeonExactRoadWorld.Enabled && site == Drift && Mathf.Abs(x + 1600f) <= 6.5f + margin &&
        Mathf.Abs(z - (site.Origin.z + 322f)) <= 8f + margin;

    internal static bool CanWalkAt(Vector3 position)
    {
        if (position.y >= -.8f && position.y <= 3f)
        {
            Vector3 ridge = position - NeonRidgeEntrance.Center;
            if (ridge.x >= -6.8f && ridge.x <= 3.2f && Mathf.Abs(ridge.z) <= 16.8f) return true;
            Vector3 home = NeonFontanellesHouse.Local(position);
            if (home.x >= -24 && home.x <= -15 && home.z >= -38 && home.z <= -9) return true;
        }
        if (NeonPropertyBroker.OnForecourt(position) || NeonSceneMeeting.OnRelayYard(position)) return true;
        if (position.y < RoadY - 1 || position.y > 7) return false;
        foreach (Site site in All)
            if (site.Use != Purpose.Drift && site.Contains(position.x, position.z) &&
                position.z >= site.Origin.z + 21f) return true;
        return false;
    }

    internal static bool HasGrading(int x, int z)
    {
        foreach (Site site in All)
            if (site.Cell.x == x && site.Cell.y == z) return true;
        return false;
    }

    internal static float Grade(float x, float z, float original)
    {
        foreach (Site site in All)
        {
            float u = x - site.Origin.x, v = z - site.Origin.z;
            float rearBlend = site.Use == Purpose.Meeting ? 108f : site.Use == Purpose.Drift ? 75f : 56f;
            float sideBlend = site.Use == Purpose.Dealer ? 42f : 60f;
            if (v <= 0f || !site.Contains(x, z, rearBlend)) continue;
            Rect yard = site.Yard;
            float dx = Mathf.Max(yard.xMin - u, u - yard.xMax, 0f);
            float dz = Mathf.Max(yard.yMin - v, v - yard.yMax, 0f);
            float edge = Mathf.Max(dx / sideBlend, dz / (v < yard.yMin ? 18f : rearBlend));
            if (edge >= 1f) continue;
            float weight = (1f - Mathf.SmoothStep(0f, 1f, edge)) *
                Mathf.SmoothStep(0f, 1f, v / 13f);
            float grade = -.14f;
            if (site == Drift)
            {
                // Quay geometry covers the sloped submerged transition. The
                // depth is sampled by the same collision mesh as the banks.
                float basinEdge = Mathf.Min(u - 120f, 300f - u, v - 40f, 320f - v);
                grade = Mathf.Lerp(grade, -5.5f, Mathf.SmoothStep(0f, 1f, basinEdge / 19f));
            }
            return Mathf.Lerp(original, grade, weight);
        }
        return original;
    }

    internal static void GradeCachedTerrain(Mesh mesh, int x, int z)
    {
        Vector3[] vertices = mesh.vertices;
        float originX = -5000f + x * 1000f, originZ = -5000f + z * 1000f;
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 p = vertices[i];
            p.y = Grade(originX + p.x, originZ + p.z, p.y);
            vertices[i] = p;
        }
        mesh.vertices = vertices;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
    }

    internal static List<Vector3> DriftLine()
    {
        const float radius = 43f, x = 18f, south = 97f, north = 206f;
        var points = new List<Vector3>();
        for (int i = 0; i <= 40; i++)
        {
            float angle = i * Mathf.PI / 40;
            points.Add(Drift.At(x + radius * Mathf.Cos(angle), north + radius * Mathf.Sin(angle), RoadY));
        }
        for (int i = 0; i <= 40; i++)
        {
            float angle = Mathf.PI + i * Mathf.PI / 40;
            points.Add(Drift.At(x + radius * Mathf.Cos(angle), south + radius * Mathf.Sin(angle), RoadY));
        }
        points.Add(points[0]);
        return points;
    }

    internal static Vector2 DisplaySlot(Site site, int index) =>
        site.Use == Purpose.Dealer ? DealerBaseline ? new Vector2((index - 1) * 10.7f, 72f + (index % 2) * 4f) :
        index == 7 ? new Vector2(0, 76.5f) : index == 6 ? new Vector2(0, 79.5f) :
        new Vector2(index < 3 ? -9.5f : 9.5f, 61 + index % 3 * 8) :
        new Vector2(index % 2 == 0 ? -8.6f : 8.6f, 67f + (index / 2) * 12f);

    internal static List<Matrix4x4> EdgePlanting(Site site)
    {
        var trees = new List<Matrix4x4>();
        if (site.Use == Purpose.Meeting)
        {
            // Break up the embankment behind the industrial hall.
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < 13; i++)
                {
                    float x = -72f + i * 12f + Mathf.Sin(i * 2.3f + row) * 4f;
                    float z = 158f + row * 28f + Mathf.Cos(i * 1.5f + row) * 7f;
                    Add(x, z, .82f + Mathf.Sin(i * 1.8f + row) * .20f);
                }
            Add(-85f, 45f, .83f); Add(85f, 45f, .82f);
        }
        else if (site.Use == Purpose.Drift)
        {
            for (int i = 0; i < 11; i++)
                Add(-114f + i * 35f, 353f + Mathf.Cos(i * 1.3f) * 8f, .74f + Mathf.Sin(i * 1.9f) * .13f);
        }
        else
        {
            Add(-60f, 45f, .74f); Add(60f, 45f, .74f);
            for (int i = 0; i < 6; i++) Add(-49f + i * 20f, 115f + (i % 2) * 7f, .74f);
        }
        return trees;

        void Add(float x, float z, float scale)
        {
            Vector3 p = site.At(x, z);
            p.y = OpenWorldLandscape.GroundSurfaceHeight(p.x, p.z);
            trees.Add(Matrix4x4.TRS(p, Quaternion.Euler(0f, x * 17f + z * 11f, 0f), Vector3.one * scale));
        }
    }
}
