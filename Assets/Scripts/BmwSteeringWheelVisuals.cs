using System;
using System.Collections.Generic;
using UnityEngine;

// The BMW import stores the steering wheel as four separate material meshes.
// Rotate the complete assembly about the centre of its leather rim, preserving
// the original steering-column tilt and all relative part positions.
[RequireComponent(typeof(PrototypeCarController))]
public sealed class BmwSteeringWheelVisuals : MonoBehaviour
{
    private const float SteeringRatio = 14f;
    private PrototypeCarController car;
    private Transform pivot;
    private Quaternion restRotation;
    private float displayedAngle;

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        Transform model = transform.Find("Imported BMW (visual)");
        if (model == null) return;

        var parts = new List<Transform>();
        Transform rim = null;
        foreach (Transform part in model.GetComponentsInChildren<Transform>(true))
        {
            if (!part.name.StartsWith("e92_steer_m3_", StringComparison.OrdinalIgnoreCase)) continue;
            parts.Add(part);
            if (part.name.EndsWith("e92_leather_0", StringComparison.OrdinalIgnoreCase)) rim = part;
        }
        if (rim == null || parts.Count == 0)
        {
            Debug.LogWarning("BMW steering wheel setup skipped: steering wheel meshes were not found.");
            return;
        }

        MeshFilter rimMesh = rim.GetComponent<MeshFilter>();
        Vector3 centre = rimMesh != null && rimMesh.sharedMesh != null
            ? rim.TransformPoint(rimMesh.sharedMesh.bounds.center) : rim.position;
        pivot = new GameObject("BMW steering wheel pivot").transform;
        pivot.SetParent(transform, false);
        pivot.SetPositionAndRotation(centre, rim.rotation);
        restRotation = pivot.localRotation;
        foreach (Transform part in parts) part.SetParent(pivot, true);
        Debug.Log("BMW steering wheel visuals connected: " + parts.Count);
    }

    private void LateUpdate()
    {
        if (pivot == null || car == null) return;
        // Local Y is the wheel's shaft: its mesh is a ring in the XZ plane.
        // In the imported Unity coordinates, positive local-Y rotation moves
        // the top of the rim to the driver's right (clockwise in the cockpit).
        float targetAngle = car.SteeringAngle * SteeringRatio;
        displayedAngle = Mathf.Lerp(displayedAngle, targetAngle, 1f - Mathf.Exp(-20f * Time.deltaTime));
        pivot.localRotation = restRotation * Quaternion.AngleAxis(displayedAngle, Vector3.up);
    }
}
