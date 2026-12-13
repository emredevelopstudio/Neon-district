using System.Collections.Generic;
using UnityEngine;

// The prepared Skyline groups parts by material. Recover the right door's
// disconnected mesh islands for the stationary prologue shot only.
internal sealed class NeonR34DriverDoor
{
    private readonly struct Part
    {
        internal readonly MeshFilter Filter;
        internal readonly Mesh Original, Fixed, Moving;
        internal Part(MeshFilter filter, Mesh original, Mesh fixedMesh, Mesh moving)
        { Filter = filter; Original = original; Fixed = fixedMesh; Moving = moving; }
    }

    private static readonly HashSet<string> CandidateParts = new HashSet<string>
    { "Object_5", "Object_6", "Object_10", "Object_12", "Object_19" };
    private readonly Transform hinge;
    private readonly List<Part> parts = new List<Part>();

    private NeonR34DriverDoor(Transform car)
    {
        hinge = new GameObject("Boarding driver door").transform;
        hinge.SetParent(car, false);
        hinge.localPosition = new Vector3(.80f, -.06f, .75f);
    }

    internal static NeonR34DriverDoor Open(Transform car)
    {
        var door = new NeonR34DriverDoor(car);
        bool hasPanel = false;
        foreach (var filter in car.GetComponentsInChildren<MeshFilter>())
            if (CandidateParts.Contains(filter.name) && door.Split(car, filter) && filter.name == "Object_5") hasPanel = true;
        if (hasPanel) return door;
        // Alternate or unreadable assets keep their original meshes.
        door.Dispose();
        return null;
    }

    private bool Split(Transform car, MeshFilter filter)
    {
        var source = filter.sharedMesh;
        var renderer = filter.GetComponent<MeshRenderer>();
        if (source == null || !source.isReadable || source.subMeshCount != 1 || renderer == null) return false;
        var vertices = source.vertices;
        var triangles = source.GetTriangles(0);
        var matrix = car.worldToLocalMatrix * filter.transform.localToWorldMatrix;
        int[] parent = new int[vertices.Length];
        var weld = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < vertices.Length; i++)
        {
            parent[i] = i;
            vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
            var point = Vector3Int.RoundToInt(vertices[i] * 4000f);
            if (weld.TryGetValue(point, out int existing)) Link(i, existing);
            else weld.Add(point, i);
        }
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Link(triangles[i], triangles[i + 1]);
            Link(triangles[i], triangles[i + 2]);
        }
        var bounds = new Dictionary<int, Bounds>();
        for (int i = 0; i < vertices.Length; i++)
        {
            int root = Find(i);
            if (!bounds.TryGetValue(root, out Bounds span)) span = new Bounds(vertices[i], Vector3.zero);
            else span.Encapsulate(vertices[i]);
            bounds[root] = span;
        }
        var fixedIndices = new List<int>();
        var movingIndices = new List<int>();
        for (int i = 0; i < triangles.Length; i += 3)
        {
            var b = bounds[Find(triangles[i])];
            // Driver-side aperture in metres in the prepared 4.60 m car rig.
            bool moves = b.min.x > .49f && b.max.x < 1.10f && b.min.z > -.67f && b.max.z < .88f &&
                b.min.y > -.42f && b.max.y < .66f;
            var indices = moves ? movingIndices : fixedIndices;
            indices.Add(triangles[i]); indices.Add(triangles[i + 1]); indices.Add(triangles[i + 2]);
        }
        if (movingIndices.Count == 0) return false;
        var fixedMesh = Copy(source, fixedIndices);
        var movingMesh = Copy(source, movingIndices);
        var leaf = new GameObject(filter.name + " driver door") { layer = filter.gameObject.layer };
        var copy = leaf.transform;
        copy.SetParent(filter.transform.parent, false);
        copy.SetLocalPositionAndRotation(filter.transform.localPosition, filter.transform.localRotation);
        copy.localScale = filter.transform.localScale;
        copy.SetParent(hinge, true);
        leaf.AddComponent<MeshFilter>().sharedMesh = movingMesh;
        var newRenderer = leaf.AddComponent<MeshRenderer>();
        newRenderer.sharedMaterials = renderer.sharedMaterials;
        newRenderer.shadowCastingMode = renderer.shadowCastingMode;
        newRenderer.receiveShadows = renderer.receiveShadows;
        filter.sharedMesh = fixedMesh;
        parts.Add(new Part(filter, source, fixedMesh, movingMesh));
        return true;

        int Find(int value)
        {
            while (parent[value] != value)
            {
                parent[value] = parent[parent[value]];
                value = parent[value];
            }
            return value;
        }
        void Link(int a, int b) => parent[Find(a)] = Find(b);
    }

    private static Mesh Copy(Mesh source, List<int> indices)
    {
        var mesh = Object.Instantiate(source);
        mesh.SetTriangles(indices, 0, false);
        return mesh;
    }

    internal void SetOpening(float amount) => hinge.localRotation = Quaternion.Euler(0f, -66f * amount, 0f);

    internal void Dispose()
    {
        hinge.gameObject.SetActive(false);
        foreach (var part in parts)
        {
            if (part.Filter != null) part.Filter.sharedMesh = part.Original;
            Object.Destroy(part.Fixed);
            Object.Destroy(part.Moving);
        }
        Object.Destroy(hinge.gameObject);
    }
}
