using System;
using UnityEngine;

internal sealed class NeonCitySprintTiming
{
    internal enum Result { Driving, Finished, Invalid }
    internal readonly NeonCitySprintData.Route Route;
    internal int NextGate { get; private set; }
    internal bool Started => NextGate > 0;
    internal float Progress { get; private set; }
    internal double Seconds => elapsed;
    private double elapsed;
    private float outside;
    private float currentStation;

    internal NeonCitySprintTiming(NeonCitySprintData.Route route) => Route = route;

    internal Result Sample(Vector2 from, Vector2 to, float dt)
    {
        if (NextGate >= Route.GateCount) return Result.Finished;
        if (dt <= 0 || !float.IsFinite(dt) || !Finite(from) || !Finite(to) || Vector2.Distance(from, to) > 155f * dt + 2f)
            return Result.Invalid;
        Measure(to, out currentStation, out float lateral);
        float margin = Started ? 0f : NeonCitySprintData.RunUp + 18f;
        if (lateral > NeonCitySprintData.CorridorHalfWidth &&
            !(margin > 0 && Vector2.Distance(to, Route.path[0].Position) <= margin))
        {
            outside += dt;
            if (outside >= .9f) return Result.Invalid;
        }
        else outside = Mathf.Max(0, outside - dt * 2f);

        bool alreadyRunning = Started;
        if (alreadyRunning)
        {
            elapsed += dt;
            Progress = Mathf.Max(Progress, currentStation);
            if (elapsed > Route.bronze.seconds + 120f || currentStation < Route.GateDistance(NextGate - 1) - 45f)
                return Result.Invalid;
        }
        Vector2 gate = Route.At(Route.GateDistance(NextGate), out var direction);
        float before = Vector2.Dot(from - gate, direction), after = Vector2.Dot(to - gate, direction);
        if (before >= 0f || after < 0f) return Result.Driving;
        float fraction = before / (before - after);
        Vector2 crossing = Vector2.Lerp(from, to, fraction);
        if (Mathf.Abs(Vector2.Dot(crossing - gate, new Vector2(direction.y, -direction.x))) > NeonCitySprintData.GateHalfWidth)
            return Result.Invalid;
        NextGate++;
        if (!alreadyRunning) elapsed = dt * (1 - fraction);
        if (NextGate != Route.GateCount) return Result.Driving;
        elapsed -= dt * (1 - fraction);
        Progress = Route.Length;
        return Result.Finished;
    }

    internal string TurnHint()
    {
        if (NextGate >= Route.GateCount) return null;
        for (int i = 1; i < Route.Stations.Length - 1; i++)
        {
            float distance = Route.Stations[i] - currentStation;
            if (distance is < -6f or > 110f || Route.GateDistance(NextGate) < Route.Stations[i]) continue;
            Vector2 incoming = Route.path[i].Position - Route.path[i - 1].Position;
            Vector2 outgoing = Route.path[i + 1].Position - Route.path[i].Position;
            bool right = incoming.y * outgoing.x - incoming.x * outgoing.y > 0f;
            return (right ? "Rechts" : "Links") + $" · {Mathf.Max(0, distance):0} m";
        }
        return null;
    }

    private void Measure(Vector2 point, out float station, out float lateral)
    {
        station = 0;
        float best = float.PositiveInfinity;
        for (int i = 1; i < Route.path.Length; i++)
        {
            Vector2 a = Route.path[i - 1].Position, segment = Route.path[i].Position - a;
            float t = Mathf.Clamp01(Vector2.Dot(point - a, segment) / segment.sqrMagnitude);
            float distance = (point - (a + segment * t)).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            station = Mathf.Lerp(Route.Stations[i - 1], Route.Stations[i], t);
        }
        lateral = Mathf.Sqrt(best);
    }

    private static bool Finite(Vector2 point) => float.IsFinite(point.x) && float.IsFinite(point.y);
}
