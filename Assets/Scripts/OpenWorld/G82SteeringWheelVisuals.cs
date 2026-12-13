using System.Collections.Generic;
using UnityEngine;

// The G82 import combines steering-wheel pieces with several interior meshes.
// Split complete connected pieces inside the original wheel; keep the GLB intact.
public sealed class G82SteeringWheelVisuals : MonoBehaviour
{
    private sealed class Part
    {
        public MeshFilter filter;
        public Mesh stationary, moving;
        public Bounds selectedBounds, largestComponentBounds;
        public int selectedTriangles;
    }

    private readonly List<Mesh> generatedMeshes = new List<Mesh>();
    private PrototypeCarController car;
    private Transform pivot;
    private float displayedAngle;
    public bool Connected => pivot != null;
    public float DisplayedAngle => displayedAngle;

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || pivot != null) return;
        string[] names = { "Object_2", "Object_4", "Object_6", "Object_31", "Object_33" };
        int[] vertexCounts = { 367, 4077, 28979, 28763, 1277 };
        var prepared = new List<Part>();
        for (int i = 0; i < names.Length; ++i)
        {
            Part part = Prepare(FindUnique(names[i]), vertexCounts[i]);
            if (part == null)
            { Release(prepared); Debug.LogWarning("G82 steering wheel skipped: model mesh changed: " + names[i]); return; }
            prepared.Add(part);
        }
        Part main = prepared[3], badge = prepared[0];
        Vector3 size = main.selectedBounds.size;
        // Fail safely without changing any visible mesh if the expected rim or badge is missing.
        if (main.selectedTriangles < 1500 || size.x < .30f || size.x > .40f ||
            size.y < .29f || size.y > .38f || badge.selectedTriangles < 10 || badge.selectedTriangles > 300)
        { Release(prepared); Debug.LogWarning("G82 steering wheel skipped: wheel geometry did not match."); return; }

        car = controller;
        pivot = new GameObject("G82 cockpit steering wheel pivot").transform;
        pivot.SetParent(transform, false);
        // The BMW badge is on the shaft; an M badge is also in the selection.
        pivot.localPosition = badge.largestComponentBounds.center;
        foreach (Part part in prepared)
        {
            generatedMeshes.Add(part.stationary);
            generatedMeshes.Add(part.moving);
            GameObject visual = Instantiate(part.filter.gameObject, part.filter.transform.parent);
            visual.name = part.filter.name + " steering wheel";
            visual.GetComponent<MeshFilter>().sharedMesh = part.moving;
            visual.transform.SetParent(pivot, true);
            part.filter.sharedMesh = part.stationary;
        }
        Debug.Log("G82 cockpit steering wheel connected: " + prepared.Count + " material meshes");
    }

    private Part Prepare(Transform source, int vertexCount)
    {
        if (source == null) return null;
        MeshFilter filter = source.GetComponent<MeshFilter>();
        Mesh original = filter != null ? filter.sharedMesh : null;
        if (source.GetComponent<MeshRenderer>() == null || original == null || !original.isReadable ||
            original.vertexCount != vertexCount || original.subMeshCount != 1 ||
            original.GetTopology(0) != MeshTopology.Triangles) return null;
        Vector3[] vertices = original.vertices;
        int[] triangles = original.triangles;
        int[] roots = new int[vertices.Length];
        var byPosition = new Dictionary<Vector3, int>();
        for (int i = 0; i < roots.Length; ++i)
        {
            roots[i] = i;
            // Weld exact duplicate positions at material UV/normal seams only.
            if (byPosition.TryGetValue(vertices[i], out int other)) roots[i] = other;
            else byPosition.Add(vertices[i], i);
        }
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int root = Root(roots, triangles[i]);
            roots[Root(roots, triangles[i + 1])] = root;
            roots[Root(roots, triangles[i + 2])] = root;
        }
        var bounds = new Dictionary<int, Bounds>();
        var counts = new Dictionary<int, int>();
        foreach (int index in triangles)
        {
            int root = Root(roots, index);
            counts[root] = counts.TryGetValue(root, out int count) ? count + 1 : 1;
            Vector3 p = transform.InverseTransformPoint(source.TransformPoint(vertices[index]));
            if (bounds.TryGetValue(root, out Bounds b)) { b.Encapsulate(p); bounds[root] = b; }
            else bounds.Add(root, new Bounds(p, Vector3.zero));
        }
        var selected = new HashSet<int>();
        Bounds selection = default, largest = default;
        bool hasBounds = false;
        int largestCount = 0;
        foreach (var entry in bounds)
        {
            Bounds b = entry.Value;
            // Coordinates are relative to the already scaled G82 visual holder.
            if (b.min.x < -.56f || b.max.x > -.17f || b.min.y < -.005f || b.max.y > .36f ||
                b.min.z < .24f || b.max.z > .44f) continue;
            selected.Add(entry.Key);
            if (counts[entry.Key] > largestCount) { largest = b; largestCount = counts[entry.Key]; }
            if (!hasBounds) { selection = b; hasBounds = true; } else selection.Encapsulate(b);
        }
        if (!hasBounds) return null;
        var stationary = new List<int>(triangles.Length);
        var moving = new List<int>();
        for (int i = 0; i < triangles.Length; i += 3)
        {
            List<int> target = selected.Contains(Root(roots, triangles[i])) ? moving : stationary;
            target.Add(triangles[i]); target.Add(triangles[i + 1]); target.Add(triangles[i + 2]);
        }
        if (moving.Count == 0 || stationary.Count == 0) return null;
        Mesh stillMesh = Instantiate(original), movingMesh = Instantiate(original);
        stillMesh.name = original.name + " without steering wheel";
        movingMesh.name = original.name + " steering wheel";
        stillMesh.SetTriangles(stationary, 0, false);
        movingMesh.SetTriangles(moving, 0, false);
        stillMesh.bounds = original.bounds; movingMesh.bounds = original.bounds;
        return new Part { filter = filter, stationary = stillMesh, moving = movingMesh,
            selectedBounds = selection, largestComponentBounds = largest, selectedTriangles = moving.Count / 3 };
    }

    private static int Root(int[] roots, int i)
    {
        while (roots[i] != i) { roots[i] = roots[roots[i]]; i = roots[i]; }
        return i;
    }
    private Transform FindUnique(string name)
    {
        Transform result = null;
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
            if (child.name == name) { if (result != null) return null; result = child; }
        return result;
    }
    private static void Release(List<Part> parts)
    {
        foreach (Part part in parts) { Destroy(part.stationary); Destroy(part.moving); }
    }
    private void LateUpdate()
    {
        if (pivot == null || car == null) return;
        displayedAngle = Mathf.Lerp(displayedAngle, car.SteeringAngle * 14f, 1f - Mathf.Exp(-20f * Time.deltaTime));
        pivot.localRotation = Quaternion.AngleAxis(displayedAngle, new Vector3(0f, .382f, -.924f).normalized);
    }
    private void OnDestroy()
    {
        foreach (Mesh mesh in generatedMeshes) if (mesh != null) Destroy(mesh);
    }
}
