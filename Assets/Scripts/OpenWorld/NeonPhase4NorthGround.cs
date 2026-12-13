using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Two pedestrian frontage strips connect the existing northward crossing
// sidewalks to the new building entrances. They never extend into the road.
public static class NeonPhase4NorthGround
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        if (GameObject.Find("Phase 4 north frontage") != null) return;
        var streamer = Object.FindFirstObjectByType<NeonWorldStreamer>();
        var original = GameObject.Find("Right sidewalk");
        var source = original != null ? original.GetComponent<Renderer>() : null;
        var material = source != null ? source.sharedMaterial : streamer != null ? streamer.cityConcreteMaterial : null;
        if (material == null) { Debug.LogWarning("PHASE4 NORTH GROUND: sidewalk material missing"); return; }
        var vertices = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
        foreach (float side in new[] { -1f, 1f })
        {
            float x0 = side > 0f ? 9.001f : -11.12f, x1 = side > 0f ? 11.12f : -9.001f;
            const float z0 = 113.001f, z1 = 150f, y = .089f;
            int n = vertices.Count;
            vertices.Add(new Vector3(x0,y,z0)); vertices.Add(new Vector3(x0,y,z1));
            vertices.Add(new Vector3(x1,y,z1)); vertices.Add(new Vector3(x1,y,z0));
            uv.Add(new Vector2(x0/2f,z0/2f)); uv.Add(new Vector2(x0/2f,z1/2f));
            uv.Add(new Vector2(x1/2f,z1/2f)); uv.Add(new Vector2(x1/2f,z0/2f));
            triangles.Add(n); triangles.Add(n+1); triangles.Add(n+2);
            triangles.Add(n); triangles.Add(n+2); triangles.Add(n+3);
        }
        var mesh = new Mesh { name = "Phase 4 north frontage pavement" };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles,0);
        mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        var root = new GameObject("Phase 4 north frontage");
        root.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = root.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        root.AddComponent<MeshCollider>().sharedMesh = mesh;
        root.AddComponent<OpenWorldGeneratedMesh>().mesh = mesh;
    }
}
