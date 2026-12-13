#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Read-only batch check: generated test objects exist only in an unsaved scene.
public static class NeonOpenWorldValidation
{
    private static readonly List<string> Errors = new List<string>();
    private static int roadSamples;
    private static int seamVertices;
    private static int underpassSamples;

    [MenuItem("Neon District/Open World/Strassen und Grenzen pruefen")]
    public static void Run()
    {
        Errors.Clear(); roadSamples = 0; seamVertices = 0; underpassSamples = 0;
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        var car = UnityEngine.Object.FindFirstObjectByType<PrototypeCarController>();
        var camera = UnityEngine.Object.FindFirstObjectByType<PrototypeFollowCamera>();
        var streamer = UnityEngine.Object.FindFirstObjectByType<NeonWorldStreamer>();
        Require(car != null && car.GetComponent<Rigidbody>() != null, "Car/controller/rigidbody missing");
        Require(car != null && car.wheels != null && car.wheels.Length == 4 && Array.TrueForAll(car.wheels, w => w != null && w.collider != null), "Four wheel colliders required");
        Require(car != null && car.GetComponent<PrototypeDrivingHUD>() != null && car.GetComponent<PrototypeTimeTrial>() != null, "HUD or time trial missing");
        Require(camera != null && car != null && camera.target == car.transform, "Follow camera target missing");
        Require(GameObject.Find("Garage floor") != null && GameObject.Find("Garage floor").GetComponent<Collider>() != null, "Workshop floor collider missing");
        var oldRoad = GameObject.Find("Original workshop road");
        Require(oldRoad != null && oldRoad.GetComponent<Collider>() != null, "Original workshop road collider missing");
        Require(streamer != null && car != null && streamer.player == car.transform && streamer.roadMaterial != null && streamer.groundMaterial != null && streamer.treeBarkMaterial != null && streamer.treeFoliageMaterial != null && streamer.buildingMaterial != null && streamer.windowMaterial != null && streamer.cityConcreteMaterial != null && streamer.cityDarkMaterial != null && streamer.cityAccentMaterial != null && streamer.markingMaterial != null, "Streamer references missing");
        if (streamer == null || streamer.roadMaterial == null || streamer.groundMaterial == null || streamer.treeBarkMaterial == null || streamer.treeFoliageMaterial == null || streamer.buildingMaterial == null || streamer.windowMaterial == null || streamer.cityConcreteMaterial == null || streamer.cityDarkMaterial == null || streamer.cityAccentMaterial == null || streamer.markingMaterial == null)
            throw new InvalidOperationException("Open-world scene is missing streamer materials; see Unity log.");

        var root = new GameObject("TEMP validation, do not save");
        var terrain = new MeshFilter[10, 10];
        for (int x = 0; x < 10; x++) for (int z = 0; z < 10; z++)
        {
            var tile = new GameObject("Validation chunk " + x + "," + z);
            tile.transform.SetParent(root.transform, false);
            GameObject landscape = OpenWorldLandscape.Generate(tile.transform, x, z, streamer.groundMaterial, streamer.treeBarkMaterial, streamer.treeFoliageMaterial, streamer.buildingMaterial, streamer.windowMaterial);
            var ground = landscape.transform.Find("Ground");
            Require(ground != null, "Ground missing at " + x + "," + z);
            if (ground != null)
            {
                terrain[x, z] = ground.GetComponent<MeshFilter>();
                var collider = ground.GetComponent<MeshCollider>();
                Require(terrain[x, z] != null && terrain[x, z].sharedMesh != null && collider != null && collider.sharedMesh == terrain[x, z].sharedMesh, "Ground mesh/collider mismatch at " + x + "," + z);
            }
            var road = NeonOpenWorldRoads.BuildChunk(tile.transform, x, z, streamer.roadMaterial, streamer.markingMaterial);
            if (OpenWorldLandscape.IsCityChunk(x, z))
                NeonCityBuildings.Build(tile.transform, x, z, streamer.buildingMaterial, streamer.cityConcreteMaterial, streamer.windowMaterial, streamer.cityDarkMaterial, streamer.cityAccentMaterial);
            var filter = road.GetComponent<MeshFilter>();
            var roadCollider = road.GetComponent<MeshCollider>();
            Require(filter != null && filter.sharedMesh != null && roadCollider != null && roadCollider.sharedMesh == filter.sharedMesh, "Road mesh/collider mismatch at " + x + "," + z);
            if (filter != null && filter.sharedMesh != null)
                CheckRoadTriangleEdges(filter.sharedMesh, x, z);
            if (x == 6 && z == 6)
            {
                Transform connector = road.transform.Find("Roads curved connector");
                Require(connector != null, "Curved connector missing");
                if (connector != null)
                {
                    var curveFilter = connector.GetComponent<MeshFilter>();
                    var curveCollider = connector.GetComponent<MeshCollider>();
                    Require(curveFilter != null && curveFilter.sharedMesh != null &&
                        curveFilter.sharedMesh.triangles.Length > 0 && curveCollider != null &&
                        curveCollider.sharedMesh == curveFilter.sharedMesh, "Curved connector mesh/collider mismatch");
                    if (curveFilter != null && curveFilter.sharedMesh != null)
                        CheckRoadTriangleEdges(curveFilter.sharedMesh, x, z);
                }
            }
        }
        Physics.SyncTransforms();
        CheckTerrainSeams(terrain);
        CheckTerrainSurface(terrain);
        CheckRoads();
        CheckCurve();
        CheckMotorwayUnderpasses();
        Debug.Log("OPEN WORLD VALIDATION: " + (Errors.Count == 0 ? "PASS" : "FAIL") + "; 100 chunks; " + seamVertices + " terrain border vertex pairs; " + roadSamples + " road ray samples; " + underpassSamples + " underpass probes; errors=" + Errors.Count);
        foreach (string error in Errors) Debug.LogError("OPEN WORLD VALIDATION: " + error);
        // The scene is never saved: generated validation objects do not touch the authored scene.
        if (Errors.Count != 0) throw new InvalidOperationException("Open world validation failed with " + Errors.Count + " error(s); see log.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition && Errors.Count < 100) Errors.Add(message);
    }

    private static void CheckTerrainSeams(MeshFilter[,] terrain)
    {
        // Generator makes a square regular grid; infer its side instead of assuming resolution.
        for (int x = 0; x < 10; x++) for (int z = 0; z < 10; z++)
        {
            if (terrain[x,z] == null || terrain[x,z].sharedMesh == null) continue;
            if (x < 9) CompareEdge(terrain[x,z], terrain[x+1,z], true, x, z);
            if (z < 9) CompareEdge(terrain[x,z], terrain[x,z+1], false, x, z);
        }
    }

    private static void CompareEdge(MeshFilter a, MeshFilter b, bool xEdge, int x, int z)
    {
        if (b == null || b.sharedMesh == null) { Require(false, "Missing neighbouring ground at " + x + "," + z); return; }
        Vector3[] va = a.sharedMesh.vertices, vb = b.sharedMesh.vertices;
        Vector3[] na = a.sharedMesh.normals, nb = b.sharedMesh.normals;
        int side = Mathf.RoundToInt(Mathf.Sqrt(va.Length));
        if (side * side != va.Length || vb.Length != va.Length || na.Length != va.Length || nb.Length != vb.Length)
        { Require(false, "Terrain grid shape mismatch at " + x + "," + z); return; }
        for (int i = 0; i < side; i++)
        {
            int ia = xEdge ? i * side + side - 1 : (side - 1) * side + i;
            int ib = xEdge ? i * side : i;
            Vector3 pa = a.transform.TransformPoint(va[ia]), pb = b.transform.TransformPoint(vb[ib]);
            seamVertices++;
            if (Vector3.Distance(pa, pb) > .002f || Vector3.Distance(na[ia], nb[ib]) > .002f)
            { Require(false, "Terrain seam mismatch at " + x + "," + z + " vertex " + i); return; }
        }
    }

    private static void CheckTerrainSurface(MeshFilter[,] terrain)
    {
        // Sample both triangles of grid cells using the collider as independent
        // evidence for the height used when placing landscape objects.
        for (int x = 0; x < 10; x++) for (int z = 0; z < 10; z++)
        {
            if (terrain[x, z] == null) continue;
            var ground = terrain[x, z].GetComponent<MeshCollider>();
            if (ground == null) continue;
            Vector3 origin = terrain[x, z].transform.position;
            foreach (Vector2 local in new[] { new Vector2(127f, 133f), new Vector2(133f, 137f), new Vector2(517f, 523f), new Vector2(523f, 537f) })
            {
                float wx = origin.x + local.x, wz = origin.z + local.y;
                RaycastHit hit;
                bool found = ground.Raycast(new Ray(new Vector3(wx, 1000f, wz), Vector3.down), out hit, 2000f);
                Require(found && Mathf.Abs(hit.point.y - OpenWorldLandscape.GroundSurfaceHeight(wx, wz)) < .01f,
                    "Terrain surface height differs from collider at " + x + "," + z + " / " + local);
            }
            Transform trees = terrain[x, z].transform.parent.Find("Workshop-style trees/Tree trunks");
            if (trees == null) continue;
            MeshFilter trunks = trees.GetComponent<MeshFilter>();
            if (trunks == null || trunks.sharedMesh == null) continue;
            Vector3[] vertices = trunks.sharedMesh.vertices;
            // Each eight-sided trunk contributes 18 vertices; opposite bottom
            // vertices give its centre regardless of trunk radius.
            for (int i = 0; i + 8 < vertices.Length; i += 18)
            {
                Vector3 center = trees.TransformPoint((vertices[i] + vertices[i + 8]) * .5f);
                RaycastHit hit;
                bool found = ground.Raycast(new Ray(center + Vector3.up * 1000f, Vector3.down), out hit, 2000f);
                Require(found && Mathf.Abs(center.y - hit.point.y) < .01f,
                    "Tree base differs from terrain at " + x + "," + z + " / " + center);
            }
        }
    }

    private static void CheckRoadTriangleEdges(Mesh mesh, int x, int z)
    {
        Vector3[] vertices = mesh.vertices;
        int[] triangles = mesh.triangles;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
            if ((a - b).sqrMagnitude > 499f * 499f || (b - c).sqrMagnitude > 499f * 499f || (c - a).sqrMagnitude > 499f * 499f)
            {
                Require(false, "Road triangle edge exceeds 499 m at chunk " + x + "," + z);
                return;
            }
        }
    }
    private static void CheckRoads()
    {
        // The centre lines run on all internal kilometre boundaries. Probe both lanes
        // every 100 m, with points immediately either side of each chunk boundary.
        for (int line = -4000; line <= 4000; line += 1000)
        for (int along = -4999; along <= 4999; along += 100)
        foreach (float offset in new[] { -3.5f, 3.5f })
        {
            SampleRoad(line + offset, along);
            // The workshop reserve removes the central horizontal road deliberately.
            if (!(line == 0 && Math.Abs(along) < 100)) SampleRoad(along, line + offset);
        }
        for (int boundary = -4000; boundary <= 4000; boundary += 1000)
        for (int line = -4000; line <= 4000; line += 1000)
        foreach (float side in new[] { -.1f, .1f })
        foreach (float lane in new[] { -3.5f, 3.5f })
        {
            SampleRoad(line + lane, boundary + side);
            if (!(line == 0 && Math.Abs(boundary + side) < 100)) SampleRoad(boundary + side, line + lane);
        }
        // Cover almost the full 14 m width at both bypass-to-grid junctions.
        // The central exclusion formerly cut half of each bypass at z=0..7.
        foreach (float xCenter in new[] { -100f, 100f })
        foreach (float offset in new[] { -6f, -3.5f, 0f, 3.5f, 6f })
        foreach (float z in new[] { .5f, 3.5f, 6.5f, 7.5f, 12f })
            SampleRoad(xCenter + offset, z);
        foreach (float x in new[] { -106f, -100f, -94f, 94f, 100f, 106f })
        foreach (float z in new[] { -6f, -3.5f, 0f, 3.5f, 6f })
            SampleRoad(x, z);
        // Exact transition at z=70 and the three sides of the garage bypass.
        foreach (float lane in new[] { -3.5f, 3.5f })
        {
            foreach (float z in new[] { -60.1f, -59.9f, 69.9f, 70.1f, 100f }) SampleRoad(lane, z);
            for (int z = 8; z <= 100; z += 4) { SampleRoad(-100 + lane, z); SampleRoad(100 + lane, z); }
            for (int x = -100; x <= 100; x += 4) SampleRoad(x, 100 + lane);
        }
    }

