using System.Collections.Generic;
using UnityEngine;

// Model-specific visuals for the converted Gabe/Bruce Kelt SVJ GLB only.
// The selected model must first be rotated 180 degrees around Y, scaled to
// ~4.94 m length and placed with its bottom at the intended chassis height.
// Do not integrate before verifying the model's rights and real-game visuals.
public sealed class SVJVisuals : MonoBehaviour
{
    private sealed class Wheel
    {
        public NeonWheelVisualPose pose;
        public WheelCollider collider;
        public Transform steering, rolling;
        public Vector3 rest;
        public float roll;
    }
    private readonly List<Wheel> wheels = new List<Wheel>();
    private readonly List<Material> materials = new List<Material>();
    private PrototypeCarController car;
    private Transform cockpitWheel;
    private Quaternion cockpitRest;
    private float cockpitAngle;
    private Transform rpmNeedle;
    private Quaternion rpmNeedleRest;
    private const float NeedleDegreesPerRpm = .0121f;
    // Normal of seven wheel-part meshes measured from the converted GLB in
    // STEER_HR-local coordinates. The rotation direction still needs a drive test.
    private static readonly Vector3 CockpitAxis = new Vector3(-.00032f, .0624f, -.99805f).normalized;

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || controller.wheels == null || controller.wheels.Length != 4 || wheels.Count != 0) return;
        string[] corners = { "LF", "RF", "LR", "RR" };
        var suspension = new Transform[4];
        var visualWheel = new Transform[4];
        var brakeDisc = new Transform[4];
        var match = new int[4];
        var remaining = new List<int> { 0, 1, 2, 3 };
        for (int i = 0; i < 4; i++)
        {
            suspension[i] = FindUnique("SUSP_" + corners[i]);
            visualWheel[i] = FindUnique("WHEEL_" + corners[i]);
            if (suspension[i] != null)
                foreach (Transform t in suspension[i])
                    if (t.name == "wheels_" + corners[i].ToLowerInvariant() + "_SUB0") brakeDisc[i] = t;
            if (suspension[i] == null || visualWheel[i] == null || brakeDisc[i] == null || !visualWheel[i].IsChildOf(suspension[i]))
            { Debug.LogWarning("SVJ wheel draft: unexpected model hierarchy; no changes made"); return; }
        }
        cockpitWheel = FindUnique("STEER_HR");
        if (cockpitWheel == null) { Debug.LogWarning("SVJ steering draft: missing wheel; no changes made"); return; }
        for (int i = 0; i < 4; i++)
        {
            WheelCollider wc = controller.wheels[i]?.collider;
            if (wc == null) return;
            int bestIndex = -1; float best = float.PositiveInfinity;
            foreach (int k in remaining)
            {
                float d = (visualWheel[k].position - wc.transform.TransformPoint(wc.center)).sqrMagnitude;
                if (d < best) { best = d; bestIndex = k; }
            }
            if (bestIndex < 0 || best > 1.0f) { Debug.LogWarning("SVJ wheel draft: collider not near model wheel"); return; }
            match[i] = bestIndex; remaining.Remove(bestIndex);
        }
        car = controller;
        cockpitRest = cockpitWheel.localRotation;
        rpmNeedle = FindUnique("ARROW_RPM");
        if (rpmNeedle != null) rpmNeedleRest = rpmNeedle.localRotation;
        else Debug.LogWarning("SVJ dashboard draft: ARROW_RPM not found; RPM needle disabled");
        for (int i = 0; i < 4; i++)
        {
            int k = match[i];
            var steering = new GameObject("SVJ steering pivot " + corners[k]).transform;
            steering.SetParent(transform, false);
            steering.SetPositionAndRotation(visualWheel[k].position, controller.transform.rotation);
            suspension[k].SetParent(steering, true);
            var rolling = new GameObject("SVJ rolling pivot " + corners[k]).transform;
            rolling.SetParent(steering, false);
            rolling.SetPositionAndRotation(visualWheel[k].position, controller.transform.rotation);
            visualWheel[k].SetParent(rolling, true);
            // Brake rotor spins with the wheel; hub_lf/rf/lr/rr (caliper) stays on steering.
            brakeDisc[k].SetParent(rolling, true);
            wheels.Add(new Wheel { collider = controller.wheels[i].collider, steering = steering,
                rolling = rolling, rest = steering.localPosition });
        }
        FixKnownPreviewMaterials();
    }

    private Transform FindUnique(string wanted)
    {
        Transform found = null;
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == wanted) { if (found != null) return null; found = t; }
        return found;
    }

    private void FixKnownPreviewMaterials()
    {
        // The source has a red/blue MIRROR_PLACEMENT.png test pattern.
        // Use an instance-only neutral fallback, not a fake reflection claim.
        // The skinless conversion leaves several interior surfaces as pale AO.
        // Give the leather, cloth and interior trim distinct charcoal finishes
        // while keeping the original textures, stitching and instruments.
        var copies = new Dictionary<Material, Material>();
        var steeringCopies = new Dictionary<Material, Material>();
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            var slots = renderer.sharedMaterials; bool changed = false;
            for (int i = 0; i < slots.Length; i++)
            {
                var source = slots[i];
                if (source == null) continue;
                bool mirror = source.name == "Mirror";
                bool leather = source.name == "leather";
                bool cloth = source.name == "clotch_int";
                bool interiorTrim = source.name == "trim_int" && renderer.name == "interior_001_SUB5_001";
                // These two door-panel meshes use the pale, skinless carbon AO
                // map. Keep its texture while matching the dark cabin finish.
                bool doorCarbon = source.name == "carbon_int" &&
                    (renderer.name == "door_lf_ok_SUB4" || renderer.name == "door_rf_ok_SUB6");
                // The skinless source leaves the wheel's grip/trim pale. Restrict
                // the darker finish to the steering assembly, retaining the logo,
                // labels and stitching as well as shared materials elsewhere.
                bool steering = cockpitWheel != null && renderer.transform.IsChildOf(cockpitWheel) &&
                    (source.name == "leather" || source.name == "trim_int" || source.name == "carpet");
                if (!mirror && !leather && !cloth && !interiorTrim && !doorCarbon && !steering) continue;
                var pool = steering ? steeringCopies : copies;
                if (!pool.TryGetValue(source, out Material copy))
                {
                    copy = new Material(source); materials.Add(copy); pool.Add(source, copy);
                    if (mirror && copy.HasProperty("baseColorTexture")) copy.SetTexture("baseColorTexture", null);
                    if (mirror && copy.HasProperty("_BaseMap")) copy.SetTexture("_BaseMap", null);
                    if (mirror && copy.HasProperty("_MainTex")) copy.SetTexture("_MainTex", null);
                    Color c = mirror ? new Color(.18f, .2f, .22f) :
                        steering ? new Color(.19f, .19f, .19f) :
                        interiorTrim ? new Color(.24f, .25f, .26f) :
                        doorCarbon ? new Color(.16f, .17f, .18f) :
                        cloth ? new Color(.16f, .16f, .17f) : new Color(.18f, .18f, .19f);
                    if (copy.HasProperty("baseColorFactor")) copy.SetColor("baseColorFactor", c);
                    if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", c);
                    if (copy.HasProperty("_Color")) copy.SetColor("_Color", c);
                }
                slots[i] = copy; changed = true;
            }
            if (changed) renderer.sharedMaterials = slots;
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
        if (car != null && cockpitWheel != null)
        {
            cockpitAngle = Mathf.Lerp(cockpitAngle, car.SteeringAngle * 14f, 1f - Mathf.Exp(-20f * Time.deltaTime));
            cockpitWheel.localRotation = cockpitRest * Quaternion.AngleAxis(cockpitAngle, CockpitAxis);
        }
        if (car != null && rpmNeedle != null)
        {
            // Source data/analog_instruments.ini: ZERO=0, STEP=0.0121 deg/RPM.
            // The red_gauge mesh lies in the local XY plane. Conversion handedness
            // and the apparent zero/clockwise direction require screenshot review.
            float rpm = Mathf.Clamp(car.EngineRpm, 0f, car.MaxEngineRpm);
            rpmNeedle.localRotation = rpmNeedleRest * Quaternion.AngleAxis(rpm * NeedleDegreesPerRpm, Vector3.forward);
        }
    }
    private void OnDestroy() { foreach (var m in materials) if (m != null) Destroy(m); }
}
