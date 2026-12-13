using System.Collections.Generic;
using UnityEngine;

/// <summary>Spatial contract between the pilot roads and the procedural world.</summary>
public static class NeonPhase5AIntegration
{
    public const int ChunkX = 6, ChunkZ = 5;
    private struct Segment { public Vector2 A, B; public float HalfWidth; }
    private static readonly NeonPhase5ARoadNetwork.Network Network = NeonPhase5ARoadNetwork.BuildPilot();
    private static readonly List<Segment> Segments = MakeSegments();
    // The index contains every segment whose existing 130 m-expanded AABB
    // touches the bucket. Insertion follows Segments order, preserving the
    // result and floating-point comparison order of the linear search.
    private const float BucketSize = 100f;
    private const int BucketSide = 10;
    private const float SegmentSearchPadding = 130f;
    private static readonly int[][] SegmentBuckets = BuildSegmentBuckets();
    public static NeonPhase5ARoadNetwork.Network PilotNetwork => Network;

    private static int BucketCoordinate(float value, float origin) =>
        Mathf.Clamp(Mathf.FloorToInt((value - origin) / BucketSize), 0, BucketSide - 1);

    private static int[][] BuildSegmentBuckets()
    {
        var lists = new List<int>[BucketSide * BucketSide];
        for (int i = 0; i < lists.Length; i++) lists[i] = new List<int>();
        for (int i = 0; i < Segments.Count; i++)
        {
            Segment s = Segments[i];
            float minX = Mathf.Min(s.A.x, s.B.x) - SegmentSearchPadding;
            float maxX = Mathf.Max(s.A.x, s.B.x) + SegmentSearchPadding;
            float minZ = Mathf.Min(s.A.y, s.B.y) - SegmentSearchPadding;
            float maxZ = Mathf.Max(s.A.y, s.B.y) + SegmentSearchPadding;
            if (maxX < 1000f || minX > 2000f || maxZ < 0f || minZ > 1000f) continue;
            int x0 = BucketCoordinate(minX, 1000f), x1 = BucketCoordinate(maxX, 1000f);
            int z0 = BucketCoordinate(minZ, 0f), z1 = BucketCoordinate(maxZ, 0f);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                lists[z * BucketSide + x].Add(i);
        }
        var buckets = new int[lists.Length][];
        for (int i = 0; i < lists.Length; i++) buckets[i] = lists[i].ToArray();
        return buckets;
    }

    private static List<Segment> MakeSegments()
    {
        var result = new List<Segment>();
        foreach (var road in Network.Roads)
            for (int i = 1; i < road.Centerline.Count; i++)
            {
                Vector3 a = road.Centerline[i - 1], b = road.Centerline[i];
                result.Add(new Segment { A = new Vector2(a.x, a.z), B = new Vector2(b.x, b.z), HalfWidth = road.Width * .5f });
            }
        return result;
    }

    /// <summary>Signed distance to a conservative road/junction corridor.</summary>
    public static float RoadClearance(float x, float z)
    {
        // Existing boundary roads already flatten and clear their own chunk edges.
        if (x < 1000f || x > 2000f || z < 0f || z > 1000f) return float.PositiveInfinity;
        // Preserve the former linear search's behaviour for non-finite coordinates.
        if (float.IsNaN(x) || float.IsNaN(z)) return RoadClearanceLinear(x, z);
        Vector2 p = new Vector2(x, z);
        float best = float.PositiveInfinity;
        int[] bucket = SegmentBuckets[BucketCoordinate(z, 0f) * BucketSide + BucketCoordinate(x, 1000f)];
        for (int i = 0; i < bucket.Length; i++)
        {
            Segment s = Segments[bucket[i]];
            if (x < Mathf.Min(s.A.x, s.B.x) - 130f || x > Mathf.Max(s.A.x, s.B.x) + 130f ||
                z < Mathf.Min(s.A.y, s.B.y) - 130f || z > Mathf.Max(s.A.y, s.B.y) + 130f) continue;
            Vector2 d = s.B - s.A;
            float t = Mathf.Clamp01(Vector2.Dot(p - s.A, d) / d.sqrMagnitude);
            best = Mathf.Min(best, (p - (s.A + t * d)).magnitude - s.HalfWidth);
        }
        // Junction polygons can occupy the wedge between different arms.
        foreach (var n in Network.Nodes)
            if (n.Kind != NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort)
                best = Mathf.Min(best, Vector2.Distance(p, new Vector2(n.Position.x, n.Position.z)) - 30f);
        return best;
    }

    // Original linear implementation retained as a reference and as a fallback
    // for NaN inputs, for which a spatial bucket is not meaningful.
    private static float RoadClearanceLinear(float x, float z)
    {
        if (x < 1000f || x > 2000f || z < 0f || z > 1000f) return float.PositiveInfinity;
        Vector2 p = new Vector2(x, z);
        float best = float.PositiveInfinity;
        foreach (Segment s in Segments)
        {
            if (x < Mathf.Min(s.A.x, s.B.x) - 130f || x > Mathf.Max(s.A.x, s.B.x) + 130f ||
                z < Mathf.Min(s.A.y, s.B.y) - 130f || z > Mathf.Max(s.A.y, s.B.y) + 130f) continue;
            Vector2 d = s.B - s.A;
            float t = Mathf.Clamp01(Vector2.Dot(p - s.A, d) / d.sqrMagnitude);
            best = Mathf.Min(best, (p - (s.A + t * d)).magnitude - s.HalfWidth);
        }
        foreach (var n in Network.Nodes)
            if (n.Kind != NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort)
                best = Mathf.Min(best, Vector2.Distance(p, new Vector2(n.Position.x, n.Position.z)) - 30f);
        return best;
    }

#if UNITY_EDITOR
    public static float RoadClearanceLinearForValidation(float x, float z) => RoadClearanceLinear(x, z);
    public static int RoadClearanceCandidateCountForValidation(float x, float z) =>
        x < 1000f || x > 2000f || z < 0f || z > 1000f || float.IsNaN(x) || float.IsNaN(z)
            ? 0 : SegmentBuckets[BucketCoordinate(z, 0f) * BucketSide + BucketCoordinate(x, 1000f)].Length;
    public static int RoadClearanceSegmentCountForValidation => Segments.Count;
#endif
    /// <summary>Zero covers road plus a terrain-grid buffer; one restores unmodified ground.</summary>
    public static float GroundBlend(float x, float z)
    {
        float distance = RoadClearance(x, z);
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 85f, distance));
    }

    public static bool NearPort(Vector3 p, float distance)
    {
        foreach (var n in Network.Nodes)
            if (n.Kind == NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort &&
                (new Vector2(p.x - n.Position.x, p.z - n.Position.z)).sqrMagnitude < distance * distance) return true;
        return false;
    }

    public static bool LegacyPaintAtPort(float axis, float start, float end, bool vertical)
    {
        foreach (var n in Network.Nodes)
        {
            if (n.Kind != NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort) continue;
            float across = vertical ? n.Position.x : n.Position.z;
            float along = vertical ? n.Position.z : n.Position.x;
            if (Mathf.Abs(axis - across) < .01f && start < along + 18f && end > along - 18f) return true;
        }
        return false;
    }
}
