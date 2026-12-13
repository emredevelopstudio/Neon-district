#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated runtime/API regression. Input is not injected: this does not claim
// a physical TAB/Escape, mouse, visual approval or driving test.
[InitializeOnLoad]
public static class NeonVillaTabTargetValidation
{
    private const string Flag = "NeonVillaTabTargetValidation.Running";
    static NeonVillaTabTargetValidation() { EditorApplication.playModeStateChanged += Changed; }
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
            Debug.LogError("VILLA TAB NOT STARTED: " + error);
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
            new GameObject("TEMP villa TAB target validation").AddComponent<NeonVillaTabTargetValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonVillaTabTargetValidationRunner : MonoBehaviour
{
    private static readonly string[] Ids = { "c63_coupe", "bmw_m4_f82", "bmw_m4_g82", "bugatti_chiron", "lamborghini_svj", "bmw" };
    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    private static void Move(GarageFirstPerson walker, Vector3 position)
    {
        var character = walker.PlayerTransform.GetComponent<CharacterController>();
        Check(character != null, "walking controller missing");
        character.enabled = false; walker.PlayerTransform.position = position; character.enabled = true;
        Physics.SyncTransforms();
    }
    private static void Aim(GarageFirstPerson walker, Vector3 target)
    {
        var view = walker.PlayerTransform.GetComponentInChildren<Camera>();
        Check(view != null, "walking camera missing");
        view.transform.LookAt(target); Physics.SyncTransforms();
    }
    private IEnumerator Start()
    {
        IEnumerator test = RunTest();
        while (true)
        {
            bool more = false; Exception failure = null;
            try { more = test.MoveNext(); } catch (Exception error) { failure = error; }
            if (failure != null) { Debug.LogError("VILLA TAB FAIL: " + failure); NeonVillaTabTargetValidation.Finish(false); yield break; }
            if (!more) yield break;
            yield return test.Current;
        }
    }
    private IEnumerator RunTest()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) && NeonSaveSystem.IsDiagnosticRun,
              "isolated preferences/save suppression missing");
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var selection = FindFirstObjectByType<VillaVehicleSelection>();
        var menu = FindFirstObjectByType<GarageVehicleUI>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        Check(walker != null && selection != null && menu != null && transition != null && car != null, "garage systems missing");
        Check(collection != null, "garage collection missing");
        foreach (string id in Ids) Check(collection.TryAddOwnedVehicle(id), "isolated test model unavailable: " + id);
        Check(transition.EnterVilla() && walker.IsOnFoot && selection.ActiveVehicleId == "bmw", "isolated garage setup failed");
        var exit = typeof(GarageFirstPerson).GetMethod("ExitCar", BindingFlags.Instance | BindingFlags.NonPublic);
        Check(exit != null, "normal exit method missing");
        yield return null;
        foreach (string id in Ids)
        {
            Check(walker.IsOnFoot && selection.ActiveVehicleId != id, id + ": expected parked owned target");
            var display = GameObject.Find("Villa parked - " + id);
            var box = display != null ? display.GetComponent<BoxCollider>() : null;
            Check(box != null, id + ": parked owned vehicle collider missing");
            Vector3 target = box.bounds.center;
            Move(walker, display.transform.position + display.transform.rotation * new Vector3(0f, .06f, 4f));
            Aim(walker, target);
            Check(!walker.TryGetAimedVehicle(out _) && !walker.TryOpenAimedVehicle() && !menu.IsOpen,
                  id + ": an out-of-reach car was selectable");
            Move(walker, display.transform.position + display.transform.rotation * new Vector3(0f, .06f, 2.7f));
            Aim(walker, target);
            Check(walker.TryGetAimedVehicle(out string aimed) && aimed == id, id + ": camera did not identify correct vehicle");
            string before = selection.ActiveVehicleId; Vector3 beforePosition = car.transform.position;
            Check(walker.TryOpenAimedVehicle() && menu.IsOpen && menu.SelectedVehicleId == id && selection.ActiveVehicleId == before,
                  id + ": preview failed or changed active car");
            Check(!walker.TryOpenAimedVehicle() && menu.SelectedVehicleId == id, id + ": duplicate selection accepted while menu open");
            menu.Close();
            Check(!menu.IsOpen && selection.ActiveVehicleId == before && Vector3.Distance(car.transform.position, beforePosition) < .01f,
                  id + ": cancelling preview changed active identity or position");
            Check(walker.TryOpenAimedVehicle() && menu.SelectedVehicleId == id, id + ": preview did not reopen");
            menu.PerformAction(0);
            Check(!walker.IsOnFoot && transition.InVilla && selection.ActiveVehicleId == id && !walker.TryOpenAimedVehicle(),
                  id + ": entry failed or selection allowed while driving");
            yield return null;
            NeonVillaParkingAssertions.Verify(selection, id);
            exit.Invoke(walker, null);
            Check(walker.IsOnFoot, id + ": could not exit parked car");
            yield return null;
            Debug.Log("VILLA TAB MODEL API PASS: " + id + "; 3m range, targeted preview, cancel identity, entry and no duplicate");
        }
        Debug.Log("VILLA TAB TARGET PASS: six isolated test-owned models; target-only API, distance, immediate selection, repeat guard, entry and driving guard. Setup and calls simulated; no physical TAB/Escape or manual driving test.");
        NeonVillaTabTargetValidation.Finish(true);
    }
}

// Keep test expectations aligned with the actual owned, available collection,
// including new models, while independently checking the displayed objects.
internal static class NeonVillaParkingAssertions
{
    internal static void Verify(VillaVehicleSelection selection, string context)
    {
        var collection = UnityEngine.Object.FindFirstObjectByType<GarageVehicleCollection>();
        if (collection == null || selection == null)
            throw new InvalidOperationException(context + ": vehicle collection or selection missing");
        var available = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in collection.OwnedVehicleIds)
        {
            if (string.IsNullOrEmpty(id)) continue;
            string resource = id == "bmw_m4_f82" ? "bmw_m4_f82_vorsteiner" : id;
            if (id == "bmw" || Resources.Load<GameObject>("GarageVehicles/" + resource) != null)
                available.Add(id);
        }
        if (!available.Contains(selection.ActiveVehicleId))
            throw new InvalidOperationException(context + ": active vehicle is not available in the collection");
        int expected = Mathf.Min(available.Count, VillaInteriorEnvironment.ParkingPlaces.Length) - 1;
        if (selection.ParkedCount != expected)
            throw new InvalidOperationException(context + ": parked count=" + selection.ParkedCount + ", expected=" + expected);
        if (UnityEngine.Object.FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None).Length != 1)
            throw new InvalidOperationException(context + ": expected exactly one active car controller");

        const string prefix = "Villa parked - ";
        var displayed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var transform in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (!transform.name.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string id = transform.name.Substring(prefix.Length);
            if (id == selection.ActiveVehicleId)
                throw new InvalidOperationException(context + ": active vehicle has a parked duplicate: " + id);
            if (!available.Contains(id))
                throw new InvalidOperationException(context + ": parked vehicle is not owned and available: " + id);
            if (!displayed.Add(id))
                throw new InvalidOperationException(context + ": duplicate parked vehicle: " + id);
        }
        if (displayed.Count != expected)
            throw new InvalidOperationException(context + ": visible parked objects=" + displayed.Count + ", expected=" + expected);
    }
}
#endif
