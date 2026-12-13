using System.Collections.Generic;
using UnityEngine;

// Wheel parts are separate nodes in the 3D Cars Studio F82 asset. This only
// animates the selected instance; parked cars and physics remain unchanged.
public sealed class F82WheelVisuals : MonoBehaviour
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

    private readonly List<Wheel> wheels = new List<Wheel>(4);
    public int ConnectedWheelCount => wheels.Count;

    public void Configure(PrototypeCarController car)
    {
        if (car == null || car.wheels == null || car.wheels.Length != 4 || transform.childCount == 0) return;
        // The first child is the imported body. Wheel parts are detached from it
        // below, so the body can be aligned without moving the grounded wheels.
        Transform modelRoot = transform.GetChild(0);
        // Each range contains rim, logo, tyre and brake disc. Calipers steer
        // separately so they do not rotate with the rim.
        int[] starts = { 84, 91, 98, 105 };
        var groups = new List<Transform[]>();
        var centres = new List<Vector3>();
        var calipers = new List<Transform>();
        foreach (int start in starts)
        {
            var parts = new Transform[7];
            for (int i = 0; i < parts.Length; ++i)
            {
                parts[i] = FindExact("object." + (start + i).ToString("000"));
                if (parts[i] == null)
                { Debug.LogWarning("F82 wheel animation skipped: expected wheel parts missing."); return; }
            }
            Transform caliper = FindExact("object." + (112 + groups.Count).ToString("000"));
            var renderers = parts[0].GetComponentsInChildren<Renderer>(true);
            if (caliper == null || renderers.Length == 0) return;
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; ++i) bounds.Encapsulate(renderers[i].bounds);
            groups.Add(parts); centres.Add(bounds.center); calipers.Add(caliper);
        }

        var matched = new int[4];
        var available = new List<int> { 0, 1, 2, 3 };
        for (int i = 0; i < 4; ++i)
        {
            var collider = car.wheels[i]?.collider;
            if (collider == null) return;
            float best = float.PositiveInfinity;
            int chosen = -1;
            foreach (int candidate in available)
            {
                float distance = (centres[candidate] - collider.transform.position).sqrMagnitude;
                if (distance < best) { best = distance; chosen = candidate; }
            }
            if (chosen < 0 || best > 1.2f * 1.2f)
            { Debug.LogWarning("F82 wheel animation skipped: wheel positions do not match chassis."); return; }
            matched[i] = chosen;
            available.Remove(chosen);
        }

        for (int i = 0; i < 4; ++i)
        {
            int group = matched[i];
            var steer = new GameObject("F82 steering pivot " + (i + 1)).transform;
            steer.SetParent(transform, false);
            steer.position = centres[group];
            var roll = new GameObject("F82 rolling pivot " + (i + 1)).transform;
            roll.SetParent(steer, false);
            foreach (Transform part in groups[group]) part.SetParent(roll, true);
            calipers[group].SetParent(steer, true);
            wheels.Add(new Wheel { collider = car.wheels[i].collider, steering = steer,
                rolling = roll, restPosition = steer.localPosition });
        }
        // The selected-model importer puts the model's lowest point 0.70 m
        // below the chassis origin. At normal suspension height the chassis is
        // higher than that, while the wheel visuals already follow ground contact.
        // Bring only the body down to the corresponding showroom ride height;
        // the detached wheel pivots and all WheelColliders stay where they are.
        float expectedRideHeight = 0f;
        foreach (Wheel wheel in wheels)
        {
            var profile = car.GetComponent<NeonTuningProfile>();
            Vector3 restCentre = profile != null ? profile.BaseSuspensionWheelCentre(wheel.collider) :
                wheel.collider.transform.TransformPoint(wheel.collider.center - Vector3.up *
                    (wheel.collider.suspensionDistance * (1f - wheel.collider.suspensionSpring.targetPosition)));
            expectedRideHeight += wheel.collider.radius - car.transform.InverseTransformPoint(restCentre).y;
        }
        expectedRideHeight /= wheels.Count;
        float bodyOffset = Mathf.Clamp(expectedRideHeight - 0.70f, 0f, 0.25f);
        modelRoot.localPosition -= Vector3.up * bodyOffset;
        Debug.Log("F82 wheel visuals connected: " + wheels.Count + "; body alignment " + bodyOffset.ToString("F3") + " m");
    }

    private Transform FindExact(string name)
    {
        Transform result = null;
        foreach (Transform part in GetComponentsInChildren<Transform>(true))
        {
            if (part.name != name) continue;
            if (result != null) return null;
            result = part;
        }
        return result;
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
