#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// -executeMethod NeonAllGarageVehiclesValidation.Run (without -quit).
// Exercises real vehicle physics with injected gas after placing the car on a
// temporary test floor. Simulates F/G through their actual public action APIs.
[InitializeOnLoad]
public static class NeonAllGarageVehiclesValidation
{
    private const string Flag = "NeonAllGarageVehiclesValidation.Running";
    private const string Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string Active = "NeonDistrict.Garage.ActiveVehicle.v1";
    private static readonly string[] Keys = { Owned, Active };
    static NeonAllGarageVehiclesValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        foreach (string key in Keys)
        {
            SessionState.SetBool(Flag + ".Had." + key, PlayerPrefs.HasKey(key));
            SessionState.SetString(Flag + ".Value." + key, PlayerPrefs.GetString(key, ""));
        }
        PlayerPrefs.SetString(Owned, "{\"vehicleIds\":[\"bmw\",\"c63_coupe\",\"bmw_m4_f82\",\"bmw_m4_g82\"]}");
        PlayerPrefs.SetString(Active, "bmw");
        PlayerPrefs.Save();
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    public static void Restore()
    {
        if (!SessionState.GetBool(Flag, false)) return;
        foreach (string key in Keys)
        {
            if (SessionState.GetBool(Flag + ".Had." + key, false)) PlayerPrefs.SetString(key, SessionState.GetString(Flag + ".Value." + key, ""));
            else PlayerPrefs.DeleteKey(key);
            SessionState.EraseString(Flag + ".Value." + key);
        }
        PlayerPrefs.Save();
        SessionState.SetBool(Flag, false);
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP all garage vehicles validation").AddComponent<NeonAllGarageVehiclesValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonAllGarageVehiclesValidationRunner : MonoBehaviour
{
    private static readonly string[] Ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private PrototypeCarController car;
    private Rigidbody body;
    private FieldInfo throttle, steering, brake, handbrake;
    private bool drive, done;
    private int groundedSteps, tested;
    private float started;
    private readonly List<string> skipped = new List<string>();

    private IEnumerator Start()
    {
        started = Time.realtimeSinceStartup;
        yield return null;
        yield return new WaitForFixedUpdate();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        var workshop = car != null ? car.GetComponent<GarageWorkshopInteractions>() : null;
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        if (transition == null || walker == null || car == null || body == null || workshop == null || selection == null || car.wheels == null)
        { Finish(false, "vehicle or villa components unavailable"); yield break; }
        var type = typeof(PrototypeCarController);
        throttle = type.GetField("throttle", Private); steering = type.GetField("steering", Private);
        brake = type.GetField("braking", Private); handbrake = type.GetField("handbraking", Private);
        if (throttle == null || steering == null || brake == null || handbrake == null)
        { Finish(false, "controller input fields unavailable"); yield break; }
        if (!transition.EnterVilla()) { Finish(false, "could not enter villa"); yield break; }
        yield return null;
        var character = walker.PlayerTransform != null ? walker.PlayerTransform.GetComponent<CharacterController>() : null;
        if (character == null) { Finish(false, "no walking controller"); yield break; }
        var testFloor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        testFloor.name = "TEMP vehicle drive floor";
        testFloor.transform.position = new Vector3(150f, VillaInteriorEnvironment.Level - .25f, 150f);
        testFloor.transform.localScale = new Vector3(90f, .5f, 90f);
        Physics.SyncTransforms();

        foreach (string id in Ids)
        {
            if (Resources.Load<GameObject>("GarageVehicles/" + id) == null)
            { skipped.Add(id); continue; }
            if (!walker.IsOnFoot || walker.PlayerTransform == null) { Finish(false, id + ": expected on-foot before entry"); yield break; }
            character = walker.PlayerTransform.GetComponent<CharacterController>();
            if (character == null) { Finish(false, id + ": walking controller missing"); yield break; }
            GameObject parked = GameObject.Find("Villa parked - " + id);
            Vector3 near = id == selection.ActiveVehicleId ? body.position + new Vector3(1.9f, 0f, 0f) :
                parked != null ? parked.transform.position + new Vector3(0f, .06f, 2.7f) : Vector3.zero;
            if (id != selection.ActiveVehicleId && parked == null)
            { Finish(false, id + ": owned display missing"); yield break; }
            MoveWalker(character, near);
            if (!walker.TryEnterNearbyVehicle() || walker.IsOnFoot || !car.enabled || selection.ActiveVehicleId != id)
            { Finish(false, id + ": direct F selection/entry failed"); yield break; }
            yield return null;

            // Drive with the real wheel colliders and normal controller torque.
            body.isKinematic = false;
            Teleport(new Vector3(150f, VillaInteriorEnvironment.Level + .8f, 130f), Quaternion.identity);
            car.EngineRunning = true;
            yield return new WaitForSeconds(1.5f);
            groundedSteps = 0;
            Vector3 start = body.position;
            drive = true;
            yield return new WaitForSeconds(2.5f);
            drive = false;
            float distance = Vector3.Dot(body.position - start, Vector3.forward);
            float speed = car.SpeedKmh;
            if (groundedSteps == 0 || distance < 2f || speed < 2f || body.position.y < VillaInteriorEnvironment.Level - 2f)
            { Finish(false, id + ": drive failed, distance=" + distance.ToString("F1") + " speed=" + speed.ToString("F1") + " grounded=" + groundedSteps); yield break; }

            // G from the driving seat brings the stationary car to the lift.
            Teleport(VillaInteriorEnvironment.GarageEntry, Quaternion.identity);
            yield return new WaitForFixedUpdate();
            if (!workshop.TryToggleLift() || !workshop.LiftRaised)
            { Finish(false, id + ": seated G did not begin raising"); yield break; }
            if (workshop.LiftMoving && workshop.TryToggleLift())
            { Finish(false, id + ": G accepted during lift travel"); yield break; }
            yield return WaitUntilLiftStops(workshop);
            if (workshop.LiftMoving || !workshop.LiftRaised ||
                Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(VillaInteriorEnvironment.LiftCenter.x, VillaInteriorEnvironment.LiftCenter.z)) > .4f ||
                body.position.y < VillaInteriorEnvironment.Level + 1.5f)
            { Finish(false, id + ": raised car not centered or reached wrong height: " + body.position); yield break; }
            if (!workshop.TryToggleLift()) { Finish(false, id + ": seated G did not lower"); yield break; }
            yield return WaitUntilLiftStops(workshop);
            if (workshop.LiftRaised || workshop.LiftMoving || body.isKinematic)
            { Finish(false, id + ": lowering did not restore driving physics"); yield break; }
            yield return new WaitForFixedUpdate();

            // Exit at the lift, then exercise the same operation on foot and
            // verify entering a raised car is refused until it is lowered.
            var exit = typeof(GarageFirstPerson).GetMethod("ExitCar", Private);
            if (exit == null) { Finish(false, "exit method missing"); yield break; }
            exit.Invoke(walker, null);
            if (!walker.IsOnFoot || car.enabled) { Finish(false, id + ": F exit failed"); yield break; }
            if (!workshop.TryToggleLift() || !workshop.LiftRaised)
            { Finish(false, id + ": on-foot G did not raise"); yield break; }
            yield return WaitUntilLiftStops(workshop);
            if (!workshop.LiftRaised || workshop.LiftMoving || walker.TryEnterNearbyVehicle())
            { Finish(false, id + ": raised lift did not block F entry"); yield break; }
            if (!workshop.TryToggleLift()) { Finish(false, id + ": on-foot G did not lower"); yield break; }
            yield return WaitUntilLiftStops(workshop);
            if (workshop.LiftRaised || workshop.LiftMoving || !walker.IsOnFoot || car.enabled)
            { Finish(false, id + ": on-foot lower did not restore safe state"); yield break; }
            tested++;
            Debug.Log("NEON ALL GARAGE VEHICLE PASS: " + id + "; distance=" + distance.ToString("F1") + "m; grounded=" + groundedSteps + "; F selection/entry; G seated and on foot");
            yield return null; // allow old parked display destruction before next lookup.
        }
        Finish(tested > 0, "tested=" + tested + "; missing resources skipped=" + (skipped.Count == 0 ? "none" : string.Join(",", skipped)));
    }

    private IEnumerator WaitUntilLiftStops(GarageWorkshopInteractions workshop)
    {
        float limit = Time.realtimeSinceStartup + 8f;
        while (workshop.LiftMoving && Time.realtimeSinceStartup < limit) yield return null;
    }
    private static void MoveWalker(CharacterController character, Vector3 position)
    {
        character.enabled = false; character.transform.position = position; character.enabled = true;
        Physics.SyncTransforms();
    }
    private void Teleport(Vector3 position, Quaternion rotation)
    {
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = position; body.rotation = rotation;
        body.transform.SetPositionAndRotation(position, rotation); Physics.SyncTransforms(); body.WakeUp();
    }
    private void LateUpdate()
    {
        if (done || !drive || car == null) return;
        throttle.SetValue(car, 1f); steering.SetValue(car, 0f); brake.SetValue(car, false); handbrake.SetValue(car, false);
    }
    private void FixedUpdate()
    {
        if (!drive || done || car == null || car.wheels == null) return;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) { groundedSteps++; break; }
    }
    private void Update()
    {
        if (!done && Time.realtimeSinceStartup - started > 240f) Finish(false, "validation timed out");
    }
    private void Finish(bool success, string detail)
    {
        if (done) return;
        done = true; drive = false;
        NeonAllGarageVehiclesValidation.Restore();
        Debug.Log("NEON ALL GARAGE VEHICLES " + (success ? "PASS: " : "FAIL: ") + detail +
                  "; F/G action APIs and injected driving input with temporary floor, not a physical-key or visual test");
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
