using System;
using System.Collections.Generic;
using UnityEngine;

// The imported C63 steering wheel consists of separate material groups.
// Reparent just those groups around a shared pivot on the selected model.
public sealed class C63SteeringWheelVisuals : MonoBehaviour
{
    private PrototypeCarController car;
    private Transform pivot;
    private float angle;
    private Vector3 shaftAxisLocal;
    private Quaternion restRotation;

    public Vector3 ShaftAxisLocal => shaftAxisLocal;
    public Vector3 WheelCenterLocal => pivot != null ? pivot.localPosition : Vector3.zero;
    public float DisplayedAngle => angle;

    public void Configure(PrototypeCarController controller)
    {
        car = controller;
        if (car == null) return;
        var parts = new List<Transform>();
        foreach (Transform part in GetComponentsInChildren<Transform>(true))
        {
            const string prefix = "c63:ANC_SteeringWheel_";
            if (!part.name.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string suffix = part.name.Substring(prefix.Length);
            if (suffix.Length != 2 || !int.TryParse(suffix, out _)) continue;
            parts.Add(part);
        }
        if (parts.Count != 26) { Debug.LogWarning("C63 steering wheel animation skipped: unexpected model hierarchy."); return; }
        // The shaft is the normal of the imported wheel plane. Measured from
        // the wheel mesh, it slopes DOWN towards the dashboard. Transform it
        // through the import hierarchy so it stays correct when the vehicle
        // or the imported model is rotated.
        Transform basis = parts[0];
        Vector3 shaft = transform.InverseTransformDirection(
            basis.TransformDirection(new Vector3(0f, -0.344f, 0.939f))).normalized;
        Vector3 right = transform.InverseTransformDirection(basis.TransformDirection(Vector3.right)).normalized;
        Vector3 up = Vector3.Cross(shaft, right).normalized;
        right = Vector3.Cross(up, shaft).normalized;
        if (shaft.sqrMagnitude < .99f || up.sqrMagnitude < .99f || right.sqrMagnitude < .99f)
        { Debug.LogWarning("C63 steering wheel animation skipped: unexpected wheel axes."); return; }

        // Renderer.bounds is an axis-aligned WORLD box: its centre shifts as
        // the car turns. Use model-fixed axes to validate the assembly.
        Vector3 min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        bool found = false;
        foreach (Transform part in parts)
            foreach (Renderer renderer in part.GetComponentsInChildren<Renderer>(true))
            {
                Bounds bounds = renderer.localBounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 p = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                        (corner & 1) == 0 ? -1f : 1f,
                        (corner & 2) == 0 ? -1f : 1f,
                        (corner & 4) == 0 ? -1f : 1f));
                    p = transform.InverseTransformPoint(renderer.transform.TransformPoint(p));
                    Vector3 projected = new Vector3(Vector3.Dot(p, right), Vector3.Dot(p, up), Vector3.Dot(p, shaft));
                    min = Vector3.Min(min, projected);
                    max = Vector3.Max(max, projected);
                    found = true;
                }
            }
        Vector3 size = max - min;
        if (!found || size.x < .1f || size.y < .1f || size.x > 1f || size.y > 1f || size.z > 1f)
        { Debug.LogWarning("C63 steering wheel animation skipped: unexpected bounds."); return; }
        // The rim is not perfectly circular, so the middle of its bounding
        // box is above the steering shaft and makes the hub visibly orbit.
        // Group 16 is the small, symmetrical central ring of this model. Its
        // local mesh centre lies on the shaft, irrespective of vehicle yaw.
        Transform hubPart = parts.Find(part => part.name == "c63:ANC_SteeringWheel_16");
        Renderer[] hubRenderers = hubPart != null ? hubPart.GetComponentsInChildren<Renderer>(true) : Array.Empty<Renderer>();
        if (hubRenderers.Length != 1)
        { Debug.LogWarning("C63 steering wheel animation skipped: central hub not found."); return; }
        Renderer hub = hubRenderers[0];
        Vector3 hubCentre = transform.InverseTransformPoint(hub.transform.TransformPoint(hub.localBounds.center));
        Vector3 hubProjected = new Vector3(Vector3.Dot(hubCentre, right), Vector3.Dot(hubCentre, up), Vector3.Dot(hubCentre, shaft));
        if (hubProjected.x < min.x || hubProjected.x > max.x || hubProjected.y < min.y || hubProjected.y > max.y ||
            hubProjected.z < min.z || hubProjected.z > max.z)
        { Debug.LogWarning("C63 steering wheel animation skipped: central hub is outside the wheel."); return; }
        shaftAxisLocal = shaft;
        pivot = new GameObject("C63 steering wheel pivot").transform;
        pivot.SetParent(transform, false);
        pivot.localPosition = hubCentre;
        restRotation = pivot.localRotation;
        foreach (Transform part in parts) part.SetParent(pivot, true);
    }

    private void LateUpdate()
    {
        if (pivot == null || car == null) return;
        angle = Mathf.Lerp(angle, car.SteeringAngle * 14f, 1f - Mathf.Exp(-20f * Time.deltaTime));
        // Positive road-wheel steering turns the top of the wheel to the right.
        pivot.localRotation = Quaternion.AngleAxis(-angle, shaftAxisLocal) * restRotation;
    }
}
