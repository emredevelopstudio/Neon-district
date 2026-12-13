#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Temporary editor-only geometry and collision checks. Nothing is saved.
// Batch: -executeMethod NeonCityGeometryValidation.Run -quit
public static class NeonCityGeometryValidation
{
    private static readonly List<string> errors = new List<string>();
    private static readonly List<NeonCityBuildings.BuildingSite> sites = new List<NeonCityBuildings.BuildingSite>();
    private static int roadSamples, buildingProbes, sidewalkChunks;
    private static Transform carRoot;

    [MenuItem("Neon District/Open World/City-Strassen und Gebaeude pruefen")]
    public static void Run()
    {
        errors.Clear(); sites.Clear(); roadSamples = buildingProbes = sidewalkChunks = 0;
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        var streamer = UnityEngine.Object.FindFirstObjectByType<NeonWorldStreamer>();
        var car = UnityEngine.Object.FindFirstObjectByType<PrototypeCarController>();
        if (streamer == null || car == null) throw new InvalidOperationException("City check: streamer or car missing");
        carRoot = car.transform;
        var parent = new GameObject("CITY GEOMETRY TEST (temporary, never saved)");
        // Invoke the same chunk builder used by runtime streaming, without Play
        // mode or saving the scene. This checks actual landscape/roads/city wiring.
        var testStreamer = parent.AddComponent<NeonWorldStreamer>();
        testStreamer.enabled = false;
        testStreamer.player = streamer.player;
        testStreamer.roadMaterial = streamer.roadMaterial;
        testStreamer.groundMaterial = streamer.groundMaterial;
        testStreamer.treeBarkMaterial = streamer.treeBarkMaterial;
        testStreamer.treeFoliageMaterial = streamer.treeFoliageMaterial;
        testStreamer.buildingMaterial = streamer.buildingMaterial;
        testStreamer.windowMaterial = streamer.windowMaterial;
        testStreamer.cityConcreteMaterial = streamer.cityConcreteMaterial;
        testStreamer.cityDarkMaterial = streamer.cityDarkMaterial;
        testStreamer.cityAccentMaterial = streamer.cityAccentMaterial;
        testStreamer.markingMaterial = streamer.markingMaterial;
        var build = typeof(NeonWorldStreamer).GetMethod("Build", BindingFlags.NonPublic | BindingFlags.Instance);
        if (build == null) throw new InvalidOperationException("Runtime chunk builder missing");
        for (int z = 4; z <= 5; z++) for (int x = 4; x <= 5; x++)
        {
            build.Invoke(testStreamer, new object[] { x, z });
            Transform tile = parent.transform.Find($"Chunk {x:D2}-{z:D2}");
            Require(tile != null, "Runtime chunk missing " + x + "," + z);
            if (tile == null) continue;
            Transform road = tile.Find("Roads " + x + "," + z);
            Require(road != null && road.GetComponent<MeshCollider>() != null, "No road MeshCollider in " + x + "," + z);
            if (road != null) CheckGridMarkings(road);
            Transform sidewalk = road == null ? null : road.Find("City sidewalks and curbs");
            if (sidewalk != null && sidewalk.GetComponent<MeshCollider>() != null) sidewalkChunks++;
            else Require(false, "City sidewalk/collider missing in " + x + "," + z);
            Transform blocks = tile.Find("City blocks " + x + "," + z);
            Require(blocks != null, "City buildings not integrated for " + x + "," + z);
            if (blocks != null)
            {
                var buildingColliders = blocks.GetComponentsInChildren<MeshCollider>();
                Require(buildingColliders.Length > 0, "City building colliders missing in " + x + "," + z);
                foreach (var collider in buildingColliders)
                    Require(collider.sharedMesh != null && collider.sharedMesh.vertexCount > 0, "Missing building collider mesh " + collider.name);
            }
            sites.AddRange(NeonCityBuildings.GetSites(x, z));
        }
        Physics.SyncTransforms();
        CheckAxes();
        CheckTStreets();
        CheckSites();
        Debug.Log($"CITY GEOMETRY {(errors.Count == 0 ? "PASS" : "FAIL")}: 4 chunks, {roadSamples} road/edge ray samples, {sites.Count} building lots, {buildingProbes} building collision rays, {sidewalkChunks} sidewalk colliders; errors={errors.Count}");
        foreach (string error in errors) Debug.LogError("CITY GEOMETRY: " + error);
        if (errors.Count > 0) throw new InvalidOperationException("City geometry failed; see CITY GEOMETRY lines in log");
    }
    private static void CheckGridMarkings(Transform road)
    {
        Transform markings = road.Find("Lane markings");
        MeshFilter filter = markings != null ? markings.GetComponent<MeshFilter>() : null;
        Require(filter != null && filter.sharedMesh != null, "Grid lane markings missing under " + road.name);
        if (filter == null || filter.sharedMesh == null) return;
        Vector3[] vertices = filter.sharedMesh.vertices;
        Require(vertices.Length > 0 && vertices.Length % 4 == 0, "Unexpected grid-marking mesh under " + road.name);
        // MakeUnionMesh emits four vertices per painted rectangle. Check the
        // actual generated geometry, including the portions at chunk seams.
        for (int i = 0; i + 3 < vertices.Length; i += 4)
        {
            Vector3 a = markings.TransformPoint(vertices[i]);
            Vector3 b = markings.TransformPoint(vertices[i + 2]);
            float x0 = Mathf.Min(a.x, b.x), x1 = Mathf.Max(a.x, b.x);
            float z0 = Mathf.Min(a.z, b.z), z1 = Mathf.Max(a.z, b.z);
            foreach (int axis in new[] { -1000, 0, 1000 })
            foreach (int cross in new[] { -750, -500, -250, 250, 500, 750 })
            {
                bool vertical = x0 < axis + .2f && x1 > axis - .2f && z0 < cross + 18f && z1 > cross - 18f;
                bool horizontal = z0 < axis + .2f && z1 > axis - .2f && x0 < cross + 18f && x1 > cross - 18f;
                Require(!vertical && !horizontal, $"Grid paint crosses city junction ({axis},{cross}) under {road.name}");
            }
        }
    }

