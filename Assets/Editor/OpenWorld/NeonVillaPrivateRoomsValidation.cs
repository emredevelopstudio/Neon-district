#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonVillaPrivateRoomsValidation.Run (without -quit).
// Isolates all Editor PlayerPrefs before loading the scene; never touches real saves.
[InitializeOnLoad]
public static class NeonVillaPrivateRoomsValidation
{
    private const string Flag = "NeonVillaPrivateRoomsValidation.Running";
    static NeonVillaPrivateRoomsValidation() { EditorApplication.playModeStateChanged += Changed; }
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
            Debug.LogError("PRIVATE ROOMS TEST NOT STARTED: " + e);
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
            // Begin scans runtime scripts for unisolated PlayerPrefs access.
            // The normal collection bootstrap uses the isolated in-memory store.
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            {
                Debug.LogError("PRIVATE ROOMS TEST NOT STARTED: preference isolation lost.");
                NeonPhase5AIsolatedPrefs.Complete(Flag, false);
                return;
            }
            new GameObject("TEMP Private rooms validation").AddComponent<NeonVillaPrivateRoomsValidationRunner>();
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

public sealed class NeonVillaPrivateRoomsValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        Exception setupFailure = null;
        try
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
                throw new InvalidOperationException("Preference isolation lost before test.");
            if (transition == null || walker == null || FindFirstObjectByType<NeonPauseMenu>()?.StartInHouse() != true)
                throw new InvalidOperationException("Cannot enter villa through existing transition API.");
        }
        catch (Exception e) { setupFailure = e; }
        if (setupFailure != null)
        {
            Debug.LogError("PRIVATE ROOMS FAIL: " + setupFailure);
            NeonVillaPrivateRoomsValidation.Finish(false);
            yield break;
        }
        // The procedural builder destroys decorative colliders at end of frame.
        yield return null;
        try
        {
            if (!walker.IsOnFoot || walker.PlayerTransform == null ||
                Vector3.Distance(walker.PlayerTransform.position, VillaInteriorEnvironment.HouseSpawn) > .4f)
                throw new InvalidOperationException("Player not at house spawn.");
            var character = walker.PlayerTransform.GetComponent<CharacterController>();
            if (character == null || !character.enabled) throw new InvalidOperationException("Walking capsule unavailable.");
            Physics.SyncTransforms();
            Walk(character, new Vector2(0f, 31f), "living room");
            Walk(character, new Vector2(0f, 34f), "hall entrance");
            Walk(character, new Vector2(0f, 36.5f), "hall");
            Walk(character, new Vector2(-4f, 36.5f), "bedroom");
            Walk(character, new Vector2(0f, 36.5f), "bedroom return");
            Walk(character, new Vector2(4f, 36.5f), "bathroom");
            Walk(character, new Vector2(0f, 36.5f), "bathroom return");
            Walk(character, new Vector2(0f, 34f), "hall return");
            Walk(character, new Vector2(0f, 20f), "house spawn return");
            Debug.Log("PRIVATE ROOMS PASS: CharacterController walked house spawn, hall, bedroom, bathroom and return without route teleports. EnterVilla used directly; no keyboard, visual or audio test.");
            NeonVillaPrivateRoomsValidation.Finish(true);
        }
        catch (Exception e)
        {
            Debug.LogError("PRIVATE ROOMS FAIL: " + e);
            NeonVillaPrivateRoomsValidation.Finish(false);
        }
    }

    private static void Walk(CharacterController controller, Vector2 target, string leg)
    {
        for (int i = 0; i < 500; i++)
        {
            Vector3 before = controller.transform.position;
            Vector2 delta = target - new Vector2(before.x, before.z);
            if (delta.magnitude <= .12f) return;
            Vector2 step = Vector2.ClampMagnitude(delta, .1f);
            CollisionFlags flags = controller.Move(new Vector3(step.x, -.03f, step.y));
            Vector3 after = controller.transform.position;
            if (after.y < VillaInteriorEnvironment.Level - .4f || after.y > VillaInteriorEnvironment.Level + .6f)
                throw new InvalidOperationException(leg + " left the floor at " + after);
            if ((new Vector2(after.x - before.x, after.z - before.z)).magnitude < .005f)
                throw new InvalidOperationException(leg + " blocked at " + after + ", collision=" + flags);
        }
        throw new InvalidOperationException(leg + " did not reach " + target + "; actual=" + controller.transform.position);
    }
}
#endif