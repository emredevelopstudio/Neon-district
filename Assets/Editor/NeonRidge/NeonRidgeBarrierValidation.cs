#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonRidgeBarrierValidation
{
    private const string Flag = "NeonRidgeBarrierValidation.Active";
    static NeonRidgeBarrierValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true); SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Ridge barrier validation").AddComponent<NeonRidgeBarrierValidationRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        Time.timeScale = 1; SessionState.SetBool(Flag, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory();
    }
}
public sealed class NeonRidgeBarrierValidationRunner : MonoBehaviour
{
    private NeonRidgeSession session;
    private NeonRidgeEntrance gate;
    private Rigidbody body;
    private Vector3 returnPosition;
    private bool done;

    private IEnumerator Start()
    {
        yield return null;
        if (!Prepare()) yield break;
        float deadline = Time.realtimeSinceStartup + 5f;
        while (!gate.BarrierFullyOpen && Time.realtimeSinceStartup < deadline) yield return null;
        if (!Check(gate.BarrierFullyOpen && !gate.BarrierClosed, "session did not raise both arms")) yield break;
        if (!Check(session.StartRace(), "start failed")) yield break;
        yield return null;
        if (!Check(session.Leave(), "return failed")) yield break;
        if (!Check(Vector3.Distance(body.position, returnPosition) < .05f, "return position changed")) yield break;
        yield return new WaitForSecondsRealtime(1.3f);
        if (!Check(gate.BarrierFullyOpen && !gate.BarrierClosed, "barrier closed on returned vehicle")) yield break;

        // Let the arms start lowering, then occupy the sweep again. They must
        // abort closing and return to the raised, non-colliding position.
        MoveForSetup(new Vector3(2008f,.8f,650f));
        yield return new WaitForSecondsRealtime(.25f);
        MoveForSetup(returnPosition);
        yield return new WaitForSecondsRealtime(1.3f);
        if (!Check(gate.BarrierFullyOpen && !gate.BarrierClosed, "closing did not abort on occupancy")) yield break;

        MoveForSetup(new Vector3(2008f,.8f,650f));
        deadline = Time.realtimeSinceStartup + 5f;
        while (!gate.BarrierClosed && Time.realtimeSinceStartup < deadline) yield return null;
        Physics.SyncTransforms();
        if (!Check(gate.BarrierClosed && HitArm("Raceway barrier left", 649.4f) && HitArm("Raceway barrier right", 650.6f),
            "unoccupied arms did not close as physical obstacles")) yield break;
        Debug.Log("NEON RIDGE BARRIER PASS session opens both arms, occupied return stays open, closing aborts on occupancy, free passage closes with two raycast-confirmed colliders; setup teleports and API calls, no keyboard or manual drive");
        Finish(true);
    }
    private bool Prepare()
    {
        try
        {
            var car = FindFirstObjectByType<PrototypeCarController>();
            session = car != null ? car.GetComponent<NeonRidgeSession>() : null;
            body = car != null ? car.GetComponent<Rigidbody>() : null;
            gate = FindFirstObjectByType<NeonRidgeEntrance>();
            if (session == null || body == null || gate == null || !gate.BarrierClosed ||
                !HitArm("Raceway barrier left",649.4f) || !HitArm("Raceway barrier right",650.6f))
                throw new Exception("initial physical barrier missing");
            body.constraints = RigidbodyConstraints.FreezeAll;
            body.rotation = Quaternion.Euler(0f,90f,0f);
            returnPosition = new Vector3(2018f,.8f,650f);
            MoveForSetup(returnPosition);
            if (!session.OpenEntrance()) throw new Exception("entry menu failed");
            return true;
        }
        catch (Exception e) { Debug.LogError("NEON RIDGE BARRIER SETUP FAIL " + e); Finish(false); return false; }
    }
    private void MoveForSetup(Vector3 position)
    {
        body.position = position; body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.transform.SetPositionAndRotation(position, body.rotation); Physics.SyncTransforms();
    }
    private static bool HitArm(string name, float z)
    {
        foreach (var hit in Physics.RaycastAll(new Vector3(2016f,1.15f,z), Vector3.right, 4f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider != null && hit.collider.name == name) return true;
        return false;
    }
    private bool Check(bool condition, string failure)
    {
        if (condition) return true;
        Debug.LogError("NEON RIDGE BARRIER FAIL " + failure); Finish(false); return false;
    }
    private void Finish(bool pass)
    {
        if (done) return; done = true;
        if (!pass && session != null && session.SessionActive) session.Leave();
        NeonRidgeBarrierValidation.Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
