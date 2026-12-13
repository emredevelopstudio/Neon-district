#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Pure selector checks against the authored 3D lane and movement inventory. These
// do not claim that streaming, colliders or a real vehicle have been exercised.
public static class NeonRoadFastTravelValidation
{
    [Serializable]
    public sealed class KindCoverage
    {
        public string kind;
        public int lanes, samples;
    }

    [Serializable]
    public sealed class Report
    {
        public bool passed;
        public string checkedAtUtc;
        public string scope = "Road selection, directed heading and elevation; no physical vehicle or streaming test.";
        public int roads, lanes, laneSamples, coveredLanes, elevatedSamples;
        public int movements, movementSamples, coveredMovements, laneChangeMovements;
        public int forwardLanes, reverseLanes, oneWayLanes, offRoadChecks, overlapChecks, underpassCentreChecks;
        public double durationSeconds;
        public List<KindCoverage> coverage = new List<KindCoverage>();
        public List<string> failures = new List<string>();
    }

    public static void Run()
    { EditorApplication.Exit(Check() ? 0 : 1); }

    public static bool Check()
    {
        var report = new Report { checkedAtUtc = DateTime.UtcNow.ToString("O") };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try { Validate(report); }
        catch (Exception error) { report.failures.Add(error.ToString()); }
        watch.Stop();
        report.durationSeconds = watch.Elapsed.TotalSeconds;
        report.passed = report.failures.Count == 0;
        string directory = Path.Combine(Application.dataPath, "../Projektmaterial/Schnellreise");
        Directory.CreateDirectory(directory);
        string path = Path.GetFullPath(Path.Combine(directory, "Strassenauswahl-Validierung.json"));
        File.WriteAllText(path, JsonUtility.ToJson(report, true));
        string summary = $"ROAD FAST TRAVEL {(report.passed ? "PASS" : "FAIL")}: " +
            $"roads={report.roads}, lanes={report.coveredLanes}/{report.lanes}, samples={report.laneSamples}, " +
            $"movements={report.coveredMovements}/{report.movements}, movementSamples={report.movementSamples}, " +
            $"overlapChecks={report.overlapChecks}, failures={report.failures.Count}; {path}";
        if (report.passed) Debug.Log(summary);
        else Debug.LogError(summary + "\n" + string.Join("\n", report.failures));
        return report.passed;
    }