    private static void CheckCurve()
    {
        var lanes = NeonOpenWorldRoads.GetLaneSegments(6, 6);
        // The chunk has four existing grid-lane segments plus 128 pairs.
        Require(lanes.Count == 260, "Curved connector must supply 256 lane segments");
        if (lanes.Count == 260)
        {
            Vector3 center = new Vector3(1500f, NeonOpenWorldRoads.RoadHeight, 1500f);
            for (int i = 0; i < 128; i++)
            {
                var forward = lanes[4 + i * 2];
                var reverse = lanes[5 + i * 2];
                Require(forward.direction == 1 && reverse.direction == -1,
                    "Incorrect curved lane direction at segment " + i);
                Require(Mathf.Abs(Vector3.Distance(forward.start, center) - 496.5f) < .01f &&
                        Mathf.Abs(Vector3.Distance(forward.end, center) - 496.5f) < .01f &&
                        Mathf.Abs(Vector3.Distance(reverse.start, center) - 503.5f) < .01f &&
                        Mathf.Abs(Vector3.Distance(reverse.end, center) - 503.5f) < .01f,
                    "Incorrect curved lane position at segment " + i);
                if (i > 0)
                    Require(Vector3.Distance(lanes[4 + (i - 1) * 2].end, forward.start) < .01f &&
                            Vector3.Distance(lanes[5 + (i - 1) * 2].start, reverse.end) < .01f,
                        "Disconnected curved lane segments at " + i);
            }
            Require(Vector3.Distance(lanes[4].start, new Vector3(1500f, NeonOpenWorldRoads.RoadHeight, 1003.5f)) < .01f &&
                    Vector3.Distance(lanes[258].end, new Vector3(1003.5f, NeonOpenWorldRoads.RoadHeight, 1500f)) < .01f &&
                    Vector3.Distance(lanes[259].start, new Vector3(996.5f, NeonOpenWorldRoads.RoadHeight, 1500f)) < .01f &&
                    Vector3.Distance(lanes[5].end, new Vector3(1500f, NeonOpenWorldRoads.RoadHeight, 996.5f)) < .01f,
                "Curved lane endpoints or travel directions incorrect");
        }
        // At half-segment positions sample the full 14 m width (1 m edge margin),
        // including both future lane centres. Raycasts detect terrain or objects
        // obscuring the curve as well as missing colliders.
        for (int i = 0; i < 128; i++)
        {
            float angle = -Mathf.PI * .5f - (i + .5f) * Mathf.PI * .5f / 128f;
            foreach (float offset in new[] { -6f, -3.5f, 0f, 3.5f, 6f })
            {
                float r = 500f + offset;
                SampleRoad(1500f + Mathf.Cos(angle) * r, 1500f + Mathf.Sin(angle) * r);
            }
        }
        // Probe immediately on each side of the curve/grid clipping boundary.
        float cross = 1500f - Mathf.Sqrt(500f * 500f - 493f * 493f);
        foreach (float side in new[] { -.1f, .1f })
        {
            SampleRoad(cross, 1007f + side);
            SampleRoad(1007f + side, cross);
        }
        foreach (float offset in new[] { -6f, -3.5f, 0f, 3.5f, 6f })
        {
            SampleRoad(1500f, 1000f + offset);
            SampleRoad(1000f + offset, 1500f);
        }
    }

