#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Run in batch mode with -executeMethod NeonVehicleMenuValidation.Run (no -quit).
// This checks the same interaction APIs used by the menu; it is not a visual
// or physical keyboard/mouse test. PlayerPrefs are restored before exit.
[InitializeOnLoad]
public static class NeonVehicleMenuValidation
{
    private const string Flag = "NeonVehicleMenuValidation.Running";
    private const string Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string Active = "NeonDistrict.Garage.ActiveVehicle.v1";
    private static readonly string[] Keys = { Owned, Active };

    static NeonVehicleMenuValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        foreach (string key in Keys)
        {
            SessionState.SetBool(Flag + ".Had." + key, PlayerPrefs.HasKey(key));
            SessionState.SetString(Flag + ".Value." + key, PlayerPrefs.GetString(key, ""));
        }
        PlayerPrefs.SetString(Owned, "{\"vehicleIds\":[\"bmw\",\"c63_coupe\"]}");
        PlayerPrefs.SetString(Active, "bmw");
        PlayerPrefs.Save();
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP vehicle menu validation").AddComponent<NeonVehicleMenuValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }

    public static void Restore()
    {
        if (!SessionState.GetBool(Flag, false)) return;
        foreach (string key in Keys)
        {
            if (SessionState.GetBool(Flag + ".Had." + key, false))
                PlayerPrefs.SetString(key, SessionState.GetString(Flag + ".Value." + key, ""));
            else PlayerPrefs.DeleteKey(key);
            SessionState.EraseString(Flag + ".Value." + key);
        }
        PlayerPrefs.Save();
        SessionState.SetBool(Flag, false);
    }
}

public sealed class NeonVehicleMenuValidationRunner : MonoBehaviour
{
    private bool done;
    private float started;

