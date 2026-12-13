using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Opt-in, read-only correspondence between the city inventory and the legacy
/// ground axes contained in a Phase 5A.3 snapshot. This is not a traffic graph,
/// routing service, lane-transition model, registration hook, or driveability
/// certification. No source graph or scene object is modified.
/// </summary>
public static class NeonCityWorldRoadOverlay
{
    // Distances are in world metres, fractions are dimensionless.
    public const float PositionTolerance = .001f;
    private const float FractionTolerance = .00001f;

    public sealed class LegacyOverlap
    {
        public readonly string CityRoadId, LegacyRoadId;
        public readonly float CityFrom, CityTo, LegacyFrom, LegacyTo, LengthMetres;
        internal LegacyOverlap(string city, string legacy, float cityFrom, float cityTo,
            float legacyFrom, float legacyTo, float length)
        {
            CityRoadId = city; LegacyRoadId = legacy; CityFrom = cityFrom; CityTo = cityTo;
            LegacyFrom = legacyFrom; LegacyTo = legacyTo; LengthMetres = length;
        }
    }

    public sealed class AttachmentCandidate
    {
        public readonly string CityNodeId, LegacyRoadId;
        public readonly float LegacyFraction;
        public readonly Vector3 Position;
        public bool IsValidatedTrafficRule => false;
        internal AttachmentCandidate(string node, string road, float fraction, Vector3 position)
        { CityNodeId = node; LegacyRoadId = road; LegacyFraction = fraction; Position = position; }
    }

    public sealed class Issue
    {
        public readonly string CityRoadId, Description;
        internal Issue(string road, string description) { CityRoadId = road; Description = description; }
    }

    public sealed class Snapshot
    {
        public readonly IReadOnlyList<NeonCityRoadInventory.Road> LocalRoads;
        public readonly IReadOnlyList<NeonCityRoadInventory.Lane> LocalLanes;
        public readonly IReadOnlyList<LegacyOverlap> LegacyOverlaps;
        public readonly IReadOnlyList<AttachmentCandidate> Attachments;
        public readonly IReadOnlyList<NeonCityRoadInventory.Gap> KnownCityGaps;
        public readonly IReadOnlyList<Issue> Issues;
        public bool HasValidatedTrafficRules => false;
        public string Coverage => "Partial city-to-legacy ground-axis correspondence only; no routing, lane transitions, workshop gap closure, traffic or vehicle validation.";
        internal Snapshot(List<NeonCityRoadInventory.Road> roads, List<NeonCityRoadInventory.Lane> lanes,
            List<LegacyOverlap> overlaps, List<AttachmentCandidate> attachments,
            List<NeonCityRoadInventory.Gap> gaps, List<Issue> issues)
        {
            LocalRoads = roads.AsReadOnly(); LocalLanes = lanes.AsReadOnly();
            LegacyOverlaps = overlaps.AsReadOnly(); Attachments = attachments.AsReadOnly();
            KnownCityGaps = gaps.AsReadOnly(); Issues = issues.AsReadOnly();
        }
    }

