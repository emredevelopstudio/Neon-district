using System.Collections.Generic;
using UnityEngine;

// Uses the same directed, height-aware lanes as GPS, even in unloaded chunks.
// Free road destinations are transient and do not add discovery/save keys.
public static class NeonRoadFastTravel
{
    private struct Candidate
    {
        public NeonEuropeanRoadNetwork.Lane Lane;
        public Vector3 Position, Direction;
        public float Distance;
    }

    public static bool TrySelect(Vector2 clicked, NeonGpsRoute.TargetLevel level, float maxDistance,
        out NeonFastTravelPoints.Point point, out string reason)
    {
        point = null;
        reason = "Hier ist keine befahrbare Straße. Bitte näher an die Fahrbahn klicken.";
        if (!float.IsFinite(clicked.x) || !float.IsFinite(clicked.y) || !float.IsFinite(maxDistance) || maxDistance <= 0f) return false;
        if (!NeonWorldBounds.Playable(clicked)) { reason = "Dieser Ort liegt außerhalb der 7 × 7 km Spielwelt."; return false; }
        var candidates = new List<Candidate>();
        float nearest = maxDistance;
        foreach (var lane in NeonEuropeanRoadNetwork.Shared.Lanes)
            AddCandidate(lane, lane.Points);
        // Lanes stop before junctions and lane-change stations. Their authored
        // movements cover the remaining drivable asphalt between lane ends.
        foreach (var movement in NeonEuropeanRoadNetwork.Shared.Movements)
            AddCandidate(movement.From, movement.Points);

        void AddCandidate(NeonEuropeanRoadNetwork.Lane lane, IReadOnlyList<Vector3> points)
        {
            float best = maxDistance;
            Candidate candidate = default;
            for (int i = 1; i < points.Count; i++)
            {
                Vector3 a = points[i - 1], b = points[i];
                Vector2 start = new Vector2(a.x, a.z), delta = new Vector2(b.x - a.x, b.z - a.z);
                if (delta.sqrMagnitude < .0001f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(clicked - start, delta) / delta.sqrMagnitude);
                float distance = Vector2.Distance(clicked, start + delta * t);
                if (distance > best) continue;
                best = distance;
                candidate = new Candidate { Lane = lane, Position = Vector3.Lerp(a, b, t), Direction = (b - a).normalized, Distance = distance };
            }
            if (candidate.Lane == null) return;
            candidates.Add(candidate);
            nearest = Mathf.Min(nearest, best);
        }
        if (candidates.Count == 0) return false;
        // At overpasses offer the existing map level selector. A lane several
        // metres farther sideways must not silently change the selected level.
        float low = float.PositiveInfinity, high = float.NegativeInfinity;
        foreach (var c in candidates)
            if (c.Distance <= nearest + 4f) { low = Mathf.Min(low, c.Position.y); high = Mathf.Max(high, c.Position.y); }
        bool layered = high - low > 4f;
        if (layered && level == NeonGpsRoute.TargetLevel.Automatic)
        { reason = "Hier liegen Straßen übereinander. Unten oder Oben wählen."; return false; }
        float height = level == NeonGpsRoute.TargetLevel.Upper ? high : low;
        Candidate selected = default;
        float score = float.PositiveInfinity;
        foreach (var c in candidates)
        {
            if (layered && (c.Distance > nearest + 4f || Mathf.Abs(c.Position.y - height) > 2f)) continue;
            if (c.Distance >= score) continue;
            selected = c; score = c.Distance;
        }
        if (selected.Lane == null) return false;
        NeonExactWorldFringe.EnsurePhysicalAt(selected.Position);
        string name = selected.Lane.Road.Kind == NeonEuropeanRoadNetwork.RoadKind.Motorway ? "Autobahn" :
            selected.Lane.Road.Kind == NeonEuropeanRoadNetwork.RoadKind.Ramp ? "Auf- / Abfahrt" :
            selected.Lane.Road.Kind == NeonEuropeanRoadNetwork.RoadKind.Circuit ? (selected.Lane.Road.SourceId.StartsWith("suzuka:", System.StringComparison.Ordinal) ? "Suzuka Circuit" : "Neon Ring") :
            selected.Lane.Road.SourceId.StartsWith("suzuka:", System.StringComparison.Ordinal) ? "Suzuka – Zufahrt" : "Straßenziel";
        point = new NeonFastTravelPoints.Point("road:" + selected.Lane.Id, name, selected.Position + Vector3.up * .8f,
            Mathf.Atan2(selected.Direction.x, selected.Direction.z) * Mathf.Rad2Deg, true, true);
        reason = null;
        return true;
    }

    public static bool IsRoadSurface(Collider collider)
    {
        if (collider == null || collider.isTrigger) return false;
        var expansion=collider.GetComponent<NeonExpansionSurface>();
        if(expansion!=null)return expansion.PublicRoad||expansion.AccessibleDriveway;
        if (collider.GetComponent<NeonRoadMeshLifetime>() != null || collider.name == "Original workshop road") return true;
        if ((collider.name == "Destination access asphalt" || collider.name == "Driftkai continuous asphalt" ||
             collider.name == "Dealer forecourt asphalt" || collider.name == "Motor club forecourt asphalt") &&
            collider.GetComponentInParent<NeonDestinationPresentation>() != null) return true;
        if (collider is BoxCollider && (collider.name == "Workshop floor" || collider.name == "Workshop forecourt" || collider.name == "Driveway apron") &&
            collider.GetComponentInParent<NeonTuningWorkshop>() != null) return true;
        if (collider is BoxCollider && collider.name == "Raceway entrance apron" &&
            collider.GetComponentInParent<NeonRidgeEntrance>() != null) return true;
        var mesh = collider as MeshCollider;
        if (mesh == null || mesh.sharedMesh == null) return false;
        var regional = collider.GetComponent<NeonPhase5A2RegionalMeshOwner>();
        if (regional != null && mesh.sharedMesh == regional.surface) return true;
        var mountain = collider.GetComponentInParent<NeonPhase5A3MountainMeshOwner>();
        if (mountain != null && mesh.sharedMesh == mountain.surface) return true;
        if (collider.name == "Phase 5A road surface" && collider.GetComponentInParent<NeonPhase5ARoadMeshOwner>() != null) return true;
        if ((collider.name == "Motorway carriageways and ramps" || collider.name == "Motorway public workshop connection" ||
            collider.name == "Motorway emergency bay" || collider.name.StartsWith("Motorway 2.0 connected ramp ", System.StringComparison.Ordinal)) &&
            collider.GetComponentInParent<NeonPhase5A3HighwayOwner>() != null) return true;
        if (collider.GetComponentInParent<NeonSuzukaCircuit>() != null &&
            (collider.name == "Suzuka continuous road collider" ||
             collider.name == "Suzuka pit lane" || collider.name == "Suzuka access road" || collider.name == NeonSuzukaCircuit.ServiceApronName)) return true;
        return (collider.name == "Continuous Ring road collider" || collider.name == "Ring access road") &&
            collider.GetComponentInParent<NeonRingCircuit>() != null;
    }
}
