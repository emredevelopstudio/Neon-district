#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch invocation: -executeMethod NeonVillaPlaymodeValidation.Run (no -quit).
// Editor PlayerPrefs are isolated in memory throughout Playmode.
[InitializeOnLoad]
public static class NeonVillaPlaymodeValidation
{
    private const string Flag = "NeonVillaValidation.Running";
    static NeonVillaPlaymodeValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (System.Exception e)
        {
            Debug.LogError("ISOLATED TEST NOT STARTED: " + e);
            if (SessionState.GetBool(Flag, false))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) { NeonPhase5AIsolatedPrefs.Complete(Flag, false); return; }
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
            if (!NeonPhase5AIsolatedPrefs.Ready("villa"))
            {
                Debug.LogError("ISOLATED TEST NOT STARTED: pre-scene PlayerPrefs setup was not verified.");
                NeonPhase5AIsolatedPrefs.Complete(Flag, false);
                return;
            }
            new GameObject("TEMP Villa validation").AddComponent<NeonVillaPlaymodeValidationRunner>();
        }
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

public sealed class NeonVillaPlaymodeValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private IEnumerator Start()
    {
        IEnumerator test = RunTest();
        while (true)
        {
            bool more = false; System.Exception failure = null;
            try { more = test.MoveNext(); } catch (System.Exception e) { failure = e; }
            if (failure != null) { Finish(false, "unexpected exception: " + failure); yield break; }
            if (!more) yield break;
            yield return test.Current;
        }
    }
    private IEnumerator RunTest()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (transition == null || walker == null || car == null || collection == null)
        { Finish(false, "missing transition, player, car or collection"); yield break; }
        if (Resources.Load<GameObject>("GarageVehicles/c63_coupe") == null)
        { Finish(false, "C63 resource missing"); yield break; }
        string error;
        if (!ForceTestCollection(collection, out error))
        { Finish(false, "collection setup: " + error); yield break; }
        Transform oldStreamTarget = streamer == null ? null : streamer.player;
        if (FindFirstObjectByType<NeonPauseMenu>()?.StartInHouse() != true) { Finish(false, "enter transition returned false"); yield break; }
        yield return null;
        var interior = FindFirstObjectByType<VillaInteriorEnvironment>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        if (!transition.InVilla || interior == null || transition.InteriorFloor == null || !walker.IsOnFoot ||
            walker.PlayerTransform == null || car.enabled || selection == null || !selection.IsInside)
        { Finish(false, "interior initialization or on-foot state invalid"); yield break; }
        if (Vector3.Distance(walker.PlayerTransform.position, VillaInteriorEnvironment.HouseSpawn) > .4f)
        { Finish(false, "player did not appear in house: " + walker.PlayerTransform.position); yield break; }
        if (oldStreamTarget != null && (streamer.player == oldStreamTarget || streamer.player == car.transform))
        { Finish(false, "world streaming target was not anchored outside"); yield break; }
        if (selection.ActiveVehicleId != "bmw" || selection.ParkedCount < 1 || GameObject.Find("Villa parked - c63_coupe") == null)
        { Finish(false, "owned C63 is not displayed in showroom"); yield break; }
        if (!TryBool(walker, "NearCar", out bool nearAtHouse, out error) || nearAtHouse)
        { Finish(false, "entry should not be offered from house: " + error); yield break; }

        // Approach the automatic single-leaf door across frames so it can react.
        var character = walker.PlayerTransform.GetComponent<CharacterController>();
        if (character == null) { Finish(false, "walking capsule missing"); yield break; }
        var door = FindFirstObjectByType<NeonVillaDoor>();
        var leftHinge = GameObject.Find("House passage left hinge");
        var leaf = GameObject.Find("House passage left door");
        if (door == null || leftHinge == null || leaf == null || !leaf.activeInHierarchy || leaf.GetComponent<BoxCollider>() == null || !leaf.GetComponent<BoxCollider>().enabled || door.IsOpen || Quaternion.Angle(leftHinge.transform.localRotation, Quaternion.identity) > 1f)
        { Finish(false, "automatic door missing, inactive or not initially closed"); yield break; }
        for (int i = 0; i < 16; i++)
        {
            character.Move(Vector3.back * .25f);
            yield return null;
        }
        Physics.SyncTransforms();
        float doorDeadline = Time.realtimeSinceStartup + 30f;
        while (!door.FullyOpen && Time.realtimeSinceStartup < doorDeadline) yield return null;
        if (!door.FullyOpen || Quaternion.Angle(leftHinge.transform.localRotation, Quaternion.Euler(0f, 90f, 0f)) > 1f)
        { Finish(false, "automatic house door did not reach the open pose"); yield break; }
        Physics.SyncTransforms();
        for (int i = 0; i < 20; i++) character.Move(Vector3.back * .25f);
        Physics.SyncTransforms();
        if (walker.PlayerTransform.position.z > 13.4f)
        { Finish(false, "house-to-garage doorway blocked: " + walker.PlayerTransform.position); yield break; }

        var parked = GameObject.Find("Villa parked - c63_coupe");
        if (parked == null) { Finish(false, "C63 display disappeared"); yield break; }
        MoveWalker(character, parked.transform.position + new Vector3(0f, .06f, 2.7f));
        if (!TryString(selection, "NearestParked", out string nearest, out error) || nearest != "c63_coupe")
        { Finish(false, "nearby vehicle selection failed: " + nearest + " " + error); yield break; }
        if (!selection.TrySelect("c63_coupe") || selection.ActiveVehicleId != "c63_coupe")
        { Finish(false, "could not select parked C63"); yield break; }
        yield return null;
        if (!TryBool(walker, "NearCar", out bool nearSelectedCar, out error) || !nearSelectedCar)
        { Finish(false, "F entry proximity failed: " + error); yield break; }
        if (!TryInvoke(walker, "EnterCar", out error) || walker.IsOnFoot || !car.enabled)
        { Finish(false, "F entry did not restore driving: " + error); yield break; }
        if (!transition.LeaveVilla() || transition.InVilla || walker.IsOnFoot || car.transform.position.y > 100f)
        { Finish(false, "driving exit did not return to open world"); yield break; }
        if (oldStreamTarget != null && streamer.player != oldStreamTarget)
        { Finish(false, "world streaming target was not restored"); yield break; }
        Finish(true, "enter villa, house spawn, walkable doorway, C63 display and selection, entry, drive-out and streaming restore");
    }

    private static void MoveWalker(CharacterController controller, Vector3 p)
    {
        controller.enabled = false;
        controller.transform.position = p;
        controller.enabled = true;
        Physics.SyncTransforms();
    }
    private static bool ForceTestCollection(GarageVehicleCollection collection, out string error)
    {
        try
        {
            Type type = typeof(GarageVehicleCollection).GetNestedType("OwnedData", BindingFlags.NonPublic);
            object data = Activator.CreateInstance(type, true);
            type.GetField("vehicleIds").SetValue(data, new List<string> { "bmw", "c63_coupe" });
            typeof(GarageVehicleCollection).GetField("owned", Private).SetValue(collection, data);
            error = null; return true;
        }
        catch (Exception e) { error = e.ToString(); return false; }
    }
    private static bool TryInvoke(object target, string method, out string error)
    {
        try
        {
            MethodInfo m = target.GetType().GetMethod(method, Private);
            if (m == null) throw new MissingMethodException(target.GetType().Name, method);
            m.Invoke(target, null); error = null; return true;
        }
        catch (Exception e) { error = e.ToString(); return false; }
    }
    private static bool TryBool(object target, string method, out bool value, out string error)
    {
        value = false;
        try { value = (bool)target.GetType().GetMethod(method, Private).Invoke(target, null); error = null; return true; }
        catch (Exception e) { error = e.ToString(); return false; }
    }
    private static bool TryString(object target, string method, out string value, out string error)
    {
        value = null;
        try { value = (string)target.GetType().GetMethod(method, Private).Invoke(target, null); error = null; return true; }
        catch (Exception e) { error = e.ToString(); return false; }
    }
    private static void Finish(bool pass, string detail)
    {
        Debug.Log("NEON VILLA VALIDATION " + (pass ? "PASS: " : "FAIL: ") + detail +
            "; direct methods and setup teleport, no keyboard, exterior drive or visual-quality test");
        NeonVillaPlaymodeValidation.Finish(pass);
    }
}
#endif