    /// <summary>
    /// Builds a separate snapshot from already-created read-only source data.
    /// Legacy axis overlap is represented by references and fractions, not a
    /// second set of world edges. Attachments are candidates, not connections.
    /// </summary>
    public static Snapshot Build(NeonCityRoadInventory.Inventory city, NeonPhase5A3RoadGraph.Graph world)
    {
        if (city == null) throw new ArgumentNullException(nameof(city));
        if (world == null) throw new ArgumentNullException(nameof(world));
        var localRoads = new List<NeonCityRoadInventory.Road>();
        var localLanes = new List<NeonCityRoadInventory.Lane>();
        var localIds = new HashSet<string>(StringComparer.Ordinal);
        var overlaps = new List<LegacyOverlap>();
        var attachments = new List<AttachmentCandidate>();
        var gaps = new List<NeonCityRoadInventory.Gap>();
        var issues = new List<Issue>();
        var legacyAxes = new List<NeonPhase5A2WorldRoadGraph.Road>();
        foreach (var road in world.Legacy.Roads)
            if (road.Origin == NeonPhase5A2WorldRoadGraph.Source.LegacyAxis) legacyAxes.Add(road);
        legacyAxes.Sort((a,b) => string.CompareOrdinal(a.Id,b.Id));

        foreach (var cityRoad in city.Roads)
        {
            if (!IsLegacyAxis(cityRoad))
            {
                localRoads.Add(cityRoad); localIds.Add(cityRoad.Id);
                continue;
            }
            var matches = new List<LegacyOverlap>();
            foreach (var legacy in legacyAxes)
            {
                LegacyOverlap overlap = Intersect(cityRoad, legacy);
                if (overlap != null) matches.Add(overlap);
            }
            matches.Sort(CompareOverlaps);
            float end = 0f;
            foreach (var match in matches)
            {
                if (match.CityFrom > end + FractionTolerance)
                    issues.Add(new Issue(cityRoad.Id, "Uncovered interval on a legacy city axis."));
                if (match.CityFrom < end - FractionTolerance)
                    issues.Add(new Issue(cityRoad.Id, "Ambiguous overlapping legacy axis intervals."));
                end = Mathf.Max(end, match.CityTo);
                overlaps.Add(match);
            }
            if (end < 1f - FractionTolerance)
                issues.Add(new Issue(cityRoad.Id, "Legacy city axis is not fully represented."));
        }
        foreach (var lane in city.Lanes) if (localIds.Contains(lane.RoadId)) localLanes.Add(lane);
        foreach (var node in city.Nodes)
        foreach (var legacy in legacyAxes)
        {
            if (legacy.Centerline.Count != 2) continue;
            Vector3 start = legacy.Centerline[0], d = legacy.Centerline[1] - start;
            if (d.sqrMagnitude < PositionTolerance * PositionTolerance) continue;
            float t = Vector3.Dot(node.Position - start, d) / d.sqrMagnitude;
            if (t < -FractionTolerance || t > 1f + FractionTolerance) continue;
            t = Mathf.Clamp01(t);
            if (Vector3.Distance(node.Position, start + d * t) <= PositionTolerance)
                attachments.Add(new AttachmentCandidate(node.Id, legacy.Id, t, node.Position));
        }
        foreach (var gap in city.Gaps) gaps.Add(gap);
        localRoads.Sort((a,b) => string.CompareOrdinal(a.Id,b.Id));
        localLanes.Sort((a,b) => string.CompareOrdinal(a.Id,b.Id));
        overlaps.Sort((a,b) => { int c = string.CompareOrdinal(a.CityRoadId,b.CityRoadId); return c != 0 ? c : CompareOverlaps(a,b); });
        attachments.Sort((a,b) => { int c = string.CompareOrdinal(a.CityNodeId,b.CityNodeId); return c != 0 ? c : string.CompareOrdinal(a.LegacyRoadId,b.LegacyRoadId); });
        gaps.Sort((a,b) => string.CompareOrdinal(a.Id,b.Id));
        issues.Sort((a,b) => { int c = string.CompareOrdinal(a.CityRoadId,b.CityRoadId); return c != 0 ? c : string.CompareOrdinal(a.Description,b.Description); });
        return new Snapshot(localRoads,localLanes,overlaps,attachments,gaps,issues);
    }

    private static int CompareOverlaps(LegacyOverlap a, LegacyOverlap b)
    {
        int c = a.CityFrom.CompareTo(b.CityFrom);
        return c != 0 ? c : string.CompareOrdinal(a.LegacyRoadId,b.LegacyRoadId);
    }

    private static bool IsLegacyAxis(NeonCityRoadInventory.Road road)
    {
        bool vertical = Mathf.Abs(road.Start.x-road.End.x) <= PositionTolerance;
        bool horizontal = Mathf.Abs(road.Start.z-road.End.z) <= PositionTolerance;
        return (vertical && IsAxisCoordinate(road.Start.x)) || (horizontal && IsAxisCoordinate(road.Start.z));
    }

    private static bool IsAxisCoordinate(float value) =>
        Mathf.Abs(value) <= PositionTolerance || Mathf.Abs(Mathf.Abs(value)-1000f) <= PositionTolerance;

    private static LegacyOverlap Intersect(NeonCityRoadInventory.Road city, NeonPhase5A2WorldRoadGraph.Road legacy)
    {
        if (legacy.Centerline.Count != 2) return null;
        Vector3 a = city.Start, b = city.End, d = b-a;
        Vector3 p = legacy.Centerline[0], q = legacy.Centerline[1], e = q-p;
        if (d.sqrMagnitude < PositionTolerance*PositionTolerance || e.sqrMagnitude < PositionTolerance*PositionTolerance) return null;
        if (Vector3.Cross(d.normalized,e.normalized).sqrMagnitude > FractionTolerance*FractionTolerance) return null;
        float projection = Vector3.Dot(p-a,d)/d.sqrMagnitude;
        if (Vector3.Distance(p, a + projection*d) > PositionTolerance) return null;
        float first = Vector3.Dot(p-a,d)/d.sqrMagnitude, last = Vector3.Dot(q-a,d)/d.sqrMagnitude;
        float from = Mathf.Max(0f, Mathf.Min(first,last)), to = Mathf.Min(1f, Mathf.Max(first,last));
        if (to-from <= FractionTolerance) return null;
        Vector3 start = a+d*from, end = a+d*to;
        float legacyFrom = Mathf.Clamp01(Vector3.Dot(start-p,e)/e.sqrMagnitude);
        float legacyTo = Mathf.Clamp01(Vector3.Dot(end-p,e)/e.sqrMagnitude);
        return new LegacyOverlap(city.Id,legacy.Id,from,to,legacyFrom,legacyTo,Vector3.Distance(start,end));
    }
}
