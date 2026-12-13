using System;
using System.Collections.Generic;

namespace NeonDistrict.CityBuild
{
    // Engine-independent geometry used by the real Editor baker. This permits
    // targeted tests without importing a second Unity project or its assets.
    public static class CityPaintGeometry
    {
        public readonly struct Point
        {
            public readonly double x, z;
            public Point(double x, double z) { this.x = x; this.z = z; }
        }
        public static double Cross(Point a, Point b, Point p) => (b.x - a.x) * (p.z - a.z) - (b.z - a.z) * (p.x - a.x);
        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        static void Validate(IReadOnlyList<Point> points)
        {
            if (points == null) throw new ArgumentNullException(nameof(points));
            foreach (var p in points) if (!Finite(p.x) || !Finite(p.z)) throw new ArgumentException("Finite world coordinates required");
        }
        public static double SignedArea(IReadOnlyList<Point> polygon)
        {
            Validate(polygon); double area = 0;
            for (int i = 1; i + 1 < polygon.Count; i++) area += Cross(polygon[0], polygon[i], polygon[i + 1]);
            return area * .5;
        }
        public static List<Point> ClipToConvex(IReadOnlyList<Point> polygon, IReadOnlyList<Point> clip)
        {
            Validate(polygon); Validate(clip); var current = new List<Point>(polygon);
            double area = SignedArea(clip); if (clip.Count < 3 || Math.Abs(area) < 1e-12) return new List<Point>();
            double sign = area >= 0 ? 1 : -1;
            for (int edge = 0; edge < clip.Count && current.Count >= 3; edge++)
            {
                Point a = clip[edge], b = clip[(edge + 1) % clip.Count]; var next = new List<Point>();
                Point previous = current[current.Count - 1]; double old = Cross(a, b, previous) * sign;
                foreach (var p in current)
                {
                    double value = Cross(a, b, p) * sign;
                    bool oldInside = old >= -1e-9, inside = value >= -1e-9;
                    if (oldInside != inside)
                    {
                        double t = old / (old - value);
                        next.Add(new Point(previous.x + t * (p.x - previous.x), previous.z + t * (p.z - previous.z)));
                    }
                    if (inside) next.Add(p);
                    previous = p; old = value;
                }
                current = next;
            }
            return current;
        }
        public static List<Point> ClipToTriangle(IReadOnlyList<Point> polygon, Point a, Point b, Point c) =>
            ClipToConvex(polygon, new[] { a, b, c });
        public static double PlaneHeight(Point p, Point a, double ay, Point b, double by, Point c, double cy)
        {
            Validate(new[] { p, a, b, c });
            if (!Finite(ay) || !Finite(by) || !Finite(cy)) throw new ArgumentException("Finite surface heights required");
            double denominator = Cross(a, b, c);
            if (Math.Abs(denominator) < 1e-12) throw new ArgumentException("Nondegenerate source triangle required");
            return ay + Cross(a, p, c) / denominator * (by - ay) + Cross(a, b, p) / denominator * (cy - ay);
        }
        static bool BoundsOverlap(IReadOnlyList<Point> a, IReadOnlyList<Point> b)
        {
            double ax0 = double.PositiveInfinity, az0 = ax0, bx0 = ax0, bz0 = ax0;
            double ax1 = double.NegativeInfinity, az1 = ax1, bx1 = ax1, bz1 = ax1;
            foreach (var p in a) { ax0 = Math.Min(ax0, p.x); ax1 = Math.Max(ax1, p.x); az0 = Math.Min(az0, p.z); az1 = Math.Max(az1, p.z); }
            foreach (var p in b) { bx0 = Math.Min(bx0, p.x); bx1 = Math.Max(bx1, p.x); bz0 = Math.Min(bz0, p.z); bz1 = Math.Max(bz1, p.z); }
            return Math.Min(ax1, bx1) - Math.Max(ax0, bx0) > 1e-9 && Math.Min(az1, bz1) - Math.Max(az0, bz0) > 1e-9;
        }
        public static bool ProvesCompleteCoverage(IReadOnlyList<Point> original, IReadOnlyList<IReadOnlyList<Point>> pieces, out string reason)
        {
            reason = null; Validate(original);
            if (pieces == null) throw new ArgumentNullException(nameof(pieces));
            double expected = Math.Abs(SignedArea(original)), sum = 0;
            if (expected < 1e-8) { reason = "degenerate paint footprint"; return false; }
            var nonempty = new List<IReadOnlyList<Point>>();
            foreach (var piece in pieces)
            {
                double area = Math.Abs(SignedArea(piece)); if (piece.Count < 3 || area < 1e-9) continue;
                double inside = Math.Abs(SignedArea(ClipToConvex(piece, original)));
                if (Math.Abs(area - inside) > Math.Max(1e-8, area * 1e-8)) { reason = "support polygon escapes paint footprint"; return false; }
                sum += area; nonempty.Add(piece);
            }
            if (Math.Abs(sum - expected) > Math.Max(.00001, expected * .000001))
            { reason = "paint footprint has missing or duplicate asphalt coverage"; return false; }
            // Equal total area alone is insufficient: a gap and a duplicated
            // patch can cancel. Verify the actual clipped pieces are disjoint.
            for (int i = 0; i < nonempty.Count; i++) for (int j = i + 1; j < nonempty.Count; j++)
            {
                if (!BoundsOverlap(nonempty[i], nonempty[j])) continue;
                double overlap = Math.Abs(SignedArea(ClipToConvex(nonempty[i], nonempty[j])));
                if (overlap > Math.Max(1e-8, expected * 1e-8)) { reason = "overlapping asphalt patches cannot certify paint support"; return false; }
            }
            return nonempty.Count > 0;
        }
    }
}
