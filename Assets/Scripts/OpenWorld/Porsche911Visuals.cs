using System.Collections.Generic;
using UnityEngine;

// The supplied 911 model is exported with separate suspension, rolling and
// steering-wheel groups. Bind them to the shared drivable chassis without
// modifying the imported asset or parked display copies.
public sealed class Porsche911Visuals : MonoBehaviour
{
    private sealed class Wheel
    {
        public NeonWheelVisualPose pose;
        public WheelCollider collider;
        public Transform suspension, rolling;
        public Vector3 rest;
        public float angle;
    }

    private readonly List<Wheel> wheels = new List<Wheel>(4);
    private PrototypeCarController car;
    private Transform steeringWheel;
    private Quaternion steeringRest;
    private float steeringAngle;

    public int BoundWheelCount => wheels.Count;
    public bool HasSteeringWheel => steeringWheel != null;

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || controller.wheels == null || controller.wheels.Length != 4 || transform.childCount == 0) return;
        Transform body = transform.GetChild(0);
        string[] suffixes = { "FL", "FR", "RL", "RR" };
        var groups = new Transform[4];
        var rolls = new Transform[4];
        for (int i = 0; i < suffixes.Length; i++)
        {
            groups[i] = FindUnique(body, "Porsche_Wheel_" + suffixes[i]);
            rolls[i] = groups[i] != null ? FindUnique(groups[i], "Porsche_Roll_" + suffixes[i]) : null;
            if (groups[i] == null || rolls[i] == null || rolls[i].GetComponentInChildren<Renderer>() == null)
            { Debug.LogWarning("Porsche 911 wheel group missing: " + suffixes[i]); return; }
        }

        var available = new List<int> { 0, 1, 2, 3 };
        var matches = new int[4];
        for (int i = 0; i < 4; i++)
        {
            WheelCollider collider = controller.wheels[i]?.collider;
            if (collider == null) return;
            float best = float.PositiveInfinity;
            int match = -1;
            foreach (int candidate in available)
            {
                float distance = (groups[candidate].position - collider.transform.TransformPoint(collider.center)).sqrMagnitude;
                if (distance < best) { best = distance; match = candidate; }
            }
            if (match < 0 || best > 1.2f * 1.2f)
            { Debug.LogWarning("Porsche 911 wheel positions do not match the shared chassis"); return; }
            matches[i] = match;
            available.Remove(match);
        }

        for (int i = 0; i < 4; i++)
        {
            int match = matches[i];
            Transform suspension = new GameObject("Porsche suspension " + suffixes[match]).transform;
            suspension.SetParent(transform, false);
            suspension.position = groups[match].position;
            Transform rolling = new GameObject("Porsche rolling " + suffixes[match]).transform;
            rolling.SetParent(suspension, false);
            groups[match].SetParent(suspension, true);
            rolls[match].SetParent(rolling, true);
            wheels.Add(new Wheel { collider = controller.wheels[i].collider, suspension = suspension,
                rolling = rolling, rest = suspension.localPosition });
        }

        // The shared chassis suspension settles lower than this asset's authored
        // wheel centres. Lower only the body after the four suspension groups
        // have been detached: the tyres keep their collider-driven ground contact,
        // while the arches return to the supplied model's low stance.
        body.localPosition += Vector3.down * .09f;

        steeringWheel = FindUnique(body, "Porsche_SteeringWheel");
        if (steeringWheel != null)
            steeringRest = Quaternion.Inverse(transform.rotation) * steeringWheel.rotation;
        else Debug.LogWarning("Porsche 911 steering wheel group is unavailable.");
        car = controller;
    }

    private void LateUpdate()
    {
        if (car == null) return;
        foreach (var wheel in wheels)
        {
            if (wheel.collider == null) continue;
            if (wheel.pose == null) wheel.pose = new NeonWheelVisualPose(wheel.collider, wheel.suspension, wheel.rolling);
            wheel.pose.Update();
        }
        if (steeringWheel != null)
        {
            steeringAngle = Mathf.Lerp(steeringAngle, car.SteeringAngle * 14f, 1f - Mathf.Exp(-20f * Time.deltaTime));
            steeringWheel.rotation = transform.rotation *
                Quaternion.AngleAxis(steeringAngle, new Vector3(0f, .35f, -.94f).normalized) * steeringRest;
        }
    }

    private static Transform FindUnique(Transform root, string name)
    {
        Transform found = null;
        foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
        {
            if (candidate.name != name) continue;
            if (found != null) return null;
            found = candidate;
        }
        return found;
    }
}
