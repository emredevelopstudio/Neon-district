using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// A deliberately bounded street frontage in the north-east workshop block.
// The original roads, villa and their colliders are not changed. The parent is
// the streamed (5,5) chunk, so all generated objects leave with that chunk.
public static class NeonPhase43CityBlock
{
    private static readonly float[] Centers = { 30.4f, 45.4f, 60.7f };
    private static readonly float[] Widths = { 14.4f, 15.6f, 15f };
    private static readonly float[] SourceZ = { 21f, 41f, 61f };
    private static readonly float[] Heights = { 9f, 12f, 9f };

    public static void Build(Transform parent)
    {
        var prefab = Resources.Load<GameObject>("Phase4Baked/ShowcaseBuildings");
        if (prefab == null) { Debug.LogWarning("PHASE43 BLOCK: original facade prefab missing"); return; }
        var houses = new Transform[3];
        for (int i = 0; i < houses.Length; i++)
        {
            houses[i] = prefab.transform.Find("Modular house " + (i + 1));
            if (houses[i] == null) { Debug.LogWarning("PHASE43 BLOCK: facade variant missing"); return; }
            foreach (var filter in houses[i].GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh == null || !filter.sharedMesh.isReadable || filter.GetComponent<MeshRenderer>() == null)
                { Debug.LogWarning("PHASE43 BLOCK: facade mesh not readable or renderer missing"); return; }
        }
        var streamer = parent.GetComponentInParent<NeonWorldStreamer>();
        if (streamer == null || streamer.cityConcreteMaterial == null)
        { Debug.LogWarning("PHASE43 BLOCK: shared pavement material missing"); return; }

        var root = new GameObject("Phase 4.3 northern street frontage");
        root.transform.SetParent(parent, false);
        var combined = new Dictionary<Material, List<CombineInstance>>();
        var volumeMaterials = new HashSet<Material>();
        for (int i = 0; i < houses.Length; i++)
        {
            // Source facade is authored facing -X, centered at (17.1,SourceZ).
            // Rotate it towards the existing street at z=100. Three touching
            // footprints have deliberately different widths and roof heights.
            Matrix4x4 lot = Matrix4x4.TRS(new Vector3(Centers[i], 0f, 125f),
                Quaternion.Euler(0f, -90f, 0f), new Vector3(1f, 1f, Widths[i] / 15f));
            Matrix4x4 recenter = Matrix4x4.Translate(new Vector3(-17.1f, 0f, -SourceZ[i]));
            Matrix4x4 rear = Matrix4x4.Rotate(Quaternion.Euler(0f, 180f, 0f));
            foreach (var filter in houses[i].GetComponentsInChildren<MeshFilter>(true))
            {
                bool volume = filter.name == "Building volume";
                if (volume)
                    foreach (var material in filter.GetComponent<MeshRenderer>().sharedMaterials)
                        if (material != null) volumeMaterials.Add(material);
                Matrix4x4 relative = houses[i].worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Add(combined, filter, lot * recenter * relative);
                if (!volume)
                {
                    // Actual reusable, dimensional window/door geometry faces
                    // the shared rear court as well as the front street.
                    Add(combined, filter, lot * rear * recenter * relative);
                    // Only the exposed east end receives a side facade. Other
                    // ends are party walls or meet the pre-existing corner lot.
                    if (i == houses.Length - 1)
                    {
                        Matrix4x4 side = Matrix4x4.TRS(new Vector3(0f, 0f, -1.6f),
                            Quaternion.Euler(0f, -90f, 0f), new Vector3(1f, 1f, 11.8f / 15f));
                        Add(combined, filter, lot * side * recenter * relative);
                    }
                }
            }
            var collision = new GameObject("Northern row lot " + (i + 1) + " collider");
            collision.transform.SetParent(root.transform, false);
            var box = collision.AddComponent<BoxCollider>();
            box.center = new Vector3(Centers[i], Heights[i] * .5f, 125f);
            box.size = new Vector3(Widths[i], Heights[i], 11.8f);
        }

        int part = 0;
        foreach (var pair in combined)
        {
            if (pair.Value.Count == 0) continue;
            var mesh = new Mesh { name = "Phase43 frontage batch " + part, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(pair.Value.ToArray(), true, true, false);
            mesh.RecalculateBounds();
            var go = new GameObject(mesh.name); go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = pair.Key;
            if (volumeMaterials.Contains(pair.Key))
            {
                var tiling = new MaterialPropertyBlock();
                tiling.SetVector("_BaseMap_ST", new Vector4(6f, 6f, 0f, 0f));
                renderer.SetPropertyBlock(tiling);
            }
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            go.AddComponent<OpenWorldGeneratedMesh>().mesh = mesh;
            part++;
        }
        // The existing crossing sidewalk finishes at z=109. These two paved
        // lot surfaces meet the side-street sidewalk at z=149 without overlap.
        // Two intentional planting beds preserve a small amount of open soil.
        var surface = new Surface();
        surface.Quad(23.2f,109.01f,68.2f,118.95f,.075f);
        surface.Quad(23.2f,131.05f,35f,149f,.025f);
        surface.Quad(35f,131.05f,41f,136f,.025f);
        surface.Quad(35f,142f,41f,149f,.025f);
        surface.Quad(41f,131.05f,50f,149f,.025f);
        surface.Quad(50f,131.05f,56f,136f,.025f);
        surface.Quad(50f,142f,56f,149f,.025f);
        surface.Quad(56f,131.05f,68.2f,149f,.025f);
        var paving = surface.Build();
        var court = new GameObject("Northern row paved frontage and rear court");
        court.transform.SetParent(root.transform, false);
        court.AddComponent<MeshFilter>().sharedMesh = paving;
        var pavingRenderer = court.AddComponent<MeshRenderer>();
        pavingRenderer.sharedMaterial = streamer.cityConcreteMaterial;
        pavingRenderer.shadowCastingMode = ShadowCastingMode.Off;
        court.AddComponent<MeshCollider>().sharedMesh = paving;
        court.AddComponent<OpenWorldGeneratedMesh>().mesh = paving;
        if (NeonCity40.Enabled) NeonCity40Architecture.UpgradeNorthernRow(root.transform);
        Debug.Log("PHASE43 BLOCK: three attached lots, existing facade meshes on street/rear/end, chunk-local court and colliders");
    }

    private static void Add(Dictionary<Material, List<CombineInstance>> groups, MeshFilter filter, Matrix4x4 transform)
    {
        var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
        for (int sub = 0; sub < filter.sharedMesh.subMeshCount && sub < materials.Length; sub++)
        {
            var material = materials[sub]; if (material == null) continue;
            if (!groups.TryGetValue(material, out var list)) groups.Add(material, list = new List<CombineInstance>());
            list.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = sub, transform = transform });
        }
    }

    private sealed class Surface
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();
        public void Quad(float x0, float z0, float x1, float z1, float y)
        {
            int n = vertices.Count;
            vertices.Add(new Vector3(x0,y,z0)); vertices.Add(new Vector3(x0,y,z1));
            vertices.Add(new Vector3(x1,y,z1)); vertices.Add(new Vector3(x1,y,z0));
            uv.Add(new Vector2(x0/2f,z0/2f)); uv.Add(new Vector2(x0/2f,z1/2f));
            uv.Add(new Vector2(x1/2f,z1/2f)); uv.Add(new Vector2(x1/2f,z0/2f));
            triangles.Add(n); triangles.Add(n+1); triangles.Add(n+2);
            triangles.Add(n); triangles.Add(n+2); triangles.Add(n+3);
        }
        public Mesh Build()
        {
            var mesh = new Mesh { name = "Phase43 northern lot paving" };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
