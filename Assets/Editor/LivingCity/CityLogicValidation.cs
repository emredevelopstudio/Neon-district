using System;
using System.Collections.Generic;
using NeonDistrict.LivingCity;
using UnityEngine;

// Batch entry point: -batchmode -quit -executeMethod CityLogicValidation.Run
// Exercises the production route and signal APIs without a scene or Play mode.
public static class CityLogicValidation
{
    private static int checks;

    public static void Run()
    {
        checks = 0;
        try
        {
            Routes();
            PedestrianPath();
            Signals();
            ClearanceAndFailure();
            Debug.Log("LIVING CITY LOGIC PASS: " + checks + " checks");
        }
        catch (Exception e)
        {
            Debug.LogError("LIVING CITY LOGIC FAIL after " + checks + " checks: " + e);
            throw;
        }
    }

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(message);
    }

    private static Vector3 Rotate(Vector3 p, CityApproach approach)
    {
        switch (approach)
        {
            case CityApproach.West: return new Vector3(p.z, p.y, -p.x);
            case CityApproach.North: return new Vector3(-p.x, p.y, -p.z);
            case CityApproach.East: return new Vector3(-p.z, p.y, p.x);
            default: return p;
        }
    }

    private static bool Near(Vector3 a, Vector3 b, float tolerance = .01f) => Vector3.Distance(a, b) <= tolerance;

    private static void Routes()
    {
        CityRoadNetwork first = CityRoadNetwork.BuildPilot();
        CityRoadNetwork second = CityRoadNetwork.BuildPilot();
        Check(first.Routes.Count == 12 && second.Routes.Count == 12, "expected exactly 12 pilot routes");
        Check(first.InventoryError == null && second.InventoryError == null, "road layer inventory failed: " + first.InventoryError);
        Check(first.LegacyLaneSegmentCount >= 0 && first.Phase5A2LaneCount >= 0 && first.Phase5A3LaneCount >= 0 && first.UnvalidatedTransitionCount >= 0, "negative layer count");
        var ids = new HashSet<string>();
        foreach (CityRoute route in first.Routes)
        {
            Check(ids.Add(route.Id), "duplicate route id " + route.Id);
            Check(route.Id == "workshop:" + route.Approach + ":" + route.Turn, "unexpected imported route " + route.Id);
            CityRoute match = second.Routes.Find(r => r.Id == route.Id);
            Check(match != null && match.Points.Length == route.Points.Length, "unstable id or point count " + route.Id);
            Check(Mathf.Abs(route.StopDistance - 46f) < .001f && route.StopDistance < route.ExitDistance && route.ExitDistance < route.Length, "invalid distances " + route.Id);
            Vector3 start = Rotate(new Vector3(3.5f, .025f, -60f), route.Approach) + CityRoadNetwork.Center;
            Vector3 stop = Rotate(new Vector3(3.5f, .025f, -14f), route.Approach) + CityRoadNetwork.Center;
            Check(Near(route.Sample(0f), start) && Near(route.Sample(46f), stop), "wrong right-hand approach " + route.Id);
            Vector3 incoming = Rotate(Vector3.forward, route.Approach);
            Vector3 outgoing = Rotate(route.Turn == 0 ? Vector3.forward : Vector3.right * route.Turn, route.Approach);
            Check(Vector3.Dot(route.Tangent(0f), incoming) > .999f && Vector3.Dot(route.Tangent(route.Length), outgoing) > .999f, "wrong endpoint tangent " + route.Id);
            for (int i = 0; i < route.Points.Length; i++)
            {
                Check(Near(route.Points[i], match.Points[i]), "unstable route geometry " + route.Id);
                if (i < 2 || i >= route.Points.Length - 1) continue;
                Vector3 a = (route.Points[i] - route.Points[i - 1]).normalized;
                Vector3 b = (route.Points[i + 1] - route.Points[i]).normalized;
                Check(Vector3.Dot(a, b) > .98f, "non-tangential segment join " + route.Id + " point " + i);
            }
            for (int i = 0; i <= 10; i++)
            {
                float distance = route.Length * i / 10f;
                Check(Mathf.Abs(route.Project(route.Sample(distance)) - distance) < .03f, "sample/project mismatch " + route.Id);
            }
        }
        // The legacy, Phase 5A2 and 5A3 data above are inventory only:
        // the exact ID set proves none were silently admitted as pilot routes.
        foreach (CityApproach approach in Enum.GetValues(typeof(CityApproach)))
            for (int turn = -1; turn <= 1; turn++)
                Check(ids.Contains("workshop:" + approach + ":" + turn), "missing pilot route");
    }

    private static void PedestrianPath()
    {
        Vector3[] forward = CityPedestrianNavigation.BuildPilotPath(false);
        Vector3[] backward = CityPedestrianNavigation.BuildPilotPath(true);
        Check(forward.Length == 10 && backward.Length == forward.Length, "pedestrian route length");
        for (int i = 0; i < forward.Length; i++) Check(Near(forward[i], backward[forward.Length - i - 1]), "pedestrian reverse route");
        int crossing = CityPedestrianNavigation.PilotCrossingSegment;
        Check(crossing == 4 && Near(forward[crossing], new Vector3(-9f, .1f, 110f)) && Near(forward[crossing + 1], new Vector3(9f, .1f, 110f)), "pedestrian crossing location");
        for (int i = 1; i < 4; i++)
        {
            Vector2 p = new Vector2(Mathf.Abs(forward[i].x), forward[i].z);
            float radius = Vector2.Distance(p, new Vector2(13f, 113f));
            Check(radius > 4.3f && radius < 5.7f, "pedestrian corner leaves sidewalk");
        }
    }

    private static CityIntersection NewSignal(out GameObject obj)
    {
        obj = new GameObject("City logic validation signal");
        var signal = obj.AddComponent<CityIntersection>();
        signal.enabled = false;
        return signal;
    }

    private static void Phase(CityIntersection signal, string phase, CitySignal ns, CitySignal ew, bool walk)
    {
        Check(signal.PhaseName == phase, "expected phase " + phase + " got " + signal.PhaseName);
        Check(signal.Signal(CityApproach.North) == ns && signal.Signal(CityApproach.South) == ns, "north/south phase " + phase);
        Check(signal.Signal(CityApproach.East) == ew && signal.Signal(CityApproach.West) == ew, "east/west phase " + phase);
        Check(signal.PedestrianGreen == walk, "pedestrian phase " + phase);
        Check(!(walk && (ns == CitySignal.Green || ew == CitySignal.Green)), "conflicting signal greens");
        Check(!(ns == CitySignal.Green && ew == CitySignal.Green), "opposing traffic greens");
        foreach (CityApproach approach in Enum.GetValues(typeof(CityApproach)))
        {
            bool expected = signal.Signal(approach) == CitySignal.Green && !walk;
            bool accepted = signal.TryEnter(100 + (int)approach, approach);
            Check(accepted == expected, "incorrect entry in " + phase + " from " + approach);
            if (accepted) signal.Leave(100 + (int)approach);
        }
    }

    private static void Signals()
    {
        GameObject obj;
        CityIntersection s = NewSignal(out obj);
        try
        {
            Phase(s, "NorthSouthGreen", CitySignal.Green, CitySignal.Red, false);
            s.Tick(18f); Phase(s, "NorthSouthAmber", CitySignal.Amber, CitySignal.Red, false);
            s.Tick(3f); Phase(s, "ClearNorthSouth", CitySignal.Red, CitySignal.Red, false);
            s.Tick(2f); Phase(s, "EastWestGreen", CitySignal.Red, CitySignal.Green, false);
            s.Tick(18f); Phase(s, "EastWestAmber", CitySignal.Red, CitySignal.Amber, false);
            s.Tick(3f); Phase(s, "ClearEastWest", CitySignal.Red, CitySignal.Red, false);
            s.Tick(2f); Phase(s, "PedestriansGreen", CitySignal.Red, CitySignal.Red, true);
            s.Tick(12f); Phase(s, "ClearPedestrians", CitySignal.Red, CitySignal.Red, false);
            s.Tick(2f); Phase(s, "NorthSouthGreen", CitySignal.Green, CitySignal.Red, false);
            Check(s.TryEnter(1, CityApproach.North), "reservation denied");
            Check(s.TryEnter(1, CityApproach.North), "owner cannot retain reservation");
            Check(!s.TryEnter(2, CityApproach.South), "two vehicles reserved intersection");
            s.Leave(1);
            Check(s.TryEnter(2, CityApproach.South), "released reservation unavailable");
            s.Leave(2);
        }
        finally { UnityEngine.Object.DestroyImmediate(obj); }
    }

    private static void ClearanceAndFailure()
    {
        GameObject obj;
        CityIntersection s = NewSignal(out obj);
        try
        {
            Check(s.TryEnter(10, CityApproach.North), "initial vehicle entry");
            s.Tick(18f); s.Tick(3f); s.Tick(20f);
            Check(s.PhaseName == "ClearNorthSouth" && s.Signal(CityApproach.East) == CitySignal.Red, "vehicle failed to hold clearance");
            s.Leave(10); s.Tick(.01f);
            Check(s.PhaseName == "EastWestGreen", "clearance did not release after vehicle");
            s.Tick(18f); s.Tick(3f); s.Tick(2f);
            Check(s.PedestrianGreen, "expected pedestrian green");
            s.SetPedestrianOccupancy(1);
            s.Tick(12f); s.Tick(20f);
            Check(s.PhaseName == "ClearPedestrians" && s.Signal(CityApproach.North) == CitySignal.Red, "long crossing failed to hold all-red");
            s.SetPedestrianOccupancy(0); s.Tick(.01f);
            Check(s.PhaseName == "NorthSouthGreen", "pedestrian clearance did not release");
            Check(s.TryEnter(20, CityApproach.North), "pre-failure reservation");
            s.SetFailed();
            foreach (CityApproach approach in Enum.GetValues(typeof(CityApproach)))
                Check(s.Signal(approach) == CitySignal.Red, "failure must show all-red");
            Check(s.Failed && !s.PedestrianGreen, "failure pedestrian signal");
            // All-red remains a stop instruction, including after a long wait.
            Check(!s.TryEnter(21, CityApproach.West) && !s.TryEnter(22, CityApproach.East), "failed signal accepted unexpired stop");
            s.Tick(1.9f); s.Leave(20);
            Check(!s.TryEnter(21, CityApproach.West), "failed signal accepted before two seconds");
            s.Tick(.2f);
            Check(!s.TryEnter(22, CityApproach.East), "failed red signal granted entry");
            Check(!s.TryEnter(21, CityApproach.West), "failed red signal granted entry after two seconds");
            s.Tick(120f);
            foreach (CityApproach approach in Enum.GetValues(typeof(CityApproach)))
                Check(!s.TryEnter(30 + (int)approach, approach), "waiting at red incorrectly granted entry");
        }
        finally { UnityEngine.Object.DestroyImmediate(obj); }
    }
}
