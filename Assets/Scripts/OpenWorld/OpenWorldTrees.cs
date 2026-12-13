using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Deterministic low-poly roadside trees in the visual language of the original
/// workshop trees. A whole kilometre shares two meshes and two renderers; the
/// photographic presentation registers shared solid lower-stem colliders. Runtime meshes are
/// owned by OpenWorldGeneratedMesh and released when the chunk unloads.
/// </summary>
public static class OpenWorldTrees
{
    private const float WorldMin = -5000f;
    private const float ChunkSize = 1000f;

    /// <summary>Builds roadside trees everywhere and additional forest trees when requested.</summary>
    public static GameObject Generate(Transform parent, int chunkX, int chunkZ, Material bark, Material foliage, bool forest = true)
    {
        if (parent == null || bark == null || foliage == null)
            throw new ArgumentNullException("Tree parent and shared materials are required.");
        if (chunkX < 0 || chunkX >= 10 || chunkZ < 0 || chunkZ >= 10)
            throw new ArgumentOutOfRangeException("Tree chunk coordinates must be between 0 and 9.");

        float x0 = WorldMin + chunkX * ChunkSize, z0 = WorldMin + chunkZ * ChunkSize;
        var root = new GameObject("Workshop-style trees");
        root.transform.SetParent(parent, false);
        root.transform.position = new Vector3(x0, 0f, z0);
        var trunks = new MeshBuilder();
        var crowns = new MeshBuilder();
        var roadsideRandom = new System.Random(84631 + chunkX * 1299709 + chunkZ * 7919);
        var forestRandom = new System.Random(563827 + chunkX * 1299709 + chunkZ * 7919);
        // Trees occupy the inside of each chunk, so each side of an internal
        // border road is owned by exactly one chunk. World edges do not have
        // the grid roads and are deliberately left without roadside rows.
        for (int i = 0; i < 20; i++)
        {
            float along = 42f + 48f * i + Mathf.Lerp(-9,9,(float)roadsideRandom.NextDouble());
            float setback=25f+Mathf.Lerp(0,11,(float)roadsideRandom.NextDouble());
            if (chunkX > 0) AddTree(trunks, crowns, roadsideRandom, x0, z0, setback, along);
            if (chunkX < 9) AddTree(trunks, crowns, roadsideRandom, x0, z0, ChunkSize - setback, along);
            if (chunkZ > 0) AddTree(trunks, crowns, roadsideRandom, x0, z0, along, setback);
            if (chunkZ < 9) AddTree(trunks, crowns, roadsideRandom, x0, z0, along, ChunkSize - setback);
        }
        // Loose groves leave open flowering meadows between mature trees. The
        // grouping is deterministic in world space, rather than a regular grid.
        for (int i = 0; forest && i < 160; i++)
        {
            float x = 75f + (float)forestRandom.NextDouble() * 850f;
            float z = 75f + (float)forestRandom.NextDouble() * 850f;
            float grove=Mathf.PerlinNoise((x0+x+8134f)*.009f,(z0+z+1647f)*.009f);
            if(grove<.36f)continue;
            // The placement band stays at least 75 m away from chunk borders,
            // where the shared road network runs; no tree blocks a road.
            AddTree(trunks, crowns, forestRandom, x0, z0, x, z);
        }
        CreateMesh(root.transform, "Tree trunks", trunks.Build("Forest trunks"), bark, false);
        CreateMesh(root.transform, "Tree crowns", crowns.Build("Forest crowns"), foliage, false);
        // Install the photographic tree bank before this chunk is first drawn.
        // The presentation scanner remains a fallback for old authored chunks.
        NeonNaturePresentation.RegisterTreeGroup(root.transform);
        return root;
    }