    private static void CheckAxes()
    {
        foreach (int axis in new[] {-750,-500,-250,250,500,750})
        {
            float half = Math.Abs(axis) == 500 ? 10f : 5f;
            for (float t = -975f; t <= 975f; t += 25f)
            {
                // Three lateral points confirm center and almost full width; at
                // the same time detect sidewalks/buildings above the road.
                foreach (float offset in new[] { -half + .3f, 0f, half - .3f })
                {
                    Road(axis + offset, t, "north-south axis " + axis);
                    Road(t, axis + offset, "east-west axis " + axis);
                }
            }
            // Samples either side of the 1 km seam ensure chunk ownership joins.
            foreach (float t in new[] { -.1f, .1f })
            {
                Road(axis, t, "north-south seam " + axis);
                Road(t, axis, "east-west seam " + axis);
            }
        }
    }
    private static void CheckTStreets()
    {
        foreach (int axis in new[] { -375, 375 })
            foreach (float z in new[] { 249.9f, 250.1f, 255f, 300f, 375f, 450f, 495f, 499.9f, 500.1f })
                foreach (float dx in new[] { -4.5f, 0f, 4.5f }) Road(axis + dx, z, "T street " + axis);
        foreach (int axis in new[] { -625, 625 })
            foreach (float z in new[] { -500.1f, -499.9f, -495f, -450f, -375f, -300f, -255f, -250.1f, -249.9f })
                foreach (float dx in new[] { -4.5f, 0f, 4.5f }) Road(axis + dx, z, "T street " + axis);
    }
    private static void Road(float x, float z, string label)
    {
        roadSamples++;
        bool found = false;
        foreach (var hit in Physics.RaycastAll(new Vector3(x, 100f, z), Vector3.down, 130f))
        {
            if (hit.collider == null || hit.collider.isTrigger || hit.collider.transform.IsChildOf(carRoot)) continue;
            if (hit.collider.name.StartsWith("Roads ", StringComparison.Ordinal) && Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .04f)
                found = true;
            else if (hit.point.y > NeonOpenWorldRoads.RoadHeight + .025f)
                Require(false, $"{label}: obstructing {hit.collider.name} at ({x:F1},{z:F1}), y={hit.point.y:F2}");
        }
        Require(found, $"{label}: missing asphalt collider at ({x:F1},{z:F1})");
    }
    private static void CheckSites()
    {
        Require(sites.Count > 0, "No city building sites returned");
        int[] axes = { -1000, -750, -500, -250, 0, 250, 500, 750, 1000 };
        for (int i = 0; i < sites.Count; i++)
        {
            var s = sites[i];
            foreach (int axis in axes)
            {
                float half = Mathf.Abs(axis) == 500 ? 10f : (axis == 0 || Mathf.Abs(axis) == 1000 ? 7f : 5f);
                Require(Mathf.Abs(s.center.x - axis) - s.width * .5f > half,
                    $"Building lot overlaps x road {axis}: {s.center}");
                Require(Mathf.Abs(s.center.y - axis) - s.depth * .5f > half,
                    $"Building lot overlaps z road {axis}: {s.center}");
            }
            CheckInfill(s, -375, 250, 500); CheckInfill(s, 375, 250, 500);
            CheckInfill(s, -625, -500, -250); CheckInfill(s, 625, -500, -250);
            for (int j = i + 1; j < sites.Count; j++)
            {
                var b = sites[j];
                if (Mathf.Abs(s.center.x - b.center.x) < (s.width + b.width) * .5f - .01f &&
                    Mathf.Abs(s.center.y - b.center.y) < (s.depth + b.depth) * .5f - .01f)
                    Require(false, $"Overlapping building lots {s.center} and {b.center}");
            }
            // Probe exterior facade towards the building, requiring a genuine
            // generated building collider, not ground or a decorative window.
            float outwardExtent = s.front.x != 0 ? s.width * .5f : s.depth * .5f;
            Vector2 origin2 = s.center + s.front * (outwardExtent + 2f);
            float ground = OpenWorldLandscape.GroundHeight(s.center.x, s.center.y);
            var origin = new Vector3(origin2.x, ground + 2f, origin2.y);
            var direction = new Vector3(-s.front.x, 0f, -s.front.y);
            bool found = false;
            foreach (var hit in Physics.RaycastAll(origin, direction, 4f))
                if (hit.collider != null && hit.collider.name.StartsWith("City ", StringComparison.Ordinal) && hit.collider.name.Contains("buildings")) { found = true; break; }
            buildingProbes++;
            Require(found, $"Building facade collider missing at {s.center} ({s.kind})");
        }
    }
    private static void CheckInfill(NeonCityBuildings.BuildingSite s, float x, float z0, float z1)
    {
        if (s.center.y + s.depth * .5f > z0 && s.center.y - s.depth * .5f < z1)
            Require(Mathf.Abs(s.center.x - x) - s.width * .5f > 5f, $"Building lot overlaps T street {x}: {s.center}");
    }
    private static void Require(bool ok, string message)
    {
        if (!ok && errors.Count < 100) errors.Add(message);
    }
}
#endif
