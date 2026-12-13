#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Interactive, temporary Editor session in the actual scene. No project,
// scene, user save or user PlayerPrefs are intentionally modified. Test input
// is real mouse/keyboard only if a person actually operates the Game view.
[InitializeOnLoad]
public static class NeonVillaInteractiveReview
{
    private const string Running = "NeonVillaInteractiveReview.Running";
    private const string GarageStart = "NeonVillaInteractiveReview.GarageStart";
    static NeonVillaInteractiveReview() { EditorApplication.playModeStateChanged += Changed; }

    [MenuItem("Neon District/Tests/Villa 3.1 - interaktiv im Haus")]
    public static void StartHouse() { Begin(false); }
    [MenuItem("Neon District/Tests/Villa 3.1 - interaktiv in der Garage")]
    public static void StartGarage() { Begin(true); }

    private static void Begin(bool garage)
    {
        if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("An existing Playmode/test session or batch mode prevents interactive isolation.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Unsaved scene changes: interactive review cancelled.");
        foreach (Type type in typeof(NeonVillaInteractiveReview).Assembly.GetTypes())
        {
            if (!Attribute.IsDefined(type, typeof(InitializeOnLoadAttribute))) continue;
            foreach (string fieldName in new[] { "Flag", "Running", "RunningKey" })
            {
                FieldInfo field = type.GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null && field.IsLiteral && field.FieldType == typeof(string) &&
                    SessionState.GetBool((string)field.GetRawConstantValue(), false))
                    throw new InvalidOperationException("Another editor review is active: " + type.Name);
            }
        }
        // Match the project's existing preview isolation audit: fail before
        // Playmode if runtime code can reach the actual Unity PlayerPrefs.
        foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string source = File.ReadAllText(path);
            if (!Regex.IsMatch(source, @"\bPlayerPrefs\s*\.")) continue;
            if (!source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") || source.Contains("UnityEngine.PlayerPrefs"))
                throw new InvalidOperationException("Unisolated PlayerPrefs: " + path);
        }
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(GarageStart, garage);
        SessionState.SetBool(Running, true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP isolated interactive villa review").AddComponent<NeonVillaInteractiveReviewRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    private static void Cleanup()
    {
        // Keep isolation armed until Playmode has actually ended, including
        // OnDisable/OnDestroy from systems which might otherwise save.
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(GarageStart, false);
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
    }
    public static bool WantsGarage => SessionState.GetBool(GarageStart, false);
    public static void Abort(string message)
    {
        Debug.LogError("VILLA INTERACTIVE REVIEW ABORTED: " + message);
        EditorApplication.isPlaying = false;
    }
}

public sealed class NeonVillaInteractiveReviewRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        // Let the real start menu and its references initialize before using
        // StartInHouse, which internally invokes VillaGarageTransition.EnterVilla.
        yield return null; yield return null; yield return null;
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
        { NeonVillaInteractiveReview.Abort("PlayerPrefs isolation is not active."); yield break; }
        MethodInfo isolated = typeof(NeonSaveSystem).GetMethod("IsIsolatedTest", BindingFlags.NonPublic | BindingFlags.Static);
        if (isolated == null || !(bool)isolated.Invoke(null, null))
        { NeonVillaInteractiveReview.Abort("Save-system isolation could not be verified."); yield break; }
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        if (pause == null || transition == null || walker == null || !pause.StartInHouse() ||
            !transition.InVilla || !walker.IsOnFoot || walker.PlayerTransform == null)
        { NeonVillaInteractiveReview.Abort("Could not start the normal villa session."); yield break; }
        yield return null; yield return new WaitForFixedUpdate();
        if (NeonVillaInteractiveReview.WantsGarage)
        {
            bool moved = false;
            foreach (float z in new[] { 10.5f, 11f, 9.5f })
            {
                if (!walker.TryTransferFoot(new Vector3(0f, VillaInteriorEnvironment.Level + .06f, z), Quaternion.Euler(0f, 180f, 0f))) continue;
                moved = true; break;
            }
            if (!moved) { NeonVillaInteractiveReview.Abort("No safe garage start point available."); yield break; }
        }
        Debug.Log("VILLA INTERACTIVE REVIEW READY: real OpenWorld scene; saves blocked and PlayerPrefs in memory only. This message is not evidence of manual input or a passed visual test. Stop Playmode to end and clear isolation.");
        // Deliberately remain in Playmode for a human to operate Game view.
    }
}
#endif