    private static void AddTree(MeshBuilder trunks, MeshBuilder crowns, System.Random random,
        float x0, float z0, float x, float z)
    {
        float wx = x0 + x, wz = z0 + z;
        if (wx * wx + wz * wz < 250f * 250f || NeonOpenWorldRoads.ConnectorDistance(wx, wz) < 24f || NeonPhase5A2RegionalRoads.Distance(wx, wz) < 24f)
            return;
        if (NeonPhase5AIntegration.RoadClearance(wx, wz) < 5f || NeonPhase5A3Highway.Clearance(wx, wz) < 8f || NeonPhase5A3ResidentialRoads.Clearance(wx, wz) < 8f || NeonPhase5A3MountainRoad.Distance(wx, wz) < 24f || NeonRingSite.InDrivingCorridor(wx, wz, 9f) || OpenWorldLandscape.RegionalFrontageOccupies(wx, wz, 4f) || NeonDestinations.Reserves(wx, wz, 6f))
        {
            // Preserve the seeded sequence for subsequent trees.
            random.NextDouble();
            return;
        }
        float scale = Mathf.Lerp(.8f, 1.65f, (float)random.NextDouble());
        if(NeonVegetationReservations.Occupies(wx,wz,5))return;
        float ground = OpenWorldLandscape.GroundSurfaceHeight(wx, wz);
        var basePosition = new Vector3(x, ground, z);
        trunks.AddTrunk(basePosition, .24f * scale, 3.1f * scale);
        crowns.AddSphere(basePosition + new Vector3(0f, 4.5f * scale, 0f), new Vector3(1.5f, 1.5f, 1.35f) * scale);
        crowns.AddSphere(basePosition + new Vector3(-.9f * scale, 3.9f * scale, .3f * scale), new Vector3(1.05f, 1.1f, 1.1f) * scale);
        crowns.AddSphere(basePosition + new Vector3(.9f * scale, 4.05f * scale, -.3f * scale), new Vector3(1.05f, 1.2f, 1f) * scale);
        crowns.AddSphere(basePosition + new Vector3(.15f * scale, 5.35f * scale, .1f * scale), new Vector3(1.15f, 1f, 1f) * scale);
    }

    private static void CreateMesh(Transform parent, string name, Mesh mesh, Material material, bool castShadows)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        if (!castShadows) renderer.shadowCastingMode = ShadowCastingMode.Off;
        go.AddComponent<OpenWorldGeneratedMesh>().mesh = mesh;
    }

    private sealed class MeshBuilder
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> triangles = new List<int>();

        public void AddTrunk(Vector3 position, float radius, float height)
        {
            const int sides = 8;
            int first = vertices.Count;
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                var offset = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                vertices.Add(position + offset);
                vertices.Add(position + offset + Vector3.up * height);
            }
            for (int i = 0; i < sides; i++)
            {
                int a = first + i * 2;
                triangles.Add(a); triangles.Add(a + 1); triangles.Add(a + 2);
                triangles.Add(a + 2); triangles.Add(a + 1); triangles.Add(a + 3);
            }
        }

        public void AddSphere(Vector3 center, Vector3 radii)
        {
            const int rings = 6, sides = 8;
            int first = vertices.Count;
            for (int ring = 0; ring <= rings; ring++)
            {
                float phi = Mathf.PI * ring / rings;
                float y = Mathf.Cos(phi), radial = Mathf.Sin(phi);
                for (int side = 0; side <= sides; side++)
                {
                    float a = side * Mathf.PI * 2f / sides;
                    vertices.Add(center + new Vector3(radial * Mathf.Cos(a) * radii.x,
                        y * radii.y, radial * Mathf.Sin(a) * radii.z));
                }
            }
            for (int ring = 0; ring < rings; ring++)
                for (int side = 0; side < sides; side++)
                {
                    int a = first + ring * (sides + 1) + side;
                    int b = a + sides + 1;
                    triangles.Add(a); triangles.Add(a + 1); triangles.Add(b);
                    triangles.Add(a + 1); triangles.Add(b + 1); triangles.Add(b);
                }
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            if(vertices.Count>65535)mesh.indexFormat=IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
