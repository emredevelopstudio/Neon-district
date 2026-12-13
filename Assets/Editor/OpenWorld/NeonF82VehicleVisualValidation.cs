#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Execute without -quit: NeonF82VehicleVisualValidation.Run.
// This checks real selected-model pivots, including visible children, during
// forward travel, left/right front-wheel steering and cockpit steering input.
[InitializeOnLoad]
public static class NeonF82VehicleVisualValidation
{
    private const string Flag = "NeonF82VehicleVisualValidation.Running";
    private static readonly string[] Keys = { "NeonDistrict.Garage.OwnedVehicles.v1", "NeonDistrict.Garage.ActiveVehicle.v1" };
    static NeonF82VehicleVisualValidation() { EditorApplication.playModeStateChanged += OnPlayModeChanged; }

    public static void Run()
    {
        for (int i = 0; i < Keys.Length; ++i)
        {
            SessionState.SetBool(Flag + ".Had" + i, PlayerPrefs.HasKey(Keys[i]));
            SessionState.SetString(Flag + ".Value" + i, PlayerPrefs.GetString(Keys[i], ""));
        }
        SessionState.SetBool(Flag, true);
        PlayerPrefs.SetString(Keys[0], "{\"vehicleIds\":[\"bmw\",\"bmw_m4_f82\"]}");
        PlayerPrefs.SetString(Keys[1], "bmw");
        PlayerPrefs.Save();
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP F82 visual validation").AddComponent<NeonF82VehicleVisualValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }

    public static void Restore()
    {
        if (!SessionState.GetBool(Flag, false)) return;
        for (int i = 0; i < Keys.Length; ++i)
        {
            if (SessionState.GetBool(Flag + ".Had" + i, false)) PlayerPrefs.SetString(Keys[i], SessionState.GetString(Flag + ".Value" + i, ""));
            else PlayerPrefs.DeleteKey(Keys[i]);
            SessionState.EraseString(Flag + ".Value" + i);
        }
        PlayerPrefs.Save();
        SessionState.SetBool(Flag, false);
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonF82VehicleVisualValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private PrototypeCarController car;
    private FieldInfo throttle, steering, brake, handbrake;
    private bool driving, finished, physicsChanged;
    private SimulationMode previousSimulation;

    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        car = FindFirstObjectByType<PrototypeCarController>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        if (car == null || transition == null || walker == null || selection == null || body == null || !transition.EnterVilla())
        { Finish(false, "car or garage unavailable"); yield break; }
        yield return null;
        var parked = GameObject.Find("Villa parked - bmw_m4_f82");
        var character = walker.PlayerTransform != null ? walker.PlayerTransform.GetComponent<CharacterController>() : null;
        if (parked == null || character == null) { Finish(false, "parked F82 or character missing"); yield break; }
        character.enabled = false;
        character.transform.position = parked.transform.position + new Vector3(0f, .06f, 2.7f);
        character.enabled = true;
        Physics.SyncTransforms();
        if (!selection.TrySelect("bmw_m4_f82")) { Finish(false, "F82 selection failed"); yield break; }
        yield return null;
        var enter = typeof(GarageFirstPerson).GetMethod("EnterCar", Private);
        if (enter == null) { Finish(false, "enter method missing"); yield break; }
        enter.Invoke(walker, null);
        if (walker.IsOnFoot || !car.enabled || !transition.LeaveVilla())
        { Finish(false, "could not enter car or leave villa"); yield break; }

        var selected = car.transform.Find("Selected car - bmw_m4_f82");
        if (selected == null || car.wheels == null || car.wheels.Length != 4)
        { Finish(false, "selected car or wheel colliders missing"); yield break; }
        var steerPivots = new Transform[4];
        var rollPivots = new Transform[4];
        for (int i = 0; i < 4; ++i)
        {
            steerPivots[i] = selected.Find("F82 steering pivot " + (i + 1));
            rollPivots[i] = steerPivots[i] != null ? steerPivots[i].Find("F82 rolling pivot " + (i + 1)) : null;
            if (car.wheels[i] == null || car.wheels[i].collider == null || rollPivots[i] == null || !HasVisibleMesh(rollPivots[i]))
            { Finish(false, "wheel " + (i + 1) + " pivot, collider or visible geometry missing"); yield break; }
        }
        var wheel = FindUnique(selected, "F82 steering wheel pivot");
        if (wheel == null || !HasVisibleMesh(wheel)) { Finish(false, "visible cockpit steering wheel missing"); yield break; }
        var wheelMeshes = wheel.GetComponentsInChildren<MeshFilter>(false);
        if (wheelMeshes.Length == 0) { Finish(false, "cockpit steering geometry missing"); yield break; }
        Transform wheelPart = wheelMeshes[0].transform;
        Vector3 localWheelPart = wheel.InverseTransformPoint(wheelPart.position);
        var steeringTelemetry = typeof(PrototypeCarController).GetField("currentSteeringAngle", Private);
        throttle = typeof(PrototypeCarController).GetField("throttle", Private);
        steering = typeof(PrototypeCarController).GetField("steering", Private);
        brake = typeof(PrototypeCarController).GetField("braking", Private);
        handbrake = typeof(PrototypeCarController).GetField("handbraking", Private);
        if (steeringTelemetry == null || throttle == null || steering == null || brake == null || handbrake == null)
        { Finish(false, "controller telemetry unavailable"); yield break; }

        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, .8f, 25f);
        body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        car.EngineRunning = true;
        yield return new WaitForSeconds(1f);
        Vector3 start = body.position;
        driving = true;
        yield return new WaitForSeconds(1.5f);
        var previousRoll = new Quaternion[4];
        var rollForward = new float[4];
        for (int i = 0; i < 4; ++i) previousRoll[i] = rollPivots[i].localRotation;
        float end = Time.time + .35f;
        while (Time.time < end)
        {
            yield return null;
            for (int i = 0; i < 4; ++i)
            {
                Quaternion current = rollPivots[i].localRotation;
                rollForward[i] += Vector3.SignedAngle(previousRoll[i] * Vector3.up, current * Vector3.up, Vector3.right);
                previousRoll[i] = current;
            }
        }
        driving = false;
        if (Vector3.Dot(body.position - start, car.transform.forward) < 1f)
        { Finish(false, "forward drive did not move sufficiently"); yield break; }
        for (int i = 0; i < 4; ++i)
        {
            if (rollForward[i] < 5f) { Finish(false, "wheel " + (i + 1) + " did not roll forward: " + rollForward[i]); yield break; }
        }

        // Fix physics and supply steering telemetry directly while each visual
        // component still receives rendered-frame updates.
        previousSimulation = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        physicsChanged = true;
        car.enabled = false;
        steeringTelemetry.SetValue(car, 0f);
        foreach (var item in car.wheels) item.collider.steerAngle = 0f;
        yield return new WaitForSecondsRealtime(.6f);
        Quaternion neutral = wheel.localRotation;
        Vector3 neutralPosition = wheel.localPosition;
        Vector3 topLocal = wheel.InverseTransformDirection(car.transform.up);
        Vector3 neutralTop = wheel.TransformDirection(topLocal);
        for (int direction = 1; direction >= -1; direction -= 2)
        {
            steeringTelemetry.SetValue(car, 4f * direction);
            for (int i = 0; i < 4; ++i) car.wheels[i].collider.steerAngle = car.wheels[i].steering ? 12f * direction : 0f;
            yield return new WaitForSecondsRealtime(.6f);
            float wheelAngle = Quaternion.Angle(neutral, wheel.localRotation);
            float topMotion = Vector3.Dot(wheel.TransformDirection(topLocal) - neutralTop, car.transform.right) * direction;
            if (wheelAngle < 5f || wheelAngle > 170f || topMotion < .03f ||
                Vector3.Distance(wheel.localPosition, neutralPosition) > .001f ||
                Vector3.Distance(wheel.InverseTransformPoint(wheelPart.position), localWheelPart) > .001f)
            { Finish(false, "cockpit steering direction, fixed pivot or attached geometry incorrect"); yield break; }
            for (int i = 0; i < 4; ++i)
            {
                float actual = Mathf.DeltaAngle(0f, steerPivots[i].localEulerAngles.y);
                float expected = car.wheels[i].collider.steerAngle;
                if (Mathf.Abs(Mathf.DeltaAngle(actual, expected)) > 2f)
                { Finish(false, "wheel " + (i + 1) + " steering direction mismatch: " + actual + "/" + expected); yield break; }
            }
        }
        steeringTelemetry.SetValue(car, 0f);
        yield return new WaitForSecondsRealtime(.6f);
        if (Quaternion.Angle(neutral, wheel.localRotation) > 2f)
        { Finish(false, "cockpit steering wheel did not return to centre"); yield break; }
        Finish(true, "four visible wheels roll forward; front wheels and cockpit wheel turn left and right; cockpit wheel returns to centre");
    }

    private static bool HasVisibleMesh(Transform root)
    {
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(false))
            if (renderer.enabled && renderer.GetComponent<MeshFilter>() != null && renderer.GetComponent<MeshFilter>().sharedMesh != null)
                return true;
        return false;
    }

    private static Transform FindUnique(Transform root, string name)
    {
        Transform result = null;
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name != name) continue;
            if (result != null) return null;
            result = child;
        }
        return result;
    }

    private void LateUpdate()
    {
        if (!driving || car == null) return;
        throttle.SetValue(car, .5f);
        steering.SetValue(car, 0f);
        brake.SetValue(car, false);
        handbrake.SetValue(car, false);
    }

    private void Finish(bool success, string detail)
    {
        if (finished) return;
        finished = true;
        driving = false;
        if (physicsChanged) Physics.simulationMode = previousSimulation;
        NeonF82VehicleVisualValidation.Restore();
        Debug.Log("NEON F82 VEHICLE VISUAL VALIDATION " + (success ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
