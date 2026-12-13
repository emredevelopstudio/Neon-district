using System.Collections.Generic;
using UnityEngine;

// Animates the wheel groups included in the pryanex F82 runtime export.
// The groups are prepared before any hierarchy changes, so an incomplete
// model is left intact rather than showing a partly disassembled vehicle.
public sealed class F82VorsteinerVisuals : MonoBehaviour
{
    private sealed class Wheel
    {
        public NeonWheelVisualPose pose;
        public WheelCollider collider;
        public Transform steering;
        public Transform rolling;
        public Vector3 restPosition;
        public float angle;
    }
    private readonly List<Wheel> wheels = new List<Wheel>(4);
    private PrototypeCarController car;
    private Transform steeringWheel;
    private float wheelAngle;
    private Quaternion steeringRestInChassis;
    private readonly List<Mesh> steeringButtonMeshes = new List<Mesh>();

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || controller.wheels == null || controller.wheels.Length != 4 || transform.childCount == 0) return;
        Transform body = transform.GetChild(0);
        var groups = new Transform[4];
        var rolls = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            groups[i] = FindUnique(body, "F82_Vorsteiner_Wheel_" + (i + 1));
            rolls[i] = groups[i] != null ? FindUnique(groups[i], "F82_Vorsteiner_Roll_" + (i + 1)) : null;
            if (groups[i] == null || rolls[i] == null || rolls[i].GetComponentInChildren<Renderer>() == null)
            { Debug.LogWarning("F82 Vorsteiner wheel group missing: " + (i + 1)); return; }
        }
        Transform wheel = FindUnique(body, "F82_Vorsteiner_SteeringWheel");
        if (wheel == null || wheel.GetComponentInChildren<Renderer>() == null)
        { Debug.LogWarning("F82 Vorsteiner steering wheel group missing"); return; }
        int[] match = new int[4];
        var remaining = new List<int> { 0, 1, 2, 3 };
        for (int i = 0; i < 4; i++)
        {
            WheelCollider collider = controller.wheels[i]?.collider;
            if (collider == null) return;
            float best = float.PositiveInfinity;
            int index = -1;
            foreach (int candidate in remaining)
            {
                float d = (groups[candidate].position - collider.transform.position).sqrMagnitude;
                if (d < best) { best = d; index = candidate; }
            }
            if (index < 0 || best > 1.2f * 1.2f)
            { Debug.LogWarning("F82 Vorsteiner wheel positions do not match chassis"); return; }
            match[i] = index;
            remaining.Remove(index);
        }
        for (int i = 0; i < 4; i++)
        {
            int index = match[i];
            Transform pivot = new GameObject("F82 steering pivot " + (i + 1)).transform;
            pivot.SetParent(transform, false);
            pivot.position = groups[index].position;
            Transform rolling = new GameObject("F82 rolling pivot " + (i + 1)).transform;
            rolling.SetParent(pivot, false);
            groups[index].SetParent(pivot, true);
            rolls[index].SetParent(rolling, true);
            wheels.Add(new Wheel { collider = controller.wheels[i].collider,
                steering = pivot, rolling = rolling, restPosition = pivot.localPosition });
        }

        steeringWheel = new GameObject("F82 steering wheel pivot").transform;
        steeringWheel.SetParent(body, false);
        steeringWheel.position = wheel.position;
        steeringRestInChassis = Quaternion.Inverse(transform.rotation) * steeringWheel.rotation;
        wheel.SetParent(steeringWheel, true);
        AttachSteeringControls(body, wheel, steeringWheel);
        car = controller;

        float expectedRideHeight = 0f;
        foreach (Wheel item in wheels)
        {
            var profile = car.GetComponent<NeonTuningProfile>();
            Vector3 restCentre = profile != null ? profile.BaseSuspensionWheelCentre(item.collider) :
                item.collider.transform.TransformPoint(item.collider.center - Vector3.up *
                    (item.collider.suspensionDistance * (1f - item.collider.suspensionSpring.targetPosition)));
            expectedRideHeight += item.collider.radius - car.transform.InverseTransformPoint(restCentre).y;
        }
        expectedRideHeight /= wheels.Count;
        float bodyOffset = Mathf.Clamp(expectedRideHeight - .70f, 0f, .25f);
        body.localPosition -= Vector3.up * bodyOffset;
        Debug.Log("F82 Vorsteiner visual groups connected: four wheels and steering wheel; body alignment " + bodyOffset.ToString("F3") + " m");
    }

    // The Vorsteiner model keeps its buttons and their printed symbols outside
    // the pre-grouped wheel. Some meshes also contain unrelated cabin details,
    // so only triangles on the two spoke control panels move with the wheel.
    private void AttachSteeringControls(Transform body, Transform wheel, Transform pivot)
    {
        foreach (string name in new[] { "Mesh.205", "Mesh.222" })
        {
            Transform part = FindUnique(body, name);
            if (part == null || part.GetComponent<Renderer>() == null)
            { Debug.LogWarning("F82 steering control missing: " + name); continue; }
            part.SetParent(pivot, true);
        }
        foreach (string name in new[] { "Mesh.043", "Mesh.261", "Mesh.327" })
            SplitSteeringControlTriangles(body, wheel, pivot, name);
    }

    private void SplitSteeringControlTriangles(Transform body, Transform wheel, Transform pivot, string name)
    {
        Transform part = FindUnique(body, name);
        MeshFilter source = part != null ? part.GetComponent<MeshFilter>() : null;
        MeshRenderer renderer = part != null ? part.GetComponent<MeshRenderer>() : null;
        if (source == null || renderer == null || source.sharedMesh == null || !source.sharedMesh.isReadable)
        { Debug.LogWarning("F82 steering control mesh unavailable: " + name); return; }
        Mesh original = source.sharedMesh;
        Vector3[] vertices = original.vertices;
        var moving = new List<int>[original.subMeshCount];
        var remaining = new List<int>[original.subMeshCount];
        int selected = 0;
        for (int sub = 0; sub < original.subMeshCount; sub++)
        {
            if (original.GetTopology(sub) != MeshTopology.Triangles) return;
            moving[sub] = new List<int>(); remaining[sub] = new List<int>();
            int[] triangles = original.GetTriangles(sub);
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                Vector3 center = (vertices[triangles[i]] + vertices[triangles[i + 1]] + vertices[triangles[i + 2]]) / 3f;
                Vector3 p = wheel.InverseTransformPoint(part.TransformPoint(center));
                float x = Mathf.Abs(p.x);
                bool onControl = x > .035f && x < .155f && p.y > -.075f && p.y < .075f && Mathf.Abs(p.z) < .13f;
                List<int> destination = onControl ? moving[sub] : remaining[sub];
                destination.Add(triangles[i]); destination.Add(triangles[i + 1]); destination.Add(triangles[i + 2]);
                if (onControl) selected++;
            }
        }
        if (selected == 0) { Debug.LogWarning("F82 steering control triangles not found: " + name); return; }
        Mesh fixedMesh = Instantiate(original);
        Mesh movingMesh = Instantiate(original);
        fixedMesh.name = original.name + " fixed cabin";
        movingMesh.name = original.name + " moving steering controls";
        for (int sub = 0; sub < original.subMeshCount; sub++)
        {
            fixedMesh.SetTriangles(remaining[sub], sub, false);
            movingMesh.SetTriangles(moving[sub], sub, false);
        }
        source.sharedMesh = fixedMesh;
        steeringButtonMeshes.Add(fixedMesh); steeringButtonMeshes.Add(movingMesh);
        GameObject copy = new GameObject(name + " steering controls");
        copy.transform.SetParent(part.parent, false);
        copy.transform.localPosition = part.localPosition;
        copy.transform.localRotation = part.localRotation;
        copy.transform.localScale = part.localScale;
        copy.AddComponent<MeshFilter>().sharedMesh = movingMesh;
        var copyRenderer = copy.AddComponent<MeshRenderer>();
        copyRenderer.sharedMaterials = renderer.sharedMaterials;
        copyRenderer.shadowCastingMode = renderer.shadowCastingMode;
        copyRenderer.receiveShadows = renderer.receiveShadows;
        copyRenderer.lightProbeUsage = renderer.lightProbeUsage;
        copyRenderer.reflectionProbeUsage = renderer.reflectionProbeUsage;
        copyRenderer.enabled = renderer.enabled;
        copy.transform.SetParent(pivot, true);
    }

    private void OnDestroy()
    {
        foreach (Mesh mesh in steeringButtonMeshes) if (mesh != null) Destroy(mesh);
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
        wheelAngle = Mathf.Lerp(wheelAngle, car.SteeringAngle * 14f, 1f - Mathf.Exp(-20f * Time.deltaTime));
        // Rotation about the model's tilted steering column. Use chassis axes
        // so the imported root's axis conversion does not change its direction.
        steeringWheel.rotation = transform.rotation *
            Quaternion.AngleAxis(wheelAngle, new Vector3(0f, .35f, -.94f).normalized) * steeringRestInChassis;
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
