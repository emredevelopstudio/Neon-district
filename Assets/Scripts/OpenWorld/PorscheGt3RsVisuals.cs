using System;
using System.Collections.Generic;
using UnityEngine;

// Binds the supplied GT3 RS meshes to the existing four WheelColliders.
public sealed class PorscheGt3RsVisuals : MonoBehaviour
{
    private sealed class Wheel
    {
        public WheelCollider collider;
        public Transform steering, rolling;
        public NeonWheelVisualPose pose;
    }

    private readonly List<Wheel> wheels = new List<Wheel>(4);
    private PrototypeCarController car;
    private Transform steeringWheel;
    private Quaternion steeringRest;
    private Transform tachometerNeedle, redundantNeedle;
    private Transform leftDoor, rightDoor;
    private Quaternion tachometerRest;
    private float steeringAngle;
    public int BoundWheelCount => wheels.Count;
    public bool DoorsReady => leftDoor != null && rightDoor != null;

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || controller.wheels == null || controller.wheels.Length != 4) return;
        var rims = new List<Transform>();
        var tyres = new List<Transform>();
        var brakes = new List<Transform>();
        Transform automaticShifter = null;
        var manualShifterParts = new List<Transform>(3);
        foreach (Transform part in GetComponentsInChildren<Transform>(true))
        {
            string n = part.name;
            if (n.StartsWith("TwiXeR_992_gt3rs_style_1_chrome_wheels_20x9", StringComparison.OrdinalIgnoreCase) &&
                part.GetComponent<Renderer>() == null && part.GetComponentInChildren<Renderer>() != null) rims.Add(part);
            else if (n.StartsWith("Object_4.", StringComparison.OrdinalIgnoreCase) && part.GetComponent<Renderer>() == null &&
                part.GetComponentInChildren<Renderer>() != null) tyres.Add(part);
            else if (n.StartsWith("amdb11_brakedisc_FR.", StringComparison.OrdinalIgnoreCase) && part.GetComponent<Renderer>() == null &&
                part.GetComponentInChildren<Renderer>() != null) brakes.Add(part);
            else if (n == "TwiXeR_992_steer_3") steeringWheel = part;
            else if (n == "TwiXeR_992_needle_tacho_9000") tachometerNeedle = part;
            else if (n == "TwiXeR_992_needle_tacho") redundantNeedle = part;
            else if (n == "TwiXeR_992_shifter_A") automaticShifter = part;
            else if (n == "TwiXeR_992_shifter_base_M" || n == "TwiXeR_992_shifter_boot_M" || n == "TwiXeR_992_shifter_knob_M") manualShifterParts.Add(part);
        }
        // This asset contains overlapping manual and automatic variants.
        // The GT3 RS is PDK-only: preserve the automatic mesh and hide the
        // complete manual assembly only when both variants are present.
        if (automaticShifter != null && automaticShifter.GetComponentInChildren<Renderer>(true) != null && manualShifterParts.Count == 3)
            foreach (Transform part in manualShifterParts) part.gameObject.SetActive(false);
        if (rims.Count != 4 || tyres.Count != 4 || brakes.Count != 4)
        {
            Debug.LogWarning($"GT3 RS wheel hierarchy differs from expected: {rims.Count} rims, {tyres.Count} tyres, {brakes.Count} brakes.");
            return;
        }
        var groups = new Transform[4, 3];
        var centres = new Vector3[4];
        for (int i = 0; i < 4; i++)
        {
            var collider = controller.wheels[i]?.collider;
            if (collider == null) return;
            Vector3 point = collider.transform.TransformPoint(collider.center);
            groups[i, 0] = TakeClosest(rims, point);
            if (groups[i, 0] == null) return;
            centres[i] = BoundsOf(groups[i, 0]).center;
            groups[i, 1] = TakeClosest(tyres, centres[i]);
            groups[i, 2] = TakeClosest(brakes, centres[i]);
            if (groups[i, 1] == null || groups[i, 2] == null) return;
        }
        for (int i = 0; i < 4; i++)
        {
            var steer = new GameObject("GT3 RS steering pivot " + i).transform;
            steer.SetParent(transform, false); steer.position = centres[i];
            var roll = new GameObject("GT3 RS rolling pivot " + i).transform;
            roll.SetParent(steer, false);
            // This GLB's rim and tyre meshes measure roughly 0.66 m and
            // 0.78 m across: considerably larger than the real 20/21-inch
            // wheels and the existing 0.359 m physical tyre radius. Scale
            // only the visible radial axes about the original hub.
            bool front = controller.transform.InverseTransformPoint(centres[i]).z > 0f;
            float rimDiameter = front ? .528f : .555f; // includes the rim lip
            float tyreDiameter = controller.wheels[i].collider.radius * 2f *
                Mathf.Abs(controller.wheels[i].collider.transform.lossyScale.y);
            AttachRadiallyScaled(groups[i, 0], roll, centres[i], rimDiameter);
            AttachRadiallyScaled(groups[i, 1], roll, centres[i], tyreDiameter);
            groups[i, 2].SetParent(steer, true);
            // The supplied brake group has a fixed caliper and a separate
            // disc renderer. Only the disc rotates with the wheel.
            foreach (Transform part in groups[i, 2].GetComponentsInChildren<Transform>(true))
                if (part.name.EndsWith("_amdb11_brake.002_0", StringComparison.OrdinalIgnoreCase))
                    part.SetParent(roll, true);
            wheels.Add(new Wheel { collider = controller.wheels[i].collider, steering = steer, rolling = roll });
        }
        if (steeringWheel != null) steeringRest = Quaternion.Inverse(transform.rotation) * steeringWheel.rotation;
        if (tachometerNeedle != null)
        {
            tachometerRest = tachometerNeedle.localRotation;
            // The supplied GLB contains two coincident versions of the same
            // pointer. Animate the 9000-rpm version, and hide only its twin.
            if (redundantNeedle != null) redundantNeedle.gameObject.SetActive(false);
        }
        leftDoor = BindDoor("L");
        rightDoor = BindDoor("R");
        car = controller;
    }

    private Transform BindDoor(string side)
    {
        string[] names = { "TwiXeR_992_gt3rs_door_" + side, "TwiXeR_992_doorglass_" + side + "_tint",
            "TwiXeR_992_doorpanel_" + side + "_antichrome", "TwiXeR_992_door_" + side + "_antichrome_end",
            "TwiXeR_992_door_" + side + "_chrome_end", "TwiXeR_992_mirror_" + side };
        var parts = new List<Transform>(); Transform body = null;
        foreach (Transform part in GetComponentsInChildren<Transform>(true))
            foreach (string name in names)
                if (part.name == name) { parts.Add(part); if (name == names[0]) body = part; break; }
        if (body == null || parts.Count != names.Length) return null;
        bool found = false; Bounds bounds = default;
        foreach (var filter in body.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null) continue;
            Bounds b = filter.sharedMesh.bounds;
            Matrix4x4 toModel = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2)
            {
                Vector3 p = toModel.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3(x, y, z)));
                if (!found) { bounds = new Bounds(p, Vector3.zero); found = true; } else bounds.Encapsulate(p);
            }
        }
        if (!found) return null;
        var pivot = new GameObject("GT3 RS door hinge " + side).transform;
        pivot.SetParent(transform, false);
        pivot.localPosition = new Vector3(bounds.center.x, bounds.center.y, bounds.max.z - .04f);
        foreach (Transform part in parts) part.SetParent(pivot, true);
        return pivot;
    }

    public void SetDoorAngle(float angle)
    {
        RotateDoor(leftDoor, angle);
        RotateDoor(rightDoor, angle);
    }

    private static void RotateDoor(Transform door, float angle)
    { if (door != null) door.localRotation = Quaternion.Euler(0f, (door.localPosition.x < 0f ? 1f : -1f) * angle, 0f); }

    private static Bounds BoundsOf(Transform root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    private static void AttachRadiallyScaled(Transform part, Transform roll, Vector3 centre, float targetDiameter)
    {
        float authoredDiameter = BoundsOf(part).size.y;
        var adapter = new GameObject("GT3 RS visual wheel size").transform;
        adapter.SetParent(roll, false);
        adapter.position = centre;
        part.SetParent(adapter, true);
        // Guard unexpected imports; never resize collider or vehicle physics.
        float factor = authoredDiameter > .1f ? Mathf.Clamp(targetDiameter / authoredDiameter, .65f, 1.1f) : 1f;
        adapter.localScale = new Vector3(1f, factor, factor);
    }

    private static Transform TakeClosest(List<Transform> options, Vector3 point)
    {
        int selected = -1; float best = .65f * .65f;
        for (int i = 0; i < options.Count; i++)
        {
            Vector3 d = BoundsOf(options[i]).center - point;
            d.y = 0f;
            if (d.sqrMagnitude < best) { selected = i; best = d.sqrMagnitude; }
        }
        if (selected < 0) return null;
        Transform result = options[selected]; options.RemoveAt(selected); return result;
    }

    private void LateUpdate()
    {
        if (car == null) return;
        if (tachometerNeedle != null)
        {
            float fraction = Mathf.Clamp01(car.EngineRpm / 9000f);
            tachometerNeedle.localRotation = tachometerRest * Quaternion.AngleAxis(Mathf.Lerp(-125f, 125f, fraction), Vector3.forward);
        }
        foreach (var wheel in wheels)
        {
            if (wheel.pose == null) wheel.pose = new NeonWheelVisualPose(wheel.collider, wheel.steering, wheel.rolling);
            wheel.pose.Update();
        }
        if (steeringWheel != null)
        {
            steeringAngle = Mathf.Lerp(steeringAngle, car.SteeringAngle * 14f, 1f - Mathf.Exp(-20f * Time.deltaTime));
            steeringWheel.rotation = transform.rotation * Quaternion.AngleAxis(steeringAngle, new Vector3(0f, .35f, -.94f).normalized) * steeringRest;
        }
    }
}
