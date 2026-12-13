#if UNITY_EDITOR && NEON_LEGACY_GARAGE_DOOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonExteriorGarageDoorValidation.Run, without -quit.
[InitializeOnLoad]
public static class NeonExteriorGarageDoorValidation
{
    private const string Flag = "NeonExteriorGarageDoorValidation.Running";
    static NeonExteriorGarageDoorValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception e)
        {
            Debug.LogError("GARAGE DOOR TEST NOT STARTED: " + e);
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
            {
                Debug.LogError("GARAGE DOOR TEST NOT STARTED: preference isolation lost.");
                NeonPhase5AIsolatedPrefs.Complete(Flag, false);
                return;
            }
            new GameObject("TEMP Garage door validation").AddComponent<NeonExteriorGarageDoorValidationRunner>();
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonExteriorGarageDoorValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        IEnumerator test = RunTest();
        while (true)
        {
            bool more = false; Exception failure = null;
            try { more = test.MoveNext(); } catch (Exception e) { failure = e; }
            if (failure != null)
            {
                Debug.LogError("GARAGE DOOR FAIL: " + failure);
                NeonExteriorGarageDoorValidation.Finish(false);
                yield break;
            }
            if (!more) yield break;
            yield return test.Current;
        }
    }
    private IEnumerator RunTest()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preference isolation lost");
        var door = FindFirstObjectByType<NeonExteriorGarageDoor>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        var barrierObject = GameObject.Find("Villa garage door closed barrier");
        var barrier = barrierObject != null ? barrierObject.GetComponent<BoxCollider>() : null;
        var panel = GameObject.Find("Villa exterior overhead shutter");
        Check(door != null && transition != null && body != null && barrier != null && panel != null,
            "missing door, barrier, panel, car or transition");
        bool hasCarCollider = false;
        foreach (Collider c in car.GetComponentsInChildren<Collider>())
            if (c != null && c.enabled && !c.isTrigger && c.attachedRigidbody == body) hasCarCollider = true;
        Check(hasCarCollider, "vehicle has no enabled rigidbody collider for safety test");
        car.enabled = false; body.isKinematic = true;
        Place(body, new Vector3(-4f, .8f, 2f));
        Check(!door.IsFullyOpen && barrier.enabled, "initial door must be closed and collidable");
        Check(barrier.Raycast(new Ray(new Vector3(-10f, 1.4f, 2f), Vector3.left), out _, 4f),
            "closed barrier does not block doorway ray");
        Place(body, new Vector3(-13f, .8f, 2f));
        yield return null;
        Check(!transition.InVilla, "closed door permitted transition");
        Place(body, new Vector3(-4f, .8f, 2f));
        float closedHeight = panel.transform.position.y;
        door.Toggle();
        yield return null;
        Check(!door.IsFullyOpen && barrier.enabled, "partially open door did not keep barrier");
        float deadline = Time.realtimeSinceStartup + 15f;
        while (!door.IsFullyOpen && Time.realtimeSinceStartup < deadline) yield return null;
        Check(door.IsFullyOpen && !barrier.enabled && panel.transform.position.y > closedHeight + 3f,
            "door failed to open fully or free barrier");
        // A fixed obstacle (no Rigidbody) in the actual opening must also
        // prevent closing; fixed floor and doorway piers must not count.
        var staticObstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        staticObstacle.name = "TEMP static door obstruction";
        staticObstacle.transform.position = new Vector3(-12f, 1.2f, 2f);
        staticObstacle.transform.localScale = new Vector3(.6f, 1f, .6f);
        Physics.SyncTransforms();
        door.Toggle();
        yield return null;
        Check(door.IsFullyOpen && !barrier.enabled, "static obstacle did not prevent closing");
        Destroy(staticObstacle);
        yield return null;
        Physics.SyncTransforms();
        Place(body, new Vector3(-10.4f, .8f, 2f));
        door.Toggle();
        yield return null;
        Check(door.IsFullyOpen && !barrier.enabled, "vehicle in safety zone did not prevent closing");
        Place(body, new Vector3(-4f, .8f, 2f));
        door.Toggle();
        yield return null;
        Check(!door.IsFullyOpen, "door failed to start closing");
        Place(body, new Vector3(-10.4f, .8f, 2f));
        yield return null;
        Check(!barrier.enabled, "door failed to release barrier when obstructed while closing");
        deadline = Time.realtimeSinceStartup + 15f;
        while (!door.IsFullyOpen && Time.realtimeSinceStartup < deadline) yield return null;
        Check(door.IsFullyOpen && !barrier.enabled, "door failed to reopen after obstruction");
        Place(body, new Vector3(-4f, .8f, 2f));
        door.Toggle();
        deadline = Time.realtimeSinceStartup + 15f;
        while (panel.transform.position.y > closedHeight + .001f && Time.realtimeSinceStartup < deadline) yield return null;
        Check(!door.IsFullyOpen && barrier.enabled && panel.transform.position.y <= closedHeight + .001f,
            "door failed to close");
        door.Toggle();
        Place(body, new Vector3(-13f, .8f, 2f));
        yield return null;
        Check(!door.IsFullyOpen && !transition.InVilla, "partially open door permitted transition");
        deadline = Time.realtimeSinceStartup + 15f;
        while (!transition.InVilla && Time.realtimeSinceStartup < deadline) yield return null;
        Check(door.IsFullyOpen && transition.InVilla, "fully open door did not permit transition");
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        Check(walker != null && walker.IsOnFoot && walker.PlayerTransform != null, "walker unavailable inside villa");
        var character = walker.PlayerTransform.GetComponent<CharacterController>();
        Check(character != null, "walking controller missing");
        character.enabled = false;
        walker.PlayerTransform.position = body.position + new Vector3(0f, -.7f, 2.7f);
        character.enabled = true;
        Physics.SyncTransforms();
        Check(walker.TryEnterNearbyVehicle(), "could not enter vehicle for exit test");
        door.Toggle();
        deadline = Time.realtimeSinceStartup + 15f;
        while (panel.transform.position.y > closedHeight + .001f && Time.realtimeSinceStartup < deadline) yield return null;
        Check(!door.IsFullyOpen && !transition.LeaveVilla() && transition.InVilla,
            "public exit permitted leaving through a closed door");
        door.RequestOpen();
        deadline = Time.realtimeSinceStartup + 15f;
        while (!door.IsFullyOpen && Time.realtimeSinceStartup < deadline) yield return null;
        Check(door.IsFullyOpen, "exit door did not open");
        var exitObstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        exitObstacle.name = "TEMP static exit obstruction";
        exitObstacle.transform.position = new Vector3(-8.3f, 1f, 2f);
        exitObstacle.transform.localScale = new Vector3(.6f, 1f, .6f);
        Physics.SyncTransforms();
        Check(!transition.LeaveVilla() && transition.InVilla, "occupied exterior exit was not blocked");
        Destroy(exitObstacle);
        yield return null;
        Physics.SyncTransforms();
        Check(transition.LeaveVilla() && !transition.InVilla && body.position.y < 5f,
            "clear exterior exit failed after door opened");
        Debug.Log("GARAGE DOOR PASS: open/close, static and vehicle obstruction, safety reversal, closed/partial/full entry gate, public exit guard and occupied exit. API actions and kinematic setup teleports; no keyboard, physical driving, visual or audio test.");
        NeonExteriorGarageDoorValidation.Finish(true);
    }
    private static void Place(Rigidbody body, Vector3 position)
    {
        body.position = position;
        body.rotation = Quaternion.Euler(0f, 90f, 0f);
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
    }
    private static void Check(bool ok, string message)
    { if (!ok) throw new InvalidOperationException(message); }
}
#endif
#if UNITY_EDITOR && !NEON_LEGACY_GARAGE_DOOR
// Compatibility entry point: the former gate test is archived behind the
// NEON_LEGACY_GARAGE_DOOR symbol. The supported scenario has no garage gate.
public static class NeonExteriorGarageDoorValidation
{
    public static void Run()
    {
        UnityEngine.Debug.Log("Legacy garage-gate test replaced by the automatic entrance sequence test.");
        NeonVillaEntrySequenceValidation.Run();
    }
}
#endif