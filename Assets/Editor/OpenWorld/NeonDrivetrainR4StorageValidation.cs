#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PlayerPrefs = NeonEditorTestPlayerPrefs;

// Real workshop/profile/save paths with the existing empty in-memory test prefs.
// No user save files are opened. This checks storage and driven flags, not handling.
[InitializeOnLoad]
public static class NeonDrivetrainR4StorageValidation
{
    private const string Flag = "NeonDrivetrainR4StorageValidation.Running";
    static NeonDrivetrainR4StorageValidation() { EditorApplication.playModeStateChanged += Changed; }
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
            Debug.LogError("R4 STORAGE NOT STARTED: " + ex);
            if (SessionState.GetBool(Flag, false)) NeonPhase5AIsolatedPrefs.End(Flag);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP R4 drivetrain storage validation").AddComponent<NeonDrivetrainR4StorageRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    internal static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

[DefaultExecutionOrder(20000)]
public sealed class NeonDrivetrainR4StorageRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string ProfilePrefix = "NeonDistrict.Workshop.Profile.v1.";
    private const string UpgradePrefix = "NeonDistrict.VehicleTuning.";
    private static readonly string[] Vehicles = { "bmw_m4_f82", "bmw", "c63_coupe", "bmw_m4_g82" };
    private PrototypeCarController car;
    private NeonTuningProfile profile;
    private VillaVehicleSelection selection;
    private Rigidbody body;
    private bool done;
    private double began;
    private int checks;
    private float oldScale;

