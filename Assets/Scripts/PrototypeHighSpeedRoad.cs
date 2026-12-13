using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Extend the existing street beyond the small workshop district so that an
// upgraded car can actually reach its top speed without leaving the road.
public static class PrototypeHighSpeedRoad
{
    private const int SegmentCount = 30;
    private const float SegmentLength = 100f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AddHighSpeedStraight()
    {
        GameObject road = GameObject.Find("Road");
        GameObject ground = GameObject.Find("Ground");
        GameObject line = GameObject.Find("Center line");
        if (road == null || ground == null || line == null ||
            Object.FindFirstObjectByType<PrototypeCarController>() == null) return;
        var roadRenderer = road.GetComponent<Renderer>();
        var groundRenderer = ground.GetComponent<Renderer>();
        var lineRenderer = line.GetComponent<Renderer>();
        if (roadRenderer == null || groundRenderer == null || lineRenderer == null) return;

        var root = new GameObject("High-speed straight").transform;
        float roadEnd = roadRenderer.bounds.max.z;
        float groundEnd = groundRenderer.bounds.max.z;
        float x = road.transform.position.x;
        float roadY = road.transform.position.y;
        float roadWidth = roadRenderer.bounds.size.x;
        float topY = roadRenderer.bounds.max.y + 0.006f;
        for (int i = 0; i < SegmentCount; i++)
        {
            float start = roadEnd + i * SegmentLength;
            var surface = GameObject.CreatePrimitive(PrimitiveType.Cube);
            surface.name = "High-speed road " + (i + 1);
            surface.transform.SetParent(root, false);
            surface.transform.position = new Vector3(x, roadY, start + SegmentLength * 0.5f);
            surface.transform.localScale = new Vector3(roadWidth, 0.1f, SegmentLength);
            ConfigureSurface(surface.GetComponent<Renderer>(), roadRenderer.sharedMaterial,
                new Vector2(roadWidth / 3f, SegmentLength / 3f));

            var grass = GameObject.CreatePrimitive(PrimitiveType.Cube);
            grass.name = "High-speed roadside " + (i + 1);
            grass.transform.SetParent(root, false);
            grass.transform.position = new Vector3(x, ground.transform.position.y, groundEnd + i * SegmentLength + SegmentLength * 0.5f);
            grass.transform.localScale = new Vector3(200f, 0.4f, SegmentLength);
            ConfigureSurface(grass.GetComponent<Renderer>(), groundRenderer.sharedMaterial, new Vector2(100f, 50f));

            CreateMarkings(root, lineRenderer.sharedMaterial, x, topY, start, roadWidth);
        }
    }

    private static void ConfigureSurface(Renderer renderer, Material material, Vector2 repeat)
    {
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        var block = new MaterialPropertyBlock();
        block.SetVector("_BaseMap_ST", new Vector4(repeat.x, repeat.y, 0f, 0f));
        renderer.SetPropertyBlock(block);
    }

    private static void CreateMarkings(Transform parent, Material material, float x, float y, float start, float width)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (float z = start + 2f; z + 3f < start + SegmentLength; z += 8f)
            AddQuad(vertices, triangles, x - 0.08f, x + 0.08f, y, z, z + 3f);
        AddQuad(vertices, triangles, x - width * 0.5f + 0.4f, x - width * 0.5f + 0.5f, y, start, start + SegmentLength);
        AddQuad(vertices, triangles, x + width * 0.5f - 0.5f, x + width * 0.5f - 0.4f, y, start, start + SegmentLength);
        var mesh = new Mesh { name = "High-speed road markings" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        var markings = new GameObject("High-speed lane markings");
        markings.transform.SetParent(parent, false);
        markings.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = markings.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    private static void AddQuad(List<Vector3> vertices, List<int> triangles, float left, float right, float y, float start, float end)
    {
        int index = vertices.Count;
        vertices.Add(new Vector3(left, y, start));
        vertices.Add(new Vector3(left, y, end));
        vertices.Add(new Vector3(right, y, end));
        vertices.Add(new Vector3(right, y, start));
        triangles.Add(index); triangles.Add(index + 1); triangles.Add(index + 2);
        triangles.Add(index); triangles.Add(index + 2); triangles.Add(index + 3);
    }
}
