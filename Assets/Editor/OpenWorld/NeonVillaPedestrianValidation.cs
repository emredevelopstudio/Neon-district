#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated playmode simulation; no real input, rendered visual or save test.
[InitializeOnLoad]
public static class NeonVillaPedestrianValidation
{
    private const string Flag = "NeonVillaPedestrianValidation.Running";
    static NeonVillaPedestrianValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception error)
        {
            Debug.LogError("PEDESTRIAN TEST NOT STARTED: " + error);
            if (SessionState.GetBool(Flag, false))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                { NeonPhase5AIsolatedPrefs.Complete(Flag, false); return; }
                NeonPhase5AIsolatedPrefs.End(Flag);
            }
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            { Debug.LogError("PEDESTRIAN TEST NOT STARTED: isolation lost"); NeonPhase5AIsolatedPrefs.Complete(Flag, false); return; }
            new GameObject("TEMP villa pedestrian validation").AddComponent<NeonVillaPedestrianValidationRunner>();
        }
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { Time.timeScale = 1f; NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

public sealed class NeonVillaPedestrianValidationRunner : MonoBehaviour
{
    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    private IEnumerator Start()
    {
        var routines = new Stack<IEnumerator>();
        routines.Push(Test());
        while (routines.Count != 0)
        {
            bool next = false; Exception error = null; IEnumerator routine = routines.Peek();
            try { next = routine.MoveNext(); } catch (Exception ex) { error = ex; }
            if (error != null) { Debug.LogError("VILLA PEDESTRIAN FAIL: " + error); NeonVillaPedestrianValidation.Finish(false); yield break; }
            if (!next) { routines.Pop(); continue; }
            if (routine.Current is IEnumerator child) { routines.Push(child); continue; }
            yield return routine.Current;
        }
    }
    private IEnumerator Test()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var access = FindFirstObjectByType<NeonVillaPedestrianAccess>();
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        Check(car != null && transition != null && walker != null && access != null && selection != null && body != null,
            "missing player, vehicle, selection or transition");
        Check(transition.EnterVilla() && walker.IsOnFoot, "could not initialize standard villa session");
        yield return null;
        var character = walker.PlayerTransform.GetComponent<CharacterController>();
        Check(character != null, "character controller missing");
        var vehiclePosition = body.position; var vehicleRotation = body.rotation; var vehicleId = selection.ActiveVehicleId;
        // The actual CharacterController walks from the existing house spawn to the inside front door.
        yield return Walk(character, new Vector2(-10.4f, 18.8f));
        Check(access.PlayerInVilla && access.TryToggleDoor(), "inside front door cannot open");
        // Freeze portal logic, not physics, to inspect the real closed leaf and
        // to prevent an automatic teleport from masking a blocked passage.
        access.enabled = false;
        Physics.SyncTransforms();
        Check(Physics.Raycast(new Vector3(-10.4f, VillaInteriorEnvironment.Level + 1.2f, 18.8f), Vector3.left,
            out RaycastHit closedHit, 2.1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
            closedHit.collider.name == "Villa front interior door", "closed inside door does not physically block doorway");
        character.Move(Vector3.left * 2.1f);
        Check(character.transform.position.x > -11.7f, "character passed through closed inside door");
        character.Move(new Vector3(-10.4f - character.transform.position.x, 0f, 0f));
        access.enabled = true;
        float limit = Time.realtimeSinceStartup + 15f;
        while (!access.DoorFullyOpen && Time.realtimeSinceStartup < limit) yield return null;
        Check(access.DoorFullyOpen, "front door did not complete opening");
        // Supply a temporary safe floor beyond the opening; otherwise the
        // physically separate interior ends above the world at y=1000.
        var catchFloor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        catchFloor.name = "TEMP pedestrian opening catch floor";
        catchFloor.transform.position = new Vector3(-12.6f, VillaInteriorEnvironment.Level - .04f, 18.8f);
        catchFloor.transform.localScale = new Vector3(3f, .16f, 3f);
        Physics.SyncTransforms();
        access.enabled = false;
        character.Move(Vector3.left * 2.1f);
        Check(character.transform.position.x < -12.35f, "open inside door or wall blocks character passage: " + character.transform.position);
        character.Move(new Vector3(-10.4f - character.transform.position.x, 0f, 0f));
        access.enabled = true;
        Destroy(catchFloor); yield return null; Physics.SyncTransforms();
        yield return TestDoorReversal(access, new Vector3(-13.01f, 1.4f, 10.45f), "outside leaf");
        yield return TestDoorReversal(access, new Vector3(-11.82f, VillaInteriorEnvironment.Level + 1.4f, 18.8f), "inside leaf");
        yield return Walk(character, new Vector2(-11.35f, 18.8f));
        yield return WaitForCrossing(access, false);
        Check(!access.PlayerInVilla && transition.InVilla, "pedestrian did not leave while car stayed in garage");
        Check(Vector3.Distance(body.position, vehiclePosition) < .01f && Quaternion.Angle(body.rotation, vehicleRotation) < .1f &&
              selection.ActiveVehicleId == vehicleId, "parked vehicle changed during foot exit");
        Check(!selection.enabled, "garage selection not guarded while person is outside");
        yield return new WaitForSeconds(1.7f);
        // Block the indoor destination and physically approach the external threshold.
        var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.name = "TEMP pedestrian blocked destination";
        obstacle.transform.position = new Vector3(-10.4f, VillaInteriorEnvironment.Level + .9f, 18.8f);
        obstacle.transform.localScale = new Vector3(1f, 1.8f, 1f);
        Physics.SyncTransforms();
        yield return Walk(character, new Vector2(-12.85f, 10.45f));
        yield return null;
        Check(!access.PlayerInVilla && !access.TryCrossDoor(), "blocked destination accepted player");
        Check(Vector3.Distance(body.position, vehiclePosition) < .01f && selection.ActiveVehicleId == vehicleId,
            "blocked transfer moved or replaced vehicle");
        // Disable while removing the blocker to prevent automatic triggering
        // before the explicit interruption and pause cases are prepared.
        access.enabled = false;
        Destroy(obstacle); yield return null; Physics.SyncTransforms();
        access.enabled = true;
        Vector3 beforeFade = character.transform.position;
        Check(access.TryCrossDoor() && access.IsCrossing, "clear door did not start fade");
        access.enabled = false;
        Check(!access.IsCrossing && Vector3.Distance(character.transform.position, beforeFade) < .01f,
              "disabling the portal left fade active or moved the player");
        access.enabled = true;
        Check(access.TryCrossDoor() && access.IsCrossing, "fade did not restart after interruption");
        Time.timeScale = 0f;
        float pausedOpacity = access.CrossingOpacity;
        yield return new WaitForSecondsRealtime(.3f);
        Check(access.IsCrossing && Mathf.Abs(access.CrossingOpacity - pausedOpacity) < .001f &&
              Vector3.Distance(character.transform.position, beforeFade) < .01f,
              "paused fade advanced or moved the player");
        // A new obstacle appearing while paused must be caught at transfer,
        // not just by the initial preflight check.
        var lateObstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        lateObstacle.name = "TEMP late pedestrian obstruction";
        lateObstacle.transform.position = new Vector3(-10.4f, VillaInteriorEnvironment.Level + .9f, 18.8f);
        lateObstacle.transform.localScale = new Vector3(1f, 1.8f, 1f);
        Physics.SyncTransforms();
        Time.timeScale = 1f;
        limit = Time.realtimeSinceStartup + 5f;
        while (access.IsCrossing && Time.realtimeSinceStartup < limit) yield return null;
        Check(!access.IsCrossing && !access.PlayerInVilla && Vector3.Distance(character.transform.position, beforeFade) < .05f,
              "late obstruction failed to cancel the transfer");
        Check(Vector3.Distance(body.position, vehiclePosition) < .01f && selection.ActiveVehicleId == vehicleId,
              "interrupted transfer changed vehicle position or identity");
        Destroy(lateObstacle); yield return null; Physics.SyncTransforms();
        yield return WaitForCrossing(access, true);
        Check(access.PlayerInVilla && transition.InVilla && selection.enabled, "pedestrian did not return or selection stayed disabled");
        Check(Vector3.Distance(body.position, vehiclePosition) < .01f && Quaternion.Angle(body.rotation, vehicleRotation) < .1f &&
              selection.ActiveVehicleId == vehicleId, "vehicle changed during foot return");
        // Return to the car, take it outside using the existing vehicle path,
        // then repeat the pedestrian round trip with the active car outdoors.
        yield return new WaitForSeconds(1.6f);
        Vector3 nearCar = body.position + new Vector3(0f, -.70f, 3f);
        Check(walker.TryTransferFoot(nearCar, Quaternion.identity), "could not position walker near parked car for setup");
        Check(walker.TryEnterNearbyVehicle() && !walker.IsOnFoot, "could not enter existing parked car");
        Check(transition.LeaveVilla(), "existing gate-free drive-out setup failed");
        yield return new WaitForFixedUpdate();
        var exitMethod = typeof(GarageFirstPerson).GetMethod("ExitCar", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        Check(exitMethod != null, "vehicle exit method missing");
        exitMethod.Invoke(walker, null);
        Check(walker.IsOnFoot && walker.PlayerTransform != null, "could not exit car outside villa");
        character = walker.PlayerTransform.GetComponent<CharacterController>();
        yield return Walk(character, new Vector2(-11.4f, 10.45f));
        vehiclePosition = body.position; vehicleRotation = body.rotation; vehicleId = selection.ActiveVehicleId;
        yield return Walk(character, new Vector2(-12.85f, 10.45f));
        yield return WaitForCrossing(access, true);
        Check(access.PlayerInVilla && !transition.InVilla, "pedestrian did not enter while vehicle remained outside; position=" + character.transform.position + ", doorOpen=" + access.DoorFullyOpen + ", carInside=" + transition.InVilla);
        Check(Vector3.Distance(body.position, vehiclePosition) < .02f && Quaternion.Angle(body.rotation, vehicleRotation) < .2f &&
              selection.ActiveVehicleId == vehicleId, "outside vehicle changed during pedestrian entrance");
        Check(!selection.enabled, "vehicle selection not guarded with car outside");
        yield return new WaitForSeconds(1.7f);
        yield return Walk(character, new Vector2(-11.35f, 18.8f));
        yield return WaitForCrossing(access, false);
        Check(!access.PlayerInVilla && !transition.InVilla, "pedestrian did not return to outside car");
        Check(Vector3.Distance(body.position, vehiclePosition) < .02f && Quaternion.Angle(body.rotation, vehicleRotation) < .2f &&
              selection.ActiveVehicleId == vehicleId && selection.enabled, "outside vehicle or selection not preserved after return");
        Debug.Log("VILLA PEDESTRIAN PASS: closed/open inside door collision, safe reopening, timed foot crossings, pause and disable cancellation, blocked and late-blocked destination, vehicle identity/position and selection guard. Door toggled by API; no keyboard, save or visual test.");
        NeonVillaPedestrianValidation.Finish(true);
    }
    private static IEnumerator WaitForCrossing(NeonVillaPedestrianAccess access, bool expectedInside)
    {
        float deadline = Time.realtimeSinceStartup + 8f;
        while ((access.PlayerInVilla != expectedInside || access.IsCrossing) && Time.realtimeSinceStartup < deadline)
            yield return null;
        Check(access.PlayerInVilla == expectedInside && !access.IsCrossing, "pedestrian fade timed out");
    }
    private static IEnumerator TestDoorReversal(NeonVillaPedestrianAccess access, Vector3 obstaclePosition, string label)
    {
        Check(access.TryToggleDoor(), label + ": failed to request closing");
        yield return new WaitForSeconds(.2f);
        Check(!access.DoorFullyOpen, label + ": did not start closing");
        var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.name = "TEMP " + label + " closing obstruction";
        obstacle.transform.position = obstaclePosition;
        obstacle.transform.localScale = new Vector3(.3f, 1.5f, .3f);
        var body = obstacle.AddComponent<Rigidbody>();
        body.isKinematic = true;
        Physics.SyncTransforms();
        float limit = Time.realtimeSinceStartup + 5f;
        while (!access.DoorFullyOpen && Time.realtimeSinceStartup < limit) yield return null;
        Check(access.DoorFullyOpen, label + ": door failed to reverse after new obstruction");
        Check(!access.TryToggleDoor(), label + ": door allowed closing while obstructed");
        Destroy(obstacle); yield return null; Physics.SyncTransforms();
    }
    private static IEnumerator Walk(CharacterController character, Vector2 target)
    {
        float initialY = character.transform.position.y;
        for (int step = 0; step < 500; step++)
        {
            Vector3 before = character.transform.position;
            if (Mathf.Abs(before.y - initialY) > 50f) yield break;
            var delta = target - new Vector2(before.x, before.z);
            if (delta.magnitude < .12f) yield break;
            Vector2 move = Vector2.ClampMagnitude(delta, .09f);
            character.Move(new Vector3(move.x, -.025f, move.y));
            if (Vector3.Distance(new Vector3(before.x,0,before.z),
                new Vector3(character.transform.position.x,0,character.transform.position.z)) < .003f)
                throw new InvalidOperationException("walking blocked at " + character.transform.position + " towards " + target);
            // A threshold transfer changes height; finish this route immediately.
            if (Mathf.Abs(character.transform.position.y - before.y) > 50f) yield break;
            yield return null;
        }
        throw new InvalidOperationException("walking timeout towards " + target);
    }
}
#endif