    private IEnumerator Start()
    {
        oldScale = Time.timeScale; began = EditorApplication.timeSinceStartup;
        DontDestroyOnLoad(gameObject);
        var stack = new Stack<IEnumerator>(); stack.Push(Suite());
        while (stack.Count > 0 && !done)
        {
            object wait = null; bool advanced = false; Exception failure = null;
            try
            {
                IEnumerator step = stack.Peek(); advanced = step.MoveNext();
                if (advanced) wait = step.Current; else { (step as IDisposable)?.Dispose(); stack.Pop(); }
            }
            catch (Exception ex) { failure = ex; }
            if (failure != null) { Finish(false, failure.ToString()); yield break; }
            if (!advanced) continue;
            if (wait is IEnumerator nested) { stack.Push(nested); continue; }
            yield return wait;
        }
        if (!done) Finish(true, checks + " checks; all four vehicles RWD/AWD/RWD, preview/cancel, independent profiles, serialized snapshots, real scene reload, legacy25/defaults and invalid values; actual driven flags after FixedUpdate; no user save files, no manual/UI/handling acceptance");
    }
    private IEnumerator Suite()
    {
        yield return null; yield return null; yield return null;
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preferences are not isolated");
        PlayerPrefs.SetString("NeonDistrict.Garage.OwnedVehicles.v1", "{\"vehicleIds\":[\"bmw\",\"c63_coupe\",\"bmw_m4_f82\",\"bmw_m4_g82\"]}");
        PlayerPrefs.SetInt(NeonSaveSystem.TrialBestKey, 54321);
        foreach (string id in Vehicles)
        {
            Check(!PlayerPrefs.HasKey(Key(id)), "test did not start with absent drivetrain preferences: " + id);
            PlayerPrefs.SetInt(ProfilePrefix + id + ".16", 1);
            PlayerPrefs.SetInt(UpgradePrefix + "TurboWhistle." + id, 1);
            PlayerPrefs.SetInt(NeonRidgeSession.RecordPrefix + id + ".lap", 65432);
        }
        Bind();
        foreach (string id in Vehicles)
        {
            yield return Select(id);
            Check(profile.Categories.Length == NeonTuningProfile.CategoryCount && profile.Available(25) && profile.MaxLevel(25) == 1,
                "drivetrain category contract: " + id);
            Check(profile.SavedDrivetrain == PrototypeCarController.StockDrivetrainForVehicle(id), "absent preference did not use stock: " + id);
            CheckDrive(PrototypeCarController.StockDrivetrainForVehicle(id));
            Dictionary<string, string> others = OtherProfiles(id);
            // Cancel a still-pending request in the same frame as well as an
            // applied preview; neither path may leave AWD flags or save state.
            profile.BeginPreview(); Preview(PrototypeCarController.DrivetrainMode.Awd); profile.Cancel();
            Check(car.RequestedDrivetrain == PrototypeCarController.StockDrivetrainForVehicle(id) && !car.DrivetrainChangePending,
                "same-frame cancel retained a queued conversion: " + id);
            profile.BeginPreview(); Preview(PrototypeCarController.DrivetrainMode.Awd);
            Check(!PlayerPrefs.HasKey(Key(id)) && profile.SavedDrivetrain == PrototypeCarController.StockDrivetrainForVehicle(id), "preview saved before confirmation: " + id);
            yield return Applied(PrototypeCarController.DrivetrainMode.Awd);
            profile.Cancel();
            yield return Applied(PrototypeCarController.StockDrivetrainForVehicle(id));
            Check(!PlayerPrefs.HasKey(Key(id)), "cancel created a drivetrain preference: " + id);
            Confirm(PrototypeCarController.DrivetrainMode.Awd);
            yield return Applied(PrototypeCarController.DrivetrainMode.Awd);
            CheckOtherProfiles(others);
            object roundtrip = CopySnapshot(Capture());
            Check(Valid(roundtrip), "new 26-category snapshot rejected: " + id);
            Confirm(PrototypeCarController.DrivetrainMode.Rwd);
            yield return Applied(PrototypeCarController.DrivetrainMode.Rwd);
            Restore(roundtrip); ReloadProfile();
            yield return Applied(PrototypeCarController.DrivetrainMode.Awd);
            Check(profile.SavedDrivetrain == PrototypeCarController.DrivetrainMode.Awd && PlayerPrefs.GetInt(Key(id), -1) == 1,
                "serialized AWD snapshot did not restore: " + id);
            Confirm(PrototypeCarController.DrivetrainMode.Rwd);
            yield return Applied(PrototypeCarController.DrivetrainMode.Rwd);
            Check(PlayerPrefs.GetInt(Key(id), -1) == 0, "RWD return not persisted: " + id);
            CheckOtherProfiles(others);
            // Leave a distinct, saved AWD conversion for the real scene reload.
            Confirm(PrototypeCarController.DrivetrainMode.Awd);
            yield return Applied(PrototypeCarController.DrivetrainMode.Awd);
            Debug.Log("R4 STORAGE VEHICLE PASS: " + id + " preview/cancel and RWD/AWD/RWD/AWD; other-car profiles unchanged");
        }
        object savedAll = CopySnapshot(Capture());
        Check(Valid(savedAll), "all-car snapshot rejected");
        CheckProtectedPreferences();
        // A second scene constructs new controllers/profiles from the same store.
        AsyncOperation reload = SceneManager.LoadSceneAsync(NeonOpenWorldEditor.ScenePath, LoadSceneMode.Single);
        Check(reload != null, "scene reload not started");
        while (!reload.isDone) yield return null;
        yield return null; yield return null; yield return null;
        Bind();
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preference isolation lost on scene reload");
        Check(FindFirstObjectByType<NeonSaveSystem>() != null, "save service missing after real scene reload");
        Check(FindObjectsByType<NeonSaveSystem>(FindObjectsSortMode.None).Length == 1, "duplicate save services after scene reload");
        foreach (string id in Vehicles)
        {
            yield return Select(id);
            Check(profile.SavedDrivetrain == PrototypeCarController.DrivetrainMode.Awd, "AWD lost after scene reload: " + id);
            yield return Applied(PrototypeCarController.DrivetrainMode.Awd);
            Confirm(PrototypeCarController.DrivetrainMode.Rwd);
            yield return Applied(PrototypeCarController.DrivetrainMode.Rwd);
        }
        // Reject invalid drivetrain values and duplicate keys before any restore.
        foreach (int invalid in new[] { -1, 2 })
        {
            object bad = CopySnapshot(savedAll); SetFirstDriveValue(bad, invalid);
            Check(!Valid(bad), "invalid drivetrain value accepted: " + invalid);
        }
        object duplicate = CopySnapshot(savedAll);
        IList duplicateEntries = Entries(duplicate); duplicateEntries.Add(FindDriveEntry(duplicate));
        Check(!Valid(duplicate), "duplicate drivetrain key accepted");
        // Earlier snapshots omit only the new category. Loading one must reset
        // later live AWD choices to stock and retain older tuning/audio/records.
        object legacy = CopySnapshot(savedAll); IList entries = Entries(legacy);
        for (int i = entries.Count - 1; i >= 0; i--) if (IsDriveEntry(entries[i])) entries.RemoveAt(i);
        Check(Valid(legacy), "old 25-category v1 snapshot rejected");
        Restore(CopySnapshot(savedAll));
        foreach (string id in Vehicles) Check(PlayerPrefs.GetInt(Key(id), -1) == 1, "new AWD snapshot missing car: " + id);
        Restore(CopySnapshot(legacy));
        foreach (string id in Vehicles)
        {
            Check(!PlayerPrefs.HasKey(Key(id)), "old snapshot inherited newer AWD: " + id);
            yield return Select(id);
            yield return Applied(PrototypeCarController.StockDrivetrainForVehicle(id));
            Check(profile.GetLevel(16) == 1, "old profile tuning lost: " + id);
        }
        CheckProtectedPreferences();
        // Fail closed before calling either real-save API if isolation was lost.
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preference isolation lost before save guard checks");
        var save = FindFirstObjectByType<NeonSaveSystem>();
        Check(save != null && NeonSaveSystem.Instance == save, "save service/Instance missing after reload");
        Check(!save.TrySave(out string saveMessage), "isolated TrySave was not blocked");
        Check(!save.TryLoad(out string loadMessage), "isolated TryLoad was not blocked");
        Check(!save.HasValidSave, "isolated HasValidSave accessed a real save");
        Debug.Log("R4 STORAGE ISOLATION: memoryPrefs=True saveServices=1 TrySave=False (" + saveMessage +
            ") TryLoad=False (" + loadMessage + ") HasValidSave=False; no persistent save file opened");
    }
    private void Bind()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        Check(car != null, "controller missing");
        body = car.GetComponent<Rigidbody>(); profile = car.GetComponent<NeonTuningProfile>(); selection = car.GetComponent<VillaVehicleSelection>();
        Check(body != null && profile != null && selection != null, "workshop components missing");
        Check(car.enabled && !NeonPauseMenu.IsPaused, "vehicle suspended");
        Time.timeScale = 1f;
        car.ClearDriverInput(); car.EngineRunning = false;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.constraints = RigidbodyConstraints.FreezeAll;
    }
    private IEnumerator Select(string id)
    {
        MethodInfo select = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private, null, new[] { typeof(string), typeof(bool) }, null);
        bool success;
        if (select != null) success = (bool)select.Invoke(selection, new object[] { id, false });
        else
        {
            select = typeof(VillaVehicleSelection).GetMethod("ApplyModel", Private, null, new[] { typeof(string) }, null);
            Check(select != null, "vehicle selection method missing");
            success = (bool)select.Invoke(selection, new object[] { id });
        }
        Check(success && selection.ActiveVehicleId == id, "actual vehicle selection failed: " + id);
        car.ResetDrivetrainForVehicleSelection(); car.EngineRunning = false; car.ClearDriverInput();
        ReloadProfile();
        yield return null; yield return null;
        yield return new WaitForFixedUpdate(); yield return null;
        Check(profile.VehicleId == id, "profile did not follow vehicle: " + id);
    }
    private void ReloadProfile()
    {
        MethodInfo load = typeof(NeonTuningProfile).GetMethod("LoadVehicle", Private);
        Check(load != null, "profile load method missing"); load.Invoke(profile, null);
    }
    private void Confirm(PrototypeCarController.DrivetrainMode mode)
    {
        profile.BeginPreview(); Preview(mode); profile.Commit();
        Check(PlayerPrefs.GetInt(Key(profile.VehicleId), -1) == (int)mode && profile.SavedDrivetrain == mode,
            "confirmed drivetrain not saved: " + profile.VehicleId);
    }
    private void Preview(PrototypeCarController.DrivetrainMode mode)
    {
        var applied = car.CurrentDrivetrain;
        long physicsStep = car.PhysicsStepIndex;
        var driven = new bool[car.wheels.Length];
        for (int i = 0; i < driven.Length; i++) driven[i] = car.wheels[i].driven;
        profile.SetPreviewLevel(25, (int)mode);
        Check(car.RequestedDrivetrain == mode && car.CurrentDrivetrain == applied && car.PhysicsStepIndex == physicsStep,
            "workshop changed the applied drivetrain outside FixedUpdate");
        for (int i = 0; i < driven.Length; i++)
            Check(car.wheels[i].driven == driven[i], "workshop changed a driven flag synchronously");
    }
    private IEnumerator Applied(PrototypeCarController.DrivetrainMode mode)
    {
        Check(car.RequestedDrivetrain == mode, "workshop did not request expected drivetrain: " + mode);
        for (int attempt = 0; attempt < 10 && (car.DrivetrainChangePending || car.CurrentDrivetrain != mode); attempt++)
        { yield return new WaitForFixedUpdate(); yield return null; }
        CheckDrive(mode);
    }
    private void CheckDrive(PrototypeCarController.DrivetrainMode mode)
    {
        Check(car.CurrentDrivetrain == mode && !car.DrivetrainChangePending, "queued drivetrain did not reach a safe FixedUpdate: " + mode);
        Check(Mathf.Abs(car.FrontDriveFraction - (mode == PrototypeCarController.DrivetrainMode.Awd ? .3f : 0f)) < .0001f,
            "front torque fraction incorrect: " + mode);
        int front = 0, rear = 0;
        foreach (var wheel in car.wheels)
        {
            Check(wheel != null && wheel.collider != null, "wheel missing");
            if (wheel.steering) { front++; Check(wheel.driven == (mode == PrototypeCarController.DrivetrainMode.Awd), "front driven flag incorrect"); }
            else { rear++; Check(wheel.driven, "rear driven flag incorrect"); }
        }
        Check(front == 2 && rear == 2, "actual axle configuration incomplete");
    }
    private static string Key(string id) { return ProfilePrefix + id + ".25"; }
    private Dictionary<string, string> OtherProfiles(string selected)
    {
        var result = new Dictionary<string, string>();
        foreach (string id in Vehicles) if (id != selected)
            for (int i = 0; i < NeonTuningProfile.CategoryCount; i++)
            {
                string key = ProfilePrefix + id + "." + i;
                result[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key).ToString() : "absent";
            }
        return result;
    }
    private void CheckOtherProfiles(Dictionary<string, string> expected)
    {
        foreach (var pair in expected)
            Check(pair.Value == (PlayerPrefs.HasKey(pair.Key) ? PlayerPrefs.GetInt(pair.Key).ToString() : "absent"), "another vehicle profile changed: " + pair.Key);
    }
    private void CheckProtectedPreferences()
    {
        Check(PlayerPrefs.GetInt(NeonSaveSystem.TrialBestKey) == 54321, "time-trial record lost");
        foreach (string id in Vehicles)
        {
            Check(PlayerPrefs.GetInt(UpgradePrefix + "TurboWhistle." + id) == 1, "turbo whistle preference lost: " + id);
            Check(PlayerPrefs.GetInt(NeonRidgeSession.RecordPrefix + id + ".lap") == 65432, "Ridge record lost: " + id);
        }
    }
    private object Capture()
    {
        var save = FindFirstObjectByType<NeonSaveSystem>(); Check(save != null, "save system missing");
        typeof(NeonSaveSystem).GetMethod("CacheReferences", Private).Invoke(save, null);
        return typeof(NeonSaveSystem).GetMethod("Capture", Private).Invoke(save, null);
    }
    private static object CopySnapshot(object snapshot) { return JsonUtility.FromJson(JsonUtility.ToJson(snapshot), snapshot.GetType()); }
    private static bool Valid(object snapshot)
    { return (bool)typeof(NeonSaveSystem).GetMethod("Validate", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new[] { snapshot }); }
    private void Restore(object snapshot)
    {
        object[] args = { snapshot, false, null };
        Check((bool)typeof(NeonSaveSystem).GetMethod("ApplySnapshot", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args), "snapshot apply rejected: " + args[2]);
    }
    private static IList Entries(object snapshot) { return (IList)snapshot.GetType().GetField("integers").GetValue(snapshot); }
    private static bool IsDriveEntry(object entry)
    {
        string key = (string)entry.GetType().GetField("key").GetValue(entry);
        return key.StartsWith(ProfilePrefix, StringComparison.Ordinal) && key.EndsWith(".25", StringComparison.Ordinal);
    }
    private static object FindDriveEntry(object snapshot)
    {
        foreach (object entry in Entries(snapshot)) if (IsDriveEntry(entry)) return entry;
        throw new InvalidOperationException("snapshot lacks drivetrain entries");
    }
    private static void SetFirstDriveValue(object snapshot, int value)
    { object entry = FindDriveEntry(snapshot); entry.GetType().GetField("value").SetValue(entry, value); }
    private void Check(bool pass, string detail) { checks++; if (!pass) throw new InvalidOperationException(detail); }
    private void Update() { if (!done && EditorApplication.timeSinceStartup - began > 120d) Finish(false, "wall-clock timeout"); }
    private void Finish(bool pass, string detail)
    {
        if (done) return; done = true; Time.timeScale = oldScale;
        if (pass) Debug.Log("R4 STORAGE PASS: " + detail); else Debug.LogError("R4 STORAGE FAIL: " + detail);
        NeonDrivetrainR4StorageValidation.Finish(pass);
    }
}
#endif
