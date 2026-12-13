#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Runs the real automatic passage and CharacterController in an isolated
// Playmode session. Input and walking are simulated; this is not a visual test.
[InitializeOnLoad]
public static class NeonVillaAutomaticPassageValidation
{
    private const string Flag = "NeonVillaAutomaticPassageValidation.Running";
    static NeonVillaAutomaticPassageValidation() { EditorApplication.playModeStateChanged += Changed; }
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
            Debug.LogError("VILLA AUTO PASSAGE NOT STARTED: " + error);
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
            new GameObject("TEMP villa automatic passage validation").AddComponent<NeonVillaAutomaticPassageValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

public sealed class NeonVillaAutomaticPassageValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        var routines = new Stack<IEnumerator>();
        routines.Push(Test());
        while (routines.Count > 0)
        {
            IEnumerator routine = routines.Peek();
            bool more = false;
            Exception failure = null;
            try { more = routine.MoveNext(); } catch (Exception error) { failure = error; }
            if (failure != null)
            {
                Debug.LogError("VILLA AUTO PASSAGE FAIL: " + failure);
                NeonVillaAutomaticPassageValidation.Finish(false);
                yield break;
            }
            if (!more) { routines.Pop(); continue; }
            if (routine.Current is IEnumerator child) { routines.Push(child); continue; }
            yield return routine.Current;
        }
    }

    private IEnumerator Test()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("PlayerPrefs isolation unavailable.");
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        if (transition == null || walker == null || !transition.EnterVilla() || !walker.IsOnFoot)
            throw new InvalidOperationException("Could not enter the villa.");
        yield return null; yield return new WaitForFixedUpdate();
        var door = FindFirstObjectByType<NeonVillaDoor>();
        var hinge = GameObject.Find("House passage left hinge");
        var leafObject = GameObject.Find("House passage left door");
        var character = walker.PlayerTransform != null ? walker.PlayerTransform.GetComponent<CharacterController>() : null;
        if (door == null || hinge == null || leafObject == null || character == null)
            throw new InvalidOperationException("Actual single leaf or walking controller missing.");
        if (GameObject.Find("House passage right door") != null)
            throw new InvalidOperationException("Former double leaf still exists.");
        Collider leaf = leafObject.GetComponent<BoxCollider>();
        if (leaf == null || !leaf.enabled) throw new InvalidOperationException("Door has no solid collider.");

        // Opening toward the garage must stop for a solid obstacle in its arc.
        GameObject blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blocker.name = "TEMP passage opening obstacle";
        blocker.transform.position = new Vector3(0f, VillaInteriorEnvironment.Level + 1.2f, 13.3f);
        blocker.transform.localScale = new Vector3(.35f, 1.8f, .35f);
        Physics.SyncTransforms();
        yield return Walk(character, new Vector2(0f, 16.2f));
        yield return new WaitForSeconds(.8f);
        if (door.IsOpen || Quaternion.Angle(hinge.transform.localRotation, Quaternion.identity) > .5f)
            throw new InvalidOperationException("Automatic opening ignored a static obstacle.");
        Destroy(blocker); yield return null;
        yield return WaitUntil(() => door.FullyOpen, 8f, "automatic opening from house");
        yield return Walk(character, new Vector2(0f, 14f));
        yield return new WaitForSeconds(2f);
        if (!door.FullyOpen) throw new InvalidOperationException("Door closed on the pedestrian in the passage.");
        yield return Walk(character, new Vector2(0f, 10.5f));
        yield return WaitUntil(() => !door.IsOpen && Quaternion.Angle(hinge.transform.localRotation, Quaternion.identity) < 1f,
            8f, "automatic closing after crossing");

        // Come back from the other side and check both automatic reverse swing
        // and a new obstruction in the future closing path.
        yield return Walk(character, new Vector2(0f, 11.8f));
        yield return WaitUntil(() => door.FullyOpen, 8f, "automatic opening from garage");
        if (Mathf.DeltaAngle(0f, hinge.transform.localEulerAngles.y) >= -45f)
            throw new InvalidOperationException("Door did not swing away from garage-side pedestrian.");
        blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blocker.name = "TEMP passage closing obstacle";
        blocker.transform.position = new Vector3(0f, VillaInteriorEnvironment.Level + 1.2f, 14f);
        blocker.transform.localScale = new Vector3(.3f, 1.8f, .3f);
        Physics.SyncTransforms();
        yield return Walk(character, new Vector2(0f, 10.5f));
        yield return new WaitForSeconds(2.2f);
        if (!door.IsOpen || !door.FullyOpen)
            throw new InvalidOperationException("Door closed despite an obstacle in the closing sweep.");
        Destroy(blocker); yield return null;
        yield return WaitUntil(() => !door.IsOpen && Quaternion.Angle(hinge.transform.localRotation, Quaternion.identity) < 1f,
            8f, "closing after obstacle removed");
        yield return Walk(character, new Vector2(0f, 11.8f));
        yield return WaitUntil(() => door.FullyOpen, 8f, "reopening from garage");
        yield return Walk(character, new Vector2(0f, 16.2f));
        if (character.transform.position.z < 15.9f)
            throw new InvalidOperationException("Automatic passage prevented the return walk.");
        Debug.Log("VILLA AUTO PASSAGE PASS: automatic opening from both sides, simulated CharacterController crossing, held-open occupied passage, automatic closing, static opening and closing obstructions; no key or manual visual test.");
        NeonVillaAutomaticPassageValidation.Finish(true);
    }

    private static IEnumerator WaitUntil(Func<bool> condition, float timeout, string label)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
        if (!condition()) throw new InvalidOperationException("Timed out: " + label);
    }
    private static IEnumerator Walk(CharacterController controller, Vector2 destination)
    {
        for (int i = 0; i < 450; i++)
        {
            Vector3 before = controller.transform.position;
            Vector2 delta = destination - new Vector2(before.x, before.z);
            if (delta.magnitude < .09f) yield break;
            Vector2 step = Vector2.ClampMagnitude(delta, .045f);
            controller.Move(new Vector3(step.x, -.01f, step.y));
            yield return null;
        }
        throw new InvalidOperationException("Simulated walk blocked before " + destination + "; at " + controller.transform.position);
    }
}
#endif
