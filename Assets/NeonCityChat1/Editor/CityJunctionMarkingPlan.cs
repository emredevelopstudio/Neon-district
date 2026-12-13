#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonDistrict.CityBuild.Editor
{
    // Offline only. Branches come from real source-line intersections; the
    // planner never creates or moves a road, a building or a plant.
    public static class CityJunctionMarkingPlan
    {
        public sealed class Arm
        {
            public NeonExactRoadLayout.Segment segment;
            public Vector2 direction;
            public float available;
        }
        public sealed class Node
        {
            public string id, district;
            public Vector2 center;
            public readonly List<Arm> arms = new List<Arm>();
        }
        public sealed class Feature
        {
            public string id, nodeId, district, sourceLine, kind;
            public Vector2 center;
            public readonly List<Vector2[]> polygons = new List<Vector2[]>();
            public readonly List<Vector2[]> sidewalkLandings = new List<Vector2[]>();
        }
        static double Cross(Vector2 a, Vector2 b) => (double)a.x * b.y - (double)a.y * b.x;
        public static bool Intersection(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out Vector2 point)
        {
            Vector2 ab = b - a, cd = d - c; double denominator = Cross(ab, cd);
            point = default;
            if (Math.Abs(denominator) < .000001) return false;
            double t = Cross(c - a, cd) / denominator, u = Cross(c - a, ab) / denominator;
            if (t < -.0000001 || t > 1.0000001 || u < -.0000001 || u > 1.0000001) return false;
            point = new Vector2((float)(a.x + t * ab.x), (float)(a.y + t * ab.y)); return true;
        }
        static bool Eligible(NeonExactRoadLayout.Segment s) =>
            (s.Line.Class == NeonMasterPlan.RoadClass.Residential || s.Line.Class == NeonMasterPlan.RoadClass.Minor || s.Line.Class == NeonMasterPlan.RoadClass.Main);
        static bool Urban(string area) => area == "Innenstadt" || area == "Westend" || area == "Südstadt" || area == "Sonnenhöhe" ||
            area.Contains("Neon-West") || area.Contains("Neon-Ost") || area.Contains("Neo-West") || area.Contains("Neo-Ost") ||
            area.Contains("Gewerbepark") || area.Contains("Industrie") || area.Contains("Hafen") || area.Contains("Logistik") || area == "Neon Ridge";
        static float Distance(Vector2 p, Vector2 a, Vector2 b)
        { var d = b - a; return (p - (a + d * Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(.000001f, d.sqrMagnitude)))).magnitude; }
        static void AddArm(Node node, NeonExactRoadLayout.Segment segment, Vector2 endpoint)
        {
            Vector2 delta = endpoint - node.center; float length = delta.magnitude;
            if (length < .05f) return;
            var direction = delta / length;
            foreach (var old in node.arms)
                if (Vector2.Dot(old.direction, direction) > .995f)
                {
                    if (segment.Width == old.segment.Width && length > old.available) { old.available = length; old.segment = segment; }
                    return;
                }
            node.arms.Add(new Arm { segment = segment, direction = direction, available = length });
        }
        public static List<Feature> Build(out List<Node> acceptedNodes)
        {
            var layout = NeonExactRoadLayout.Shared; var plan = NeonMasterPlan.Load();
            var eligible = new List<NeonExactRoadLayout.Segment>();
            var highways = new List<NeonExactRoadLayout.Segment>();
            foreach (var s in layout.Segments) { if (Eligible(s)) eligible.Add(s); if (s.Line.Class == NeonMasterPlan.RoadClass.Motorway) highways.Add(s); }
            var nodes = new List<Node>();
            for (int i = 0; i < eligible.Count; i++) for (int j = i + 1; j < eligible.Count; j++)
            {
                var a = eligible[i]; var b = eligible[j];
                if (ReferenceEquals(a.Line, b.Line) || !a.Bounds.Overlaps(b.Bounds) ||
                    Mathf.Abs(Vector2.Dot((a.B - a.A).normalized, (b.B - b.A).normalized)) > .93f ||
                    !Intersection(a.A, a.B, b.A, b.B, out Vector2 p)) continue;
                string area = plan.AreaName(p); if (!Urban(area) || !NeonWorldBounds.Playable(p)) continue;
                bool protectedNode = false;
                foreach (var h in highways) if (Distance(p, h.A, h.B) < h.Width * .5f + 24) { protectedNode = true; break; }
                foreach (var circle in NeonExactRoundabouts.Definitions) if (circle.Reserve.Contains(p)) { protectedNode = true; break; }
                if (protectedNode) continue;
                Node node = null; foreach (var n in nodes) if ((n.center - p).sqrMagnitude < .05f * .05f) { node = n; break; }
                if (node == null) { node = new Node { center = p, district = area, id = "native-junction:" + a.Id + ":" + b.Id }; nodes.Add(node); }
                AddArm(node, a, a.A); AddArm(node, a, a.B); AddArm(node, b, b.A); AddArm(node, b, b.B);
            }
            var features = new List<Feature>(); acceptedNodes = new List<Node>();
            foreach (var node in nodes)
            {
                if (node.arms.Count < 3) continue;
                // Closely spaced junctions require a separately designed
                // compound layout. Never overlap crossings in a narrow block.
                bool compound = false;
                foreach (var other in nodes) if (!ReferenceEquals(other, node) && other.arms.Count >= 3 && (other.center - node.center).sqrMagnitude < 32 * 32) { compound = true; break; }
                if (compound) continue;
                bool any = false;
                for (int armIndex = 0; armIndex < node.arms.Count; armIndex++)
                {
                    var arm = node.arms[armIndex]; float width = arm.segment.Width;
                    if (width < 6 || width > 20 || arm.segment.SidewalkWidth < 1) continue;
                    float edge = 0;
                    foreach (var other in node.arms)
                    {
                        float sine = Mathf.Abs((float)Cross(arm.direction, other.direction));
                        if (sine > .35f) edge = Mathf.Max(edge, other.segment.Width * .5f / sine);
                    }
                    bool through = false;
                    foreach (var other in node.arms) if (Vector2.Dot(arm.direction, other.direction) < -.995f) through = true;
                    if (!CityMarkingPlacement.TryCreate(new CityPaintGeometry.Point(node.center.x,node.center.y),
                        new CityPaintGeometry.Point(arm.direction.x,arm.direction.y), width,edge,arm.available,arm.segment.SidewalkWidth,through,
                        out var placement,out _)) continue;
                    Vector2 center = new Vector2((float)placement.crossingCenter.x,(float)placement.crossingCenter.z);
                    var crossing = new Feature { id = node.id + "/arm/" + armIndex + "/crosswalk", nodeId = node.id, district = node.district,
                        sourceLine = arm.segment.Line.Id, kind = "crosswalk", center = center };
                    foreach (var polygon in placement.stripes) crossing.polygons.Add(ToUnity(polygon));
                    foreach (var polygon in placement.sidewalkLandings) crossing.sidewalkLandings.Add(ToUnity(polygon));
                    features.Add(crossing); any = true;
                    if (placement.arrow.Count == 0) continue;
                    // Right-hand traffic: inbound lane is left of the outward
                    // arm direction. Only straight-through arms get an arrow.
                    Vector2 arrowCenter = new Vector2((float)placement.arrowCenter.x,(float)placement.arrowCenter.z);
                    var arrow = new Feature { id = node.id + "/arm/" + armIndex + "/arrow", nodeId = node.id, district = node.district,
                        sourceLine = arm.segment.Line.Id, kind = "straight-arrow", center = arrowCenter };
                    foreach (var polygon in placement.arrow) arrow.polygons.Add(ToUnity(polygon));
                    features.Add(arrow);
                }
                if (any) acceptedNodes.Add(node);
            }
            return features;
        }
        static Vector2[] ToUnity(CityPaintGeometry.Point[] points)
        { var output=new Vector2[points.Length];for(int i=0;i<points.Length;i++) output[i]=new Vector2((float)points[i].x,(float)points[i].z);return output; }
    }
}
#endif
