#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonVillaEntrySequenceValidation.Run (without -quit).
// In-memory Editor PlayerPrefs; the test never saves a real game.
[InitializeOnLoad]
public static class NeonVillaEntrySequenceValidation
{
    private const string Flag = "NeonVillaEntrySequenceValidation.Running";
    static NeonVillaEntrySequenceValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception ex)
        {
            Debug.LogError("ENTRY SEQUENCE TEST NOT STARTED: " + ex);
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
            { Debug.LogError("ENTRY SEQUENCE TEST NOT STARTED: preferences not isolated"); Finish(false); return; }
            new GameObject("TEMP entrance sequence validation").AddComponent<NeonVillaEntrySequenceValidationRunner>();
        }
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass)
    {
        Time.timeScale = 1f;
        NeonPhase5AIsolatedPrefs.Complete(Flag, pass);
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonVillaEntrySequenceValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        IEnumerator test = RunTest();
        while (true)
        {
            bool more = false; Exception failure = null;
            try { more = test.MoveNext(); } catch (Exception ex) { failure = ex; }
            if (failure != null) { Debug.LogError("ENTRY SEQUENCE FAIL: " + failure); NeonVillaEntrySequenceValidation.Finish(false); yield break; }
            if (!more) yield break;
            yield return test.Current;
        }
    }

    private IEnumerator RunTest()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preferences not isolated");
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        var view = follow != null ? follow.GetComponent<Camera>() : null;
        Check(transition != null && walker != null && car != null && body != null && view != null,
            "missing transition, player, vehicle or driving camera");
        Check(GameObject.Find("Villa garage door closed barrier") == null && GameObject.Find("Villa exterior overhead shutter") == null,
            "an exterior garage gate or collision barrier was created");
        Check(!transition.InVilla && !transition.IsEntrySequencePlaying, "unexpected initial sequence state");
        body.isKinematic = false;
        PositionForApproach(body, Quaternion.Euler(0f, 90f, 0f));
        yield return null;
        Check(!transition.IsEntrySequencePlaying && !transition.InVilla, "entry triggered while car faced away");

        // A parked obstacle in the intended route must prevent automatic takeover.
        var obstruction = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstruction.name = "TEMP entrance obstruction";
        obstruction.transform.position = new Vector3(-14.5f, 1.1f, 2f);
        obstruction.transform.localScale = new Vector3(.8f, 1.4f, 1.2f);
        Physics.SyncTransforms();
        PositionForApproach(body, Quaternion.Euler(0f, -90f, 0f));
        yield return null;
        Check(!transition.IsEntrySequencePlaying && !transition.InVilla, "obstructed entrance started sequence");
        // Move out of the trigger before yielding after destruction: otherwise
        // the free-path frame would legitimately start the sequence before pause.
        body.linearVelocity = Vector3.zero;
        body.position = new Vector3(-4f, .8f, 2f);
        body.transform.position = body.position;
        Destroy(obstruction); yield return null; Physics.SyncTransforms();

        // Pause before moving into the entry region, so Update cannot run an
        // unpaused frame with a valid approach between the two conditions.
        Time.timeScale = 0f;
        PositionForApproach(body, Quaternion.Euler(0f, -90f, 0f));
        yield return new WaitForSecondsRealtime(.25f);
        Check(!transition.IsEntrySequencePlaying && !transition.InVilla, "entry started while paused");
        Time.timeScale = 1f;
        PositionForApproach(body, Quaternion.Euler(0f, -90f, 0f));
        float deadline = Time.realtimeSinceStartup + 5f;
        while (!transition.IsEntrySequencePlaying && Time.realtimeSinceStartup < deadline) yield return null;
        Check(transition.IsEntrySequencePlaying && !transition.InVilla, "automatic approach did not start sequence");

        Vector3 pausedPosition = body.position;
        Time.timeScale = 0f;
        yield return new WaitForSecondsRealtime(.3f);
        Check(transition.IsEntrySequencePlaying && !transition.InVilla && Vector3.Distance(body.position, pausedPosition) < .02f,
            "paused sequence advanced or moved vehicle");
        Time.timeScale = 1f;
        Vector3 startCar = body.position, startCamera = view.transform.position;
        bool carMoved = false, cameraMoved = false;
        deadline = Time.realtimeSinceStartup + 20f;
        while (transition.IsEntrySequencePlaying && !transition.InVilla && Time.realtimeSinceStartup < deadline)
        {
            carMoved |= Vector3.Distance(body.position, startCar) > .2f;
            cameraMoved |= Vector3.Distance(view.transform.position, startCamera) > .1f;
            yield return null;
        }
        Check(transition.InVilla && walker.IsOnFoot && walker.PlayerTransform != null,
            "sequence failed to enter villa and restore on-foot gameplay");
        Check(carMoved && cameraMoved, "vehicle or camera did not visibly move during sequence");
        Check(body.constraints == RigidbodyConstraints.FreezeAll, "active vehicle not locked at garage bay");
        // EnterVilla occurs under black; the presentation remains active while
        // the view fades back in. Do not equate one frame with sequence end.
        deadline = Time.realtimeSinceStartup + 5f;
        while (transition.IsEntrySequencePlaying && Time.realtimeSinceStartup < deadline) yield return null;
        Check(!transition.IsEntrySequencePlaying && transition.InVilla, "sequence did not finish its fade after entry");
        Check(view.transform.parent == walker.PlayerTransform, "walking camera was not restored after sequence");

        // Simulate getting in by the regular proximity API, then check the
        // collision-safe exit without any gate operation.
        Vector3 nearCar = body.position + new Vector3(0f, -.7f, 2.7f);
        Check(walker.TryTransferFoot(nearCar, Quaternion.identity), "cannot reach parked car for exit setup");
        Check(walker.TryEnterNearbyVehicle() && !walker.IsOnFoot, "could not enter parked car");
        var exitBlock = GameObject.CreatePrimitive(PrimitiveType.Cube);
        exitBlock.name = "TEMP exit obstruction";
        exitBlock.transform.position = new Vector3(-8.3f, 1f, 2f);
        exitBlock.transform.localScale = new Vector3(.8f, 1f, .8f);
        Physics.SyncTransforms();
        Check(!transition.LeaveVilla() && transition.InVilla, "occupied exterior exit allowed departure");
        Destroy(exitBlock); yield return null; Physics.SyncTransforms();
        Check(transition.LeaveVilla() && !transition.InVilla && body.position.y < 5f,
            "safe exterior exit failed without gate operation");
        yield return null;
        Check(!transition.IsEntrySequencePlaying, "entry restarted immediately on exit");
        Debug.Log("ENTRY SEQUENCE PASS: no gate, wrong-direction/obstacle/pause guards, automatic approach, camera and vehicle movement, on-foot camera, occupied and clear exterior exit. Test setup places the car and uses simulated velocity/API; no keyboard, manual driving, audiovisual or player build test.");
        NeonVillaEntrySequenceValidation.Finish(true);
    }
    private static void PositionForApproach(Rigidbody body, Quaternion facing)
    {
        body.position = new Vector3(-9.5f, .8f, 2f);
        body.rotation = facing;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        body.linearVelocity = Vector3.left * 2f;
        body.angularVelocity = Vector3.zero;
        Physics.SyncTransforms();
        body.WakeUp();
    }
    private static void Check(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
#endif