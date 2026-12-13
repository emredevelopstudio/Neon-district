#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonVillaEntryInterruptionValidation.Run (without -quit).
[InitializeOnLoad]
public static class NeonVillaEntryInterruptionValidation
{
    private const string Flag = "NeonVillaEntryInterruptionValidation.Running";
    static NeonVillaEntryInterruptionValidation() { EditorApplication.playModeStateChanged += Changed; }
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
            Debug.LogError("ENTRY INTERRUPTION TEST NOT STARTED: " + ex);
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
            { Debug.LogError("ENTRY INTERRUPTION TEST NOT STARTED: preferences not isolated"); Finish(false); return; }
            new GameObject("TEMP entrance interruption validation").AddComponent<NeonVillaEntryInterruptionValidationRunner>();
        }
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool passed) { Time.timeScale = 1f; NeonPhase5AIsolatedPrefs.Complete(Flag, passed); }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonVillaEntryInterruptionValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        IEnumerator test = RunTest();
        while (true)
        {
            bool more = false; Exception failure = null;
            try { more = test.MoveNext(); } catch (Exception ex) { failure = ex; }
            if (failure != null) { Debug.LogError("ENTRY INTERRUPTION FAIL: " + failure); NeonVillaEntryInterruptionValidation.Finish(false); yield break; }
            if (!more) yield break;
            yield return test.Current;
        }
    }
    private IEnumerator RunTest()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preferences not isolated");
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var view = follow != null ? follow.GetComponent<Camera>() : null;
        Check(transition != null && car != null && walker != null && follow != null && body != null && selection != null && view != null,
            "missing scene components");
        bool originalCarEnabled = car.enabled, originalWalkerEnabled = walker.enabled, originalFollowEnabled = follow.enabled;
        bool originalKinematic;
        RigidbodyConstraints originalConstraints;
        Transform originalCameraParent = view.transform.parent;
        float originalFieldOfView = view.fieldOfView, originalNearClip = view.nearClipPlane;
        string originalVehicle = selection.ActiveVehicleId;

        Position(body);
        originalKinematic = body.isKinematic; originalConstraints = body.constraints;
        Check(transition.TryStartEntrySequence() && transition.IsEntrySequencePlaying,
            "clear approach did not start entry sequence");
        yield return new WaitForFixedUpdate();
        Check(transition.IsEntrySequencePlaying && !transition.InVilla, "sequence did not remain active");
        var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.name = "TEMP interruption obstacle";
        obstacle.transform.position = new Vector3(-14.5f, 1.1f, 2f);
        obstacle.transform.localScale = new Vector3(.8f, 1.4f, 1.2f);
        Physics.SyncTransforms();
        float deadline = Time.realtimeSinceStartup + 5f;
        while (transition.IsEntrySequencePlaying && Time.realtimeSinceStartup < deadline) yield return null;
        Check(!transition.IsEntrySequencePlaying && !transition.InVilla, "new obstacle did not interrupt sequence");
        Check(body.position.x > -14.5f && body.position.y < 5f, "vehicle crossed the obstacle or moved inside");
        AssertRestored(car, walker, follow, body, view, selection, originalCarEnabled, originalWalkerEnabled,
            originalFollowEnabled, originalKinematic, originalConstraints, originalCameraParent, originalFieldOfView,
            originalNearClip, originalVehicle);

        // Prevent a fresh automatic start while the cooldown expires.
        body.linearVelocity = Vector3.zero;
        body.position = new Vector3(-4f, .8f, 2f);
        body.transform.position = body.position;
        Destroy(obstacle); yield return null; Physics.SyncTransforms();
        yield return new WaitForSeconds(3.3f);
        Position(body);
        originalCarEnabled = car.enabled; originalWalkerEnabled = walker.enabled; originalFollowEnabled = follow.enabled;
        originalKinematic = body.isKinematic; originalConstraints = body.constraints;
        originalCameraParent = view.transform.parent; originalFieldOfView = view.fieldOfView; originalNearClip = view.nearClipPlane;
        Vector3 startingPosition = body.position;
        Check(transition.TryStartEntrySequence() && transition.IsEntrySequencePlaying,
            "clear approach did not restart after cooldown");
        var sequence = car.GetComponent<NeonVillaGarageEntrySequence>();
        Check(sequence != null && sequence.enabled, "sequence component missing");
        yield return new WaitForFixedUpdate();
        Check(transition.IsEntrySequencePlaying, "second sequence ended before cancellation");
        sequence.enabled = false; // OnDisable must restore the prior states.
        Check(!transition.IsEntrySequencePlaying && !transition.InVilla, "component cancellation did not stop sequence");
        Check(Vector3.Distance(body.position, startingPosition) < .05f, "clear cancellation did not restore initial position");
        AssertRestored(car, walker, follow, body, view, selection, originalCarEnabled, originalWalkerEnabled,
            originalFollowEnabled, originalKinematic, originalConstraints, originalCameraParent, originalFieldOfView,
            originalNearClip, originalVehicle);
        Debug.Log("ENTRY INTERRUPTION PASS: newly arrived static obstacle stops motion; explicit component interruption restores camera, controller, walker, rigidbody and identity. Simulated setup/API; no keyboard, manual driving or visual test.");
        NeonVillaEntryInterruptionValidation.Finish(true);
    }
    private static void Position(Rigidbody body)
    {
        body.isKinematic = false;
        body.position = new Vector3(-9.5f, .8f, 2f);
        body.rotation = Quaternion.Euler(0f, -90f, 0f);
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        body.linearVelocity = Vector3.left * 2f;
        body.angularVelocity = Vector3.zero;
        Physics.SyncTransforms();
        body.WakeUp();
    }
    private static void AssertRestored(PrototypeCarController car, GarageFirstPerson walker, PrototypeFollowCamera follow,
        Rigidbody body, Camera view, VillaVehicleSelection selection, bool carEnabled, bool walkerEnabled, bool followEnabled,
        bool kinematic, RigidbodyConstraints constraints, Transform parent, float fov, float nearClip, string vehicle)
    {
        Check(car.enabled == carEnabled && walker.enabled == walkerEnabled && follow.enabled == followEnabled,
            "car, walker or follow component state was not restored");
        Check(body.isKinematic == kinematic && body.constraints == constraints, "rigidbody state was not restored");
        Check(view.transform.parent == parent && Mathf.Abs(view.fieldOfView - fov) < 2f &&
            Mathf.Abs(view.nearClipPlane - nearClip) < .001f, "camera state was not restored");
        Check(!walker.IsOnFoot && selection.ActiveVehicleId == vehicle, "player or active vehicle identity changed");
    }
    private static void Check(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
#endif