    private static void Validate(Report report)
    {
        var network = NeonEuropeanRoadNetwork.Shared;
        report.roads = network.Roads.Count;
        report.lanes = network.Lanes.Count;
        report.movements = network.Movements.Count;
        Require(report, network.Lanes.Count > 0, "Road inventory is empty.");
        var namedPoints = (NeonFastTravelPoints.Point[])NeonFastTravelPoints.All.Clone();
        var kinds = new Dictionary<NeonEuropeanRoadNetwork.RoadKind, KindCoverage>();

        foreach (var lane in network.Lanes)
        {
            if (!kinds.TryGetValue(lane.Road.Kind, out KindCoverage kind))
            {
                kind = new KindCoverage { kind = lane.Road.Kind.ToString() };
                kinds.Add(lane.Road.Kind, kind); report.coverage.Add(kind);
            }
            kind.lanes++;
            if (lane.Forward) report.forwardLanes++; else report.reverseLanes++;
            if (lane.Road.OneWay) report.oneWayLanes++;
            bool covered = true;
            float length = NeonEuropeanRoadNetwork.Length(lane.Points);
            foreach (float fraction in new[] { .25f, .5f, .75f })
            {
                report.laneSamples++; kind.samples++;
                Vector3 requested = NeonEuropeanRoadNetwork.Sample(lane.Points, length * fraction);
                if (requested.y > NeonOpenWorldRoads.RoadHeight + 3f) report.elevatedSamples++;
                // A two-dimensional click cannot identify a bridge's deck. Try
                // the explicit level nearest this lane, then the other level if
                // another deck shares precisely the same horizontal location.
                var first = requested.y > NeonOpenWorldRoads.RoadHeight + 3f
                    ? NeonGpsRoute.TargetLevel.Upper : NeonGpsRoute.TargetLevel.Ground;
                var second = first == NeonGpsRoute.TargetLevel.Upper
                    ? NeonGpsRoute.TargetLevel.Ground : NeonGpsRoute.TargetLevel.Upper;
                bool selected = SelectAtLevel(requested, first, out var point, out string reason);
                if (!selected || !NearSample(point, requested))
                    selected = SelectAtLevel(requested, second, out point, out reason);
                string sampleName = lane.Id + " at " + fraction.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                if (!selected || !NearSample(point, requested))
                {
                    covered = false;
                    report.failures.Add("Lane unavailable: " + sampleName + "; " + reason +
                        "; expected=" + requested.ToString("F3") + "; actual=" + (point == null ? "none" : point.Position.ToString("F3")));
                    continue;
                }
                Require(report, point.RoadTarget && point.AlwaysUnlocked && point.Unlocked,
                    "Road target requires discovery or lacks its road marker: " + sampleName);
                Require(report, IsFinite(point.Heading) && IsFinite(point.Position.x) && IsFinite(point.Position.y) && IsFinite(point.Position.z),
                    "Non-finite target: " + sampleName);
                // At a same-level crossing another valid directed lane may win
                // an exact-distance tie. Its heading must still belong to the
                // selected physical lane, including on one-way carriageways.
                bool directed = MatchesLane(point, lane);
                if (!directed)
                    foreach (var alternative in network.Lanes)
                        if (MatchesLane(point, alternative)) { directed = true; break; }
                if (!directed)
                    foreach (var movement in network.Movements)
                        if (MatchesPath(point, movement.Points)) { directed = true; break; }
                Require(report, directed, "Target heading or height is absent from the directed lane inventory: " + sampleName);
            }
            if (covered) report.coveredLanes++;
        }

        // Junction turns and authored midblock lane changes fill the deliberate
        // gaps between lane endpoints. A lane-only selector must fail this test.
        foreach (var movement in network.Movements)
        {
            report.movementSamples++;
            if (movement.Direction == NeonEuropeanRoadNetwork.Turn.LaneChange) report.laneChangeMovements++;
            Vector3 requested = NeonEuropeanRoadNetwork.Sample(movement.Points,
                NeonEuropeanRoadNetwork.Length(movement.Points) * .5f);
            var first = requested.y > NeonOpenWorldRoads.RoadHeight + 3f
                ? NeonGpsRoute.TargetLevel.Upper : NeonGpsRoute.TargetLevel.Ground;
            var second = first == NeonGpsRoute.TargetLevel.Upper
                ? NeonGpsRoute.TargetLevel.Ground : NeonGpsRoute.TargetLevel.Upper;
            bool selected = SelectAtLevel(requested, first, out var point, out string reason);
            if (!selected || !NearSample(point, requested))
                selected = SelectAtLevel(requested, second, out point, out reason);
            if (!selected || !NearSample(point, requested))
            {
                report.failures.Add("Movement midpoint unavailable: " + movement.Id + "; " + reason +
                    "; expected=" + requested.ToString("F3") + "; actual=" + (point == null ? "none" : point.Position.ToString("F3")));
                continue;
            }
            report.coveredMovements++;
            Require(report, point.RoadTarget && point.AlwaysUnlocked && point.Unlocked,
                "Movement target requires discovery or lacks its road marker: " + movement.Id);
            Require(report, IsFinite(point.Heading) && IsFinite(point.Position.x) && IsFinite(point.Position.y) && IsFinite(point.Position.z),
                "Non-finite movement target: " + movement.Id);
            bool directed = MatchesPath(point, movement.Points);
            if (!directed)
                foreach (var lane in network.Lanes)
                    if (MatchesLane(point, lane)) { directed = true; break; }
            if (!directed)
                foreach (var alternative in network.Movements)
                    if (MatchesPath(point, alternative.Points)) { directed = true; break; }
            Require(report, directed, "Movement target heading or height is absent from the directed inventory: " + movement.Id);
        }

        foreach (Vector2 outside in new[] { new Vector2(20000f, -20000f), new Vector2(-20000f, 20000f) })
        {
            report.offRoadChecks++;
            bool accepted = NeonRoadFastTravel.TrySelect(outside, NeonGpsRoute.TargetLevel.Automatic, 30f, out var point, out string reason);
            Require(report, !accepted && point == null && !string.IsNullOrWhiteSpace(reason), "Far off-road click was accepted or lacks feedback: " + outside);
        }

        // Real, separately authored motorway and kilometre-road crossings.
        // Both directions are checked so bridge deck choice cannot accidentally
        // depend on a particular carriageway or the graph's insertion order.
        foreach (float axis in new[] { -2000f, -1000f, 0f, 1000f })
            foreach (int side in new[] { -1, 1 })
                foreach (float offset in new[] { 3.5f, 0f })
            {
                Vector3 motorway = NeonPhase5A3Highway.LanePoint(axis + offset, side, 0);
                Vector2 click = XZ(motorway);
                // At the underpass centre its lanes are 3.5 m sideways from
                // the exact upper-lane click; the full 6 m click radius matters.
                float snap = offset == 0f ? 6f : .5f;
                bool low = NeonRoadFastTravel.TrySelect(click, NeonGpsRoute.TargetLevel.Ground, snap, out var ground, out string groundReason);
                bool high = NeonRoadFastTravel.TrySelect(click, NeonGpsRoute.TargetLevel.Upper, snap, out var upper, out string upperReason);
                bool automatic = NeonRoadFastTravel.TrySelect(click, NeonGpsRoute.TargetLevel.Automatic, snap, out var automaticPoint, out string automaticReason);
                report.overlapChecks += 3;
                if (offset == 0f) report.underpassCentreChecks += 3;
                string label = "crossing x=" + axis + ", side=" + side + ", offset=" + offset;
                Require(report, low && ground != null && Mathf.Abs(ground.Position.y - .8f - NeonOpenWorldRoads.RoadHeight) < .1f,
                    "Lower road unavailable at " + label + ": " + groundReason);
                Require(report, high && upper != null && Mathf.Abs(upper.Position.y - .8f - motorway.y) < .1f,
                    "Upper road unavailable at " + label + ": " + upperReason);
                Require(report, !automatic && automaticPoint == null && !string.IsNullOrWhiteSpace(automaticReason),
                    "Ambiguous deck silently selected at " + label);
            }

        Require(report, report.coveredLanes == report.lanes, "Not every authored lane has selectable quarter, midpoint and three-quarter samples.");
        Require(report, report.movements > 0 && report.coveredMovements == report.movements, "Not every authored movement has a selectable midpoint.");
        Require(report, report.laneChangeMovements > 0, "Inventory did not exercise authored lane changes.");
        Require(report, report.elevatedSamples > 0 && report.oneWayLanes > 0 && report.reverseLanes > 0,
            "Inventory did not exercise elevated roads, one-way roads and reverse lanes.");
        Require(report, NeonFastTravelPoints.All.Length == namedPoints.Length, "Selection changed the persistent named destinations.");
        for (int i = 0; i < namedPoints.Length && i < NeonFastTravelPoints.All.Length; i++)
            Require(report, ReferenceEquals(namedPoints[i], NeonFastTravelPoints.All[i]), "Selection replaced named destination " + i);
    }

