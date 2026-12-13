using System;
using System.Collections.Generic;
using P = NeonDistrict.CityBuild.CityPaintGeometry.Point;

namespace NeonDistrict.CityBuild
{
    // Candidate pigment positions only. Source road coordinates stay intact;
    // the Editor still has to prove real asphalt AND sidewalk support.
    public static class CityMarkingPlacement
    {
        public sealed class Approach
        {
            public P crossingCenter, arrowCenter, inbound;
            public readonly List<P[]> stripes = new List<P[]>();
            public readonly List<P[]> sidewalkLandings = new List<P[]>();
            public readonly List<P[]> arrow = new List<P[]>();
        }
        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static P Move(P p, P d, double distance) => new P(p.x + d.x * distance, p.z + d.z * distance);
        static P[] Rect(P center, P across, P along, double width, double length) => new[] {
            Move(Move(center,across,-width*.5),along,-length*.5), Move(Move(center,across,width*.5),along,-length*.5),
            Move(Move(center,across,width*.5),along,length*.5), Move(Move(center,across,-width*.5),along,length*.5) };
        public static bool TryCreate(P node, P outward, double width, double junctionEdge, double available, double sidewalkWidth,
            bool straightExists, out Approach result, out string reason)
        {
            result = null; reason = null;
            foreach (double v in new[] { node.x, node.z, outward.x, outward.z, width, junctionEdge, available, sidewalkWidth })
                if (!Finite(v)) { reason = "nonfinite source approach"; return false; }
            double magnitude = Math.Sqrt(outward.x * outward.x + outward.z * outward.z);
            if (magnitude < 1e-8 || width < 6 || width > 20 || sidewalkWidth < 1.2 || junctionEdge < 0)
            { reason = "incompatible road/sidewalk approach"; return false; }
            var along = new P(outward.x / magnitude, outward.z / magnitude); var right = new P(along.z, -along.x);
            double station = junctionEdge + 3.25;
            if (available < station + 3) { reason = "insufficient source segment length"; return false; }
            var a = new Approach { crossingCenter = Move(node, along, station), inbound = new P(-along.x, -along.z) };
            int count = (int)Math.Floor(width - .8);
            for (int i = 0; i < count; i++) a.stripes.Add(Rect(Move(a.crossingCenter, right, i - (count - 1) * .5), right, along, .5, 3.5));
            // Landings stay beyond the asphalt edge and inside the declared
            // sidewalk. Missing/cut sidewalk meshes reject the WHOLE crossing.
            for (int side = -1; side <= 1; side += 2)
                a.sidewalkLandings.Add(Rect(Move(a.crossingCenter, right, side * (width * .5 + .55)), right, along, .7, 3.5));
            if (straightExists && available >= station + 17)
            {
                a.arrowCenter = Move(Move(node, along, station + 11), right, -width * .25);
                a.arrow.Add(Rect(Move(a.arrowCenter, a.inbound, -.55), right, a.inbound, .22, 2.5));
                a.arrow.Add(new[] { Move(Move(a.arrowCenter,a.inbound,.7),right,-.72), Move(a.arrowCenter,a.inbound,2.1), Move(Move(a.arrowCenter,a.inbound,.7),right,.72) });
            }
            result = a; return true;
        }
    }
}
