using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class NeonPoliceRoads
{
    internal readonly struct Spawn
    {
        internal readonly NeonEuropeanRoadNetwork.Lane Lane;
        internal readonly Vector3 Point, Direction;
        internal Spawn(NeonEuropeanRoadNetwork.Lane lane, Vector3 point, Vector3 direction)
        { Lane = lane; Point = point; Direction = direction; }
    }

    private readonly NeonEuropeanRoadNetwork.Network network;
    private readonly List<(Spawn pose, float score)> candidates = new(64);
    private NeonGpsRoute gps;

    internal NeonPoliceRoads(NeonEuropeanRoadNetwork.Network network) => this.network = network;

    internal bool TrySpawn(Vector3 player, Vector3 heading, float min, float max, Func<Spawn, bool> accept)
    {
        candidates.Clear();
        float ideal = Mathf.Lerp(min, max, .4f);
        var forward = Vector3.ProjectOnPlane(heading, Vector3.up).normalized;
        foreach (var lane in network.Lanes)
        {
            if (lane.Road.Kind is NeonEuropeanRoadNetwork.RoadKind.Access or NeonEuropeanRoadNetwork.RoadKind.Circuit or NeonEuropeanRoadNetwork.RoadKind.Pit) continue;
            float best = float.PositiveInfinity;
            Spawn pose = default;
            for (int i = 1; i < lane.Points.Count; i++)
            {
                Vector3 a = lane.Points[i - 1], b = lane.Points[i];
                if (player.x < Mathf.Min(a.x, b.x) - max || player.x > Mathf.Max(a.x, b.x) + max ||
                    player.z < Mathf.Min(a.z, b.z) - max || player.z > Mathf.Max(a.z, b.z) + max) continue;
                Vector3 segment = b - a;
                var flat = Vector3.ProjectOnPlane(segment, Vector3.up);
                float length = flat.magnitude;
                if (length < .01f) continue;
                Vector3 dir = flat / length;
                var delta = Vector3.ProjectOnPlane(player - a, Vector3.up);
                float projection = Vector3.Dot(delta, dir);
                float leg = Mathf.Sqrt(Mathf.Max(0f, ideal * ideal - (delta - projection * dir).sqrMagnitude));
                Consider(Mathf.Clamp01((projection + leg) / length));
                Consider(Mathf.Clamp01((projection - leg) / length));

                void Consider(float t)
                {
                    var point = a + segment * t;
                    var toPlayer = Vector3.ProjectOnPlane(player - point, Vector3.up);
                    float distance = toPlayer.magnitude;
                    if (distance < min || distance > max || Mathf.Abs(player.y - point.y) > 6f || !NeonWorldBounds.Playable(point)) return;
                    float score = Mathf.Abs(distance - ideal) - 18f * Vector3.Dot(dir, toPlayer / distance) -
                        12f * Vector3.Dot(forward, toPlayer / distance);
                    if (score >= best) return;
                    best = score;
                    pose = new Spawn(lane, point, dir);
                }
            }
            if (pose.Lane != null) candidates.Add((pose, best));
        }
        candidates.Sort((a, b) => a.score.CompareTo(b.score));
        foreach (var candidate in candidates)
            if (accept(candidate.pose)) return true;
        return false;
    }

    internal bool Route(Vector3 from, Vector3 goal, List<Vector3> points)
    {
        gps ??= new NeonGpsRoute(network);
        var target = new Vector2(goal.x, goal.z);
        if (!Plan(NeonGpsRoute.TargetLevel.Automatic) && !Plan(NeonGpsRoute.TargetLevel.Ground) && !Plan(NeonGpsRoute.TargetLevel.Upper)) return false;
        points.Clear();
        points.AddRange(gps.WorldPoints);
        return true;

        bool Plan(NeonGpsRoute.TargetLevel level) => gps.CalculateFastest(from, target, level) && gps.WorldPoints.Count >= 2 &&
            Mathf.Abs(gps.WorldPoints[gps.WorldPoints.Count - 1].y - goal.y) <= 4f && (gps.WorldPoints[0] - from).sqrMagnitude <= 9f;
    }

    // Lane points straight ahead of a moving player: inside a narrow cone around its heading, on a lane that runs
    // along that heading, between min and max metres away. Best first (most straight ahead, then nearest the middle
    // of the range). Used for roadblocks; returns how many entries of 'found' were filled.
    internal int Ahead(Vector3 player, Vector3 heading, float min, float max, Spawn[] found, float[] scores)
    {
        var forward = Vector3.ProjectOnPlane(heading, Vector3.up).normalized;
        float middle = (min + max) * .5f;
        int count = 0;
        foreach (var lane in network.Lanes)
        {
            if (lane.Road.Kind is NeonEuropeanRoadNetwork.RoadKind.Access or NeonEuropeanRoadNetwork.RoadKind.Circuit or NeonEuropeanRoadNetwork.RoadKind.Pit) continue;
            for (int i = 1; i < lane.Points.Count; i++)
            {
                Vector3 a = lane.Points[i - 1], b = lane.Points[i];
                if (player.x < Mathf.Min(a.x, b.x) - max || player.x > Mathf.Max(a.x, b.x) + max ||
                    player.z < Mathf.Min(a.z, b.z) - max || player.z > Mathf.Max(a.z, b.z) + max) continue;
                Vector3 segment = b - a;
                var flat = Vector3.ProjectOnPlane(segment, Vector3.up);
                float length = flat.magnitude;
                if (length < .01f) continue;
                Vector3 direction = flat / length;
                if (Mathf.Abs(Vector3.Dot(direction, forward)) < .9f) continue;
                int steps = Mathf.Max(1, Mathf.CeilToInt(length / 8f));
                for (int s = 0; s <= steps; s++)
                {
                    var point = a + segment * (s / (float)steps);
                    var offset = Vector3.ProjectOnPlane(point - player, Vector3.up);
                    float distance = offset.magnitude;
                    if (distance < min || distance > max || Mathf.Abs(point.y - player.y) > 6f || !NeonWorldBounds.Playable(point)) continue;
                    float off = Vector3.Angle(forward, offset);
                    if (off > 8f) continue;
                    count = Keep(found, scores, count, new Spawn(lane, point, direction), off * 4f + Mathf.Abs(distance - middle) * .05f);
                }
            }
        }
        return count;
    }

    // Keeps the best entries sorted by score in place.
    private static int Keep(Spawn[] found, float[] scores, int count, Spawn candidate, float score)
    {
        int at = count;
        while (at > 0 && scores[at - 1] > score) at--;
        if (at >= found.Length) return count;
        for (int i = Mathf.Min(count, found.Length - 1); i > at; i--)
        {
            found[i] = found[i - 1];
            scores[i] = scores[i - 1];
        }
        found[at] = candidate;
        scores[at] = score;
        return Mathf.Min(count + 1, found.Length);
    }
}
