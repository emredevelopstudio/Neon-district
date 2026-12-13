#if UNITY_EDITOR
using System;
using UnityEngine;

// Tests only the optional planar-wall building block, not a complete LOD,
// image quality, performance, gameplay, or streaming.
public static class NeonPhase44PlanarWallValidation
{
    private const string Catalogue = "Phase4Facade/modular_urban_apartments_facade_1k";
    public static void Run()
    {
        var source = Resources.Load<GameObject>(Catalogue);
        if (source == null) throw new InvalidOperationException("PHASE44 WALL FAIL: catalogue unavailable");
        var instance = UnityEngine.Object.Instantiate(source);
        string[] names = { "wall_standard_standard_01", "wall_door_centered_small_01",
            "wall_window_centered_small_01", "wall_window_centered_large_01", "wall_window_centered_double_01" };
        try
        {
            foreach (string name in names)
            {
                Transform part = null;
                foreach (var candidate in instance.GetComponentsInChildren<Transform>(true))
                    if (candidate.name == name) { part = candidate; break; }
                var filter = part == null ? null : part.GetComponentInChildren<MeshFilter>(true);
                var original = filter == null ? null : filter.sharedMesh;
                if (!NeonPhase44PlanarWallReducer.TryReduce(original, out Mesh reduced, out string reason))
                    throw new InvalidOperationException("PHASE44 WALL FAIL: " + name + ": " + reason);
                try
                {
                    int before = original.GetTriangles(0).Length / 3, after = reduced.GetTriangles(0).Length / 3;
                    float originalArea = Area(original), reducedArea = Area(reduced);
                    if (after >= before || Mathf.Abs(originalArea - reducedArea) > .002f)
                        throw new InvalidOperationException("PHASE44 WALL FAIL: area or triangle count " + name);
                    Bounds bounds = original.bounds;
                    int samples = 0;
                    for (int x = 0; x < 29; x++) for (int y = 0; y < 29; y++)
                    {
                        var point = new Vector2(Mathf.Lerp(bounds.min.x, bounds.max.x, (x + .37f) / 29f),
                            Mathf.Lerp(bounds.min.y, bounds.max.y, (y + .61f) / 29f));
                        if (Covered(original, point) != Covered(reduced, point))
                            throw new InvalidOperationException("PHASE44 WALL FAIL: outline/opening mismatch " + name + " at " + point);
                        samples++;
                    }
                    Debug.Log($"PHASE44 WALL PASS: {name}; triangles={before}->{after}; area={originalArea:F5}->{reducedArea:F5}; coverageSamples={samples}; no visual/FPS/LOD approval");
                }
                finally { UnityEngine.Object.DestroyImmediate(reduced); }
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(instance); }
    }
    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    private static float Area(Mesh mesh)
    {
        Vector3[] v = mesh.vertices; int[] triangles = mesh.GetTriangles(0); float sum = 0f;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = v[triangles[i]], b = v[triangles[i + 1]], c = v[triangles[i + 2]];
            sum += Mathf.Abs(Cross(new Vector2(b.x - a.x, b.y - a.y), new Vector2(c.x - a.x, c.y - a.y))) * .5f;
        }
        return sum;
    }
    private static bool Covered(Mesh mesh, Vector2 point)
    {
        Vector3[] v = mesh.vertices; int[] triangles = mesh.GetTriangles(0);
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector2 a = v[triangles[i]], b = v[triangles[i + 1]], c = v[triangles[i + 2]];
            float ab = Cross(b - a, point - a), bc = Cross(c - b, point - b), ca = Cross(a - c, point - c);
            if ((ab >= -1e-6f && bc >= -1e-6f && ca >= -1e-6f) ||
                (ab <= 1e-6f && bc <= 1e-6f && ca <= 1e-6f)) return true;
        }
        return false;
    }
}
#endif
