using System.Collections.Generic;
using UnityEngine;

// Story 2026-12-03: a street race of the city story. The course is the map's GPS line from start over the via
// points to the finish; rivals follow it like the prologue rival (corner speed, braking, traffic check) and keep
// the race close: far ahead of the player they ease off, far behind they push harder.
internal sealed class NeonCityStoryRace
{
    internal const float RunOut = 40f;
    private readonly List<Vector3> points = new List<Vector3>();
    private readonly List<float> stations = new List<float>();
    internal readonly NeonCityStoryData.Race Settings;
    internal readonly float[] RivalStation, RivalSpeed;
    internal readonly bool[] RivalFinished;
    private readonly List<float> legEnds = new List<float>();
    private readonly List<Vector3> legPoints = new List<Vector3>();
    internal int Rivals => RivalStation.Length;
    internal float Length => stations[stations.Count - 1];
    internal float FinishStation => Mathf.Max(0f, Length - RunOut);

    private NeonCityStoryRace(NeonCityStoryData.Race settings)
    {
        Settings = settings;
        int n = settings.rivals.Length;
        RivalStation = new float[n];
        RivalSpeed = new float[n];
        RivalFinished = new bool[n];
    }

    internal static NeonCityStoryRace Plan(NeonCityStoryData.Race settings, NeonGpsRoute gps)
    {
        var race = new NeonCityStoryRace(settings);
        var stops = new List<NeonCityStoryData.Point> { settings.start };
        if (settings.via != null) stops.AddRange(settings.via);
        stops.Add(settings.finish);
        for (int i = 1; i < stops.Count; i++)
        {
            Vector3 from = race.points.Count > 0 ? race.points[race.points.Count - 1] : stops[i - 1].Road;
            if (!gps.Calculate(from, stops[i].Flat, NeonGpsRoute.TargetLevel.Ground) || gps.WorldPoints.Count < 2) return null;
            foreach (var point in gps.WorldPoints) race.Add(point);
            race.legEnds.Add(race.Length);
            race.legPoints.Add(race.points[race.points.Count - 1]);
        }
        if (race.points.Count < 2 || race.Length < 400f || race.Length > 12000f) return null;
        race.Reset();
        return race;
    }

    internal void Reset()
    {
        for (int i = 0; i < RivalStation.Length; i++)
        {
            RivalStation[i] = Mathf.Min(Settings.rivals[i].lead, Length * .1f);
            RivalSpeed[i] = 0f;
            RivalFinished[i] = false;
        }
    }

    // The map guides leg by leg (start, via points, finish), so its route matches the course.
    internal Vector3 NextTarget(float playerStation)
    {
        for (int i = 0; i < legEnds.Count - 1; i++)
            if (legEnds[i] > playerStation + 25f) return legPoints[i];
        return FinishPose.position;
    }

    private void Add(Vector3 point)
    {
        float segment = points.Count == 0 ? 0f : Vector3.Distance(point, points[points.Count - 1]);
        if (points.Count != 0 && segment < .05f) return;
        stations.Add(points.Count == 0 ? 0f : Length + segment);
        points.Add(point);
    }

    internal Vector3 At(float station)
    {
        station = Mathf.Clamp(station, 0f, Length);
        int index = stations.BinarySearch(station);
        if (index >= 0) return points[index];
        index = ~index;
        return Vector3.Lerp(points[index - 1], points[index], Mathf.InverseLerp(stations[index - 1], stations[index], station));
    }

    internal Quaternion Heading(float station)
    {
        Vector3 direction = At(station + 2f) - At(station - 2f);
        direction.y = 0f;
        return direction.sqrMagnitude > .001f ? Quaternion.LookRotation(direction, Vector3.up) : Quaternion.identity;
    }

    internal Pose Grid => new Pose(At(0f), Heading(0f));
    internal Pose FinishPose => new Pose(At(FinishStation), Heading(FinishStation));

    // Nearest point of the course within a window around the last known station (the course can pass itself).
    internal float Station(Vector3 position, float hint)
    {
        float best = float.PositiveInfinity, station = hint;
        for (int i = 1; i < points.Count; i++)
        {
            if (stations[i] < hint - 350f || stations[i - 1] > hint + 350f) continue;
            Vector3 a = points[i - 1], direction = points[i] - a;
            float t = Mathf.Clamp01(Vector3.Dot(position - a, direction) / Mathf.Max(.0001f, direction.sqrMagnitude));
            float distance = (position - a - t * direction).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            station = Mathf.Lerp(stations[i - 1], stations[i], t);
        }
        return station;
    }

    internal float DistanceFromCourse(Vector3 position, float station)
    {
        Vector3 offset = position - At(station);
        offset.y = 0f;
        return offset.magnitude;
    }

    internal void AdvanceRival(int i, float dt, float playerStation, bool blocked)
    {
        var rival = Settings.rivals[i];
        float station = RivalStation[i];
        Vector3 forward = Heading(station) * Vector3.forward;
        Vector3 upcoming = At(station + 22f) - At(station);
        upcoming.y = 0f;
        float corner = Mathf.Clamp01(Vector3.Angle(forward, upcoming) / 60f);
        float top = Mathf.Lerp(rival.speedKmh / 3.6f, 8f, corner);
        // Rubber band: up to 30 % slower when far ahead, up to 30 % faster when far behind.
        float band = Mathf.Clamp(1f + (playerStation - station) / 380f, .7f, 1.3f);
        float target = blocked ? 0f : Mathf.Min(top * band, Mathf.Sqrt(2f * 6f * Mathf.Max(0f, Length - station)));
        float speed = RivalSpeed[i];
        speed = Mathf.MoveTowards(speed, target, dt * (target < speed ? 7f : 3.4f));
        RivalSpeed[i] = speed;
        RivalStation[i] = Mathf.Min(Length, station + speed * dt);
        // Rivals queue behind each other instead of overlapping on the same line.
        for (int j = 0; j < RivalStation.Length; j++)
        {
            if (j == i) continue;
            float gap = RivalStation[j] - RivalStation[i];
            if (gap > 0f && gap < 8f && RivalStation[i] > station)
            {
                RivalStation[i] = Mathf.Max(station, RivalStation[j] - 8f);
                RivalSpeed[i] = Mathf.Min(RivalSpeed[i], RivalSpeed[j]);
            }
        }
        if (RivalStation[i] >= FinishStation) RivalFinished[i] = true;
    }

    internal int Place(float playerStation)
    {
        int place = 1;
        for (int i = 0; i < RivalStation.Length; i++)
            if (RivalFinished[i] || RivalStation[i] > playerStation) place++;
        return place;
    }

    internal int FinishedRivals
    {
        get
        {
            int count = 0;
            foreach (bool done in RivalFinished) if (done) count++;
            return count;
        }
    }

    internal bool CrossesFinish(Vector3 from, Vector3 to, float halfWidth = 9f)
    {
        var pose = FinishPose;
        Quaternion inverse = Quaternion.Inverse(pose.rotation);
        Vector3 a = inverse * (from - pose.position), b = inverse * (to - pose.position);
        if (a.z >= 0f || b.z < 0f) return false;
        Vector3 crossing = Vector3.Lerp(a, b, -a.z / (b.z - a.z));
        return Mathf.Abs(crossing.x) <= halfWidth && Mathf.Abs(crossing.y) < 4f;
    }
}
