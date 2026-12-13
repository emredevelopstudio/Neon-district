using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Decorative entrance threshold inspired by the ribbed floor in the Sa Cala garage.
// Its precise placement is an approximation, not a measured original.
// The original floor, door, parking positions and all colliders remain intact.
[DisallowMultipleComponent]
public sealed class SaCalaGarageRibbedFloor : MonoBehaviour
{
    private Mesh mesh;
    private GameObject visual;
    private readonly List<Material> materials = new List<Material>();

    private void Start()
    {
        if (transform.Find("Villa Interior Garage Floor") == null) return;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) return;

        Material baseMaterial = MakeMaterial(shader, "Garage threshold metal", new Color(.31f, .32f, .31f), .38f);
        Material grooveMaterial = MakeMaterial(shader, "Garage threshold grooves", new Color(.21f, .22f, .22f), .24f);
        Material borderMaterial = MakeMaterial(shader, "Garage threshold red border", new Color(.38f, .035f, .035f), .25f);
        var vertices = new List<Vector3>();
        var baseTriangles = new List<int>();
        var grooveTriangles = new List<int>();
        var borderTriangles = new List<int>();

        // One quiet threshold detail instead of six identical parking mats.
        // Kept clear of the door and independent of the vehicle poses.
        float left = -3.65f, right = 3.65f, near = -13.6f, far = -11.9f;
        AddRect(vertices, baseTriangles, left, right, near, far, .052f);
        for (float x = left + .10f; x < right - .10f; x += .16f)
            AddRect(vertices, grooveTriangles, x - .008f, x + .008f, near + .03f, far - .03f, .055f);
        AddRect(vertices, borderTriangles, left, left + .065f, near, far, .057f);
        AddRect(vertices, borderTriangles, right - .065f, right, near, far, .057f);

        mesh = new Mesh { name = "Sa Cala ribbed threshold" };
        mesh.SetVertices(vertices);
        mesh.subMeshCount = 3;
        mesh.SetTriangles(baseTriangles, 0);
        mesh.SetTriangles(grooveTriangles, 1);
        mesh.SetTriangles(borderTriangles, 2);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        visual = new GameObject("Sa Cala decorative threshold");
        visual.transform.SetParent(transform, false);
        visual.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = visual.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = new[] { baseMaterial, grooveMaterial, borderMaterial };
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = true;
    }

    private Material MakeMaterial(Shader shader, string label, Color color, float smoothness)
    {
        var material = new Material(shader) { name = label, color = color };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        materials.Add(material);
        return material;
    }

    private static void AddRect(List<Vector3> vertices, List<int> triangles,
                                float minX, float maxX, float minZ, float maxZ, float y)
    {
        int start = vertices.Count;
        vertices.Add(new Vector3(minX, y, minZ));
        vertices.Add(new Vector3(maxX, y, minZ));
        vertices.Add(new Vector3(minX, y, maxZ));
        vertices.Add(new Vector3(maxX, y, maxZ));
        // Winding faces upward, towards the garage camera.
        triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
        triangles.Add(start + 1); triangles.Add(start + 2); triangles.Add(start + 3);
    }

    private void OnDestroy()
    {
        if (visual != null) Destroy(visual);
        if (mesh != null) Destroy(mesh);
        foreach (Material material in materials) if (material != null) Destroy(material);
    }
}
