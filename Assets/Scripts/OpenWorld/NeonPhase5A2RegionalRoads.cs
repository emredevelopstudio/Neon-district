using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Four chunk-owned regional bypasses joining existing kilometre axes.
/// Centerlines include the shared portions in legacy roads; only the interior
/// surfaces are emitted. Endpoints are geometric ports, not validated AI turns.
/// </summary>
public static class NeonPhase5A2RegionalRoads
{
    public const float Radius = 500f;
    public const float Width = NeonOpenWorldRoads.RoadWidth;
    public const int Segments = 128;

    public sealed class Road
    {
        public readonly string Id, Region;
        public readonly int ChunkX, ChunkZ;
        public readonly Vector2 Center;
        public readonly bool NorthEast;
        public readonly float FirstParameter;
        public readonly IReadOnlyList<Vector3> Centerline;
        internal Road(string id, string region, int x, int z, bool northEast)
        {
            Id = id; Region = region; ChunkX = x; ChunkZ = z; NorthEast = northEast;
            Center = new Vector2(NeonOpenWorldRoads.WorldMin + (x + .5f) * 1000f,
                                 NeonOpenWorldRoads.WorldMin + (z + .5f) * 1000f);
            FirstParameter=id==NeonMotorsportTurningHead.RoadId&&NeonMotorsportTurningHead.Enabled?NeonMotorsportTurningHead.TieParameter:0;
            var points = new Vector3[Segments + 1];
            for (int i = 0; i <= Segments; i++) points[i] = Point(Mathf.Lerp(FirstParameter,1,i/(float)Segments), Radius);
            Centerline = Array.AsReadOnly(points);
        }
        public Vector3 Point(float t, float radius = Radius)
        {
            float angle = (NorthEast ? 90f - 90f * t : -90f - 90f * t) * Mathf.Deg2Rad;
            return new Vector3(Center.x + Mathf.Cos(angle) * radius, NeonOpenWorldRoads.RoadHeight,
                               Center.y + Mathf.Sin(angle) * radius);
        }
        public float NewCenterlineLength => Mathf.Max(0,Radius * ((1-FirstParameter)*Mathf.PI*.5f - (FirstParameter>0?1:2)*Mathf.Acos((Radius-Width*.5f)/Radius)));
    }
    private static readonly IReadOnlyList<Road> roads = Array.AsReadOnly(new[] {
        new Road("p5a2:coast", "Coast", 0, 2, true),
        new Road("p5a2:forest", "Forest", 2, 8, false),
        new Road("p5a2:motorsport", "Motorsport", 7, 1, false),
        new Road("p5a2:airport", "Airport", 8, 5, false),
        new Road(NeonEastLink.CityCurve, "Ostzubringer Stadt", 8, 4, true),
        new Road(NeonEastLink.SuzukaCurve, "Ostzubringer Suzuka", 9, 3, false)
    });
    public static IReadOnlyList<Road> Roads => roads;
    public static Road ForChunk(int x, int z)
    { foreach (var road in roads) if (road.ChunkX == x && road.ChunkZ == z) return road; return null; }

    /// <summary>Distance to finite world-space centreline, including its legacy overlap.</summary>
    public static float Distance(float x, float z)
    {
        float best = float.PositiveInfinity;
        foreach (var road in roads)
        {
            float dx = x - road.Center.x, dz = z - road.Center.y;
            // The adjacent grid is already flat at each boundary. Keep grading
            // for these curves inside the owner cells, including cached Ring land.
            if (NeonEastLink.IsConnector(road.Id) && (Mathf.Abs(dx) > 500f || Mathf.Abs(dz) > 500f)) continue;
            if (Mathf.Abs(dx) > 700f || Mathf.Abs(dz) > 700f) continue;
            if (road.NorthEast ? dx >= 0f && dz >= 0f : dx <= 0f && dz <= 0f)
                best = Mathf.Min(best, Mathf.Abs(Mathf.Sqrt(dx * dx + dz * dz) - Radius));
            else
            {
                Vector3 a = road.Point(0f), b = road.Point(1f);
                float ax = x - a.x, az = z - a.z, bx = x - b.x, bz = z - b.z;
                best = Mathf.Min(best, Mathf.Sqrt(Mathf.Min(ax * ax + az * az, bx * bx + bz * bz)));
            }
        }
        return best;
    }

    /// <summary>Blank old centre dashes around tangential merge/diverge sections.</summary>
    public static bool LegacyPaintAtPort(float axis, float start, float end, bool vertical)
    {
        foreach (var road in roads) for (int endpoint = 0; endpoint < 2; endpoint++)
        {
            if(road.FirstParameter>0&&endpoint==0)continue;
            Vector3 p = road.Point(endpoint);
            float across = vertical ? p.x : p.z, along = vertical ? p.z : p.x;
            // Only the axis on which this endpoint actually lies is affected.
            float aligned = Mathf.Round(across / 1000f) * 1000f;
            if (Mathf.Abs(across - aligned) < .01f && Mathf.Abs(axis - across) < .01f &&
                start < along + 110f && end > along - 110f) return true;
        }
        return false;
    }

