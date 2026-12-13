using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public enum CityApproach { South, West, North, East }

    // Distances are measured along the polyline in metres from the spawn boundary.
    public sealed class CityRoute
    {
        public string Id { get; internal set; }
        public CityApproach Approach { get; internal set; }
        public Vector3[] Points { get; internal set; }
        public float StopDistance { get; internal set; }
        public float ExitDistance { get; internal set; }
        public float Length { get; internal set; }
        // -1 is left, 0 straight, 1 right.
        public int Turn { get; internal set; }
        public NeonEuropeanRoadNetwork.Movement TrafficMovement { get; internal set; }
        private float[] distances;

        internal CityRoute(string id, CityApproach approach, int turn, Vector3[] points, float stop, float exit)
        {
            Id = id; Approach = approach; Turn = turn; Points = points;
            distances = new float[points.Length];
            for (int i = 1; i < points.Length; i++) distances[i] = distances[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            Length = distances[distances.Length - 1]; StopDistance = stop; ExitDistance = exit;
        }
        public Vector3 Sample(float distance)
        {
            distance = Mathf.Clamp(distance, 0f, Length);
            for (int i = 1; i < distances.Length; i++)
                if (distance <= distances[i])
                    return Vector3.Lerp(Points[i - 1], Points[i], Mathf.InverseLerp(distances[i - 1], distances[i], distance));
            return Points[Points.Length - 1];
        }
        public Vector3 Tangent(float distance)
        {
            distance = Mathf.Clamp(distance, 0f, Length);
            for (int i = 1; i < distances.Length; i++)
                if (distance <= distances[i]) return (Points[i] - Points[i - 1]).normalized;
            return (Points[Points.Length - 1] - Points[Points.Length - 2]).normalized;
        }
        public float Project(Vector3 position)
        {
            float best = float.PositiveInfinity, result = 0f;
            for (int i = 1; i < Points.Length; i++)
            {
                Vector3 a = Points[i - 1], delta = Points[i] - a;
                float t = delta.sqrMagnitude > .0001f ? Mathf.Clamp01(Vector3.Dot(position - a, delta) / delta.sqrMagnitude) : 0f;
                float d = (position - (a + t * delta)).sqrMagnitude;
                if (d < best) { best = d; result = Mathf.Lerp(distances[i - 1], distances[i], t); }
            }
            return result;
        }
    }

    public sealed class CityRoadNetwork
    {
        // The workshop junction is an explicit pilot, not an imported graph connection.
        public static Vector3 Center = new Vector3(0f, 0f, 100f);
        public readonly List<CityRoute> Routes = new List<CityRoute>();
        public int LegacyLaneSegmentCount { get; private set; }
        public int Phase5A2LaneCount { get; private set; }
        public int Phase5A3LaneCount { get; private set; }
        public int UnvalidatedTransitionCount { get; private set; }
        public string InventoryError { get; private set; }
        private static readonly object InventoryLock = new object();
        private static bool inventoryBuilt;
        private static int legacyCount, phase5A2Count, phase5A3Count, transitionCount;
        private static string inventoryError;
        // GroundReady runs during the physics loop; reuse per-network buffers.
        private readonly RaycastHit[] groundHits = new RaycastHit[64];
        private readonly Collider[] obstacleHits = new Collider[64];
        private const float SurfaceY = .025f;

        public static CityRoadNetwork BuildPilot()
        {
            var network = new CityRoadNetwork();
            // Inventory only: none of these segments or unvalidated candidates is
            // turned into an authorised crossing or a connection to the pilot.
            lock (InventoryLock)
            {
                if (!inventoryBuilt)
                {
                    try
                    {
                        for (int z = 0; z < NeonOpenWorldRoads.GridSize; z++)
                            for (int x = 0; x < NeonOpenWorldRoads.GridSize; x++)
                                legacyCount += NeonOpenWorldRoads.GetLaneSegments(x, z).Count;
                        var graph = NeonPhase5A3RoadGraph.Build();
                        phase5A2Count = graph.Legacy.Lanes.Count;
                        phase5A3Count = graph.Lanes.Count;
                        transitionCount = graph.Candidates.Count;
                    }
                    catch (Exception e) { inventoryError = e.Message; }
                    inventoryBuilt = true;
                }
                network.LegacyLaneSegmentCount = legacyCount;
                network.Phase5A2LaneCount = phase5A2Count;
                network.Phase5A3LaneCount = phase5A3Count;
                network.UnvalidatedTransitionCount = transitionCount;
                network.InventoryError = inventoryError;
            }
            foreach (CityApproach approach in Enum.GetValues(typeof(CityApproach)))
                for (int turn = -1; turn <= 1; turn++) network.Routes.Add(BuildRoute(approach, turn));
            return network;
        }

        private static CityRoute BuildRoute(CityApproach approach, int turn)
        {
            // South approach expressed in local X/Z; rotate for other arms.
            var local = new List<Vector3> { new Vector3(3.5f, SurfaceY, -60f), new Vector3(3.5f, SurfaceY, -14f) };
            if (turn == 0)
            {
                local.Add(new Vector3(3.5f, SurfaceY, 18f));
                local.Add(new Vector3(3.5f, SurfaceY, 60f));
            }
            else
            {
                float side = turn; // right exits east, left exits west
                Vector3 start = new Vector3(3.5f, SurfaceY, -14f);
                Vector3 end = new Vector3(side * 14f, SurfaceY, -side * 3.5f);
                float radius = turn > 0 ? 10.5f : 17.5f;
                float handle = radius * .55228475f;
                Vector3 controlA = start + Vector3.forward * handle;
                Vector3 controlB = end - Vector3.right * (side * handle);
                for (int i = 1; i <= 24; i++)
                {
                    float t = i / 24f, u = 1f - t;
                    local.Add(u*u*u*start + 3f*u*u*t*controlA + 3f*u*t*t*controlB + t*t*t*end);
                }
                local.Add(new Vector3(side * 18f, SurfaceY, -side * 3.5f));
                local.Add(new Vector3(side * 60f, SurfaceY, -side * 3.5f));
            }
            var points = new Vector3[local.Count];
            for (int i = 0; i < points.Length; i++) points[i] = Rotate(local[i], approach) + Center;
            float exit = 0f;
            // Penultimate point is 18 m beyond the centre, leaving the 10 m
            // crossing band plus more than a car length clear before release.
            for (int i = 1; i < points.Length - 1; i++) exit += Vector3.Distance(points[i - 1], points[i]);
            var route = new CityRoute("workshop:" + approach + ":" + turn, approach, turn, points, 46f, exit);
            var direction = turn < 0 ? NeonEuropeanRoadNetwork.Turn.Left : turn > 0 ? NeonEuropeanRoadNetwork.Turn.Right : NeonEuropeanRoadNetwork.Turn.Straight;
            route.TrafficMovement = NeonEuropeanRoadNetwork.FindMovement(NeonEuropeanRoadNetwork.Shared,
                new Vector3(Center.x, SurfaceY, Center.z), (points[1] - points[0]).normalized, direction);
            if (route.TrafficMovement == null) throw new InvalidOperationException("Pilot movement is absent from the shared traffic rules: " + route.Id);
            return route;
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

        // Checks current loaded physics, rather than accepting map polygons as roads.
        // It rejects non-road-height ground, steep ground, holes and obstacles in
        // a conservative car-sized envelope; the driving system must recheck at use.
        public bool GroundReady(Vector3 p, bool requireClearance = false)
        {
            int hitCount = Physics.RaycastNonAlloc(p + Vector3.up * 5f, Vector3.down, groundHits, 10f, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            // A full buffer may omit a closer obstruction or road surface.
            if (hitCount >= groundHits.Length) return false;
            Collider ground = null; float bestY = float.NegativeInfinity;
            for (int i = 0; i < hitCount; i++)
            {
                var hit = groundHits[i];
                if (hit.collider == null || IsDynamic(hit.collider) || hit.normal.y < .9f) continue;
                if (Mathf.Abs(hit.point.y - p.y) > .35f || hit.point.y <= bestY) continue;
                ground = hit.collider; bestY = hit.point.y;
            }
            if (ground == null) return false;
            // These are the existing original, procedural and baked workshop
            // carriageway collider names. Ground, sidewalks and roofs must not
            // make a missing road look drivable.
            string groundName = ground.gameObject.name;
            if (groundName != "Road" && groundName != "Original workshop road" && !groundName.StartsWith("Roads ", StringComparison.Ordinal)) return false;
            if (!requireClearance) return true;
            int obstacleCount = Physics.OverlapBoxNonAlloc(new Vector3(p.x, bestY + 1.02f, p.z), new Vector3(.95f, .98f, .95f), obstacleHits, Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            if (obstacleCount >= obstacleHits.Length) return false;
            for (int i = 0; i < obstacleCount; i++)
            {
                var obstacle = obstacleHits[i];
                if (obstacle == null || obstacle == ground || IsDynamic(obstacle)) continue;
                if (obstacle.bounds.max.y <= bestY + .035f) continue;
                return false;
            }
            return true;
        }
        private static bool IsDynamic(Collider collider)
        {
            // Vehicles use rigidbodies and pedestrians use CharacterController;
            // they belong to local obstacle avoidance, not road availability.
            return collider.attachedRigidbody != null || collider.GetComponentInParent<CharacterController>() != null;
        }
        public bool Validate(out string reason)
        {
            if (Routes.Count != 12) { reason = "Pilot requires twelve routes."; return false; }
            foreach (var route in Routes)
            {
                if (route == null || route.Points == null || route.Points.Length < 2 || route.StopDistance <= 0f || route.ExitDistance <= route.StopDistance || route.ExitDistance >= route.Length)
                { reason = "Invalid pilot route metadata."; return false; }
                int samples = Mathf.CeilToInt(route.Length / 1.5f);
                for (int i = 0; i <= samples; i++)
                {
                    float d = route.Length * i / samples;
                    Vector3 p = route.Sample(d), right = Vector3.Cross(Vector3.up, route.Tangent(d));
                    if (!GroundReady(p, true) || !GroundReady(p + right * .75f, true) || !GroundReady(p - right * .75f, true))
                    { reason = "Unloaded, obstructed or unsuitable ground on " + route.Id + " at " + d.ToString("F1") + " m."; return false; }
                }
            }
            reason = null; return true;
        }
    }
}
