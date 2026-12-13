using System.Collections.Generic;
using UnityEngine;

internal sealed class NeonPrologueRace
{
    internal static readonly Vector3 MartinOffset = new Vector3(3.8f, -.67f, .45f);
    private readonly NeonPrologueData.Race settings;
    private readonly List<Vector3> points = new List<Vector3>();
    private readonly List<float> stations = new List<float>();
    private float rivalSpeed;
    internal float Length => stations[stations.Count - 1];
    internal float RivalStation { get; private set; }
    internal bool RivalFinished => RivalStation >= Length;
    internal Vector3 RivalPosition => At(RivalStation);
    internal Quaternion RivalHeading => Heading(RivalStation);

    internal static Vector3 MartinAtMeeting(NeonPrologueData.Race settings, NeonPrologueRace route)
    {
        var heading = route?.RivalHeading ?? settings.Meeting.rotation;
        var rival = route?.RivalPosition ?? (settings.meeting + heading * Vector3.forward * settings.rivalLeadMetres);
        return rival + heading * new Vector3(MartinOffset.x, 0f, MartinOffset.z);
    }

    internal static NeonPrologueRace Plan(NeonPrologueData.Race settings, NeonGpsRoute gps)
    {
        if (!gps.Calculate(settings.Meeting.position, new Vector2(settings.finish.x, settings.finish.z), NeonGpsRoute.TargetLevel.Ground) ||
            gps.WorldPoints.Count < 2 || Vector3.Distance(gps.WorldPoints[gps.WorldPoints.Count - 1], settings.finish) > 8f) return null;
        var route = new NeonPrologueRace(settings, gps.WorldPoints);
        return route.Length is >= 1500f and <= 2200f ? route : null;
    }

    private NeonPrologueRace(NeonPrologueData.Race settings, IReadOnlyList<Vector3> path)
    {
        this.settings = settings;
        foreach (var point in path)
        {
            float length = points.Count == 0 ? 0f : Vector3.Distance(point, points[points.Count - 1]);
            if (points.Count != 0 && length < .04f) continue;
            stations.Add(points.Count == 0 ? 0f : Length + length);
            points.Add(point);
        }
        RivalStation = settings.rivalLeadMetres;
    }

    internal float AdvanceRival(float dt, bool blocked)
    {
        Vector3 forward = RivalHeading * Vector3.forward;
        Vector3 upcoming = At(RivalStation + 18f) - RivalPosition;
        float corner = Mathf.Clamp01(Vector3.Angle(forward, upcoming) / 65f);
        float top = Mathf.Lerp(settings.rivalSpeedKmh / 3.6f, 7f, corner);
        float target = blocked ? 0f : Mathf.Min(top, Mathf.Sqrt(2f * settings.rivalBraking * Mathf.Max(0f, Length - RivalStation)));
        rivalSpeed = Mathf.MoveTowards(rivalSpeed, target, dt * (target < rivalSpeed ? settings.rivalBraking : settings.rivalAcceleration));
        RivalStation = Mathf.Min(Length, RivalStation + rivalSpeed * dt);
        if (Length - RivalStation < .05f) RivalStation = Length;
        return rivalSpeed;
    }

    internal float Station(Vector3 position)
    {
        float best = float.PositiveInfinity;
        float station = 0f;
        for (int i = 1; i < points.Count; i++)
        {
            Vector3 a = points[i - 1], direction = points[i] - a;
            float t = Mathf.Clamp01(Vector3.Dot(position - a, direction) / direction.sqrMagnitude);
            float distance = (position - a - t * direction).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            station = Mathf.Lerp(stations[i - 1], stations[i], t);
        }
        return station;
    }

    internal int FinishPlace => RivalFinished ? 2 : 1;

    internal static bool CrossesFinish(NeonPrologueData.Race settings, Vector3 from, Vector3 to)
    {
        Quaternion inverse = Quaternion.Inverse(Quaternion.Euler(0f, settings.finishYaw, 0f));
        Vector3 a = inverse * (from - settings.finish), b = inverse * (to - settings.finish);
        if (a.z >= 0f || b.z < 0f) return false;
        Vector3 crossing = Vector3.Lerp(a, b, -a.z / (b.z - a.z));
        return Mathf.Abs(crossing.x) <= settings.finishHalfWidth && Mathf.Abs(crossing.y) < 2.5f;
    }

    private Vector3 At(float distance)
    {
        distance = Mathf.Clamp(distance, 0f, Length);
        int index = stations.BinarySearch(distance);
        if (index >= 0) return points[index];
        index = ~index;
        return Vector3.Lerp(points[index - 1], points[index], Mathf.InverseLerp(stations[index - 1], stations[index], distance));
    }

    private Quaternion Heading(float distance)
    {
        Vector3 direction = At(distance + 1.5f) - At(distance - 1.5f);
        return Quaternion.LookRotation(direction, Vector3.up);
    }
}