    private IEnumerator Start()
    {
        started = Time.realtimeSinceStartup;
        yield return null;
        yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var selection = FindFirstObjectByType<VillaVehicleSelection>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var workshop = FindFirstObjectByType<GarageWorkshopInteractions>();
        var menu = FindFirstObjectByType<GarageVehicleUI>();
        if (car == null || walker == null || selection == null || transition == null || workshop == null || menu == null)
        { Finish(false, "vehicle components missing"); yield break; }
        if (!transition.EnterVilla()) { Finish(false, "could not enter villa"); yield break; }
        yield return null;
        var character = walker.PlayerTransform != null ? walker.PlayerTransform.GetComponent<CharacterController>() : null;
        var body = car.GetComponent<Rigidbody>();
        if (!walker.IsOnFoot || character == null || body == null)
        { Finish(false, "walker or vehicle body missing"); yield break; }

        MoveWalker(character, body.position + new Vector3(1.9f, 0f, 0f));
        if (!selection.TryGetNearbyVehicle(out string nearby) || nearby != "bmw")
        { Finish(false, "active BMW not detected nearby: " + nearby); yield break; }
        if (!menu.TryOpen() || !menu.IsOpen || !walker.VehicleMenuOpen)
        { Finish(false, "menu did not open"); yield break; }
        var selectedAction = typeof(GarageVehicleUI).GetField("selectedAction", BindingFlags.Instance | BindingFlags.NonPublic);
        var moveSelection = typeof(GarageVehicleUI).GetMethod("MoveSelection", BindingFlags.Instance | BindingFlags.NonPublic);
        var closeFrame = typeof(GarageFirstPerson).GetField("vehicleMenuClosedFrame", BindingFlags.Instance | BindingFlags.NonPublic);
        if (selectedAction == null || moveSelection == null || closeFrame == null)
        { Finish(false, "menu navigation or close-frame guard missing"); yield break; }
        moveSelection.Invoke(menu, new object[] { 1 });
        if ((int)selectedAction.GetValue(menu) != 1)
        { Finish(false, "direct-drive action skipped"); yield break; }
        moveSelection.Invoke(menu, new object[] { 1 });
        if ((int)selectedAction.GetValue(menu) != 2)
        { Finish(false, "available BMW door action skipped"); yield break; }
        if (!workshop.DoorsAvailable) { Finish(false, "BMW doors unavailable"); yield break; }
        menu.PerformAction(2);
        if (!workshop.DoorsOpen)
        { Finish(false, "BMW doors did not open"); yield break; }
        menu.PerformAction(2);
        if (workshop.DoorsOpen)
        { Finish(false, "BMW doors did not close"); yield break; }
        menu.PerformAction(3);
        if (menu.IsOpen || walker.VehicleMenuOpen) { Finish(false, "menu did not close"); yield break; }
        if ((int)closeFrame.GetValue(walker) != Time.frameCount)
        { Finish(false, "menu close did not guard the current input frame"); yield break; }

        GameObject parked = GameObject.Find("Villa parked - c63_coupe");
        if (parked == null) { Finish(false, "parked C63 missing"); yield break; }
        MoveWalker(character, parked.transform.position + new Vector3(0f, .06f, 2.7f));
        if (!selection.TryGetNearbyVehicle(out nearby) || nearby != "c63_coupe")
        { Finish(false, "parked C63 not detected nearby: " + nearby); yield break; }
        if (!menu.TryOpen() || !menu.IsOpen || menu.SelectedVehicleId != "c63_coupe" || selection.ActiveVehicleId != "bmw")
        { Finish(false, "parked C63 preview changed the active BMW or selected the wrong target"); yield break; }
        moveSelection.Invoke(menu, new object[] { 1 });
        if ((int)selectedAction.GetValue(menu) != 1)
        { Finish(false, "navigation skipped C63 direct drive"); yield break; }
        moveSelection.Invoke(menu, new object[] { 1 });
        if ((int)selectedAction.GetValue(menu) != 3)
        { Finish(false, "navigation did not skip unavailable C63 doors"); yield break; }
        moveSelection.Invoke(menu, new object[] { -1 });
        if ((int)selectedAction.GetValue(menu) != 1)
        { Finish(false, "reverse navigation did not skip unavailable C63 doors"); yield break; }
        moveSelection.Invoke(menu, new object[] { -1 });
        if ((int)selectedAction.GetValue(menu) != 0)
        { Finish(false, "reverse navigation skipped C63 entry"); yield break; }
        yield return null;
        if (!selection.TryGetNearbyVehicle(out nearby) || nearby != "c63_coupe")
        { Finish(false, "selected C63 no longer detected: " + nearby); yield break; }
        menu.PerformAction(2);
        if (!workshop.DoorsAvailable || workshop.DoorsOpen)
        { Finish(false, "C63 preview unexpectedly operated the active BMW doors"); yield break; }
        menu.Close();
        if (selection.ActiveVehicleId != "bmw") { Finish(false, "cancel preview changed vehicle"); yield break; }
        MoveWalker(character, new Vector3(150f, VillaInteriorEnvironment.Level + .06f, 150f));
        if (selection.TryGetNearbyVehicle(out nearby) || menu.TryOpen() || walker.TryEnterNearbyVehicle() || workshop.TryToggleDoors())
        { Finish(false, "interaction allowed while far from a car"); yield break; }
        parked = GameObject.Find("Villa parked - c63_coupe");
        if (parked == null) { Finish(false, "C63 disappeared after cancelling preview"); yield break; }
        MoveWalker(character, parked.transform.position + new Vector3(0f, .06f, 2.7f));
        if (!menu.TryOpen() || menu.SelectedVehicleId != "c63_coupe") { Finish(false, "C63 menu did not reopen"); yield break; }
        menu.PerformAction(0);
        if (menu.IsOpen || walker.IsOnFoot || !car.enabled || selection.ActiveVehicleId != "c63_coupe")
        { Finish(false, "selected car could not be entered"); yield break; }
        Finish(true, "near and distant detection, active and parked selection, supported and unsupported doors, menu state and vehicle entry");
    }

    private static void MoveWalker(CharacterController character, Vector3 position)
    {
        character.enabled = false;
        character.transform.position = position;
        character.enabled = true;
        Physics.SyncTransforms();
    }

    private void Update()
    {
        if (!done && Time.realtimeSinceStartup - started > 120f) Finish(false, "validation timed out");
    }

    private void Finish(bool success, string detail)
    {
        if (done) return;
        done = true;
        NeonVehicleMenuValidation.Restore();
        Debug.Log("NEON VEHICLE MENU " + (success ? "PASS: " : "FAIL: ") + detail + "; action APIs, not a visual or physical input test");
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
