using System;
using System.Collections.Generic;
using UnityEngine;

internal static class NeonCitySprintData
{
    internal const string ResourcePath = "StoryData/city_sprints";
    internal const float RunUp = 14f;
    internal const float GateHalfWidth = 5.5f, CorridorHalfWidth = 7f;

    [Serializable] internal sealed class Book
    {
        public int version;
        public Route[] routes;
        public Zone[] radars, controls;
    }
    [Serializable] internal sealed class Point
    {
        public float x, z;
        internal Vector2 Position => new Vector2(x, z);
        internal bool Valid => float.IsFinite(x) && float.IsFinite(z) && NeonWorldBounds.Playable(Position);
    }
    [Serializable] internal sealed class Zone
    {
        public string name;
        public float x, z, radius, axis, limit;
        internal Vector2 Position => new Vector2(x, z);
        internal bool Contains(Vector2 point) => (point - Position).sqrMagnitude <= radius * radius;
        internal bool OnAxis(Vector2 point)
        {
            Vector2 offset = point - Position;
            float radians = axis * Mathf.Deg2Rad;
            var forward = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            return Mathf.Abs(Vector2.Dot(offset, forward)) < 210f &&
                Mathf.Abs(Vector2.Dot(offset, new Vector2(forward.y, -forward.x))) < 11f;
        }
    }
    [Serializable] internal sealed class Medal
    {
        public float seconds;
        public int credits;
    }
    [Serializable] internal sealed class Route
    {
        public string id, name, description, recommendedClass;
        public Point[] path;
        public float[] checkpoints;
        public Medal bronze, silver, gold;
        internal float Length { get; private set; }
        internal float[] Stations { get; private set; }
        internal Vector2 Staging => path[0].Position - (path[1].Position - path[0].Position).normalized * RunUp;
        internal int GateCount => checkpoints.Length + 2;
        internal float GateDistance(int index) => index == 0 ? 0f : index == GateCount - 1 ? Length : checkpoints[index - 1];
        internal Vector2 At(float distance, out Vector2 forward)
        {
            int segment = 0;
            while (segment < path.Length - 2 && distance > Stations[segment + 1]) segment++;
            Vector2 from = path[segment].Position, delta = path[segment + 1].Position - from;
            forward = delta.normalized;
            return from + forward * (distance - Stations[segment]);
        }
        internal void Measure()
        {
            Stations = new float[path.Length];
            for (int i = 1; i < path.Length; i++)
                Stations[i] = Stations[i - 1] + Vector2.Distance(path[i - 1].Position, path[i].Position);
            Length = Stations[Stations.Length - 1];
        }
        internal int MedalFor(int milliseconds) => milliseconds <= Mathf.RoundToInt(gold.seconds * 1000f) ? 3 :
            milliseconds <= Mathf.RoundToInt(silver.seconds * 1000f) ? 2 :
            milliseconds <= Mathf.RoundToInt(bronze.seconds * 1000f) ? 1 : 0;
        internal int CreditsFor(int medal) => medal == 3 ? gold.credits : medal == 2 ? silver.credits : medal == 1 ? bronze.credits : 0;
    }

    private static bool loaded;
    private static Book book;
    internal static Book Current
    {
        get
        {
            if (loaded) return book;
            loaded = true;
            var text = Resources.Load<TextAsset>(ResourcePath);
            if (!TryLoad(text != null ? text.text : null, out book)) Debug.LogWarning("Ungültiger Innenstadt-Sprintkatalog.");
            return book;
        }
    }

    internal static Route Find(string id) => Current == null || string.IsNullOrEmpty(id) ? null :
        Array.Find(Current.routes, route => route.id == id);

    internal static bool TryLoad(string json, out Book result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        Book candidate;
        try { candidate = JsonUtility.FromJson<Book>(json); } catch (ArgumentException) { return false; }
        if (candidate == null || candidate.version != 1 || candidate.routes == null || candidate.routes.Length < 1 ||
            candidate.routes.Length > 24 || candidate.radars == null || candidate.radars.Length < 4 || candidate.radars.Length > 6 ||
            candidate.controls == null || !Array.TrueForAll(candidate.controls, zone => ValidZone(zone, false)) ||
            !Array.TrueForAll(candidate.radars, zone => ValidZone(zone, true))) return false;
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var route in candidate.routes)
        {
            if (route == null || !NeonLateShiftData.Key(route.id) || !keys.Add(route.id) || !NeonLateShiftData.Text(route.name, 80) ||
                !NeonLateShiftData.Text(route.description, 300) || route.path == null || route.path.Length < 2 || route.path.Length > 24 ||
                !Array.TrueForAll(route.path, point => point != null && point.Valid) ||
                route.checkpoints == null || route.checkpoints.Length < 3 || route.checkpoints.Length > 24 ||
                !ValidMedal(route.bronze) || !ValidMedal(route.silver) || !ValidMedal(route.gold) ||
                !(route.gold.seconds < route.silver.seconds && route.silver.seconds < route.bronze.seconds) ||
                !(route.bronze.credits < route.silver.credits && route.silver.credits < route.gold.credits)) return false;
            route.recommendedClass = NeonVehicleClassRecommendation.OptionalClass(route.recommendedClass);
            route.Measure();
            if (route.Length < 1200f || route.Length > 2200f) return false;
            for (int i = 1; i < route.Stations.Length; i++)
                if (route.Stations[i] - route.Stations[i - 1] < 16f) return false;
            if (!NeonWorldBounds.Playable(route.Staging)) return false;
            float previous = 0f;
            foreach (float gate in route.checkpoints)
            {
                if (!float.IsFinite(gate) || gate < previous + 16f || gate > route.Length - 16f) return false;
                previous = gate;
            }
        }
        result = candidate;
        return true;
    }

    private static bool ValidZone(Zone zone, bool radar) => zone != null && NeonLateShiftData.Text(zone.name, 100) &&
        float.IsFinite(zone.x) && float.IsFinite(zone.z) && NeonWorldBounds.Playable(zone.Position) &&
        float.IsFinite(zone.radius) && zone.radius >= 5 && zone.radius <= 45 &&
        (!radar || float.IsFinite(zone.axis) && float.IsFinite(zone.limit) && zone.limit >= 45 && zone.limit <= 160);

    private static bool ValidMedal(Medal medal) => medal != null && float.IsFinite(medal.seconds) &&
        medal.seconds >= 15 && medal.seconds <= 500 && medal.credits > 0 && medal.credits <= 20000;
}
