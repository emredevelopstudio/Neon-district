#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated production-scene exercise; no player save or keyboard input.
[InitializeOnLoad]
public static class NeonVillaEntrySpeedValidation
{
    private const string Flag = "NeonVillaEntrySpeedValidation.Running";
    static NeonVillaEntrySpeedValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try { NeonPhase5AIsolatedPrefs.Begin(Flag); EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); EditorApplication.isPlaying = true; }
        catch (Exception e) { Debug.LogError("ENTRY SPEED TEST NOT STARTED: " + e); if (SessionState.GetBool(Flag, false)) NeonPhase5AIsolatedPrefs.End(Flag); if (Application.isBatchMode) EditorApplication.Exit(1); }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("TEMP entry speed validation").AddComponent<NeonVillaEntrySpeedValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool success) { Time.timeScale = 1f; NeonPhase5AIsolatedPrefs.Complete(Flag, success); }
}

public sealed class NeonVillaEntrySpeedValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        var test = RunTest();
        while (true)
        {
            bool next = false; Exception error = null;
            try { next = test.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null) { Debug.LogError("ENTRY SPEED FAIL: " + error); NeonVillaEntrySpeedValidation.Finish(false); yield break; }
            if (!next) yield break;
            yield return test.Current;
        }
    }
    private static void Place(Rigidbody body, float x, float speed, float yaw = -90f, float z = 2f)
    {
        body.isKinematic = false;
        body.position = new Vector3(x, .8f, z); body.rotation = Quaternion.Euler(0, yaw, 0);
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        body.linearVelocity = Vector3.left * speed; body.angularVelocity = Vector3.zero;
        Physics.SyncTransforms(); body.WakeUp();
    }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private IEnumerator RunTest()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "test preferences not isolated");
        var car = FindFirstObjectByType<PrototypeCarController>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        Check(car != null && body != null && transition != null && walker != null, "missing player components");
        Place(body, -6.5f, 0f, 90f);
        Check(!transition.TryStartEntrySequence(), "wrong direction triggered entry");
        Place(body, -6.5f, 0f, -90f, 8f);
        Check(!transition.TryStartEntrySequence(), "outside the entrance width triggered entry");
        Place(body, -6.5f, .01f);
        Check(transition.TryStartEntrySequence() && transition.IsEntrySequencePlaying, "very slow approach did not start");
        car.GetComponent<NeonVillaGarageEntrySequence>().Cancel();
        Place(body, 2f, 0f, 90f);
        yield return new WaitForSeconds(3.2f);
        Place(body, -4.5f, 400f); // Crosses the entire trigger in one physics step.
        yield return new WaitForFixedUpdate();
        Check(transition.IsEntrySequencePlaying, "fast swept approach did not start automatically");
        car.GetComponent<NeonVillaGarageEntrySequence>().Cancel();
        Place(body, 2f, 0f, 90f);
        yield return new WaitForSeconds(3.2f);
        var door = NeonExteriorGarageDoor.EnsureCreated();
        Check(door != null && !door.IsFullyOpen, "closed-door fixture unavailable");
        Place(body, -6.5f, .01f);
        Check(transition.TryStartEntrySequence() && transition.IsEntrySequencePlaying, "closed door did not start automatic entry");
        Check(body.isKinematic && !transition.InVilla, "car was not safely held while door opens");
        float limit = Time.realtimeSinceStartup + 20f;
        while (!transition.InVilla && Time.realtimeSinceStartup < limit) yield return null;
        Check(door.IsFullyOpen && transition.InVilla && walker.IsOnFoot, "door did not open and complete entry");
        Debug.Log("ENTRY SPEED PASS: wrong direction and outside width refused; slow and swept high-speed approaches start; closed gate opens while the vehicle is held, then entry completes. Isolated API/physics setup; no manual driving or audiovisual check.");
        NeonVillaEntrySpeedValidation.Finish(true);
    }
}
#endif
