using System.Collections.Generic;
using UnityEngine;

// The selected eldaaar G82 has windscreen and front side windows in one
// renderer. Keep the side windows and remove only the connected windscreen
// surfaces in cockpit view; the original mesh is restored for exterior view.
public sealed class G82CockpitWindshield : MonoBehaviour
{
    private MeshFilter glass;
    private Mesh original;
    private Mesh withoutWindscreen;
    private PrototypeFollowCamera follow;

    public void Configure(PrototypeFollowCamera camera, Transform chassis)
    {
        follow = camera;
        if (follow == null || chassis == null) return;
        const string marker = "BMW_M4CompetitionCoupe_2021_Modified_CSB.obj.cleaner.materialmerger.gles";
        Transform parent = null, part = null;
        foreach (Transform item in GetComponentsInChildren<Transform>(true))
        {
            if (item.name == marker) { if (parent != null) return; parent = item; }
            if (item.name == "Object_41") { if (part != null) return; part = item; }
        }
        if (parent == null || part == null || part.parent != parent) return;
        glass = part.GetComponent<MeshFilter>();
        if (glass == null || glass.sharedMesh == null || !glass.sharedMesh.isReadable) return;
        original = glass.sharedMesh;
        if (original.vertexCount != 606 || original.subMeshCount != 1) { glass = null; return; }
        Vector3[] vertices = original.vertices;
        int[] triangles = original.triangles;
        if (triangles.Length != 2640) { glass = null; return; }

        // Group connected faces so an entire glass pane is kept or removed.
        int[] roots = new int[vertices.Length];
        for (int i = 0; i < roots.Length; i++) roots[i] = i;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int root = Root(roots, triangles[i]);
            roots[Root(roots, triangles[i + 1])] = root;
            roots[Root(roots, triangles[i + 2])] = root;
        }
        var bounds = new Dictionary<int, Bounds>();
        foreach (int index in triangles)
        {
            int root = Root(roots, index);
            Vector3 position = chassis.InverseTransformPoint(part.TransformPoint(vertices[index]));
            if (bounds.TryGetValue(root, out Bounds value)) { value.Encapsulate(position); bounds[root] = value; }
            else bounds.Add(root, new Bounds(position, Vector3.zero));
        }
        var windshield = new HashSet<int>();
        foreach (var item in bounds)
        {
            Bounds value = item.Value;
            if (value.min.z > .15f && value.max.z > .75f && value.size.x > .45f)
                windshield.Add(item.Key);
        }
        var visible = new List<int>(triangles.Length);
        for (int i = 0; i < triangles.Length; i += 3)
        {
            if (windshield.Contains(Root(roots, triangles[i]))) continue;
            visible.Add(triangles[i]); visible.Add(triangles[i + 1]); visible.Add(triangles[i + 2]);
        }
        // Verify against this exact model to avoid removing an unrelated pane.
        if (windshield.Count != 3 || triangles.Length - visible.Count != 468 * 3)
        { glass = null; return; }
        withoutWindscreen = Instantiate(original);
        withoutWindscreen.name = original.name + " (cockpit without windscreen)";
        withoutWindscreen.SetTriangles(visible, 0, false);
        withoutWindscreen.bounds = original.bounds;
        Debug.Log("G82 cockpit windscreen prepared; side windows retained");
    }

    private static int Root(int[] roots, int value)
    {
        while (roots[value] != value) { roots[value] = roots[roots[value]]; value = roots[value]; }
        return value;
    }

    private void LateUpdate()
    {
        if (glass == null || withoutWindscreen == null) return;
        Mesh wanted = follow != null && follow.isActiveAndEnabled && follow.IsFirstPerson ? withoutWindscreen : original;
        if (glass.sharedMesh != wanted) glass.sharedMesh = wanted;
    }

    private void OnDisable() { if (glass != null && original != null) glass.sharedMesh = original; }
    private void OnDestroy()
    {
        if (glass != null && original != null) glass.sharedMesh = original;
        if (withoutWindscreen != null) Destroy(withoutWindscreen);
    }
}
