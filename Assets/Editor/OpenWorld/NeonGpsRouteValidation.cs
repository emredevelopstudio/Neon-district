#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Deterministic topology tests only; these do not replace driving tests.
public static class NeonGpsRouteValidation
{
    private static Vector2 P(float x, float y) => new Vector2(x, y);
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException("GPS validation: " + message); }
    private static void Near(float actual, float expected, string message)
    { Require(Mathf.Abs(actual - expected) < .05f, message + ": " + actual); }
    private static NeonGpsRoute.RoadInput Road(string a, string b, bool oneWay, params Vector2[] points)
    { return new NeonGpsRoute.RoadInput(a, b, points, oneWay); }
    private static void CheckGroundSurface(NeonGpsRoute route)
    {
        List<Rect> surfaces = NeonOpenWorldRoads.GetMapRoadSurfaces();
        surfaces.Add(new Rect(-8f, -60f, 16f, 130f)); // original scene road collider
        for (int i = 1; i < route.Points.Count; i++)
        {
            Vector2 a = route.Points[i - 1], b = route.Points[i];
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 2f));
            for (int j = 0; j <= steps; j++)
            {
                Vector2 p = Vector2.Lerp(a, b, (float)j / steps);
                bool found = false;
                foreach (Rect surface in surfaces)
                    if (p.x >= surface.xMin - .01f && p.x <= surface.xMax + .01f && p.y >= surface.yMin - .01f && p.y <= surface.yMax + .01f) { found = true; break; }
                Require(found, "route leaves ground-road surface at " + p);
            }
        }
    }
    public static void Run()
    {
        var network = new NeonGpsRoute(new[] {
            Road("a", "b", false, P(0, 0), P(100, 0)),
            Road("b", "c", false, P(100, 0), P(100, 100)),
            Road("x", "y", true, P(300, 0), P(400, 0)),
            Road("z", "w", false, P(600, 0), P(700, 0))
        });
        Require(network.Calculate(P(20, 0), P(70, 0)), "same segment forward");
        Near(network.Distance, 50f, "same segment forward distance");
        Require(network.Points.Count == 2, "same segment geometry");
        Require(network.Calculate(P(70, 0), P(20, 0)), "same segment reverse");
        Near(network.Distance, 50f, "same segment reverse distance");
        Require(network.Calculate(P(20, 0), P(100, 80)), "turn route");
        Near(network.Distance, 160f, "turn route length");
        Require(network.Points.Count == 3 && network.Maneuver == "Links abbiegen", "turn instruction");
        Near(network.ManeuverDistance, 80f, "turn distance");
        Require(!network.Calculate(P(20, 0), P(650, 0)), "disconnected network must not acquire a connector");
        Require(network.Points.Count == 0, "unavailable route must clear points");
        Require(!network.Calculate(P(20, 90), P(20, 0)), "distant off-road point rejected");
        Require(network.Calculate(P(320, 0), P(380, 0)), "one-way forward");
        Near(network.Distance, 60f, "one-way distance");
        Require(!network.Calculate(P(380, 0), P(320, 0)), "one-way reverse forbidden");
        Require(network.Calculate(P(300, 0), P(400, 0)), "exact endpoints accepted");
        var real = new NeonGpsRoute();
        Require(real.Calculate(P(0, 200), P(2, 4000)) && real.Maneuver == "Geradeaus", "short destination stub must not produce a distant turn instruction");
        Require(real.Calculate(P(-3996.5f, -3990), P(-3996.5f, -3010)), "existing network straight route");
        Near(real.Distance, 980f, "existing network distance");
        Require(real.Calculate(P(0, 0), P(100, 0)), "workshop bypass route");
        Require(real.Distance > 240f && real.Distance < 360f, "lane-based workshop route must go around the garage block: " + real.Distance);
        CheckGroundSurface(real);
        Require(real.Calculate(P(-747.5f, -480), P(752.5f, 520)), "city streets connect across both axes");
        Require(real.Distance > 2400f && real.Distance < 2700f, "lane-based city route distance: " + real.Distance);
        CheckGroundSurface(real);
        Require(real.Calculate(P(377.5f, 300), P(502.5f, 520)), "short infill T-street connects to city grid");
        Require(real.Distance > 280f && real.Distance < 390f, "lane-based infill route distance: " + real.Distance);
        Require(!real.Calculate(new Vector3(-2000, 6, 2500), P(-2000, 2000)), "elevated car must not snap to ground road");
        // The vehicle's world heading must map to screen-up at cardinal
        // orientations, including a U-turn. This checks projection only;
        // visual smoothness and real input still require a driving test.
        var owner = new GameObject("Temporary map projection test");
        try
        {
            var map = owner.AddComponent<NeonWorldMap>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var heading = typeof(NeonWorldMap).GetField("miniHeading", flags);
            var project = typeof(NeonWorldMap).GetMethod("Project", flags);
            Require(heading != null && project != null, "minimap projection API");
            var viewport = new Rect(0, 0, 200, 200);
            foreach (float angle in new[] { 0f, 90f, 180f, 270f })
            {
                heading.SetValue(map, angle);
                float radians = angle * Mathf.Deg2Rad;
                var ahead = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians)) * 50f;
                var projected = (Vector2)project.Invoke(map, new object[] { ahead, viewport, Vector2.zero, 200f, false });
                Require(Mathf.Abs(projected.x - 100f) < .01f && projected.y < 100f, "heading " + angle + " points up");
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
        Debug.Log("GPS VALIDATION PASS: snap, direction, disconnected graph, city and workshop bypass, ground-surface samples, bridge height rejection and cardinal map headings. Topology only; road coverage and turn rules are partial.");
    }
}
#endif
