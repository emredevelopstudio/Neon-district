#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// WheelCollider-powered entry validation with injected controller input.
// This does not simulate or test the W key.
[InitializeOnLoad]
public static class NeonWorkshop42DriveValidation
{
    const string Running = "NeonWorkshop42DriveValidation.Running";
    static NeonWorkshop42DriveValidation()
    {
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.quitting += Cleanup;
    }
    public static void Run()
    {
        if (SessionState.GetBool(Running, false)) Cleanup();
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new System.InvalidOperationException("Another isolated validation is active.");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Workshop 4.2 driven entry validation").AddComponent<NeonWorkshop42DriveValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        if (!SessionState.GetBool(Running, false)) return;
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonWorkshop42DriveValidationRunner : MonoBehaviour
{
    static readonly string[] Ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    PrototypeCarController car;
    Rigidbody body;
    VehicleTuning shop;
    NeonTuningWorkshop workshop;
    FieldInfo throttle, steering, braking, handbraking;
    bool driving, done, observedIntake, invalidOpening, gateOpened;
    float startX, furthestX, maxSpeed, intakePeakSpeed, began;
    int groundedFrames;

    IEnumerator Start()
    {
        StartCoroutine(Watchdog());
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        shop = car != null ? car.GetComponent<VehicleTuning>() : null;
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var profile = car != null ? car.GetComponent<NeonTuningProfile>() : null;
        workshop = FindFirstObjectByType<NeonTuningWorkshop>();
        var swap = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
        throttle = typeof(PrototypeCarController).GetField("throttle", Private);
        steering = typeof(PrototypeCarController).GetField("steering", Private);
        braking = typeof(PrototypeCarController).GetField("braking", Private);
        handbraking = typeof(PrototypeCarController).GetField("handbraking", Private);
        if (car == null || body == null || shop == null || selection == null || profile == null || workshop == null ||
            swap == null || throttle == null || steering == null || braking == null || handbraking == null ||
            throttle.FieldType != typeof(float) || steering.FieldType != typeof(float) ||
            braking.FieldType != typeof(bool) || handbraking.FieldType != typeof(bool))
        { Finish(false, "vehicle, workshop or controller input fields missing"); yield break; }
        foreach (string id in Ids)
        {
            if (!(bool)swap.Invoke(selection, new object[] { id, false })) { Finish(false, id + ": model selection failed"); yield break; }
            yield return null; yield return null; yield return new WaitForFixedUpdate();
            if (profile.VehicleId != id) { Finish(false, id + ": profile mismatch"); yield break; }
            // One initial placement only. No pose or velocity injection during the drive.
            car.enabled = true; body.isKinematic = false; body.useGravity = true;
            body.position = new Vector3(-22f, .85f, -90f);
            body.rotation = Quaternion.Euler(0f, -90f, 0f);
            body.transform.SetPositionAndRotation(body.position, body.rotation);
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms(); body.WakeUp(); car.EngineRunning = true;
            driving = false;
            yield return new WaitForSecondsRealtime(1f);
            int contacts = ContactCount();
            if (contacts == 0 || shop.ShopOpen || body.position.y < -1f)
            { Finish(false, id + ": initial grounded settling failed, contacts=" + contacts + ", position=" + body.position); yield break; }
            startX = body.position.x; furthestX = startX; maxSpeed = intakePeakSpeed = 0f;
            groundedFrames = 0; observedIntake = invalidOpening = gateOpened = false; began = Time.realtimeSinceStartup;
            driving = true;
            while (!shop.ShopOpen && Time.realtimeSinceStartup - began < 25f && !invalidOpening && body.position.y > -2f) yield return null;
            driving = false;
            if (invalidOpening || !shop.ShopOpen)
            { Finish(false, id + ": entry failed/early opening, pos=" + body.position + ", speed=" + car.SpeedKmh + ", gate=" + workshop.GateOpenFraction); yield break; }
            float deadline = Time.realtimeSinceStartup + 15f;
            while (shop.WorkshopTransitioning && Time.realtimeSinceStartup < deadline) yield return null;
            float travel = startX - furthestX;
            if (shop.WorkshopTransitioning || !body.isKinematic || !observedIntake || !gateOpened || groundedFrames == 0 || travel < 14f || maxSpeed < 1f)
            { Finish(false, id + ": incomplete real drive/unsafe stop, travel=" + travel + ", grounded=" + groundedFrames + ", observedIntake=" + observedIntake + ", gateOpened=" + gateOpened); yield break; }
            Debug.Log("WORKSHOP42 DRIVE PASS " + id + ": injected input, wheel contact=" + groundedFrames +
                ", travel=" + travel.ToString("F2") + " m, max=" + maxSpeed.ToString("F1") +
                " km/h, peak in intake=" + intakePeakSpeed.ToString("F1") + " km/h; not a keyboard test");
            shop.RequestWorkshopClose(false);
            deadline = Time.realtimeSinceStartup + 15f;
            while (shop.ShopOpen && Time.realtimeSinceStartup < deadline) yield return null;
            if (shop.ShopOpen) { Finish(false, id + ": shop did not close"); yield break; }
        }
        Finish(true, "four vehicles drove to the shop using real WheelCollider forces and injected input; no keyboard or pass-by drive test");
    }

    void LateUpdate()
    {
        if (!driving || done || car == null || body == null) return;
        Vector3 position = body.position;
        // The opening frame may already have moved the vehicle to a station; only
        // inspect the vehicle's actual intake location before ShopOpen is true.
        if (!shop.ShopOpen)
        {
            if (workshop.GateOpenFraction > .05f) gateOpened = true;
            furthestX = Mathf.Min(furthestX, position.x);
            maxSpeed = Mathf.Max(maxSpeed, car.SpeedKmh);
            if (NeonTuningWorkshop.IsAtEntrance(position))
            {
                observedIntake = true;
                intakePeakSpeed = Mathf.Max(intakePeakSpeed, car.SpeedKmh);
            }
        }
        else if (!observedIntake) invalidOpening = true;
        // Once the production intake takes control it disables the controller.
        // Never overwrite its braking or physics state.
        if (!car.enabled || shop.ShopOpen) return;
        bool regulate = car.SpeedKmh > 25f;
        throttle.SetValue(car, regulate ? 0f : .34f);
        steering.SetValue(car, 0f); braking.SetValue(car, regulate); handbraking.SetValue(car, false);
    }
    void FixedUpdate()
    {
        if (driving && ContactCount() > 0) groundedFrames++;
    }
    int ContactCount()
    {
        int result = 0;
        if (car == null || car.wheels == null) return result;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) result++;
        return result;
    }
    IEnumerator Watchdog()
    {
        yield return new WaitForSecondsRealtime(180f);
        if (!done) Finish(false, "validation timed out");
    }
    void Finish(bool pass, string detail)
    {
        if (done) return; done = true; driving = false;
        Debug.Log("WORKSHOP42 DRIVE " + (pass ? "PASS: " : "FAIL: ") + detail);
        NeonWorkshop42DriveValidation.Cleanup();
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
