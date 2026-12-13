#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Runs in the existing open-world scene under the same volatile PlayerPrefs
// isolation as the nitro test. Input is injected, not sent as keyboard events.
[DefaultExecutionOrder(10000)]
public sealed class NeonGarageLockValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private PrototypeCarController car;
    private VehicleNitro nitro;
    private NeonDrivingSound drivingSound;
    private Rigidbody body;
    private FieldInfo throttle, braking, handbraking;
    private MethodInfo updateBoost;
    private bool inject, roadInject, roadTorqueObserved, nitroActivated, moved, motorTorqueObserved;
    private float peakRpm, maxDisplacement, peakEngineSound, peakEnginePitch;
    private Vector3 parkedPosition;
    private Quaternion parkedRotation;

    private IEnumerator Start()
    {
        IEnumerator test = RunTest();
        while (true)
        {
            bool hasNext;
            try { hasNext = test.MoveNext(); }
            catch (Exception exception) { Finish(false, "unexpected exception: " + exception); yield break; }
            if (!hasNext) yield break;
            yield return test.Current;
        }
    }

    private IEnumerator RunTest()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        nitro = car != null ? car.GetComponent<VehicleNitro>() : null;
        drivingSound = car != null ? car.GetComponent<NeonDrivingSound>() : null;
        var tuning = car != null ? car.GetComponent<VehicleTuning>() : null;
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (transition == null || walker == null || car == null || body == null || nitro == null || tuning == null || selection == null || collection == null || drivingSound == null || drivingSound.EngineSource == null)
        { Finish(false, "missing scene components"); yield break; }

        // Make the active ID unavailable in the in-memory owned list, then
        // verify that rejecting entry does not change selection, saved choice,
        // chassis state or streaming target. All setup here is ephemeral.
        var ownedField = typeof(GarageVehicleCollection).GetField("owned", Private);
        var ownedType = typeof(GarageVehicleCollection).GetNestedType("OwnedData", BindingFlags.NonPublic);
        var activeField = typeof(VillaVehicleSelection).GetField("activeId", Private);
        if (ownedField == null || ownedType == null || activeField == null)
        { Finish(false, "garage ownership fields missing"); yield break; }
        object originalOwned = ownedField.GetValue(collection);
        string originalId = selection.ActiveVehicleId;
        var unavailableOwned = Activator.CreateInstance(ownedType, true);
        ownedType.GetField("vehicleIds").SetValue(unavailableOwned, new List<string> { "bmw" });
        ownedField.SetValue(collection, unavailableOwned);
        activeField.SetValue(selection, "c63_coupe");
        const string activeKey = "NeonDistrict.Garage.ActiveVehicle.v1";
        string previousValue = NeonEditorTestPlayerPrefs.GetString(activeKey, "");
        NeonEditorTestPlayerPrefs.SetString(activeKey, "test-preserve");
        Vector3 beforePosition = body.position, beforeVelocity = body.linearVelocity;
        Quaternion beforeRotation = body.rotation;
        RigidbodyConstraints beforeConstraints = body.constraints;
        Transform beforeStreamTarget = streamer != null ? streamer.player : null;
        bool rejected = !transition.EnterVilla();
        bool preserved = selection.ActiveVehicleId == "c63_coupe" &&
            NeonEditorTestPlayerPrefs.GetString(activeKey, "") == "test-preserve" &&
            !transition.InVilla && !selection.IsInside && !walker.IsOnFoot &&
            body.position == beforePosition && body.rotation == beforeRotation && body.linearVelocity == beforeVelocity &&
            body.constraints == beforeConstraints && (streamer == null || streamer.player == beforeStreamTarget);
        ownedField.SetValue(collection, originalOwned);
        activeField.SetValue(selection, originalId);
        NeonEditorTestPlayerPrefs.SetString(activeKey, previousValue);
        if (!rejected || !preserved)
        { Finish(false, "unavailable active vehicle was not rejected without changing the previous state"); yield break; }
        var originalConstraints = body.constraints;
        if (!transition.EnterVilla()) { Finish(false, "villa entry failed"); yield break; }
        yield return null;
        if (!transition.InVilla || !walker.IsOnFoot || body.constraints != RigidbodyConstraints.FreezeAll)
        { Finish(false, "garage entry did not freeze chassis and spawn player on foot"); yield break; }
        if (!selection.TryGetActiveParkingPosition(out Vector3 assignedBay) ||
            Vector3.Distance(body.position, assignedBay) > .02f)
        { Finish(false, "active vehicle did not occupy its reserved parking bay"); yield break; }

        // Optional real showroom selection, using the existing display when it
        // exists. The walking capsule is placed nearby solely for setup.
        bool selectedAnother = false;
        var parked = GameObject.Find("Villa parked - c63_coupe");
        var character = walker.PlayerTransform != null ? walker.PlayerTransform.GetComponent<CharacterController>() : null;
        if (character == null) { Finish(false, "on-foot character missing"); yield break; }
        if (parked != null)
        {
            MoveWalker(character, parked.transform.position + new Vector3(0f, .06f, 2.7f));
            if (!selection.TrySelect("c63_coupe") || selection.ActiveVehicleId != "c63_coupe")
            { Finish(false, "existing C63 selection failed"); yield break; }
            selectedAnother = true;
        }
        MoveWalker(character, car.transform.position + new Vector3(0f, -.7f, 2.7f));
        if (!walker.TryEnterNearbyVehicle() || walker.IsOnFoot || !car.enabled)
        { Finish(false, "enter selected car failed"); yield break; }
        yield return new WaitForFixedUpdate();

        throttle = typeof(PrototypeCarController).GetField("throttle", Private);
        braking = typeof(PrototypeCarController).GetField("braking", Private);
        handbraking = typeof(PrototypeCarController).GetField("handbraking", Private);
        updateBoost = typeof(VehicleNitro).GetMethod("UpdateBoost", Private);
        if (throttle == null || braking == null || handbraking == null || updateBoost == null)
        { Finish(false, "controller input fields missing"); yield break; }
        // Modify only the isolated in-memory runtime cache; do not write saves.
        typeof(VehicleTuning).GetField("nitroVehicleId", Private).SetValue(tuning, selection.ActiveVehicleId);
        typeof(VehicleTuning).GetField("vehicleNitroLevel", Private).SetValue(tuning, 0);
        nitro.enabled = false;
        car.EngineRunning = true;
        yield return null;
        float idleEnginePitch = drivingSound.EngineSource.pitch;
        if (drivingSound.EngineTarget <= .001f)
        { Finish(false, "fallback engine sound unavailable at idle"); yield break; }
        float idleRpm = car.EngineRpm;
        float initialCharge = nitro.Charge01;
        parkedPosition = body.position;
        parkedRotation = body.rotation;
        inject = true;
        yield return new WaitForSeconds(3f);
        inject = false;
        throttle.SetValue(car, 0f);
        updateBoost.Invoke(nitro, new object[] { false, 0f });
        if (moved || maxDisplacement > .02f || Quaternion.Angle(parkedRotation, body.rotation) > .1f ||
            body.linearVelocity.magnitude > .02f || body.angularVelocity.magnitude > .02f || motorTorqueObserved)
        { Finish(false, $"vehicle moved/received motor torque: displacement={maxDisplacement:F4}m"); yield break; }
        if (nitroActivated || Mathf.Abs(nitro.Charge01 - initialCharge) > .0001f)
        { Finish(false, "nitro activated or consumed charge in garage"); yield break; }
        if (peakRpm < idleRpm + 500f)
        { Finish(false, $"engine did not rev: idle={idleRpm:F0}, peak={peakRpm:F0} rpm"); yield break; }
        if (peakEngineSound <= .001f || peakEnginePitch <= idleEnginePitch + .1f)
        { Finish(false, "fallback engine sound did not respond to revs in the garage"); yield break; }
        car.EngineRunning = false;
        yield return null;
        yield return null;
        if (drivingSound.EngineTarget > .001f)
        { Finish(false, "fallback engine sound remained active with engine off"); yield break; }
        car.EngineRunning = true;
        if (!transition.LeaveVilla() || transition.InVilla || body.constraints != originalConstraints || body.position.y > 100f)
        { Finish(false, "garage exit or original constraints restoration failed"); yield break; }
        Vector3 exitPosition = body.position;
        roadInject = true;
        yield return new WaitForSeconds(3f);
        roadInject = false;
        float exitDistance = Vector3.Distance(exitPosition, body.position);
        if (!roadTorqueObserved || exitDistance < .5f)
        { Finish(false, $"vehicle did not drive after garage exit: distance={exitDistance:F2}m, torque={roadTorqueObserved}"); yield break; }
        // Exercise the real garage lock for each currently available model.
        // All ownership and selections are in the isolated test store.
        var availableIds = new List<string>(collection.OwnedVehicleIds);
        foreach (string id in availableIds)
        {
            car.ClearDriverInput();
            if (!transition.EnterVilla()) { Finish(false, "repeat garage entry failed: " + id); yield break; }
            yield return null;
            character = walker.PlayerTransform != null ? walker.PlayerTransform.GetComponent<CharacterController>() : null;
            if (character == null) { Finish(false, "on-foot character missing: " + id); yield break; }
            if (selection.ActiveVehicleId != id)
            {
                var display = GameObject.Find("Villa parked - " + id);
                if (display == null) { Finish(false, "selectable showroom model missing: " + id); yield break; }
                MoveWalker(character, display.transform.position + new Vector3(0f, .06f, 2.7f));
                if (!selection.TrySelect(id) || selection.ActiveVehicleId != id)
                { Finish(false, "showroom selection failed: " + id); yield break; }
            }
            MoveWalker(character, car.transform.position + new Vector3(0f, -.7f, 2.7f));
            if (!walker.TryEnterNearbyVehicle() || walker.IsOnFoot || !car.enabled)
            { Finish(false, "enter car failed: " + id); yield break; }
            yield return new WaitForSeconds(1f);
            parkedPosition = body.position; parkedRotation = body.rotation;
            moved = motorTorqueObserved = nitroActivated = false; maxDisplacement = 0f; peakRpm = 0f;
            float beforeRpm = car.EngineRpm;
            inject = true; yield return new WaitForSeconds(2f); inject = false;
            throttle.SetValue(car, 0f); updateBoost.Invoke(nitro, new object[] { false, 0f });
            if (moved || maxDisplacement > .02f || motorTorqueObserved || nitroActivated || peakRpm < beforeRpm + 300f)
            { Finish(false, $"garage lock/rev failed {id}: displacement={maxDisplacement:F3}, torque={motorTorqueObserved}, nitro={nitroActivated}, rpm={beforeRpm:F0}->{peakRpm:F0}"); yield break; }
            if (!transition.LeaveVilla() || transition.InVilla || body.constraints != originalConstraints)
            { Finish(false, "garage exit failed: " + id); yield break; }
            Vector3 start = body.position; roadTorqueObserved = false; roadInject = true;
            yield return new WaitForSeconds(2f); roadInject = false;
            float movedDistance = Vector3.Distance(start, body.position);
            if (!roadTorqueObserved || movedDistance < .5f)
            { Finish(false, $"no wheel-powered drive after exit {id}: {movedDistance:F2}m"); yield break; }
            Debug.Log($"PHYSICS21 GARAGE id={id} parkedRevs={beforeRpm:F0}->{peakRpm:F0} parkedDisplacement={maxDisplacement:F3}m exitDrive={movedDistance:F2}m");
        }
        Finish(true, $"missing-bay state preserved; locked engine rev, nitro blocking and wheel-powered exit tested for {availableIds.Count} owned vehicles; showroom selection={(selectedAnother ? "C63 exercised" : "C63 unavailable, skipped")}; no keyboard, J action, lift, audio listening or visual test");
    }

    private void LateUpdate()
    {
        if (car == null || (!inject && !roadInject)) return;
        if (roadInject)
        {
            throttle.SetValue(car, 1f); braking.SetValue(car, false); handbraking.SetValue(car, false);
            foreach (var wheel in car.wheels)
                if (wheel != null && wheel.collider != null && Mathf.Abs(wheel.collider.motorTorque) > .01f) roadTorqueObserved = true;
            return;
        }
        throttle.SetValue(car, 1f);
        braking.SetValue(car, false);
        handbraking.SetValue(car, false);
        updateBoost.Invoke(nitro, new object[] { true, Time.deltaTime });
        nitroActivated |= nitro.IsBoosting;
        peakRpm = Mathf.Max(peakRpm, car.EngineRpm);
        peakEngineSound = Mathf.Max(peakEngineSound, drivingSound.EngineTarget);
        peakEnginePitch = Mathf.Max(peakEnginePitch, drivingSound.EngineSource.pitch);
        maxDisplacement = Mathf.Max(maxDisplacement, Vector3.Distance(parkedPosition, body.position));
        moved |= Quaternion.Angle(parkedRotation, body.rotation) > .1f;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && Mathf.Abs(wheel.collider.motorTorque) > .01f) motorTorqueObserved = true;
    }
    private static void MoveWalker(CharacterController controller, Vector3 position)
    {
        controller.enabled = false;
        controller.transform.position = position;
        controller.enabled = true;
        Physics.SyncTransforms();
    }
    private static void Finish(bool pass, string detail)
    {
        if (pass) Debug.Log("GARAGE LOCK VALIDATION PASS: " + detail);
        else Debug.LogError("GARAGE LOCK VALIDATION FAIL: " + detail);
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
