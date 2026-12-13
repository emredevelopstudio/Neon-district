using System.Collections.Generic;
using UnityEngine;

// The selected eldaaar G82 has separate rims but combines all four tyres,
// brake discs and callipers into shared meshes. Split only those known meshes
// by wheel position at runtime; the original imported asset remains untouched.
public sealed class G82WheelVisuals : MonoBehaviour
{
    private const string ModelMarker = "BMW_M4CompetitionCoupe_2021_Modified_CSB.obj.cleaner.materialmerger.gles";
    private sealed class Wheel
    {
        public NeonWheelVisualPose pose;
        public WheelCollider collider;
        public Transform steering;
        public Transform rolling;
        public Vector3 restPosition;
        public float roll;
    }
    private sealed class Split
    {
        public MeshFilter filter;
        public MeshRenderer renderer;
        public List<int>[,] triangles;
        public Bounds[] bounds;
        public bool[] present;
        public bool rolling;
    }

    private readonly List<Wheel> wheels = new List<Wheel>(4);
    private readonly List<Mesh> generatedMeshes = new List<Mesh>();
    public int ConnectedWheelCount => wheels.Count;

    public void Configure(PrototypeCarController car)
    {
        if (car == null || car.wheels == null || car.wheels.Length != 4 || wheels.Count != 0) return;
        Transform parent = FindExact(ModelMarker);
        if (parent == null) { Debug.LogWarning("G82 wheel animation skipped: model hierarchy changed."); return; }
        var rims = new Transform[4];
        var centers = new Vector3[4];
        for (int i = 0; i < 4; ++i)
        {
            rims[i] = FindExact("Object_" + (27 + i));
            if (rims[i] == null || rims[i].parent != parent || !rims[i].gameObject.activeInHierarchy) return;
            var renderer = rims[i].GetComponent<MeshRenderer>();
            if (renderer == null) return;
            centers[i] = renderer.bounds.center;
        }
        var matches = new int[4];
        var available = new List<int> { 0, 1, 2, 3 };
        for (int i = 0; i < 4; ++i)
        {
            WheelCollider collider = car.wheels[i]?.collider;
            if (collider == null) return;
            int chosen = -1;
            float best = float.PositiveInfinity;
            foreach (int candidate in available)
            {
                float distance = (centers[candidate] - collider.transform.TransformPoint(collider.center)).sqrMagnitude;
                if (distance < best) { best = distance; chosen = candidate; }
            }
            if (chosen < 0 || best > 1.2f * 1.2f)
            { Debug.LogWarning("G82 wheel animation skipped: wheel positions do not match chassis."); return; }
            matches[i] = chosen;
            available.Remove(chosen);
        }

        // Build the split before changing any visible objects. If the source
        // hierarchy or mesh data changes, leave the original car intact.
        string[] names = { "Object_34", "Object_39", "Object_24", "Object_25", "Object_26" };
        var splits = new List<Split>();
        for (int i = 0; i < names.Length; ++i)
        {
            Transform source = FindExact(names[i]);
            Split split = PrepareSplit(source, parent, centers, i < 2);
            if (split == null)
            { Debug.LogWarning("G82 wheel animation skipped: could not split " + names[i]); return; }
            // Both tyres and rotors must contain geometry for all four wheels.
            if (i < 2) for (int j = 0; j < 4; ++j) if (!split.present[j]) return;
            splits.Add(split);
        }

        var steerByGroup = new Transform[4];
        var rollByGroup = new Transform[4];
        for (int i = 0; i < 4; ++i)
        {
            int group = matches[i];
            var steer = new GameObject("G82 steering pivot " + (i + 1)).transform;
            steer.SetParent(transform, false);
            steer.position = centers[group];
            var roll = new GameObject("G82 rolling pivot " + (i + 1)).transform;
            roll.SetParent(steer, false);
            rims[group].SetParent(roll, true);
            steerByGroup[group] = steer;
            rollByGroup[group] = roll;
            wheels.Add(new Wheel { collider = car.wheels[i].collider, steering = steer,
                rolling = roll, restPosition = steer.localPosition });
        }
        foreach (Split split in splits)
        {
            Mesh sourceMesh = split.filter.sharedMesh;
            for (int wheel = 0; wheel < 4; ++wheel)
            {
                if (!split.present[wheel]) continue;
                var copy = Instantiate(split.filter.gameObject, split.filter.transform.parent);
                copy.name = split.filter.name + " wheel " + (wheel + 1);
                var mesh = Instantiate(sourceMesh);
                generatedMeshes.Add(mesh);
                for (int submesh = 0; submesh < mesh.subMeshCount; ++submesh)
                    mesh.SetTriangles(split.triangles[wheel, submesh], submesh, false);
                mesh.bounds = split.bounds[wheel];
                copy.GetComponent<MeshFilter>().sharedMesh = mesh;
                copy.transform.SetParent(split.rolling ? rollByGroup[wheel] : steerByGroup[wheel], true);
            }
            split.renderer.enabled = false;
        }
        Debug.Log("G82 wheel visuals connected: " + wheels.Count);
    }

