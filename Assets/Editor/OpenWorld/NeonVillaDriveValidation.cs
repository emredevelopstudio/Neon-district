#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Invoke -executeMethod NeonVillaDriveValidation.Run in batch mode, no -quit.
// The vehicle is placed on the road for setup; from there the real controller,
// WheelColliders and continuous injected throttle drive it into the villa.
[InitializeOnLoad]
public static class NeonVillaDriveValidation
{
    private const string Flag = "NeonVillaDriveValidation.Running";
    private const string Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string Active = "NeonDistrict.Garage.ActiveVehicle.v1";
    static NeonVillaDriveValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        SavePref(Owned, "Owned"); SavePref(Active, "Active");
        PlayerPrefs.SetString(Owned, "{\"vehicleIds\":[\"bmw\",\"c63_coupe\"]}");
        PlayerPrefs.SetString(Active, "bmw"); PlayerPrefs.Save();
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void SavePref(string key, string id)
    {
        SessionState.SetBool(Flag + ".Had" + id, PlayerPrefs.HasKey(key));
        SessionState.SetString(Flag + ".Value" + id, PlayerPrefs.GetString(key, ""));
    }
    private static void RestorePref(string key, string id)
    {
        if (SessionState.GetBool(Flag + ".Had" + id, false)) PlayerPrefs.SetString(key, SessionState.GetString(Flag + ".Value" + id, ""));
        else PlayerPrefs.DeleteKey(key);
        SessionState.EraseString(Flag + ".Value" + id);
    }
    public static void Restore()
    {
        if (!SessionState.GetBool(Flag, false)) return;
        RestorePref(Owned, "Owned"); RestorePref(Active, "Active");
        PlayerPrefs.Save(); SessionState.SetBool(Flag, false);
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP Villa physics drive").AddComponent<NeonVillaDriveValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonVillaDriveValidationRunner : MonoBehaviour
{
    private PrototypeCarController car;
    private VillaGarageTransition transition;
    private GarageFirstPerson walker;
    private Rigidbody body;
    private FieldInfo throttle, steering, braking, handbraking;
    private float startTime, previousX, minX, maxSpeed;
    private int fixedSteps, groundedSteps;
    private bool ready, done, sequenceObserved;

    private IEnumerator Start()
    {
        // Let the villa replace old workshop geometry and allow the world chunk
        // to build before placing the vehicle at the road-side approach.
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        car = FindFirstObjectByType<PrototypeCarController>();
        transition = FindFirstObjectByType<VillaGarageTransition>();
        walker = FindFirstObjectByType<GarageFirstPerson>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        var fields = BindingFlags.NonPublic | BindingFlags.Instance;
        throttle = typeof(PrototypeCarController).GetField("throttle", fields);
        steering = typeof(PrototypeCarController).GetField("steering", fields);
        braking = typeof(PrototypeCarController).GetField("braking", fields);
        handbraking = typeof(PrototypeCarController).GetField("handbraking", fields);
        if (car == null || transition == null || walker == null || body == null || car.wheels == null ||
            throttle == null || steering == null || braking == null || handbraking == null ||
            FindFirstObjectByType<NeonVillaExterior>() == null)
        { Finish(false, "car, exterior, transition or controller fields missing"); yield break; }
        body.isKinematic = false;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(-4f, .8f, 2f);
        body.rotation = Quaternion.Euler(0f, -90f, 0f);
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        car.EngineRunning = true;
        Physics.SyncTransforms(); body.WakeUp();
        previousX = minX = body.position.x;
        startTime = Time.realtimeSinceStartup;
        ready = true;
        Debug.Log("NEON VILLA DRIVE START: setup teleport to road; controller and WheelCollider input thereafter");
    }

    private void LateUpdate()
    {
        if (!ready || done) return;
        if (Time.realtimeSinceStartup - startTime > 30f)
        {
            Finish(false, "drive or sequence timeout at " + body.position + "; min approach X=" + minX.ToString("F2"));
            return;
        }
        if (transition.InVilla)
        {
            // Entry happens under black; wait for the presentation to finish.
            if (transition.IsEntrySequencePlaying) return;
            Finish(sequenceObserved && walker.IsOnFoot && walker.PlayerTransform != null && walker.PlayerTransform.position.y > 990f &&
                   fixedSteps > 0 && groundedSteps > 0 && minX <= -6.9f,
                   "transition=" + transition.InVilla + "; sequence=" + sequenceObserved + "; on foot=" + walker.IsOnFoot +
                   "; min approach X=" + minX.ToString("F2") + "; max speed=" + maxSpeed.ToString("F1") +
                   " km/h; grounded steps=" + groundedSteps);
            return;
        }
        if (transition.IsEntrySequencePlaying)
        {
            // The cinematic temporarily disables normal controls and moves the
            // same chassis; do not inject throttle or count its movement as physics.
            sequenceObserved = true;
            return;
        }
        if (sequenceObserved) { Finish(false, "entrance sequence ended without entering villa"); return; }
        // Record only the genuine wheel-physics approach, never the cinematic.
        minX = Mathf.Min(minX, body.position.x);
        if (!car.enabled) { Finish(false, "vehicle controller disabled before sequence"); return; }
        // Inject after Update reads the physical keyboard; FixedUpdate still
        // applies the normal drivetrain and wheel physics before the sequence.
        throttle.SetValue(car, .65f);
        steering.SetValue(car, 0f);
        braking.SetValue(car, false);
        handbraking.SetValue(car, false);
        maxSpeed = Mathf.Max(maxSpeed, car.SpeedKmh);
        if (body.position.y < -3f) Finish(false, "car fell below the ground: " + body.position);
        else if (Mathf.Abs(body.position.z - 2f) > 5f) Finish(false, "car left the entrance lane: " + body.position);
        previousX = body.position.x;
    }
    private void FixedUpdate()
    {
        if (!ready || done || car == null || car.wheels == null || transition.IsEntrySequencePlaying || transition.InVilla) return;
        fixedSteps++;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _))
            { groundedSteps++; break; }
    }
    private void Finish(bool pass, string detail)
    {
        if (done) return;
        done = true; NeonVillaDriveValidation.Restore();
        Debug.Log("NEON VILLA DRIVE " + (pass ? "PASS: " : "FAIL: ") + detail +
            "; setup teleport, real wheel physics and injected throttle, not keyboard or visual test");
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
