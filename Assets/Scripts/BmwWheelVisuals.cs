using System;
using System.Collections.Generic;
using UnityEngine;

// Rebuilds visual pivots at runtime because the imported BMW has separate flat
// mesh nodes, rather than complete wheel assemblies with a common pivot.
// Does not alter the glTF asset or the colliders used for vehicle physics.
[RequireComponent(typeof(PrototypeCarController))]
public sealed class BmwWheelVisuals : MonoBehaviour
{
    private sealed class Assembly
    {
        public NeonWheelVisualPose pose;
        public WheelCollider collider;
        public Transform steeringPivot;
        public Transform rollingPivot;
        public Vector3 restPosition;
        public Vector3 axleDirection;
        public float rollDegrees;
    }

    private readonly List<Assembly> assemblies = new List<Assembly>(4);

    private void Awake()
    {
        Transform model = transform.Find("Imported BMW (visual)");
        var controller = GetComponent<PrototypeCarController>();
        if (model == null || controller.wheels == null || controller.wheels.Length != 4)
            return;

        var rims = new List<Transform>();
        var tires = new List<Transform>();
        var brakes = new List<Transform>();
        foreach (Transform part in model.GetComponentsInChildren<Transform>(true))
        {
            if (part.name.StartsWith("e92_wheel_05a_19x9", StringComparison.OrdinalIgnoreCase))
                rims.Add(part);
            else if (part.name.StartsWith("Object_4.", StringComparison.OrdinalIgnoreCase))
                tires.Add(part);
            else if (part.name.StartsWith("amdb11_brakedisc_", StringComparison.OrdinalIgnoreCase))
                brakes.Add(part);
        }

        // Refuse to restructure an unexpected or incomplete asset.
        if (rims.Count != 4 || tires.Count != 4)
        {
            Debug.LogWarning("BMW wheel visual setup skipped: expected four rims and tires.");
            return;
        }

        var matches = new Transform[4];
        var remaining = new List<Transform>(rims);
        for (int i = 0; i < controller.wheels.Length; i++)
        {
            WheelCollider collider = controller.wheels[i]?.collider;
            if (collider == null) return;
            Transform closest = Closest(remaining, collider.transform.position);
            if (closest == null || Vector3.Distance(closest.position, collider.transform.position) > 0.8f)
            {
                Debug.LogWarning("BMW wheel visual setup skipped: wheel locations do not match the vehicle.");
                return;
            }
            matches[i] = closest;
            remaining.Remove(closest);
        }

        // The imported wheel meshes have camber. Their local X axes are the
        // actual axles, which are slightly tilted relative to the car's X axis.
        // Keep that tilt while rolling so the wheels do not wobble.
        var axles = new Vector3[matches.Length];
        foreach (Transform rim in matches)
            if (ClosestDistance(tires, rim.position) > 0.2f)
            {
                Debug.LogWarning("BMW wheel visual setup skipped: a tire does not match its rim.");
                return;
            }
        for (int i = 0; i < matches.Length; i++)
        {
            Vector3 axle = transform.InverseTransformDirection(matches[i].right).normalized;
            if (Mathf.Abs(Vector3.Dot(axle, Vector3.right)) < 0.8f)
            {
                Debug.LogWarning("BMW wheel visual setup skipped: unexpected wheel axle orientation.");
                return;
            }
            // Both sides must roll in the same direction despite mirrored meshes.
            axles[i] = Vector3.Dot(axle, Vector3.right) < 0f ? -axle : axle;
        }

        for (int i = 0; i < matches.Length; i++)
        {
            Transform rim = matches[i];
            var pivot = new GameObject("BMW steering pivot " + (i + 1)).transform;
            pivot.SetParent(transform, false);
            pivot.position = rim.position;
            var rolling = new GameObject("BMW rolling pivot " + (i + 1)).transform;
            rolling.SetParent(pivot, false);
            var assembly = new Assembly {
                collider = controller.wheels[i].collider,
                steeringPivot = pivot,
                rollingPivot = rolling,
                restPosition = pivot.localPosition,
                axleDirection = axles[i]
            };
            assemblies.Add(assembly);
            Transform tire = Closest(tires, rim.position);
            tires.Remove(tire);
            rim.SetParent(rolling, true);
            tire.SetParent(rolling, true);
        }

        // Brake discs rotate with the rim; calipers follow steering only.
        foreach (Transform brake in brakes)
        {
            Assembly nearest = null;
            float best = float.PositiveInfinity;
            foreach (Assembly assembly in assemblies)
            {
                float distance = Vector3.Distance(brake.position, assembly.steeringPivot.position);
                if (distance < best) { best = distance; nearest = assembly; }
            }
            if (nearest != null && best < 0.55f)
            {
                bool caliper = brake.name.IndexOf("caliper", StringComparison.OrdinalIgnoreCase) >= 0;
                brake.SetParent(caliper ? nearest.steeringPivot : nearest.rollingPivot, true);
            }
        }
        Debug.Log("BMW wheel visuals connected: " + assemblies.Count);
    }

    private void LateUpdate()
    {
        foreach (var wheel in assemblies)
        {
            if (wheel.collider == null || !wheel.steeringPivot.gameObject.activeInHierarchy) continue;
            if (wheel.pose == null) wheel.pose = new NeonWheelVisualPose(wheel.collider, wheel.steeringPivot, wheel.rollingPivot, wheel.axleDirection);
            wheel.pose.Update();
        }
    }

    private static Transform Closest(List<Transform> parts, Vector3 position)
    {
        Transform nearest = null;
        float best = float.PositiveInfinity;
        foreach (Transform part in parts)
        {
            float distance = (part.position - position).sqrMagnitude;
            if (distance < best) { best = distance; nearest = part; }
        }
        return nearest;
    }

    private static float ClosestDistance(List<Transform> parts, Vector3 position)
    {
        Transform nearest = Closest(parts, position);
        return nearest == null ? float.PositiveInfinity : Vector3.Distance(nearest.position, position);
    }
}