    /// <summary>Build under the existing road root at its chunk origin.</summary>
    public static void BuildChunk(Transform parent, int x, int z, Material asphalt, Material marking)
    {
        Road road = ForChunk(x, z); if (road == null) return;
        asphalt = NeonRoadSurface.Shared;
        var root = new GameObject("Regional road " + road.Region);
        root.transform.SetParent(parent, false);
        var owner = root.AddComponent<NeonPhase5A2RegionalMeshOwner>();
        owner.surface = MakeMesh(road, false);
        root.AddComponent<MeshFilter>().sharedMesh = owner.surface;
        root.AddComponent<MeshRenderer>().sharedMaterial = asphalt;
        root.AddComponent<MeshCollider>().sharedMesh = owner.surface;
        if(road.Id==NeonMotorsportTurningHead.RoadId&&NeonMotorsportTurningHead.Enabled)NeonMotorsportTurningHead.Build(parent,road);
        if (marking != null)
        {
            owner.paint = MakeMesh(road, true);
            var child = new GameObject("Regional markings"); child.transform.SetParent(root.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = owner.paint;
            child.AddComponent<MeshRenderer>().sharedMaterial = marking;
        }
    }

    private static Mesh MakeMesh(Road road, bool paint)
    {
        float x0 = NeonOpenWorldRoads.WorldMin + road.ChunkX * 1000f;
        float z0 = NeonOpenWorldRoads.WorldMin + road.ChunkZ * 1000f;
        var vertices = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
        if (paint)
        {
            // Leave the shared approaches free of markings across merging lanes.
            for (int i = 20; i < Segments - 20; i++)
                if ((i / 2) % 2 == 0) AddStrip(i, Radius, .10f);
            // Use the existing edge treatment on every regional bypass. The
            // tangent merge approaches retain their original unpainted area.
            // A protected comparison flag reproduces the prior four curves.
            bool originalEdges = NeonSaveSystem.IsDiagnosticRun &&
                Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-regional-edges-before") >= 0;
            if (!originalEdges || NeonEastLink.IsConnector(road.Id))
                for (int i = 19; i < Segments - 19; i++)
                {
                    AddStrip(i, Radius - 5.75f, .08f);
                    AddStrip(i, Radius + 5.75f, .08f);
                }
        }
        else
            for (int i = 0; i < Segments; i++) AddStrip(i, Radius, Width * .5f);

        var mesh = new Mesh { name = paint ? "Regional road markings" : "Regional road surface" };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        return mesh;

        void AddStrip(int i, float centerRadius, float half)
        {
            float a = i / (float)Segments, b = (i + 1) / (float)Segments;
            if(b<=road.FirstParameter)return;a=Mathf.Max(a,road.FirstParameter);
            Vector3 pa = road.Point(a, centerRadius + half), pb = road.Point(b, centerRadius + half);
            Vector3 pc = road.Point(b, centerRadius - half), pd = road.Point(a, centerRadius - half);
            var poly = new List<Vector2> { new Vector2(pa.x,pa.z), new Vector2(pb.x,pb.z), new Vector2(pc.x,pc.z), new Vector2(pd.x,pd.z) };
            if (road.NorthEast) { poly = Clip(poly, x0 + 1000f - 7f, true, false); poly = Clip(poly, z0 + 1000f - 7f, false, false); }
            else { poly = Clip(poly, x0 + 7f, true, true); poly = Clip(poly, z0 + 7f, false, true); }
            if (poly.Count < 3) return;
            int first = vertices.Count;
            foreach (var p in poly) { vertices.Add(new Vector3(p.x - x0, NeonOpenWorldRoads.RoadHeight + (paint ? .003f : 0f), p.y - z0)); uv.Add(new Vector2(p.x / 3f, p.y / 3f)); }
            for (int j = 1; j + 1 < poly.Count; j++)
            {
                Vector2 e = poly[j] - poly[0], f = poly[j + 1] - poly[0];
                if (Mathf.Abs(e.x * f.y - e.y * f.x) < .0001f) continue;
                triangles.Add(first); triangles.Add(first + j); triangles.Add(first + j + 1);
            }
        }
    }
    private static List<Vector2> Clip(List<Vector2> input, float bound, bool xAxis, bool minimum)
    {
        var output = new List<Vector2>(); if (input.Count == 0) return output;
        Vector2 prev = input[input.Count - 1]; float pv = xAxis ? prev.x : prev.y;
        foreach (Vector2 cur in input)
        {
            float cv = xAxis ? cur.x : cur.y;
            bool inside = minimum ? cv >= bound : cv <= bound, was = minimum ? pv >= bound : pv <= bound;
            if (inside != was)
            {
                Vector2 q = Vector2.Lerp(prev, cur, (bound - pv) / (cv - pv));
                if (xAxis) q.x = bound; else q.y = bound;
                output.Add(q);
            }
            if (inside) output.Add(cur);
            prev = cur; pv = cv;
        }
        return output;
    }
}

/// <summary>Owns only meshes generated for one regional road chunk.</summary>
[ExecuteAlways]
public sealed class NeonPhase5A2RegionalMeshOwner : MonoBehaviour
{
    public Mesh surface, paint;
    private void OnDestroy()
    {
        if (Application.isPlaying)
        {
            if (surface != null) Destroy(surface);
            if (paint != null) Destroy(paint);
        }
        else
        {
            if (surface != null) DestroyImmediate(surface);
            if (paint != null) DestroyImmediate(paint);
        }
        surface = null; paint = null;
    }
}
