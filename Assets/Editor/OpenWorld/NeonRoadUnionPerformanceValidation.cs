#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

// Read-only exact-output regression. The reference below retains the previous
// cell-by-cell Contains classification, independently of the optimized sweep.
public static class NeonRoadUnionPerformanceValidation
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;
    const string Evidence = "Projektmaterial/Grafik-Performance-20261104/RoadUnionParity.txt";
    static readonly Type RoadType = typeof(NeonOpenWorldRoads);
    static readonly Type RectType = RoadType.GetNestedType("RectXZ", BindingFlags.NonPublic);
    static readonly MethodInfo Union = RoadType.GetMethod("MakeUnionMesh", Hidden);
    static int cases;
    static long vertices;
    static double referenceMs, optimizedMs;

    struct Rectangle
    {
        public float x0, z0, x1, z1;
        public bool Contains(float x, float z) => x > x0 && x < x1 && z > z0 && z < z1;
    }

    public static void Run()
    {
        cases = 0; vertices = 0; referenceMs = optimizedMs = 0;
        Directory.CreateDirectory(Path.GetDirectoryName(Evidence));
        try
        {
            object roads = RoadType.GetMethod("GetRoadRects", Hidden).Invoke(null, null);
            object reserved = RoadType.GetMethod("GetReservedRects", Hidden).Invoke(null, null);
            object yellow = RoadType.GetMethod("GetYellowMarkingRects", Hidden).Invoke(null, null);
            List<Rectangle> roadRects = Read(roads), reservedRects = Read(reserved), yellowRects = Read(yellow);
            MethodInfo markings = RoadType.GetMethod("GetMarkingRects", Hidden);
            for (int x = 0; x < NeonOpenWorldRoads.GridSize; x++)
            for (int z = 0; z < NeonOpenWorldRoads.GridSize; z++)
            {
                float minX = NeonOpenWorldRoads.WorldMin + x * NeonOpenWorldRoads.ChunkSize;
                float minZ = NeonOpenWorldRoads.WorldMin + z * NeonOpenWorldRoads.ChunkSize;
                Compare($"surface {x},{z}", roads, roadRects, reserved, reservedRects, minX, minZ, true);
                object white = markings.Invoke(null, new object[] { minX, minZ });
                Compare($"white {x},{z}", white, Read(white), reserved, reservedRects, minX, minZ, false);
                Compare($"yellow {x},{z}", yellow, yellowRects, reserved, reservedRects, minX, minZ, false);
            }
            // Duplicate cuts, touching edges, holes, narrow rejected cells and
            // reversed/zero rectangles exercise strict midpoint comparisons.
            var random = new System.Random(743019);
            for (int test = 0; test < 32; test++)
            {
                IList includes = NewRectangles(), excludes = NewRectangles();
                Add(includes, 0, 0, 1000, 1000);
                Add(includes, 0, 0, 1000, 1000);
                Add(excludes, 100, 100, 200, 200);
                Add(excludes, 200, 100, 300, 200);
                Add(excludes, 500, 0, 500.0005f, 1000);
                for (int i = 0; i < 24; i++)
                {
                    float x0 = random.Next(-100, 1001), z0 = random.Next(-100, 1001);
                    float width = random.Next(-10, 301), depth = random.Next(-10, 301);
                    Add(i < 12 ? includes : excludes, x0, z0, x0 + width, z0 + depth);
                }
                Compare("synthetic " + test, includes, Read(includes), excludes, Read(excludes), 0, 0, (test & 1) == 0);
            }
            string result = $"ROAD UNION EXACT PARITY PASS: {cases} meshes (100 chunks x surface/white/yellow plus 32 boundary/overlap cases); {vertices} ordered vertices; exact positions, UVs, triangle indices, normals, tangents, bounds and index format. Reference={referenceMs:F3}ms; optimized={optimizedMs:F3}ms. No scene/assets saved.";
            File.WriteAllText(Evidence, result + Environment.NewLine); Debug.Log(result);
        }
        catch (Exception error)
        {
            File.WriteAllText(Evidence, "ROAD UNION EXACT PARITY FAIL\n" + error); throw;
        }
    }

    static IList NewRectangles() => (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(RectType));
    static void Add(IList rectangles, float x0, float z0, float x1, float z1) =>
        rectangles.Add(Activator.CreateInstance(RectType, new object[] { x0, z0, x1, z1 }));
    static List<Rectangle> Read(object rectangles)
    {
        var result = new List<Rectangle>();
        FieldInfo x0 = RectType.GetField("x0"), z0 = RectType.GetField("z0"), x1 = RectType.GetField("x1"), z1 = RectType.GetField("z1");
        foreach (object rectangle in (IEnumerable)rectangles)
            result.Add(new Rectangle { x0 = (float)x0.GetValue(rectangle), z0 = (float)z0.GetValue(rectangle), x1 = (float)x1.GetValue(rectangle), z1 = (float)z1.GetValue(rectangle) });
        return result;
    }

    static void Compare(string label, object source, List<Rectangle> includes, object omitted, List<Rectangle> excludes, float minX, float minZ, bool subdivide)
    {
        Mesh expected = null, actual = null;
        try
        {
            float height = NeonOpenWorldRoads.RoadHeight + (subdivide ? 0 : .003f);
            long start = Stopwatch.GetTimestamp();
            expected = Reference(includes, excludes, minX, minZ, height, subdivide);
            referenceMs += Milliseconds(start); start = Stopwatch.GetTimestamp();
            actual = (Mesh)Union.Invoke(null, new object[] { source, omitted, minX, minZ, height, "Road union validation", subdivide });
            optimizedMs += Milliseconds(start);
            Equal(expected.vertices, actual.vertices, label + " vertices");
            Equal(expected.uv, actual.uv, label + " UVs");
            Equal(expected.triangles, actual.triangles, label + " triangles");
            Equal(expected.normals, actual.normals, label + " normals");
            Equal(expected.tangents, actual.tangents, label + " tangents");
            if (expected.indexFormat != actual.indexFormat || !expected.bounds.Equals(actual.bounds))
                throw new InvalidOperationException(label + " bounds/index format differ");
            cases++; vertices += actual.vertexCount;
        }
        finally
        {
            if (expected != null) UnityEngine.Object.DestroyImmediate(expected);
            if (actual != null) UnityEngine.Object.DestroyImmediate(actual);
        }
    }
    static double Milliseconds(long start) => (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
    static void Equal<T>(T[] expected, T[] actual, string label)
    {
        if (expected.Length != actual.Length) throw new InvalidOperationException(label + " count differs: " + expected.Length + " / " + actual.Length);
        for (int i = 0; i < expected.Length; i++)
            if (!EqualityComparer<T>.Default.Equals(expected[i], actual[i])) throw new InvalidOperationException(label + " differs at " + i);
    }

    // Previous production algorithm, deliberately kept in editor validation.
    static Mesh Reference(List<Rectangle> includes, List<Rectangle> excludes, float minX, float minZ, float height, bool subdivide)
    {
        float maxX = minX + NeonOpenWorldRoads.ChunkSize, maxZ = minZ + NeonOpenWorldRoads.ChunkSize;
        var active = new List<Rectangle>();
        var cutsX = new List<float> { minX, maxX };
        var cutsZ = new List<float> { minZ, maxZ };
        if (subdivide)
        {
            for (float x = minX + 200f; x < maxX; x += 200f) cutsX.Add(x);
            for (float z = minZ + 200f; z < maxZ; z += 200f) cutsZ.Add(z);
        }
        foreach (Rectangle rect in includes)
        {
            if (rect.x1 <= minX || rect.x0 >= maxX || rect.z1 <= minZ || rect.z0 >= maxZ) continue;
            active.Add(rect); AddCuts(rect);
        }
        foreach (Rectangle rect in excludes)
            if (rect.x1 > minX && rect.x0 < maxX && rect.z1 > minZ && rect.z0 < maxZ) AddCuts(rect);
        cutsX.Sort(); cutsZ.Sort();
        var positions = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
        for (int x = 0; x + 1 < cutsX.Count; x++)
        for (int z = 0; z + 1 < cutsZ.Count; z++)
        {
            float x0 = cutsX[x], x1 = cutsX[x + 1], z0 = cutsZ[z], z1 = cutsZ[z + 1];
            if (x1 - x0 < .001f || z1 - z0 < .001f) continue;
            float cx = (x0 + x1) * .5f, cz = (z0 + z1) * .5f;
            bool inside = false;
            foreach (Rectangle rectangle in active) if (rectangle.Contains(cx, cz)) { inside = true; break; }
            if (!inside) continue;
            foreach (Rectangle rectangle in excludes) if (rectangle.Contains(cx, cz)) { inside = false; break; }
            if (!inside) continue;
            int index = positions.Count;
            positions.Add(new Vector3(x0 - minX, height, z0 - minZ));
            positions.Add(new Vector3(x0 - minX, height, z1 - minZ));
            positions.Add(new Vector3(x1 - minX, height, z1 - minZ));
            positions.Add(new Vector3(x1 - minX, height, z0 - minZ));
            uv.Add(new Vector2(x0 / 3f, z0 / 3f)); uv.Add(new Vector2(x0 / 3f, z1 / 3f));
            uv.Add(new Vector2(x1 / 3f, z1 / 3f)); uv.Add(new Vector2(x1 / 3f, z0 / 3f));
            triangles.Add(index); triangles.Add(index + 1); triangles.Add(index + 2);
            triangles.Add(index); triangles.Add(index + 2); triangles.Add(index + 3);
        }
        var mesh = new Mesh { name = "Road union reference", indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(positions); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals(); if (subdivide) mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;

        void AddCuts(Rectangle rect)
        {
            cutsX.Add(Mathf.Clamp(rect.x0, minX, maxX)); cutsX.Add(Mathf.Clamp(rect.x1, minX, maxX));
            cutsZ.Add(Mathf.Clamp(rect.z0, minZ, maxZ)); cutsZ.Add(Mathf.Clamp(rect.z1, minZ, maxZ));
        }
    }
}
#endif