    private Split PrepareSplit(Transform source, Transform parent, Vector3[] centers, bool rolling)
    {
        if (source == null || source.parent != parent || !source.gameObject.activeInHierarchy) return null;
        var filter = source.GetComponent<MeshFilter>();
        var renderer = source.GetComponent<MeshRenderer>();
        Mesh mesh = filter != null ? filter.sharedMesh : null;
        if (renderer == null || mesh == null || !mesh.isReadable || mesh.subMeshCount == 0) return null;
        Vector3[] vertices = mesh.vertices;
        var split = new Split { filter = filter, renderer = renderer, rolling = rolling,
            triangles = new List<int>[4, mesh.subMeshCount], bounds = new Bounds[4], present = new bool[4] };
        for (int wheel = 0; wheel < 4; ++wheel)
            for (int sub = 0; sub < mesh.subMeshCount; ++sub) split.triangles[wheel, sub] = new List<int>();
        for (int sub = 0; sub < mesh.subMeshCount; ++sub)
        {
            if (mesh.GetTopology(sub) != MeshTopology.Triangles) return null;
            int[] indices = mesh.GetTriangles(sub);
            for (int j = 0; j < indices.Length; j += 3)
            {
                Vector3 localCenter = (vertices[indices[j]] + vertices[indices[j + 1]] + vertices[indices[j + 2]]) / 3f;
                Vector3 worldCenter = source.TransformPoint(localCenter);
                int nearest = -1;
                float best = float.PositiveInfinity;
                for (int wheel = 0; wheel < 4; ++wheel)
                {
                    float d = (worldCenter - centers[wheel]).sqrMagnitude;
                    if (d < best) { best = d; nearest = wheel; }
                }
                // A wheel part should be close to its rim, and never span wheels.
                if (nearest < 0 || best > 0.9f * 0.9f) return null;
                for (int k = 0; k < 3; ++k)
                {
                    int index = indices[j + k];
                    split.triangles[nearest, sub].Add(index);
                    if (!split.present[nearest]) { split.bounds[nearest] = new Bounds(vertices[index], Vector3.zero); split.present[nearest] = true; }
                    else split.bounds[nearest].Encapsulate(vertices[index]);
                }
            }
        }
        return split;
    }

    private Transform FindExact(string name)
    {
        Transform found = null;
        foreach (Transform part in GetComponentsInChildren<Transform>(true))
        {
            if (part.name != name) continue;
            if (found != null) return null;
            found = part;
        }
        return found;
    }

    private void LateUpdate()
    {
        foreach (var wheel in wheels)
        {
            if (wheel.collider == null) continue;
            if (wheel.pose == null) wheel.pose = new NeonWheelVisualPose(wheel.collider, wheel.steering, wheel.rolling);
            wheel.pose.Update();
        }
    }

    private void OnDestroy()
    {
        foreach (Mesh mesh in generatedMeshes) if (mesh != null) Destroy(mesh);
    }
}
