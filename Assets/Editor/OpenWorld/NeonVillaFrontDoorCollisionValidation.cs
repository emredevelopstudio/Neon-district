#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated playmode collision test; input and the visual scene are not tested.
[InitializeOnLoad]
public static class NeonVillaFrontDoorCollisionValidation
{
    private const string Flag = "NeonVillaFrontDoorCollisionValidation.Running";
    static NeonVillaFrontDoorCollisionValidation() { EditorApplication.playModeStateChanged += Changed; }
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
            Debug.LogError("FRONT DOOR COLLISION TEST NOT STARTED: " + ex);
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
            new GameObject("TEMP front door collision validation").AddComponent<NeonVillaFrontDoorCollisionValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool ok) { NeonPhase5AIsolatedPrefs.Complete(Flag, ok); }
}

public sealed class NeonVillaFrontDoorCollisionValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        var test = Test();
        while (true)
        {
            bool next = false; Exception failure = null;
            try { next = test.MoveNext(); } catch (Exception ex) { failure = ex; }
            if (failure != null)
            {
                Debug.LogError("FRONT DOOR COLLISION FAIL: " + failure);
                NeonVillaFrontDoorCollisionValidation.Finish(false);
                yield break;
            }
            if (!next) yield break;
            yield return test.Current;
        }
    }
    private IEnumerator Test()
    {
        yield return null; yield return new WaitForFixedUpdate();
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("Preference isolation missing");
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var access = FindFirstObjectByType<NeonVillaPedestrianAccess>();
        if (transition == null || walker == null || access == null || !transition.EnterVilla())
            throw new InvalidOperationException("Could not initialize villa");
        yield return null;
        if (!walker.TryTransferFoot(new Vector3(-10.4f, VillaInteriorEnvironment.Level + .06f, 18.8f), Quaternion.identity))
            throw new InvalidOperationException("Could not position pedestrian for test");
        var walkerController = walker.PlayerTransform.GetComponent<CharacterController>();
        if (walkerController == null || !walkerController.enabled) throw new InvalidOperationException("Player controller missing");
        if (!access.TryToggleDoor()) throw new InvalidOperationException("Could not request door opening");
        // Door is created in its closed position before its next Update.
        var leaf = GameObject.Find("Villa front interior door");
        if (leaf == null || leaf.GetComponent<Collider>() == null) throw new InvalidOperationException("Door leaf collider missing");
        walkerController.enabled = false;
        var probe = new GameObject("TEMP door collision capsule");
        var capsule = probe.AddComponent<CharacterController>();
        capsule.height = 1.8f; capsule.radius = .28f; capsule.center = new Vector3(0f, .9f, 0f);
        Vector3 start = new Vector3(-10.9f, VillaInteriorEnvironment.Level + .06f, 18.8f);
        probe.transform.position = start;
        Physics.SyncTransforms();
        for (int i = 0; i < 24; i++) capsule.Move(Vector3.left * .06f);
        if (probe.transform.position.x < -11.56f)
            throw new InvalidOperationException("Closed door failed to block capsule: " + probe.transform.position);
        capsule.enabled = false;
        probe.transform.position = start;
        capsule.enabled = true;
        walkerController.enabled = true;
        float deadline = Time.realtimeSinceStartup + 15f;
        while (!access.DoorFullyOpen && Time.realtimeSinceStartup < deadline) yield return null;
        if (!access.DoorFullyOpen) throw new InvalidOperationException("Door did not finish opening");
        walkerController.enabled = false;
        Physics.SyncTransforms();
        for (int i = 0; i < 27; i++) capsule.Move(Vector3.left * .06f);
        if (probe.transform.position.x > -12.35f)
            throw new InvalidOperationException("Open door or wall blocked capsule: " + probe.transform.position);
        // The back of the shallow vestibule remains closed to the isolated sky.
        for (int i = 0; i < 45; i++) capsule.Move(Vector3.left * .06f);
        if (probe.transform.position.x < -14.10f)
            throw new InvalidOperationException("Vestibule failed to prevent falling outside: " + probe.transform.position);
        Destroy(probe);
        walkerController.enabled = true;
        Debug.Log("FRONT DOOR COLLISION PASS: independent CharacterController blocked by closed leaf, traversed open physical wall opening and stopped at vestibule back. Door operated by API; no keyboard or visual test.");
        NeonVillaFrontDoorCollisionValidation.Finish(true);
    }
}
#endif