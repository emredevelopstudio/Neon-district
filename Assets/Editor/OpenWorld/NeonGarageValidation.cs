#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonGarageValidation.Run (do not pass -quit).
[InitializeOnLoad]
public static class NeonGarageValidation
{
    private const string Running = "NeonGarageValidation.Running";
    private const string HadSave = "NeonGarageValidation.HadSave";
    private const string OriginalSave = "NeonGarageValidation.OriginalSave";
    private const string SaveKey = "NeonDistrict.Garage.OwnedVehicles.v1";
    static NeonGarageValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        SessionState.SetBool(HadSave, PlayerPrefs.HasKey(SaveKey));
        SessionState.SetString(OriginalSave, PlayerPrefs.GetString(SaveKey, ""));
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP garage validation").AddComponent<NeonGarageValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            Restore();
    }

    public static void Restore()
    {
        if (SessionState.GetBool(HadSave, false)) PlayerPrefs.SetString(SaveKey, SessionState.GetString(OriginalSave, ""));
        else PlayerPrefs.DeleteKey(SaveKey);
        PlayerPrefs.Save();
        SessionState.SetBool(Running, false);
        SessionState.EraseString(OriginalSave);
    }
}

public sealed class NeonGarageValidationRunner : MonoBehaviour
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    private IEnumerator Start()
    {
        // Let all scene bootstrap components complete Awake/Start.
        yield return null;
        yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var extension = FindFirstObjectByType<NeonGarageExtension>();
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var workshop = FindFirstObjectByType<GarageWorkshopInteractions>();
        if (car == null || extension == null || collection == null || walker == null || workshop == null ||
            GameObject.Find("Garage Lift Area") == null || GameObject.Find("Garage Dyno Area") == null ||
            GameObject.Find("Living room floor") == null || GameObject.Find("Sofa seat") == null ||
            Resources.Load<GameObject>("GarageVehicles/c63_coupe") == null ||
            Resources.Load<GameObject>("GarageCharacter/sam-locomotion") == null)
        { Finish(false, "garage, stations, player, collection, vehicle or character resource missing"); yield break; }
        Physics.SyncTransforms();
        if (Physics.Raycast(new Vector3(-33f, 1.0f, 9.7f), Vector3.forward, 2.7f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        { Finish(false, "living room doorway is blocked"); yield break; }

        // Inject an in-memory collection; never invoke the purchase API or save it.
        string error;
        if (!SetupCollection(collection, out error))
        { Finish(false, "collection setup: " + error); yield break; }
        yield return null; // Deferred destruction of any previously displayed vehicles.
        GameObject parked = GameObject.Find("Parked vehicle - c63_coupe");
        if (collection.VisibleVehicleCount != 1 || parked == null || parked.GetComponentsInChildren<Renderer>().Length == 0 ||
            parked.GetComponent<Collider>() == null || collection.ParkingCapacity < 1)
        { Finish(false, "C63 display, renderer or parking collider missing"); yield break; }

        Rigidbody body = car.GetComponent<Rigidbody>();
        if (body == null) { Finish(false, "vehicle rigidbody missing"); yield break; }
        body.isKinematic = true;
        body.position = new Vector3(-18f, 0.8f, 2f);
        body.rotation = Quaternion.Euler(0f, -90f, 0f);
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        yield return null;
        if (!TryInvoke(walker, "ExitCar", out error))
        { Finish(false, "exit: " + error); yield break; }
        if (!walker.IsOnFoot || walker.PlayerTransform == null || car.enabled)
        { Finish(false, "exit failed or driving remained enabled"); yield break; }
        Transform character = walker.PlayerTransform.Find("Sam first-person body");
        Animation characterAnimation = character != null ? character.GetComponentInChildren<Animation>(true) : null;
        if (character == null || character.GetComponentsInChildren<Renderer>(true).Length == 0 ||
            characterAnimation == null || characterAnimation["Idle_Standing"] == null || characterAnimation["Walk_Relaxed"] == null)
        { Finish(false, "Sam body, renderer, idle or walk animation missing"); yield break; }

        float baseY = body.position.y;
        if (!TryInvoke(workshop, "ToggleLift", out error))
        { Finish(false, "raise lift: " + error); yield break; }
        if (!workshop.LiftRaised || Mathf.Abs(body.position.y - baseY - 1.2f) > 0.02f)
        { Finish(false, "lift did not raise vehicle"); yield break; }
        if (!TryInvoke(workshop, "ToggleLift", out error))
        { Finish(false, "lower lift: " + error); yield break; }
        if (workshop.LiftRaised || Mathf.Abs(body.position.y - baseY) > 0.02f)
        { Finish(false, "lift did not lower vehicle"); yield break; }
        bool initialEngine = car.EngineRunning;
        car.EngineRunning = !initialEngine;
        if (car.EngineRunning == initialEngine) { Finish(false, "engine state did not change"); yield break; }
        car.EngineRunning = initialEngine;
        if (!TryInvoke(walker, "EnterCar", out error))
        { Finish(false, "entry: " + error); yield break; }
        if (walker.IsOnFoot || !car.enabled) { Finish(false, "entry did not restore driving"); yield break; }

        // The extension must support exiting too, not just proximity prompts.
        body.position = new Vector3(-34f, 0.8f, 2f);
        body.transform.position = body.position;
        Physics.SyncTransforms();
        yield return null;
        if (!TryInvoke(walker, "ExitCar", out error))
        { Finish(false, "exit in extension: " + error); yield break; }
        if (!walker.IsOnFoot) { Finish(false, "cannot exit in garage extension"); yield break; }
        if (!TryInvoke(walker, "EnterCar", out error))
        { Finish(false, "entry in extension: " + error); yield break; }
        Finish(true, "garage, living room doorway, C63 display, Sam idle/walk clips, exit/entry in both bays, lift and engine state");
    }

    private static bool SetupCollection(GarageVehicleCollection collection, out string error)
    {
        try
        {
            Type dataType = typeof(GarageVehicleCollection).GetNestedType("OwnedData", BindingFlags.NonPublic);
            object data = Activator.CreateInstance(dataType, true);
            dataType.GetField("vehicleIds").SetValue(data, new List<string> { "bmw", "c63_coupe" });
            typeof(GarageVehicleCollection).GetField("owned", PrivateInstance).SetValue(collection, data);
            return TryInvoke(collection, "RefreshDisplays", out error);
        }
        catch (Exception e) { error = e.ToString(); return false; }
    }

    private static bool TryInvoke(object target, string method, out string error)
    {
        try
        {
            MethodInfo m = target.GetType().GetMethod(method, PrivateInstance);
            if (m == null) throw new MissingMethodException(target.GetType().Name, method);
            m.Invoke(target, null);
            error = null;
            return true;
        }
        catch (Exception e) { error = e.ToString(); return false; }
    }

    private static void Finish(bool passed, string detail)
    {
        NeonGarageValidation.Restore();
        Debug.Log("NEON GARAGE VALIDATION " + (passed ? "PASS: " : "FAIL: ") + detail +
                  "; setup teleports/reflection, not a driving or visual-quality test");
        EditorApplication.Exit(passed ? 0 : 1);
    }
}
#endif
