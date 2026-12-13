using System.Collections.Generic;
using UnityEngine;

// Visual pivots only: the existing WheelColliders and powertrain stay unchanged.
public sealed class G82ReplacementVisuals : MonoBehaviour
{
    private sealed class Wheel
    {
        public NeonWheelVisualPose pose;
        public WheelCollider collider;
        public Transform steering, rolling;
        public Vector3 restPosition;
        public float angle;
    }
    private readonly List<Wheel> wheels = new List<Wheel>(4);
    private PrototypeCarController car;
    private Transform steeringWheel;
    private Quaternion steeringRest;
    private float displayedSteering;
    public int ConnectedWheelCount => wheels.Count;
    public bool SteeringConnected => steeringWheel != null;

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || controller.wheels == null || controller.wheels.Length != 4 || wheels.Count != 0) return;
        var groups = new Transform[4];
        var rolls = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            groups[i] = FindUnique(transform, "NeonG82_Wheel_" + (i + 1));
            rolls[i] = groups[i] != null ? FindUnique(groups[i], "NeonG82_Roll_" + (i + 1)) : null;
            if (groups[i] == null || rolls[i] == null || rolls[i].GetComponentInChildren<Renderer>() == null)
            { Debug.LogWarning("New G82 wheel group missing: " + (i + 1)); return; }
        }
        Transform wheel = FindUnique(transform, "NeonG82_SteeringWheel");
        if (wheel == null || wheel.GetComponentInChildren<Renderer>() == null)
        { Debug.LogWarning("New G82 steering wheel group missing"); return; }
        int[] match = new int[4];
        var remaining = new List<int> { 0, 1, 2, 3 };
        for (int i = 0; i < 4; i++)
        {
            WheelCollider collider = controller.wheels[i]?.collider;
            if (collider == null) return;
            int bestIndex = -1;
            float best = float.PositiveInfinity;
            foreach (int candidate in remaining)
            {
                float distance = (groups[candidate].position - collider.transform.TransformPoint(collider.center)).sqrMagnitude;
                if (distance < best) { best = distance; bestIndex = candidate; }
            }
            if (bestIndex < 0 || best > 1.2f * 1.2f)
            { Debug.LogWarning("New G82 wheels do not match the existing chassis"); return; }
            match[i] = bestIndex;
            remaining.Remove(bestIndex);
        }
        for (int i = 0; i < 4; i++)
        {
            int index = match[i];
            var pivot = new GameObject("G82 replacement steering pivot " + (i + 1)).transform;
            pivot.SetParent(transform, false);
            pivot.position = groups[index].position;
            var rolling = new GameObject("G82 replacement rolling pivot " + (i + 1)).transform;
            rolling.SetParent(pivot, false);
            groups[index].SetParent(pivot, true);
            rolls[index].SetParent(rolling, true);
            wheels.Add(new Wheel { collider = controller.wheels[i].collider,
                steering = pivot, rolling = rolling, restPosition = pivot.localPosition });
        }
        steeringWheel = new GameObject("G82 replacement cockpit steering pivot").transform;
        steeringWheel.SetParent(transform, false);
        steeringWheel.position = wheel.position;
        steeringRest = Quaternion.Inverse(transform.rotation) * steeringWheel.rotation;
        wheel.SetParent(steeringWheel, true);
        car = controller;
        Debug.Log("New G82 visual connected: four wheels and cockpit steering");
    }

    private void LateUpdate()
    {
        foreach (var wheel in wheels)
        {
            if (wheel.collider == null) continue;
            if (wheel.pose == null) wheel.pose = new NeonWheelVisualPose(wheel.collider, wheel.steering, wheel.rolling);
            wheel.pose.Update();
        }
        if (steeringWheel == null || car == null) return;
        displayedSteering = Mathf.Lerp(displayedSteering, car.SteeringAngle * 14f, 1f - Mathf.Exp(-20f * Time.deltaTime));
        steeringWheel.rotation = transform.rotation * Quaternion.AngleAxis(displayedSteering,
            new Vector3(0f, .35f, -.94f).normalized) * steeringRest;
    }

    private static Transform FindUnique(Transform root, string name)
    {
        Transform result = null;
        foreach (Transform part in root.GetComponentsInChildren<Transform>(true))
        {
            if (part.name != name) continue;
            if (result != null) return null;
            result = part;
        }
        return result;
    }
}
