#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated API and collider test; this is not a manual driving test.
[InitializeOnLoad]
public static class NeonVillaClearGarageValidation
{
    private const string Flag = "NeonVillaClearGarageValidation.Running";
    static NeonVillaClearGarageValidation() { EditorApplication.playModeStateChanged += Changed; }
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
            Debug.LogError("CLEAR GARAGE TEST NOT STARTED: " + error);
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
            new GameObject("TEMP clear garage validation").AddComponent<NeonVillaClearGarageValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

public sealed class NeonVillaClearGarageValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        try
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
                throw new InvalidOperationException("PlayerPrefs isolation missing.");
            var transition = FindFirstObjectByType<VillaGarageTransition>();
            if (transition == null || !transition.EnterVilla())
                throw new InvalidOperationException("Cannot enter existing villa.");
        }
        catch (Exception error)
        { Debug.LogError("CLEAR GARAGE FAIL: " + error); NeonVillaClearGarageValidation.Finish(false); yield break; }
        yield return null;
        yield return new WaitForFixedUpdate();
        try
        {
            var villa = FindFirstObjectByType<VillaInteriorEnvironment>();
            var workshop = FindFirstObjectByType<GarageWorkshopInteractions>();
            var car = FindFirstObjectByType<PrototypeCarController>();
            var body = car != null ? car.GetComponent<Rigidbody>() : null;
            if (villa == null || workshop == null || body == null)
                throw new InvalidOperationException("Villa, workshop or existing car missing.");
            string[] removedNames = { "Dyno flush bed", "Dyno rollers", "Villa Lift post", "Lift post base",
                "Lift post cover", "Lift post marker", "Villa Lift pad" };
            foreach (Transform part in villa.GetComponentsInChildren<Transform>(true))
                foreach (string removed in removedNames)
                    if (part.name == removed) throw new InvalidOperationException("Removed object remains: " + removed);
            Physics.SyncTransforms();
            foreach (float x in new[] { -2.6f, 2.6f })
                foreach (Collider hit in Physics.OverlapBox(new Vector3(x, VillaInteriorEnvironment.Level + 1.7f, 3f),
                    new Vector3(.16f, 1.55f, .18f), Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    if (hit != null && hit.transform.IsChildOf(villa.transform) && hit != villa.GarageFloor)
                        throw new InvalidOperationException("An interior collider still blocks the former lift: " + hit.name);
            Vector3 before = body.position;
            Quaternion beforeRotation = body.rotation;
            bool beforeKinematic = body.isKinematic;
            if (workshop.LiftRaised || workshop.LiftMoving || workshop.TryToggleLift())
                throw new InvalidOperationException("The removed villa lift can still be activated.");
            if (workshop.LiftRaised || workshop.LiftMoving || body.position != before || body.rotation != beforeRotation || body.isKinematic != beforeKinematic)
                throw new InvalidOperationException("The removed villa lift changed car position or state.");
            Debug.Log("CLEAR GARAGE PASS: lift/dyno geometry absent, former posts free of villa colliders and lift API cannot move car; simulated API test, no keyboard or visual test.");
            NeonVillaClearGarageValidation.Finish(true);
        }
        catch (Exception error)
        { Debug.LogError("CLEAR GARAGE FAIL: " + error); NeonVillaClearGarageValidation.Finish(false); }
    }
}
#endif
