using UnityEngine;
using UnityEngine.Rendering;

// Visual housings only: the existing garage Light components and fixtures are
// untouched. All pieces are above vehicles and have no collision or shadows.
[DisallowMultipleComponent]
public sealed class SaCalaGaragePendantDetails : MonoBehaviour
{
    private Mesh shadeMesh;
    private Mesh undersideMesh;
    private Material darkMetal;
    private Material paleLining;

    private void Start()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) return;

        darkMetal = MakeMaterial(shader, "Sa Cala pendant dark metal", new Color(.085f, .083f, .08f), .5f, .6f);
        paleLining = MakeMaterial(shader, "Sa Cala pendant pale lining", new Color(.80f, .78f, .72f), .2f, 0f);
        if (paleLining.HasProperty("_EmissionColor"))
        {
            paleLining.EnableKeyword("_EMISSION");
            paleLining.SetColor("_EmissionColor", new Color(.65f, .52f, .37f));
        }
        shadeMesh = CreateShadeMesh();
        undersideMesh = CreateUndersideMesh();

        // Match the replacement fixtures inside the open structural bays.
        foreach (float x in new[] { -2.4f, 2.4f })
        foreach (float z in new[] { -10f, -2f, 2f, 10f })
        {
            var anchor = new GameObject("Sa Cala pendant");
            anchor.transform.SetParent(transform, false);
            anchor.transform.localPosition = new Vector3(x, 0f, z);
            AddCable(anchor.transform);
            AddMesh(anchor.transform, "Pendant shade", shadeMesh, darkMetal);
            AddMesh(anchor.transform, "Pendant lining", undersideMesh, paleLining);
        }
    }

    private static Material MakeMaterial(Shader shader, string label, Color color, float smoothness, float metallic)
    {
        var material = new Material(shader) { name = label, color = color };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        return material;
    }

    private void AddCable(Transform anchor)
    {
        var cable = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cable.name = "Pendant suspension cable";
        cable.transform.SetParent(anchor, false);
        cable.transform.localPosition = new Vector3(0f, 4.85f, 0f);
        // Unity's cylinder primitive is two units high.
        cable.transform.localScale = new Vector3(.018f, .485f, .018f);
        Collider collider = cable.GetComponent<Collider>();
        if (collider != null) { collider.enabled = false; Destroy(collider); }
        SetRenderer(cable.GetComponent<Renderer>(), darkMetal);
    }

    private static void AddMesh(Transform anchor, string label, Mesh mesh, Material material)
    {
        var part = new GameObject(label);
        part.transform.SetParent(anchor, false);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        SetRenderer(part.AddComponent<MeshRenderer>(), material);
    }

    private static void SetRenderer(Renderer renderer, Material material)
    {
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = true;
    }

    private static Mesh CreateShadeMesh()
    {
        const int slices = 24;
        float[] radii = { .015f, .11f, .25f, .39f, .46f };
        float[] heights = { 4.365f, 4.355f, 4.30f, 4.20f, 4.12f };
        var vertices = new Vector3[radii.Length * (slices + 1)];
        var triangles = new int[(radii.Length - 1) * slices * 6];
        for (int ring = 0; ring < radii.Length; ring++)
        for (int s = 0; s <= slices; s++)
        {
            float angle = 2f * Mathf.PI * s / slices;
            vertices[ring * (slices + 1) + s] = new Vector3(
                Mathf.Cos(angle) * radii[ring], heights[ring], Mathf.Sin(angle) * radii[ring]);
            if (ring == radii.Length - 1 || s == slices) continue;
            int a = ring * (slices + 1) + s;
            int b = a + slices + 1;
            int i = (ring * slices + s) * 6;
            // The exterior normals point up and outward.
            triangles[i] = a; triangles[i + 1] = a + 1; triangles[i + 2] = b;
            triangles[i + 3] = b; triangles[i + 4] = a + 1; triangles[i + 5] = b + 1;
        }
        var mesh = new Mesh { name = "Sa Cala pendant shade mesh" };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreateUndersideMesh()
    {
        const int slices = 24;
        var vertices = new Vector3[slices + 1];
        var triangles = new int[slices * 3];
        vertices[0] = new Vector3(0f, 4.118f, 0f);
        for (int s = 0; s < slices; s++)
        {
            float angle = 2f * Mathf.PI * s / slices;
            vertices[s + 1] = new Vector3(Mathf.Cos(angle) * .445f, 4.118f, Mathf.Sin(angle) * .445f);
            triangles[s * 3] = 0;
            triangles[s * 3 + 1] = s + 1;
            triangles[s * 3 + 2] = (s + 1) % slices + 1;
        }
        var mesh = new Mesh { name = "Sa Cala pendant underside mesh" };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void OnDestroy()
    {
        if (shadeMesh != null) Destroy(shadeMesh);
        if (undersideMesh != null) Destroy(undersideMesh);
        if (darkMetal != null) Destroy(darkMetal);
        if (paleLining != null) Destroy(paleLining);
    }
}