    private static bool SelectAtLevel(Vector3 sample, NeonGpsRoute.TargetLevel level, out NeonFastTravelPoints.Point point, out string reason)
        => NeonRoadFastTravel.TrySelect(XZ(sample), level, .5f, out point, out reason);

    private static bool NearSample(NeonFastTravelPoints.Point point, Vector3 sample)
        => point != null && Vector2.Distance(XZ(point.Position), XZ(sample)) <= .51f && Mathf.Abs(point.Position.y - .8f - sample.y) <= .1f;

    private static bool MatchesLane(NeonFastTravelPoints.Point point, NeonEuropeanRoadNetwork.Lane lane)
        => MatchesPath(point, lane.Points);

    private static bool MatchesPath(NeonFastTravelPoints.Point point, IReadOnlyList<Vector3> points)
    {
        Vector3 surface = point.Position - Vector3.up * .8f;
        for (int i = 1; i < points.Count; i++)
        {
            Vector3 a = points[i - 1], delta = points[i] - a;
            Vector2 flat = XZ(delta);
            if (flat.sqrMagnitude < .000001f) continue;
            float t = Mathf.Clamp01(Vector2.Dot(XZ(surface - a), flat) / flat.sqrMagnitude);
            if (Vector3.Distance(a + delta * t, surface) > .08f) continue;
            float heading = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
            if (Mathf.Abs(Mathf.DeltaAngle(heading, point.Heading)) < 1f) return true;
        }
        return false;
    }

    private static Vector2 XZ(Vector3 value) => new Vector2(value.x, value.z);
    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static void Require(Report report, bool condition, string failure)
    { if (!condition) report.failures.Add(failure); }
}
#endif
