using System;
using UnityEngine;

// The imported BMW has separate meshes for each needle and its center cap.
// Give each pair a pivot at the actual centre of its round cap. The imported
// mesh origins sit above the caps and cannot be used as needle pivots.
[RequireComponent(typeof(PrototypeCarController))]
public sealed class BmwDashboardNeedles : MonoBehaviour
{
    private sealed class Needle
    {
        public Transform pivot;
        public Quaternion restRotation;
    }

    private PrototypeCarController car;
    private Needle speedNeedle;
    private Needle rpmNeedle;

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        Transform model = transform.Find("Imported BMW (visual)");
        if (model == null) return;
        Transform[] parts = model.GetComponentsInChildren<Transform>(true);
        speedNeedle = MakeNeedle(parts, "e92_needle_speedo_");
        rpmNeedle = MakeNeedle(parts, "e92_needle_tacho_");
        if (speedNeedle == null || rpmNeedle == null)
            Debug.LogWarning("BMW dashboard needles unavailable: expected needle meshes were not found.");
    }

    private Needle MakeNeedle(Transform[] parts, string prefix)
    {
        Transform hub = null;
        Transform pointer = null;
        foreach (Transform part in parts)
        {
            if (!part.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            if (part.name.EndsWith("plastic_interior_0", StringComparison.OrdinalIgnoreCase)) hub = part;
            else if (part.name.EndsWith("needles_0", StringComparison.OrdinalIgnoreCase)) pointer = part;
        }
        if (hub == null || pointer == null) return null;

        Transform pivot = new GameObject(prefix + "pivot").transform;
        pivot.SetParent(transform, false);
        pivot.SetPositionAndRotation(CapCentre(hub), hub.rotation);
        Quaternion rest = pivot.localRotation;
        hub.SetParent(pivot, true);
        pointer.SetParent(pivot, true);
        return new Needle { pivot = pivot, restRotation = rest };
    }

    private static Vector3 CapCentre(Transform hub)
    {
        MeshFilter filter = hub.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null) return hub.position;
        // glTFast keeps this mesh readable. Preserve the calibrated centre if
        // a later import strips its CPU vertex data in the player build.
        if (!filter.sharedMesh.isReadable)
            return hub.TransformPoint(new Vector3(0f, -0.03753776f, -0.54469436f));
        Vector3[] vertices = filter.sharedMesh.vertices;
        if (vertices.Length == 0) return hub.position;
        // The cap is the widest part of this mesh. Its opposite X extrema
        // identify the centre of the circular cap, excluding the narrow stalk.
        Vector3 left = vertices[0], right = vertices[0];
        foreach (Vector3 vertex in vertices)
        {
            if (vertex.x < left.x) left = vertex;
            if (vertex.x > right.x) right = vertex;
        }
        return hub.TransformPoint((left + right) * 0.5f);
    }

    private void LateUpdate()
    {
        if (car == null) return;
        // Angles are calibrated from the source dial's texture UVs and needle
        // tip geometry after Unity's X reflection. The artwork is marked to
        // 260 km/h and 8000 rpm; its UV mapping slightly distorts the sweep.
        SetNeedle(speedNeedle, CalibratedAngle(car.SpeedKmh, 100f, 260f, -129f, -30.3f, 130.85f));
        SetNeedle(rpmNeedle, CalibratedAngle(car.EngineRpm, 4000f, 8000f, -122.8f, 2.3f, 132.6f));
    }

    private static float CalibratedAngle(float value, float middle, float maximum, float start, float centre, float end)
    {
        return value <= middle
            ? Mathf.Lerp(start, centre, Mathf.InverseLerp(0f, middle, value))
            : Mathf.Lerp(centre, end, Mathf.InverseLerp(middle, maximum, value));
    }

    private static void SetNeedle(Needle needle, float angle)
    {
        if (needle == null || needle.pivot == null) return;
        needle.pivot.localRotation = needle.restRotation * Quaternion.AngleAxis(angle, Vector3.up);
    }
}
