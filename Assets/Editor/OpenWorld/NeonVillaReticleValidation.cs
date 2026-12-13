#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated Playmode/API test: no physical mouse, keyboard, user save or driving.
[InitializeOnLoad]
public static class NeonVillaReticleValidation
{
    private const string Flag = "NeonVillaReticleValidation.Running";
    static NeonVillaReticleValidation() { EditorApplication.playModeStateChanged += Changed; }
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
            Debug.LogError("VILLA RETICLE NOT STARTED: " + error);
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
            new GameObject("TEMP reticle target validation").AddComponent<NeonVillaReticleValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonVillaReticleValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        IEnumerator test = RunTest();
        while (true)
        {
            bool more = false; Exception failure = null;
            try { more = test.MoveNext(); } catch (Exception error) { failure = error; }
            if (failure != null)
            {
                Debug.LogError("VILLA RETICLE FAIL: " + failure);
                NeonVillaReticleValidation.Finish(false);
                yield break;
            }
            if (!more) yield break;
            yield return test.Current;
        }
    }
    private static void Check(bool value, string reason)
    { if (!value) throw new InvalidOperationException(reason); }
    private static void MoveWalker(GarageFirstPerson walker, Vector3 p)
    {
        var controller = walker.PlayerTransform.GetComponent<CharacterController>();
        Check(controller != null, "walking controller missing");
        controller.enabled = false;
        walker.PlayerTransform.position = p;
        controller.enabled = true;
        Physics.SyncTransforms();
    }
    private static void Aim(GarageFirstPerson walker, Vector3 point)
    {
        Camera camera = walker.PlayerTransform.GetComponentInChildren<Camera>();
        Check(camera != null, "walking camera missing");
        camera.transform.LookAt(point);
        Physics.SyncTransforms();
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
        Check(walker != null && selection != null && menu != null && transition != null, "existing systems missing");
        Check(transition.EnterVilla() && walker.IsOnFoot, "could not enter garage on foot");
        yield return null;
        string originalId = selection.ActiveVehicleId;
        string targetId = originalId == "bmw" ? "c63_coupe" : "bmw";
        var target = GameObject.Find("Villa parked - " + targetId);
        Check(target != null && target.GetComponent<Collider>() != null, "test target unavailable");
        Vector3 original = selection.transform.position, other = target.transform.position;
        Vector3 midpoint = Vector3.Lerp(original, other, .46f);
        midpoint.y = VillaInteriorEnvironment.Level + .06f;
        MoveWalker(walker, midpoint);
        Check(selection.TryGetNearbyVehicle(out string nearest) && nearest == originalId, "test setup did not make active car nearest");
        Vector3 aimedPoint = target.GetComponent<Collider>().bounds.center;
        Aim(walker, aimedPoint);
        Check(walker.TryGetAimedVehicle(out string aimed) && aimed == targetId, "raycast did not identify the farther, aimed car");
        Camera view = walker.PlayerTransform.GetComponentInChildren<Camera>();
        var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blocker.name = "TEMP sightline wall";
        blocker.transform.position = Vector3.Lerp(view.transform.position, aimedPoint, .5f);
        blocker.transform.localScale = new Vector3(.32f, 3f, 3f);
        Physics.SyncTransforms();
        Check(!walker.TryGetAimedVehicle(out _) && !walker.TryOpenAimedVehicle() && !menu.IsOpen,
            "TAB target path selected a car through a wall");
        DestroyImmediate(blocker);
        Physics.SyncTransforms();
        Check(walker.TryOpenAimedVehicle() && menu.IsOpen && menu.SelectedVehicleId == targetId && selection.ActiveVehicleId == originalId,
            "aimed vehicle did not take priority or preview changed active vehicle");
        Check(!walker.TryOpenAimedVehicle() && menu.SelectedVehicleId == targetId,
            "repeated TAB target selection changed an already open menu");
        var exitBlocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        exitBlocker.name = "TEMP direct drive obstruction";
        exitBlocker.transform.position = new Vector3(-8.3f, 1.1f, 2f);
        exitBlocker.transform.localScale = new Vector3(1f, 1.5f, 1f);
        Physics.SyncTransforms();
        Vector3 beforeBlockedExit = selection.transform.position;
        Quaternion rotationBeforeBlockedExit = selection.transform.rotation;
        string savedBeforeBlockedExit = NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw");
        Vector3 parkedBeforeBlockedExit = target.transform.position;
        menu.PerformAction(1);
        Check(menu.IsOpen && menu.SelectedVehicleId == targetId && walker.IsOnFoot &&
              selection.ActiveVehicleId == originalId && !transition.IsDirectDrivePending &&
              selection.transform.position == beforeBlockedExit && selection.transform.rotation == rotationBeforeBlockedExit &&
              target != null && target.activeInHierarchy && target.transform.position == parkedBeforeBlockedExit &&
              NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw") == savedBeforeBlockedExit,
            "blocked direct exit changed active/saved vehicle, positions or preview");
        DestroyImmediate(exitBlocker);
        Physics.SyncTransforms();
        menu.PerformAction(0);
        Check(!walker.IsOnFoot && selection.ActiveVehicleId == targetId && transition.InVilla && !walker.TryOpenAimedVehicle(),
            "enter changed the aimed vehicle, exited the garage, or allowed selection while driving");
        var exit = typeof(GarageFirstPerson).GetMethod("ExitCar", BindingFlags.Instance | BindingFlags.NonPublic);
        Check(exit != null, "normal exit method missing");
        exit.Invoke(walker, null);
        Check(walker.IsOnFoot, "could not exit for direct-drive test");
        yield return null;
        target = GameObject.Find("Villa parked - " + originalId);
        Check(target != null && target.GetComponent<Collider>() != null, "original parked target unavailable");
        Vector3 active = selection.transform.position;
        midpoint = Vector3.Lerp(active, target.transform.position, .46f);
        midpoint.y = VillaInteriorEnvironment.Level + .06f;
        MoveWalker(walker, midpoint);
        Aim(walker, target.GetComponent<Collider>().bounds.center);
        Check(walker.TryGetAimedVehicle(out aimed) && aimed == originalId, "could not aim back at original car");
        Check(walker.TryOpenAimedVehicle() && menu.SelectedVehicleId == originalId && selection.ActiveVehicleId == targetId,
            "could not preview the aimed original vehicle without changing the active one");
        menu.PerformAction(1);
        Check(transition.IsDirectDrivePending && !walker.IsOnFoot && selection.ActiveVehicleId == originalId,
            "direct drive did not retain aimed vehicle identity");
        float deadline = Time.realtimeSinceStartup + 25f;
        while (transition.InVilla && Time.realtimeSinceStartup < deadline) yield return null;
        Check(!transition.InVilla && selection.ActiveVehicleId == originalId, "direct drive did not finish with aimed vehicle");
        Debug.Log("VILLA RETICLE PASS: aimed car wins over closer car, wall blocks ray, blocked exit preserves active and saved vehicle and positions, enter and automatic direct drive preserve aimed identity. Synthetic camera/controller positions and API actions; no physical input, manual viewing or driving.");
        NeonVillaReticleValidation.Finish(true);
    }
}
#endif
