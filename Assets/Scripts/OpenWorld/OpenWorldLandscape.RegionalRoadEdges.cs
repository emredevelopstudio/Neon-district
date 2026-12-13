using UnityEngine;

public static partial class OpenWorldLandscape
{
    private static void BuildRegionalRoadEdges(Transform chunk, int chunkX, int chunkZ)
    {
        const float tileSize = NeonOpenWorldRoads.ChunkSize;
        const float halfRoad = NeonOpenWorldRoads.RoadWidth * .5f;
        const float stripeOffset = halfRoad - .48f;
        const float postOffset = halfRoad + 1.3f;
        float west = NeonOpenWorldRoads.WorldMin + chunkX * tileSize;
        float south = NeonOpenWorldRoads.WorldMin + chunkZ * tileSize;
        var lines = new NeonPilotBatch(chunk, "Regional road edge lines", NeonRoadSurface.WhitePaint);
        var posts = new NeonPilotBatch(chunk, "Regional road delineators", NeonCity40.Material("PlasterCream"));
        var bands = new NeonPilotBatch(chunk, "Regional delineator black panels", NeonCity40.Material("MetalDark"));

        AddSide(true, west, south, 1);
        AddSide(true, west + tileSize, south, -1);
        AddSide(false, south, west, 1);
        AddSide(false, south + tileSize, west, -1);
        lines.Finish(false);
        posts.Finish(false);
        bands.Finish(false);

        void AddSide(bool vertical, float axis, float start, int side)
        {
            // A kilometre axis is owned by the chunk on each side. End the
            // lines before grid crossings and keep the inner city treatments.
            if (Mathf.Abs(axis) >= -NeonOpenWorldRoads.WorldMin ||
                (Mathf.Abs(axis) <= tileSize && Mathf.Abs(start + tileSize * .5f) < tileSize)) return;

            float lineEnd = start + tileSize - 24f;
            float first = start + 24f;
            bool previousClear = Clear(first, stripeOffset);
            for (float from = first; from < lineEnd; from += 8f)
            {
                float to = Mathf.Min(from + 8f, lineEnd);
                bool nextClear = Clear(to, stripeOffset);
                bool clearSpan = previousClear && nextClear;
                previousClear = nextClear;
                if (!clearSpan || UsesExistingEdgeLines(from, to) ||
                    NeonPhase5A2RegionalRoads.LegacyPaintAtPort(axis, from, to, vertical) ||
                    NeonPhase5A3Highway.LegacyPaintAtRamp(axis, from, to, vertical)) continue;

                const float paintHeight = NeonOpenWorldRoads.RoadHeight + .003f;
                lines.UpQuad(Point(from, stripeOffset - .062f, paintHeight), Point(to, stripeOffset - .062f, paintHeight),
                    Point(to, stripeOffset + .062f, paintHeight), Point(from, stripeOffset + .062f, paintHeight));
            }

            for (float along = start + 50f; along <= start + tileSize - 50f; along += 50f)
            {
                if (!Clear(along, postOffset) ||
                    NeonPhase5A2RegionalRoads.LegacyPaintAtPort(axis, along - 8f, along + 8f, vertical) ||
                    NeonPhase5A3Highway.LegacyPaintAtRamp(axis, along - 8f, along + 8f, vertical)) continue;

                Vector3 foot = Point(along, postOffset, 0f);
                foot.y = GroundSurfaceHeight(foot.x, foot.z) - .035f;
                Vector3 size = vertical ? new Vector3(.18f, 1.05f, .13f) : new Vector3(.13f, 1.05f, .18f);
                posts.Box(foot + Vector3.up * .525f, size);
                bands.Box(foot + Vector3.up * .80f, new Vector3(size.x + .004f, .22f, size.z + .004f));
                Vector3 across = vertical ? Vector3.right : Vector3.forward;
                Vector3 tangent = vertical ? Vector3.forward : Vector3.right;
                Vector3 lensSize = vertical ? new Vector3(.063f, .122f, .009f) : new Vector3(.009f, .122f, .063f);
                posts.Box(foot + Vector3.up * .80f - tangent * .068f, lensSize);
                lensSize.y = .043f;
                posts.Box(foot + Vector3.up * .837f + tangent * .068f + across * .029f, lensSize);
                posts.Box(foot + Vector3.up * .762f + tangent * .068f - across * .029f, lensSize);
            }

            Vector3 Point(float along, float distance, float y) => vertical
                ? new Vector3(axis + side * distance, y, along)
                : new Vector3(along, y, axis + side * distance);

            bool UsesExistingEdgeLines(float from, float to)
            {
                foreach (var leg in NeonEastLink.Straights)
                    if (leg.Vertical == vertical && leg.Axis == axis && from < leg.End && to > leg.Start)
                        return true;
                return false;
            }

            bool Clear(float along, float distance)
            {
                Vector3 point = Point(along, distance, 0f);
                float x = point.x, z = point.z;
                bool driveway = LegacyRegionalLayout ? RegionalFrontageOccupies(x, z, 6f) : RegionalDrivewayAt(x, z);
                return !driveway && !NeonDestinations.DrivewayMouth(x, z) && !NeonWorldExpansionPlan.Occupies(x,z,.5f) &&
                    NeonOpenWorldRoads.ConnectorDistance(x, z) >= 16f && NeonPhase5A2RegionalRoads.Distance(x, z) >= 15f &&
                    NeonPhase5AIntegration.RoadClearance(x, z) >= 9f && NeonPhase5A3Highway.Clearance(x, z) >= 14f &&
                    NeonPhase5A3ResidentialRoads.Clearance(x, z) >= 9f && NeonPhase5A3MountainRoad.Distance(x, z) >= 18f &&
                    !NeonRingSite.Contains(point, 15f) && (point - NeonSuzukaCircuit.Entrance).sqrMagnitude > 48f * 48f;
            }
        }
    }
}
