#if UNITY_EDITOR
using System;
using UnityEngine;

public static class NeonSuzukaNavigationValidation
{
    private static Vector2 Flat(Vector3 p) => new Vector2(p.x, p.z);
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException("Suzuka navigation: " + message); }

    public static void Run()
    {
        var gps = new NeonGpsRoute();
        Vector3 city = new Vector3(3.5f, .825f, 300f);
        Vector3 grid = NeonSuzukaCircuit.StartGridPosition;
        Require(gps.Calculate(city, Flat(grid)), "city to Suzuka grid disconnected");
        Require(gps.Distance > 5000f, "city route shortcuts to remote grid");
        Require(gps.Calculate(grid, Flat(city)), "Suzuka grid cannot route back to city");
        Vector3 forward = NeonSuzukaCircuit.Point(900f) + Vector3.up * .8f;
        Require(gps.Calculate(forward, Flat(NeonSuzukaCircuit.Point(800f))), "closed lap broken");
        Require(gps.Distance > 5500f && gps.Distance < 6100f, "one-way lap jumps at crossover: " + gps.Distance);

        Vector3 lower = NeonSuzukaCircuit.Point(NeonSuzukaCircuit.UnderpassStation);
        Vector3 upper = NeonSuzukaCircuit.Point(NeonSuzukaCircuit.BridgeStation);
        Vector2 crossing = (Flat(lower) + Flat(upper)) * .5f;
        Require(!NeonRoadFastTravel.TrySelect(crossing, NeonGpsRoute.TargetLevel.Automatic, 8f, out _, out _),
            "crossover must request upper or lower level");
        Require(NeonRoadFastTravel.TrySelect(crossing, NeonGpsRoute.TargetLevel.Ground, 8f, out var low, out _), "lower crossover unavailable");
        Require(NeonRoadFastTravel.TrySelect(crossing, NeonGpsRoute.TargetLevel.Upper, 8f, out var high, out _), "upper crossover unavailable");
        Require(high.Position.y - low.Position.y > 4f, "travel targets collapse bridge height");
        Require(NeonRoadFastTravel.TrySelect(Flat(NeonSuzukaCircuit.Point(900)), NeonGpsRoute.TargetLevel.Automatic, 8f, out var track, out _)
            && track.Name == "Suzuka Circuit", "track cannot be selected on map");

        bool found = false;
        foreach (var point in NeonFastTravelPoints.All)
            if (point.Id == "suzuka") { found = point.AlwaysUnlocked && Vector3.Distance(point.Position, grid) < .01f; break; }
        Require(found, "permanent Suzuka start-grid destination missing");
        var owner = new GameObject("Temporary Suzuka waypoint validation");
        try
        {
            var map = owner.AddComponent<NeonWorldMap>();
            map.SetWaypoint(Flat(grid));
            Require(Vector2.Distance(map.Waypoint, Flat(grid)) < .001f, "map clips Suzuka at old world boundary");
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
        NeonGpsRouteValidation.Run();
        Debug.Log("SUZUKA NAVIGATION PASS: city/start-grid routes both ways, continuous one-way lap, independent bridge levels, map destination, original GPS regressions.");
    }
}
#endif
