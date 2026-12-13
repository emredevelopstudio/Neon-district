using System.Collections.Generic;
using UnityEngine;

// Connects the C63's four imported wheel groups to the shared chassis.  The
// parked copy stays untouched; only the selected driving model is animated.
public sealed class C63WheelVisuals : MonoBehaviour
{
    private sealed class Wheel
    {
        public NeonWheelVisualPose pose;
        public WheelCollider collider;
        public Transform steering;
        public Transform rolling;
        public Vector3 restPosition;
        public float roll;
    }

    private readonly List<Wheel> wheels = new List<Wheel>();

    public void Configure(PrototypeCarController car)
    {
        if (car == null || car.wheels == null || car.wheels.Length != 4) return;
        var groups = new List<Transform>();
        foreach (Transform part in GetComponentsInChildren<Transform>(true))
            if (part.name == "3DWheel Front L" || part.name == "3DWheel Front R" ||
                part.name == "3DWheel Rear L" || part.name == "3DWheel Rear R") groups.Add(part);
        if (groups.Count != 4) { Debug.LogWarning("C63 wheel animation skipped: four wheel groups not found."); return; }

        var remaining = new List<Transform>(groups);
        var matches = new Transform[4];
        var centers = new Vector3[4];
        for (int i = 0; i < car.wheels.Length; ++i)
        {
            WheelCollider collider = car.wheels[i]?.collider;
            if (collider == null) return;
            float best = float.PositiveInfinity;
            foreach (Transform group in remaining)
            {
                Renderer[] parts = group.GetComponentsInChildren<Renderer>(true);
                if (parts.Length == 0) continue;
                Bounds bounds = parts[0].bounds;
                for (int n = 1; n < parts.Length; ++n) bounds.Encapsulate(parts[n].bounds);
                float distance = (bounds.center - collider.transform.position).sqrMagnitude;
                if (distance < best) { best = distance; matches[i] = group; centers[i] = bounds.center; }
            }
            if (matches[i] == null || best > 1.2f * 1.2f)
            { Debug.LogWarning("C63 wheel animation skipped: wheel positions do not match chassis."); return; }
            remaining.Remove(matches[i]);
        }

        for (int i = 0; i < matches.Length; ++i)
        {
            var steer = new GameObject("C63 steering pivot " + (i + 1)).transform;
            steer.SetParent(transform, false);
            steer.position = centers[i];
            var roll = new GameObject("C63 rolling pivot " + (i + 1)).transform;
            roll.SetParent(steer, false);
            matches[i].SetParent(roll, true);
            // This source puts its gold caliper inside the complete wheel group.
            // Keep the disc/rim/tyre rolling, but let the caliper follow only the
            // steering and suspension. Match direct source roots, not their meshes.
            foreach (Transform part in matches[i].GetComponentsInChildren<Transform>(true))
                if (part.parent == matches[i] && part.name.StartsWith("c63:SM_Brake_", System.StringComparison.Ordinal))
                    part.SetParent(steer, true);
            wheels.Add(new Wheel { collider = car.wheels[i].collider, steering = steer,
                rolling = roll, restPosition = steer.localPosition });
        }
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
}