    // Upward ray hits the actual downward-facing deck collider. No allowance is
    // made for any obstruction within the 4.5 m clearance above the lower road.
    private static bool HasClearUnderpass(float x, float z, NeonPhase5A3HighwayOwner expected)
    {
        bool underside = false, blocked = false;
        float baseY = NeonOpenWorldRoads.RoadHeight;
        foreach (RaycastHit hit in Physics.RaycastAll(new Vector3(x, baseY + .06f, z), Vector3.up, 12f))
        {
            if (hit.collider == null || hit.collider.GetComponentInParent<PrototypeCarController>() != null) continue;
            if (hit.point.y - baseY < 4.5f) blocked = true;
            if (hit.collider.name == "Motorway supports" &&
                hit.collider.GetComponentInParent<NeonPhase5A3HighwayOwner>() == expected &&
                hit.point.y - baseY >= 4.5f) underside = true;
        }
        return underside && !blocked;
    }

    private static void CheckMotorwayUnderpasses()
    {
        foreach (float axis in new[] { -2000f, -1000f, 0f, 1000f })
        foreach (float lane in new[] { -3.5f, 3.5f })
        foreach (float across in new[] { -8f, -4f, 0f, 4f, 8f })
        {
            float x = axis + lane, z = NeonPhase5A3Highway.CenterZ(x) + across;
            NeonPhase5A3HighwayOwner owner = null;
            foreach (RaycastHit hit in Physics.RaycastAll(new Vector3(x, NeonOpenWorldRoads.RoadHeight + .06f, z), Vector3.up, 12f))
                if (hit.collider != null && hit.collider.name == "Motorway supports")
                { owner = hit.collider.GetComponentInParent<NeonPhase5A3HighwayOwner>(); if (owner != null) break; }
            underpassSamples++;
            Require(owner != null && HasClearUnderpass(x, z, owner),
                "Missing or obstructed motorway underside at x=" + x + ", z=" + z);
        }
    }
    private static void SampleRoad(float x, float z)
    {
        roadSamples++;
        RaycastHit[] hits = Physics.RaycastAll(new Vector3(x, 1000f, z), Vector3.down, 2000f);
        bool roadFound = false;
        foreach (RaycastHit hit in hits)
        {
            bool generated = hit.collider.gameObject.name.StartsWith("Roads ", StringComparison.Ordinal);
            bool original = hit.collider.gameObject.name == "Original workshop road";
            if ((generated || original) && Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .03f)
                roadFound = true;
            else if (hit.point.y > NeonOpenWorldRoads.RoadHeight + .03f &&
                     hit.collider.GetComponentInParent<PrototypeCarController>() == null)
            {
                var bridge = hit.collider.GetComponentInParent<NeonPhase5A3HighwayOwner>();
                // This exception applies only to the specific upper carriageway
                // and only after measuring its own physical underside from below.
                bool safeDeck = hit.collider.name == "Motorway carriageways and ramps" && bridge != null &&
                    hit.point.y - NeonOpenWorldRoads.RoadHeight >= 4.5f && HasClearUnderpass(x, z, bridge);
                if (!safeDeck)
                    Require(false, "Road obstruction " + hit.collider.name + " near x=" + x + ", z=" + z + ", y=" + hit.point.y);
            }
        }
        if (!roadFound) Require(false, "Missing road collider near x=" + x + ", z=" + z);
    }
}
#endif






