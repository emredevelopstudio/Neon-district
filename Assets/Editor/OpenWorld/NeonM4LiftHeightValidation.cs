#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonM4LiftHeightValidation.Run (no -quit).
// The M4 is selected by F, placed on the same spot once for setup, settled on
// the real WheelColliders, raised/lowered by G, then allowed to settle again.
[InitializeOnLoad]
public static class NeonM4LiftHeightValidation
{
    private const string Flag = "NeonM4LiftHeightValidation.Running";
    private static readonly string[] Keys = { "NeonDistrict.Garage.OwnedVehicles.v1", "NeonDistrict.Garage.ActiveVehicle.v1" };
    static NeonM4LiftHeightValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        foreach (string key in Keys)
        {
            SessionState.SetBool(Flag + key + ".had", PlayerPrefs.HasKey(key));
            SessionState.SetString(Flag + key + ".value", PlayerPrefs.GetString(key, ""));
        }
        PlayerPrefs.SetString(Keys[0], "{\"vehicleIds\":[\"bmw\",\"bmw_m4_f82\",\"bmw_m4_g82\"]}");
        PlayerPrefs.SetString(Keys[1], "bmw"); PlayerPrefs.Save();
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    public static void Restore()
    {
        if (!SessionState.GetBool(Flag, false)) return;
        foreach (string key in Keys)
        {
            if (SessionState.GetBool(Flag + key + ".had", false)) PlayerPrefs.SetString(key, SessionState.GetString(Flag + key + ".value", ""));
            else PlayerPrefs.DeleteKey(key);
            SessionState.EraseString(Flag + key + ".value");
        }
        PlayerPrefs.Save(); SessionState.SetBool(Flag, false);
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("TEMP M4 suspension test").AddComponent<NeonM4LiftHeightValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
}

public sealed class NeonM4LiftHeightValidationRunner : MonoBehaviour
{
    private bool finished;
    private float startTime;
    private struct Measurement
    {
        public float bodyHeight, visualBottom, avgWheelBottom, maxVisualWheelOffset;
        public int grounded, visualWheels;
        public Vector3[] physical, visual;
        public bool[] hasVisual, contacts;
        public override string ToString() => "body=" + bodyHeight.ToString("F3") + "m visualBottom=" + visualBottom.ToString("F3") +
            "m avgWheelBottom=" + avgWheelBottom.ToString("F3") + "m grounded=" + grounded + "/4 visualWheels=" + visualWheels +
            " visualOffset=" + maxVisualWheelOffset.ToString("F3") + "m";
    }
    private IEnumerator Start()
    {
        startTime = Time.realtimeSinceStartup;
        yield return null; yield return new WaitForFixedUpdate();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var workshop = car != null ? car.GetComponent<GarageWorkshopInteractions>() : null;
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        if (transition == null || walker == null || car == null || selection == null || workshop == null || body == null || car.wheels == null || car.wheels.Length != 4)
        { Finish(false, "villa, selected car or four wheels missing"); yield break; }
        if (!transition.EnterVilla()) { Finish(false, "could not enter villa"); yield break; }
        yield return null;
        foreach (string id in new[] { "bmw_m4_f82", "bmw_m4_g82" })
        {
            if (Resources.Load<GameObject>("GarageVehicles/" + id) == null) { Finish(false, id + ": resource missing"); yield break; }
            var parked = GameObject.Find("Villa parked - " + id);
            var character = walker.PlayerTransform != null ? walker.PlayerTransform.GetComponent<CharacterController>() : null;
            if (parked == null || character == null) { Finish(false, id + ": parked car/player missing"); yield break; }
            float showroomFloor = transition.InteriorFloor.bounds.max.y;
            Dictionary<string, Bounds> parkedF82 = id == "bmw_m4_f82" ? MeshBounds(parked.transform) : null;
            character.enabled = false;
            character.transform.position = parked.transform.position + new Vector3(0f, .06f, 2.7f);
            character.enabled = true; Physics.SyncTransforms();
            if (!walker.TryEnterNearbyVehicle() || selection.ActiveVehicleId != id || walker.IsOnFoot)
            { Finish(false, id + ": selection/entry failed"); yield break; }
            yield return null;
            float floor = transition.InteriorFloor.bounds.max.y;
            body.isKinematic = false; body.linearVelocity = body.angularVelocity = Vector3.zero;
            Vector3 p = VillaInteriorEnvironment.LiftCenter + new Vector3(0f, floor - VillaInteriorEnvironment.Level + .8f, 0f);
            body.position = p; body.rotation = Quaternion.identity; body.transform.SetPositionAndRotation(p, Quaternion.identity);
            Physics.SyncTransforms(); body.WakeUp();
            yield return new WaitForSeconds(4f);
            Measurement before = Measure(car, body, id, floor);
            if (parkedF82 != null && !LogMeshComparison(parkedF82, showroomFloor, car.transform.Find("Selected car - " + id), floor, "selected-settled"))
            { Finish(false, id + ": visible wheel arch stance or floor contact differs from showroom immediately after selection"); yield break; }
            if (!workshop.TryToggleLift()) { Finish(false, id + ": lift could not raise; " + before); yield break; }
            yield return WaitLift(workshop);
            if (workshop.LiftMoving || !workshop.LiftRaised) { Finish(false, id + ": did not reach raised position"); yield break; }
            if (!workshop.TryToggleLift()) { Finish(false, id + ": lift could not lower"); yield break; }
            yield return WaitLift(workshop);
            if (workshop.LiftMoving || workshop.LiftRaised || body.isKinematic) { Finish(false, id + ": did not restore physics"); yield break; }
            yield return DiagnosticSamples(car, body, id, floor, "SEATED");
            yield return new WaitForSeconds(3f);
            Measurement after = Measure(car, body, id, floor);
            if (!Compare(id, "SEATED", before, after, .06f))
            { Finish(false, id + ": seated lift changed height, grounding or wheel pose"); yield break; }
            // Repeat the lift cycle with the player standing beside the car.
            typeof(GarageFirstPerson).GetMethod("ExitCar", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(walker, null);
            if (!walker.IsOnFoot) { Finish(false, id + ": exit after seated cycle failed"); yield break; }
            if (!workshop.TryToggleLift()) { Finish(false, id + ": on-foot lift could not raise"); yield break; }
            yield return WaitLift(workshop);
            if (workshop.LiftMoving || !workshop.LiftRaised || !workshop.TryToggleLift())
            { Finish(false, id + ": on-foot lift could not lower"); yield break; }
            yield return WaitLift(workshop);
            if (workshop.LiftMoving || workshop.LiftRaised || body.isKinematic)
            { Finish(false, id + ": on-foot cycle did not restore physics"); yield break; }
            yield return DiagnosticSamples(car, body, id, floor, "ON-FOOT");
            yield return new WaitForSeconds(3f);
            Measurement footAfter = Measure(car, body, id, floor);
            if (!Compare(id, "ON-FOOT", before, footAfter, .06f))
            { Finish(false, id + ": on-foot lift changed height, grounding or wheel pose"); yield break; }
            if (!walker.TryEnterNearbyVehicle() || !transition.LeaveVilla())
            { Finish(false, id + ": could not enter and drive out"); yield break; }
            // The actual GarageExit is used, with no repositioning. Measure the
            // road under the car instead of assuming the interior floor height.
            yield return new WaitForSeconds(4f);
            float roadHeight = GroundUnderCar(car);
            if (float.IsNaN(roadHeight)) { Finish(false, id + ": no exterior surface beneath car"); yield break; }
            Measurement outside = Measure(car, body, id, roadHeight);
            if (parkedF82 != null && !LogMeshComparison(parkedF82, showroomFloor, car.transform.Find("Selected car - " + id), roadHeight, "after-GarageExit"))
            { Finish(false, id + ": visible wheel arch stance or floor contact differs from showroom after exit"); yield break; }
            if (!Compare(id, "AFTER-GARAGE-EXIT", before, outside, .10f))
            { Finish(false, id + ": height/grounding/wheel pose changed after GarageExit"); yield break; }
            // The next car is chosen in a newly entered interior, preserving the
            // same exterior->villa workflow as a real player.
            if (!transition.EnterVilla()) { Finish(false, id + ": could not re-enter villa"); yield break; }
            yield return null;
        }
        Finish(true, "F82 and G82 stable after seated and on-foot lift cycles and GarageExit; wheel pivots compared where available");
    }
    private static Measurement Measure(PrototypeCarController car, Rigidbody body, string id, float floor)
    {
        var result = new Measurement { bodyHeight = body.position.y - floor, physical = new Vector3[4], visual = new Vector3[4], hasVisual = new bool[4], contacts = new bool[4] };
        var model = car.transform.Find("Selected car - " + id);
        var renderers = model != null ? model.GetComponentsInChildren<Renderer>() : new Renderer[0];
        Bounds bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(body.position, Vector3.zero);
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        result.visualBottom = bounds.min.y - floor;
        for (int i = 0; i < 4; i++)
        {
            var wheel = car.wheels[i].collider;
            if (wheel == null) continue;
            wheel.GetWorldPose(out Vector3 pose, out _);
            result.physical[i] = body.transform.InverseTransformPoint(pose);
            result.avgWheelBottom += (pose.y - wheel.radius - floor) / 4f;
            result.contacts[i] = wheel.GetGroundHit(out _);
            if (result.contacts[i]) result.grounded++;
            Transform pivot = model != null ? FindDeep(model, "F82 steering pivot " + (i + 1)) : null;
            if (pivot == null) continue;
            result.hasVisual[i] = true;
            result.visual[i] = body.transform.InverseTransformPoint(pivot.position);
            result.maxVisualWheelOffset = Mathf.Max(result.maxVisualWheelOffset, Vector3.Distance(pivot.position, pose));
            result.visualWheels++;
        }
        return result;
    }
    // Match meshes by their authored, stable F82 node names. Groups 84..115
    // contain the wheel/rim/brake pieces; all other named meshes describe the
    // body/interior, not wheel movement. Bounds are sampled above each floor.
    private static Dictionary<string, Bounds> MeshBounds(Transform root)
    {
        var map = new Dictionary<string, Bounds>();
        if (root == null) return map;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
        {
            string name = renderer.transform.name;
            if (map.TryGetValue(name, out Bounds existing)) { existing.Encapsulate(renderer.bounds); map[name] = existing; }
            else map.Add(name, renderer.bounds);
        }
        return map;
    }
    private static bool IsF82WheelMesh(string name)
    {
        if (!name.StartsWith("object.")) return false;
        return int.TryParse(name.Substring(7), out int number) && number >= 84 && number <= 115;
    }
    private static bool LogMeshComparison(Dictionary<string, Bounds> parked, float parkedFloor, Transform selected, float selectedFloor, string stage)
    {
        var active = MeshBounds(selected);
        int bodyCount = 0, wheelCount = 0;
        float bodySum = 0f, wheelSum = 0f, bodyMin = float.PositiveInfinity, bodyMax = float.NegativeInfinity;
        float bodyBottomParked = float.PositiveInfinity, bodyBottomSelected = float.PositiveInfinity;
        float wheelBottomParked = float.PositiveInfinity, wheelBottomSelected = float.PositiveInfinity;
        foreach (var item in parked)
        {
            if (!active.TryGetValue(item.Key, out Bounds other)) continue;
            float delta = (other.center.y - selectedFloor) - (item.Value.center.y - parkedFloor);
            if (IsF82WheelMesh(item.Key))
            {
                wheelCount++; wheelSum += delta;
                wheelBottomParked = Mathf.Min(wheelBottomParked, item.Value.min.y - parkedFloor);
                wheelBottomSelected = Mathf.Min(wheelBottomSelected, other.min.y - selectedFloor);
            }
            else
            {
                bodyCount++; bodySum += delta; bodyMin = Mathf.Min(bodyMin, delta); bodyMax = Mathf.Max(bodyMax, delta);
                bodyBottomParked = Mathf.Min(bodyBottomParked, item.Value.min.y - parkedFloor);
                bodyBottomSelected = Mathf.Min(bodyBottomSelected, other.min.y - selectedFloor);
            }
        }
        float bodyAverage = bodyCount > 0 ? bodySum / bodyCount : float.NaN;
        float wheelAverage = wheelCount > 0 ? wheelSum / wheelCount : float.NaN;
        // Wheel-arch clearance depends on relative vertical motion of the body
        // and wheels, not their shared motion as the chassis settles. Also
        // require actual visible tyres to reach the floor without sinking.
        float wheelArchDelta = Mathf.Abs(bodyAverage - wheelAverage);
        bool passed = bodyCount > 0 && wheelCount >= 4 && !float.IsNaN(wheelArchDelta) &&
                      wheelArchDelta < .03f && Mathf.Abs(wheelBottomSelected) < .03f;
        Debug.Log("NEON F82 SHOWROOM COMPARISON " + (passed ? "PASS: " : "FAIL: ") + stage + " matchedBody=" + bodyCount + " matchedWheel=" + wheelCount +
            " wheelArchDelta=" + wheelArchDelta.ToString("F3") + "m" +
            " bodyCenterDeltaAvg=" + (bodyCount > 0 ? (bodySum / bodyCount).ToString("F3") : "n/a") +
            "m bodyDeltaMinMax=" + bodyMin.ToString("F3") + "/" + bodyMax.ToString("F3") +
            "m bodyBottomParked/Active=" + bodyBottomParked.ToString("F3") + "/" + bodyBottomSelected.ToString("F3") +
            "m wheelCenterDeltaAvg=" + (wheelCount > 0 ? (wheelSum / wheelCount).ToString("F3") : "n/a") +
            "m wheelBottomParked/Active=" + wheelBottomParked.ToString("F3") + "/" + wheelBottomSelected.ToString("F3") + "m");
        return passed;
    }
    private static IEnumerator DiagnosticSamples(PrototypeCarController car, Rigidbody body, string id, float floor, string stage)
    {
        LogSample(car, body, id, floor, stage, "immediate");
        yield return new WaitForFixedUpdate();
        LogSample(car, body, id, floor, stage, "one-fixed-step");
        yield return new WaitForSeconds(.25f);
        LogSample(car, body, id, floor, stage, "0.25s");
        yield return new WaitForSeconds(.25f);
        LogSample(car, body, id, floor, stage, "0.50s");
        yield return new WaitForSeconds(.5f);
        LogSample(car, body, id, floor, stage, "1.00s");
    }
    private static void LogSample(PrototypeCarController car, Rigidbody body, string id, float floor, string stage, string time)
    {
        Measurement sample = Measure(car, body, id, floor);
        string wheels = "";
        for (int i = 0; i < 4; i++)
            wheels += " w" + (i + 1) + "[poseY=" + sample.physical[i].y.ToString("F3") +
                ",visualY=" + (sample.hasVisual[i] ? sample.visual[i].y.ToString("F3") : "n/a") +
                ",contact=" + sample.contacts[i] + "]";
        Debug.Log("NEON M4 LOWER SAMPLE " + id + " " + stage + " " + time + ": " + sample + wheels);
    }
    private static bool Compare(string id, string stage, Measurement before, Measurement after, float tolerance)
    {
        float maxWheelShift = 0f, maxVisualShift = 0f;
        for (int i = 0; i < 4; i++)
        {
            maxWheelShift = Mathf.Max(maxWheelShift, Vector3.Distance(before.physical[i], after.physical[i]));
            if (before.hasVisual[i] && after.hasVisual[i])
                maxVisualShift = Mathf.Max(maxVisualShift, Vector3.Distance(before.visual[i], after.visual[i]));
        }
        bool passed = before.grounded >= 3 && after.grounded >= 3 &&
            Mathf.Abs(before.bodyHeight - after.bodyHeight) < tolerance &&
            Mathf.Abs(before.visualBottom - after.visualBottom) < tolerance &&
            maxWheelShift < .08f && maxVisualShift < .08f && before.visualWheels == after.visualWheels;
        Debug.Log("NEON M4 LIFT HEIGHT " + (passed ? "PASS: " : "FAIL: ") + id + " " + stage +
            " BEFORE [" + before + "] AFTER [" + after + "] physicalShift=" + maxWheelShift.ToString("F3") +
            "m visualShift=" + maxVisualShift.ToString("F3") + "m; wheel shifts relative to chassis");
        return passed;
    }
    private static float GroundUnderCar(PrototypeCarController car)
    {
        float highest = float.NegativeInfinity;
        foreach (var hit in Physics.RaycastAll(car.transform.position + Vector3.up * 3f, Vector3.down, 10f,
                     Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (!hit.transform.IsChildOf(car.transform)) highest = Mathf.Max(highest, hit.point.y);
        return float.IsNegativeInfinity(highest) ? float.NaN : highest;
    }
    private static Transform FindDeep(Transform root, string name)
    {
        foreach (var child in root.GetComponentsInChildren<Transform>(true)) if (child.name == name) return child;
        return null;
    }
    private static IEnumerator WaitLift(GarageWorkshopInteractions lift)
    {
        float end = Time.realtimeSinceStartup + 8f;
        while (lift.LiftMoving && Time.realtimeSinceStartup < end) yield return null;
    }
    private void Update() { if (!finished && Time.realtimeSinceStartup - startTime > 180f) Finish(false, "timeout"); }
    private void Finish(bool pass, string detail)
    {
        if (finished) return; finished = true;
        NeonM4LiftHeightValidation.Restore();
        Debug.Log("NEON M4 LIFT HEIGHT VALIDATION " + (pass ? "PASS: " : "FAIL: ") + detail +
                  "; same-position setup and F/G action APIs; no physical-key or visual-render test");
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
