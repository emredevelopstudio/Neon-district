using System.Collections.Generic;
using UnityEngine;
using Track = NeonSuzukaCircuit;

/// <summary>Track-owned original broadleaf groves, with the shared world tree bank and LODs.</summary>
public sealed class NeonSuzukaMeadowTrees : MonoBehaviour
{
    const int MaximumTrees = 640;
    const float RoadClearance = 33f, LinkClearance = 25f, TreeSpacing = 14f;
    readonly List<Matrix4x4> placements = new List<Matrix4x4>(MaximumTrees);
    readonly List<Vector3> positions = new List<Vector3>(MaximumTrees);
    readonly Collider[] obstacles = new Collider[32];
    Transform owner;
    bool generated;
    public bool Ready { get; private set; }
    public int Count => placements.Count;
    public int RejectedRoad { get; private set; }
    public int RejectedInfrastructure { get; private set; }
    public int RejectedGround { get; private set; }
    public float MinimumRoadDistance { get; private set; } = float.PositiveInfinity;

    public void Build(NeonSuzukaCircuit circuit)
    {
        if (generated || circuit == null || !circuit.Built) return;
        owner = circuit.transform;
        var random = new System.Random(246807);
        // Jittered groves on both sides of every sector. Never create primitive
        // stand-ins, source copies, tree colliders, or additional terrain meshes.
        for (float station = 18f; station < Track.Length && Count < MaximumTrees; station += 34f)
        for (int side = -1; side <= 1 && Count < MaximumTrees; side += 2)
        for (int row = 0; row < 2 && Count < MaximumTrees; row++)
        {
            float along = station + Next(random, -12f, 12f);
            float lateral = side * (61f + row * 45f + Next(random, -13f, 17f));
            Vector3 p = Track.Surface(along, lateral);
            // Low-frequency omissions make small groves and meadow openings.
            if (row == 1 && Mathf.PerlinNoise(p.x * .009f + 13f, p.z * .009f + 51f) < .35f) continue;
            if (!NeonSuzukaSite.Bounds.Contains(new Vector2(p.x, p.z))) continue;
            float roadDistance = DistanceToLine(p, Track.Centerline);
            if (roadDistance < RoadClearance || DistanceToLine(p, Track.PitLine) < LinkClearance ||
                DistanceToLine(p, Track.AccessLine) < LinkClearance)
            { RejectedRoad++; continue; }
            if (!ClearInfrastructure(p)) { RejectedInfrastructure++; continue; }
            bool close = false;
            foreach (var other in positions)
                if (SquaredXZ(p, other) < TreeSpacing * TreeSpacing) { close = true; break; }
            if (close) continue;
            // Confirm the actual built surface, including slopes and bridges.
            if (!Physics.Raycast(new Vector3(p.x, 512f, p.z), Vector3.down, out var hit, 768f, ~0, QueryTriggerInteraction.Ignore) ||
                !IsMeadow(hit.collider) || hit.normal.y < .78f)
            { RejectedGround++; continue; }
            p = hit.point;
            // Physics rejects the real combined architecture, rather than its
            // circuit-wide renderer bounds. Crown clearance includes roofs.
            int overlaps = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * 2f, p + Vector3.up * 12f,
                7f, obstacles, ~0, QueryTriggerInteraction.Ignore);
            bool obstructed = overlaps == obstacles.Length;
            for (int i = 0; i < overlaps && !obstructed; i++)
                if (!IsMeadow(obstacles[i])) obstructed = true;
            if (obstructed) { RejectedInfrastructure++; continue; }
            float height = Next(random, 8.5f, 12.5f), variety = (float)random.NextDouble();
            Vector3 scale = new Vector3(Mathf.Lerp(1.20f, 1.48f, variety), 1f, Mathf.Lerp(.99f, .80f, variety)) * (height / 7f);
            placements.Add(Matrix4x4.TRS(p, Quaternion.Euler(0f, Next(random, 0f, 360f), 0f), scale));
            positions.Add(p);
            MinimumRoadDistance = Mathf.Min(MinimumRoadDistance, roadDistance);
        }
        generated = true;
        TryRegister();
        Debug.Log($"SUZUKA MEADOW TREES placements={Count} maximum={MaximumTrees} minimumRoadCenter={MinimumRoadDistance:F2}m required={RoadClearance:F1}m rejectedRoad={RejectedRoad} rejectedInfrastructure={RejectedInfrastructure} rejectedGround={RejectedGround} originalBank=true colliders=0");
    }
    void Update() { if (generated && !Ready) TryRegister(); }
    void TryRegister()
    {
        if (Count > 0 && NeonNaturePresentation.CanRegisterTreeInstances)
            Ready = NeonNaturePresentation.RegisterTreeInstances(owner, placements);
    }
    bool IsMeadow(Collider collider)
    {
        if (collider == null || owner == null || !collider.transform.IsChildOf(owner)) return false;
        var renderer = collider.GetComponent<Renderer>();
        return renderer != null && renderer.sharedMaterial == NeonLandscapeSurface.Ground;
    }
    static bool ClearInfrastructure(Vector3 p)
    {
        // Reserve the actual non-colliding wheel and grandstand overhangs too.
        if (SquaredXZ(p, Track.Surface(200f, 143f)) < 60f * 60f ||
            SquaredXZ(p, Track.Surface(110f, 170f)) < 60f * 60f) return false;
        if (InFootprint(p, 190f, 54f, 124f, 23f) || InFootprint(p, 610f, 57f, 57f, 22f) ||
            InFootprint(p, Track.CornerDistances[10], 53f, 52f, 22f)) return false;
        for (float s = -65f; s <= 355f; s += 18f)
            if (SquaredXZ(p, Track.Surface(s, -49f)) < 31f * 31f) return false;
        return true;
    }
    static bool InFootprint(Vector3 p, float station, float lateral, float halfLength, float halfWidth)
    {
        Vector3 delta = p - Track.Surface(station, lateral); delta.y = 0f;
        Vector3 forward = Vector3.ProjectOnPlane(Track.Forward(station), Vector3.up).normalized;
        return Mathf.Abs(Vector3.Dot(delta, forward)) < halfLength && Mathf.Abs(Vector3.Dot(delta, Track.Side(station))) < halfWidth;
    }
    static float Next(System.Random random, float minimum, float maximum) => Mathf.Lerp(minimum, maximum, (float)random.NextDouble());
    static float SquaredXZ(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return x * x + z * z; }
    static float DistanceToLine(Vector3 p, IReadOnlyList<Vector3> line)
    {
        float best = float.PositiveInfinity;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            Vector3 a = line[i], delta = line[i + 1] - a; delta.y = 0f;
            Vector3 to = p - a; to.y = 0f;
            float t = Mathf.Clamp01(Vector3.Dot(to, delta) / Mathf.Max(.00001f, delta.sqrMagnitude));
            best = Mathf.Min(best, (to - delta * t).sqrMagnitude);
        }
        return Mathf.Sqrt(best);
    }
}
