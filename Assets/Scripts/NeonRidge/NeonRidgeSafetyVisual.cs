using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Track-owned visual cladding for the existing barrier colliders. Fences and
/// posts are decorative and do not add collision or change crash behaviour.
/// </summary>
public sealed class NeonRidgeSafetyVisual : MonoBehaviour
{
    private readonly List<Mesh> meshes = new List<Mesh>();
    private readonly List<Material> materials = new List<Material>();
    private readonly List<MeshRenderer> hiddenWalls = new List<MeshRenderer>();
    private static readonly float[] Heights = { .20f, .28f, .36f, .44f, .53f, .62f, .70f, .79f, .88f, .96f };
    private static readonly float[] Profile = { 0f, .018f, .052f, .018f, 0f, .018f, .052f, .018f, 0f, .015f };
    private static readonly float[] FenceHeights = { 1.32f, 1.85f, 2.38f, 2.9f };
    public void Build(NeonRidgeCircuit circuit)
    {
        if (circuit == null || circuit.Centre == null) return;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (shader == null) { Debug.LogWarning("Ridge safety visual skipped: no supported shader"); return; }
        Material steel = CreateMaterial(shader, "Ridge guardrail steel", new Color(.43f, .46f, .47f), .55f, .42f);
        Material fence = CreateMaterial(shader, "Ridge fence steel", new Color(.23f, .25f, .25f), .3f, .3f);
        int count = 0;
        count += BuildSide(circuit, "Left barrier", steel, fence);
        count += BuildSide(circuit, "Right barrier", steel, fence);
        Debug.Log("NEON RIDGE SAFETY VISUAL segments=" + count + "; original colliders retained; fence is visual only");
    }

    private int BuildSide(NeonRidgeCircuit circuit, string wallName, Material steel, Material fence)
    {
        Transform wall = circuit.transform.Find(wallName);
        var filter = wall != null ? wall.GetComponent<MeshFilter>() : null;
        var renderer = wall != null ? wall.GetComponent<MeshRenderer>() : null;
        if (filter == null || filter.sharedMesh == null || renderer == null || !filter.sharedMesh.isReadable)
        { Debug.LogWarning("Ridge safety visual skipped: " + wallName); return 0; }
        GameObject sideRoot = new GameObject("Ridge safety visual " + wallName);
        sideRoot.transform.SetParent(transform, false);
        try
        {
            Vector3[] source = filter.sharedMesh.vertices;
            int[] triangles = filter.sharedMesh.triangles;
            const int columns=4;
            if (source.Length != (NeonRidgeCircuit.Samples + 1) * columns * 2 || triangles.Length % 36 != 0)
                throw new InvalidOperationException("Unexpected wall topology");
            int segmentCount = 0;
            for (int section = 0; section < 10; section++)
            {
                var railVertices = new List<Vector3>(); var railTriangles = new List<int>();
                var fenceVertices = new List<Vector3>(); var fenceTriangles = new List<int>();
                for (int t = 0; t < triangles.Length; t += 36)
                {
                    int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                    int n = a / columns;
                    if (a != n * columns || b != a + 1 || c != a + columns || n < section * 72 || n >= (section + 1) * 72)
                        continue;
                    Vector3 p = (source[a]+source[a+2])*.5f, q = (source[c]+source[c+2])*.5f;
                    Vector3 inwardA = circuit.Centre[n] - p, inwardB = circuit.Centre[(n + 1) % NeonRidgeCircuit.Samples] - q;
                    inwardA.y = inwardB.y = 0; inwardA.Normalize(); inwardB.Normalize();
                    if (inwardA.sqrMagnitude < .9f || inwardB.sqrMagnitude < .9f) throw new InvalidOperationException("Invalid barrier side");
                    p+=inwardA*.11f;q+=inwardB*.11f;
                    // Put the visible sheet just in front of the flat collision
                    // plane. Collision still occurs at the original plane.
                    for (int h = 0; h < Heights.Length - 1; h++)
                    {
                        Vector3 a0 = p + Vector3.up * Heights[h] + inwardA * (.035f + Profile[h]);
                        Vector3 a1 = p + Vector3.up * Heights[h + 1] + inwardA * (.035f + Profile[h + 1]);
                        Vector3 b0 = q + Vector3.up * Heights[h] + inwardB * (.035f + Profile[h]);
                        Vector3 b1 = q + Vector3.up * Heights[h + 1] + inwardB * (.035f + Profile[h + 1]);
                        Quad(railVertices, railTriangles, a0, a1, b0, b1);
                    }
                    // Posts and a light wire fence are decorative, behind the
                    // barrier. Only collider segments are used, so every pit
                    // opening remains exactly as before.
                    Vector3 tangent = q - p; tangent.y = 0; tangent.Normalize();
                    if ((n & 1) == 0)
                    {
                        Vector3 post = p - inwardA * .10f;
                        Quad(fenceVertices, fenceTriangles, post - tangent*.055f + Vector3.up*.12f,
                            post - tangent*.055f + Vector3.up*2.9f, post + tangent*.055f + Vector3.up*.12f,
                            post + tangent*.055f + Vector3.up*2.9f);
                    }
                    foreach (float height in FenceHeights)
                    {
                        Vector3 pa = p - inwardA*.11f + Vector3.up*height;
                        Vector3 pb = q - inwardB*.11f + Vector3.up*height;
                        Quad(fenceVertices, fenceTriangles, pa-Vector3.up*.012f, pa+Vector3.up*.012f,
                            pb-Vector3.up*.012f, pb+Vector3.up*.012f);
                    }
                    segmentCount++;
                }
                if (railTriangles.Count == 0) continue;
                CreateMesh(sideRoot.transform, wallName + " steel " + section, railVertices, railTriangles, steel);
                CreateMesh(sideRoot.transform, wallName + " fence " + section, fenceVertices, fenceTriangles, fence);
            }
            if (segmentCount != triangles.Length / 36) throw new InvalidOperationException("Incomplete visual segment coverage");
            hiddenWalls.Add(renderer); renderer.enabled = false;
            return segmentCount;
        }
        catch (Exception e)
        {
            sideRoot.SetActive(false);
            if (Application.isPlaying) Destroy(sideRoot); else DestroyImmediate(sideRoot);
            Debug.LogWarning("Ridge safety visual skipped for " + wallName + ": " + e.Message);
            return 0;
        }
    }
    // Duplicate backface vertices so their normals do not cancel.
    private static void Quad(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int i = vertices.Count;
        vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
        vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
        triangles.Add(i); triangles.Add(i+1); triangles.Add(i+2); triangles.Add(i+1); triangles.Add(i+3); triangles.Add(i+2);
        triangles.Add(i+6); triangles.Add(i+5); triangles.Add(i+4); triangles.Add(i+6); triangles.Add(i+7); triangles.Add(i+5);
    }
    private void CreateMesh(Transform parent, string name, List<Vector3> vertices, List<int> triangles, Material material)
    {
        var mesh = new Mesh { name = name };
        if (vertices.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        meshes.Add(mesh); mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = material;
    }
    private Material CreateMaterial(Shader shader, string name, Color color, float metallic, float smoothness)
    {
        var material = new Material(shader) { name = name };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        materials.Add(material); return material;
    }
    private void OnDestroy()
    {
        foreach (var wall in hiddenWalls) if (wall != null) wall.enabled = true;
        foreach (var mesh in meshes) if (mesh != null) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
        foreach (var material in materials) if (material != null) { if (Application.isPlaying) Destroy(material); else DestroyImmediate(material); }
    }
}
