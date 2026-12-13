using System.Collections.Generic;
using UnityEngine;

public static partial class OpenWorldLandscape
{
    private static void BuildRegionalHousingWalks(Transform chunk, List<Frontage> homes)
    {
        if (homes.Count == 0) return;
        var paving = new NeonPilotBatch(chunk, "Wohnstraße Gehweg", NeonLandscapeSurface.Paving);
        homes.Sort((a, b) => a.Station.CompareTo(b.Station));
        for (int index = 0; index < homes.Count; index++)
        {
            Frontage site = homes[index];
            float first = site.Station - 37f, last = site.Station + 37f;
            for (int next = index + 1; next < homes.Count; next++)
            {
                Frontage neighbour = homes[next];
                if (neighbour.Station - site.Station > 360f) break;
                if (neighbour.RoadX != site.RoadX || neighbour.Side != site.Side) continue;
                last = neighbour.Station - 37f;
                break;
            }
            for (float from = first; from < last; from += 2f)
            {
                float to = Mathf.Min(last, from + 2f);
                float mid = (from + to) * .5f;
                if (Mathf.Abs(mid - Mathf.Round(mid / 1000f) * 1000f) < 18f ||
                    MeetsDriveway(homes, site, from, to)) continue;
                Vector3 a = Point(site, 10.85f, from), b = Point(site, 12.75f, from);
                Vector3 c = Point(site, 12.75f, to), d = Point(site, 10.85f, to);
                Vector3 p = (a + b + c + d) * .25f;
                if (NeonPhase5A2RegionalRoads.Distance(p.x, p.z) < 14f ||
                    NeonOpenWorldRoads.ConnectorDistance(p.x, p.z) < 15f ||
                    NeonPhase5AIntegration.RoadClearance(p.x, p.z) < 8f ||
                    NeonPhase5A3Highway.Clearance(p.x, p.z) < 12f ||
                    NeonPhase5A3ResidentialRoads.Clearance(p.x, p.z) < 7f ||
                    NeonPhase5A3MountainRoad.Distance(p.x, p.z) < 16f) continue;
                paving.UpQuad(a, b, c, d);
            }
        }
        var renderer = paving.Finish(false);
        if (renderer != null)
            renderer.gameObject.AddComponent<MeshCollider>().sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;

        static bool MeetsDriveway(List<Frontage> plots, Frontage site, float from, float to)
        {
            foreach (Frontage home in plots)
                if (home.RoadX == site.RoadX && home.Side == site.Side && from < home.Station + 8f && to > home.Station - 8f)
                    return true;
            return false;
        }

        static Vector3 Point(Frontage site, float across, float z)
        {
            float x = site.RoadX + site.Side * across;
            float lift = .1f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(7f, 15f, across));
            return new Vector3(x, GroundSurfaceHeight(x, z) + lift, z);
        }
    }

    private static void BuildRegionalLandscapeStrips(Transform chunk, int chunkX, int chunkZ)
    {
        if (IsCityChunk(chunkX, chunkZ)) return;
        float west = WorldMin + chunkX * ChunkSize, south = WorldMin + chunkZ * ChunkSize;
        string district = FindDistrict(west + 500f, south + 500f).Name;
        bool farming = district is "Coast" or "Suburbs" or "Highway" or "Motorsport";
        bool wooded = district is "Forest" or "Mountains";
        if (!farming && !wooded) return;

        // One or two short field boundaries per kilometre tile. Small stands
        // of trees are rendered with the shared instance bank.
        var fence = new NeonPilotBatch(chunk, "Weidezäune am Feldrand", NeonCity50Materials.Get("Wood"));
        var trees = new List<Matrix4x4>(8);
        int seed = chunkX * 13 + chunkZ * 7;
        for (int side = 0; side < 2; side++)
        {
            bool vertical = ((seed + side) & 1) == 0;
            int inward = ((seed + side * 5) & 2) == 0 ? 1 : -1;
            float axis = (vertical ? west : south) + (inward < 0 ? ChunkSize : 0);
            if (Mathf.Abs(axis) >= -WorldMin) continue;
            float first = (vertical ? south : west) + 125f + (seed * 71 + side * 360) % 680;
            float setback = wooded ? 37f : 30f + (seed % 5) * 1.5f;
            Vector3 previous = Point(first);
            bool previousClear = Clear(previous), previousPostPlaced = false;
            for (int post = 1; post <= 17; post++)
            {
                Vector3 point = Point(first + post * 5f);
                bool clear = Clear(point);
                if (clear && previousClear && Mathf.Abs(point.y - previous.y) < 2.2f)
                {
                    if (farming)
                    {
                        if (!previousPostPlaced) fence.Box(previous + Vector3.up * .43f, new Vector3(.14f, 1.08f, .14f));
                        fence.Box(point + Vector3.up * .43f, new Vector3(.14f, 1.08f, .14f));
                        for (int rail = 1; rail <= 2; rail++)
                        {
                            Vector3 p = previous + Vector3.up * (.31f * rail + .11f);
                            Vector3 q = point + Vector3.up * (.31f * rail + .11f);
                            Vector3 strip = Vector3.up * .105f;
                            fence.Quad(p, p - strip, q - strip, q);
                            fence.Quad(q, q - strip, p - strip, p);
                        }
                    }
                    if ((post + seed) % (wooded ? 4 : 7) == 0)
                    {
                        Vector3 tree = point + (vertical ? Vector3.right : Vector3.forward) * inward * 5f;
                        tree.y = GroundSurfaceHeight(tree.x, tree.z);
                        if (Clear(tree)) trees.Add(Matrix4x4.TRS(tree, Quaternion.Euler(0, seed * 19 + post * 47, 0),
                            Vector3.one * (.57f + ((seed + post * 3) % 6) * .051f)));
                    }
                }
                previousPostPlaced = clear && previousClear && Mathf.Abs(point.y - previous.y) < 2.2f;
                previous = point;
                previousClear = clear;
            }

            Vector3 Point(float along)
            {
                float off = setback + Mathf.Sin((along - first) * .037f) * 1.4f;
                float x = vertical ? axis + inward * off : along;
                float z = vertical ? along : axis + inward * off;
                return new Vector3(x, GroundSurfaceHeight(x, z), z);
            }
        }
        fence.Finish(false);
        if (Application.isPlaying && trees.Count > 0)
        {
            var owner = new GameObject("Feldrand- und Waldsaumgruppen");
            owner.transform.SetParent(chunk, false);
            NeonNaturePresentation.RegisterCityTreeInstances(owner.transform, trees, shortLods: true);
        }

        static bool Clear(Vector3 p) => !RegionalFrontageOccupies(p.x, p.z, 13f) && !NeonDestinations.Reserves(p.x, p.z, 8f) &&
            NeonOpenWorldRoads.ConnectorDistance(p.x, p.z) >= 25f &&
            NeonPhase5A2RegionalRoads.Distance(p.x, p.z) >= 24f &&
            NeonPhase5AIntegration.RoadClearance(p.x, p.z) >= 12f &&
            NeonPhase5A3Highway.Clearance(p.x, p.z) >= 18f &&
            NeonPhase5A3ResidentialRoads.Clearance(p.x, p.z) >= 14f &&
            NeonPhase5A3MountainRoad.Distance(p.x, p.z) >= 24f &&
            !NeonRingSite.Contains(p, 24f);
    }
}
