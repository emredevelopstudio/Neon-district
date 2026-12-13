#if UNITY_EDITOR
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonTrialModeValidation
{
    private const string Flag = "NeonTrialModeValidationRunning";
    static NeonTrialModeValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Flag, true);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        SessionState.SetBool(Flag, false);
        new GameObject("TEMP trial mode test").AddComponent<NeonTrialModeRunner>();
    }
}
public sealed class NeonTrialModeRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        var trial = FindFirstObjectByType<PrototypeTimeTrial>();
        if (trial == null || !trial.requireManualStart || trial.IsModeActive) { Finish(false, "free drive must be initial mode"); yield break; }
        var body = trial.GetComponent<Rigidbody>();
        var marker = GameObject.Find("Zeitfahren - nächstes Tor");
        if (marker != null) { Finish(false, "gate visible in free drive"); yield break; }
        body.isKinematic = true;
        body.position = new Vector3(0, .8f, 60);
        yield return null;
        if (trial.IsFinished || trial.IsModeActive) { Finish(false, "crossing gates activated trial in free mode"); yield break; }
        body.position = new Vector3(0, .8f, 0);
        yield return null;
        trial.SetTimeTrialActive(true);
        if (!trial.IsModeActive || GameObject.Find("Zeitfahren - nächstes Tor") == null) { Finish(false, "manual trial activation failed"); yield break; }
        foreach (float z in new[] {16f, 36f, 56f}) { body.position = new Vector3(0, .8f, z); yield return null; }
        yield return null;
        if (!trial.IsFinished) { Finish(false, "active trial did not finish after all gates"); yield break; }
        trial.SetTimeTrialActive(false);
        trial.ResetTrial();
        if (trial.IsModeActive || GameObject.Find("Zeitfahren - nächstes Tor") != null) { Finish(false, "free drive or reset showed a trial gate"); yield break; }
        Finish(true, "free drive, manual activation, gates, completion and free-drive reset");
    }
    private static void Finish(bool passed, string detail)
    {
        Debug.Log("NEON TRIAL MODE " + (passed ? "PASS: " : "FAIL: ") + detail + "; gate crossings used setup teleports, not a driving test");
        EditorApplication.Exit(passed ? 0 : 1);
    }
}
#endif
