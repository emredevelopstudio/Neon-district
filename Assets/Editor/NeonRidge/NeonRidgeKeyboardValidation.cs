#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonRidgeKeyboardValidation
{
    private const string Flag = "NeonRidgeKeyboardValidation.Active";
    static NeonRidgeKeyboardValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true); SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Ridge keyboard validation").AddComponent<NeonRidgeKeyboardValidationRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup() { SessionState.SetBool(Flag, false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory(); }
}

public sealed class NeonRidgeKeyboardValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        // The normal interactive editor starts at the main menu. For this
        // isolated input test resume the scene without starting the house flow;
        // the E key itself is never invoked through the API.
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        if (pause != null && NeonPauseMenu.IsPaused)
            typeof(NeonPauseMenu).GetMethod("Resume", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(pause, null);
        var car = FindFirstObjectByType<PrototypeCarController>();
        var session = car != null ? car.GetComponent<NeonRidgeSession>() : null;
        if (session == null || NeonInputBindings.Key(NeonInputBindings.Action.Interact) != KeyCode.E)
        { Finish(false, "missing session or default E binding"); yield break; }
        var body = car.GetComponent<Rigidbody>();
        body.position = NeonRidgeEntrance.Center + Vector3.up * .8f; body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        body.constraints = RigidbodyConstraints.FreezeAll; Physics.SyncTransforms();
        EditorApplication.ExecuteMenuItem("Window/General/Game");
        var gameView = EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"));
        if (gameView != null) gameView.Focus();
        yield return new WaitForSecondsRealtime(.5f);
        var walker = car.GetComponent<GarageFirstPerson>(); var villa = car.GetComponent<VillaGarageTransition>();
        Debug.Log("NEON RIDGE KEYBOARD STATE position=" + body.position + " scale=" + Time.timeScale + " paused=" + NeonPauseMenu.IsPaused + " onFoot=" + (walker != null && walker.IsOnFoot) + " inVilla=" + (villa != null && villa.InVilla));
        if (Vector3.Distance(body.position, NeonRidgeEntrance.Center) > 3 || Time.timeScale <= 0 || NeonPauseMenu.IsPaused || (walker != null && walker.IsOnFoot) || (villa != null && villa.InVilla))
        { Finish(false, "could not prepare eligible entrance state"); yield break; }
        Debug.Log("NEON RIDGE KEYBOARD READY at entrance; awaiting actual OS key input E");
        float deadline = Time.realtimeSinceStartup + 120f;
        while (!session.MenuOpen && Time.realtimeSinceStartup < deadline) yield return null;
        if (!session.MenuOpen) { Finish(false, "timed out awaiting E"); yield break; }
        Debug.Log("NEON RIDGE KEYBOARD PASS E opened race menu; vehicle placed at entrance; OS input, not a manual drive");
        yield return new WaitForSecondsRealtime(2f);
        if (!session.Leave()) { Finish(false, "could not return"); yield break; }
        Finish(true, "menu entered via E and original selection restored");
    }
    private static void Finish(bool pass, string reason)
    {
        Debug.Log("NEON RIDGE KEYBOARD SUITE " + (pass ? "PASS " : "FAIL ") + reason);
        NeonRidgeKeyboardValidation.Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
