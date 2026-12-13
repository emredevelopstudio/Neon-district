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

// Exercises the real profile and in-memory snapshot paths, not vehicle performance.
// The isolated preference store prevents touching real player preferences or saves.
[InitializeOnLoad]
public static class NeonElitePartsStorageValidation
{
    private const string Flag = "NeonElitePartsStorageValidation.Running";
    static NeonElitePartsStorageValidation() { EditorApplication.playModeStateChanged += Changed; }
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
            Debug.LogError("ELITE PARTS STORAGE NOT STARTED: " + ex);
            if (SessionState.GetBool(Flag, false)) NeonPhase5AIsolatedPrefs.End(Flag);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP elite parts storage validation").AddComponent<NeonElitePartsStorageRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    internal static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

[DefaultExecutionOrder(20000)]
public sealed class NeonElitePartsStorageRunner : MonoBehaviour
{
    private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    private const string Prefix = "NeonDistrict.Workshop.Profile.v1.";
    private static readonly string[] Vehicles = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    private static readonly int[] Parts = { 26, 27, 28, 29, 30 };
    private static readonly int[] EngineParts = { 16, 17, 18, 24, 26, 27, 28, 29, 30 };
    private PrototypeCarController car;
    private NeonTuningProfile profile;
    private VillaVehicleSelection selection;
    private bool done;
    private int checks;
    private double began;
    private float oldScale;

    private IEnumerator Start()
    {
        oldScale = Time.timeScale;
        began = EditorApplication.timeSinceStartup;
        DontDestroyOnLoad(gameObject);
        var stack = new Stack<IEnumerator>();
        stack.Push(Suite());
        while (stack.Count > 0 && !done)
        {
            object wait = null; bool advanced = false; Exception failure = null;
            try
            {
                IEnumerator step = stack.Peek();
                advanced = step.MoveNext();
                if (advanced) wait = step.Current;
                else { (step as IDisposable)?.Dispose(); stack.Pop(); }
            }
            catch (Exception ex) { failure = ex; }
            if (failure != null) { Finish(false, failure.ToString()); yield break; }
            if (!advanced) continue;
            if (wait is IEnumerator nested) { stack.Push(nested); continue; }
            yield return wait;
        }
        if (!done) Finish(true, checks + " checks: all vehicles and new parts, preview/cancel/commit, " +
            "serialized snapshot roundtrip and old snapshot restore; isolated prefs; no driving or UI acceptance");
    }

    private IEnumerator Suite()
    {
        yield return null; yield return null; yield return null;
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preferences are not isolated");
        PlayerPrefs.SetString("NeonDistrict.Garage.OwnedVehicles.v1",
            "{\"vehicleIds\":[\"bmw\",\"c63_coupe\",\"bmw_m4_f82\",\"bmw_m4_g82\"]}");
        foreach (string id in Vehicles) PlayerPrefs.SetInt(Key(id, 16), 1);
        car = FindFirstObjectByType<PrototypeCarController>();
        Check(car != null, "controller missing");
        profile = car.GetComponent<NeonTuningProfile>();
        selection = car.GetComponent<VillaVehicleSelection>();
        Rigidbody body = car.GetComponent<Rigidbody>();
        Check(profile != null && selection != null && body != null, "profile, selection or rigidbody missing");
        car.ClearDriverInput(); car.EngineRunning = false;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.constraints = RigidbodyConstraints.FreezeAll;
        Time.timeScale = 1f;

        foreach (string id in Vehicles)
        {
            yield return Select(id);
            Check(profile.Categories.Length == NeonTuningProfile.CategoryCount && NeonTuningProfile.CategoryCount == 31,
                id + ": category count changed");
            string baselineKey = Prefix + id + NeonTuningProfile.PowertrainBaselineSuffix;
            Check(!profile.SavedPowertrainMigrated && !profile.CurrentPowertrainMigrated && !PlayerPrefs.HasKey(baselineKey),
                id + ": untouched legacy build was migrated");
            PowertrainMetrics legacy = car.AppliedPowertrain;
            Check(legacy.IsLegacy, id + ": untouched build is not using legacy powertrain");
            profile.BeginPreview(); profile.SetPreviewLevel(26, 1);
            Check(profile.CurrentPowertrainMigrated && !profile.SavedPowertrainMigrated && !PlayerPrefs.HasKey(baselineKey),
                id + ": first preview wrote migration state");
            PowertrainMetrics migratedPreview = car.PreviewPowertrain(profile.BuildPowertrainSetup(false));
            Check(migratedPreview.HasLegacyBaseline, id + ": migrated preview lost the legacy baseline");
            for (int sample = 1; sample <= 20; sample++)
            {
                float rpm = legacy.RedlineRpm * sample / 20f;
                Check(migratedPreview.TorqueNmAtRpm(rpm) + .001f >= legacy.TorqueNmAtRpm(rpm),
                    id + ": migration reduced legacy torque at " + rpm + " rpm");
            }
            profile.Cancel();
            Check(!profile.CurrentPowertrainMigrated && !profile.SavedPowertrainMigrated && !PlayerPrefs.HasKey(baselineKey),
                id + ": cancel retained migration");
            profile.BeginPreview(); profile.SetPreviewLevel(26, 1); profile.SetPreviewLevel(26, 0);
            Check(!profile.CurrentPowertrainMigrated && !PlayerPrefs.HasKey(baselineKey),
                id + ": reverting the part did not return to legacy preview");
            profile.Commit();
            Check(!profile.SavedPowertrainMigrated && !PlayerPrefs.HasKey(baselineKey),
                id + ": committing an unchanged build wrote a migration marker");
            foreach (int part in Parts)
            {
                Check(profile.Available(part) && profile.MaxLevel(part) == 4 && NeonTuningProfile.IsEngineCategory(part),
                    id + ": part unavailable or invalid: " + part);
                string key = Key(id, part);
                for (int next = 1; next <= 4; next++)
                {
                    int original = profile.GetSavedLevel(part);
                    bool existed = PlayerPrefs.HasKey(key);
                    int previousPreference = PlayerPrefs.GetInt(key, 0);
                    var otherLevels = new Dictionary<int, int>();
                    foreach (int other in Parts) if (other != part) otherLevels.Add(other, profile.GetSavedLevel(other));
                    profile.BeginPreview(); profile.SetPreviewLevel(part, next);
                    Check(profile.GetLevel(part) == next && profile.GetSavedLevel(part) == original,
                        id + ": preview changed saved value for part " + part);
                    Check(PlayerPrefs.HasKey(key) == existed && (!existed || PlayerPrefs.GetInt(key) == previousPreference),
                        id + ": preview wrote prefs for part " + part);
                    profile.Cancel();
                    Check(profile.GetLevel(part) == original && profile.GetSavedLevel(part) == original,
                        id + ": cancel failed for part " + part);
                    Check(PlayerPrefs.HasKey(key) == existed && (!existed || PlayerPrefs.GetInt(key) == previousPreference),
                        id + ": cancel wrote prefs for part " + part);
                    profile.BeginPreview(); profile.SetPreviewLevel(part, next); profile.Commit();
                    Check(profile.GetLevel(part) == next && profile.GetSavedLevel(part) == next && PlayerPrefs.GetInt(key, -1) == next,
                        id + ": commit failed for part " + part);
                    foreach (var other in otherLevels)
                        Check(profile.GetLevel(other.Key) == other.Value && profile.GetSavedLevel(other.Key) == other.Value,
                            id + ": changing part " + part + " altered part " + other.Key);
                }
                int vehicleLevel = Array.IndexOf(Vehicles, id) + 1;
                profile.BeginPreview(); profile.SetPreviewLevel(part, vehicleLevel); profile.Commit();
                Check(profile.GetSavedLevel(part) == vehicleLevel, id + ": distinct vehicle value not saved");
            }
            Check(profile.SavedPowertrainMigrated && PlayerPrefs.HasKey(baselineKey), id + ": committed migration marker missing");
            int baselineUnits = PlayerPrefs.GetInt(baselineKey, -1);
            Check(baselineUnits >= 0 && baselineUnits <= NeonTuningProfile.MaxPowertrainBaselineUnits, id + ": baseline out of range");
            yield return new WaitForFixedUpdate(); yield return null;
            Check(car.AppliedPowertrainSetup.HasValue && !car.PowertrainChangePending,
                id + ": committed setup was not applied at a physics boundary");
            object snapshot = Copy(Capture());
            Check(Valid(snapshot), id + ": current snapshot rejected");
            profile.BeginPreview();
            foreach (int part in Parts) profile.SetPreviewLevel(part, 0);
            profile.Commit();
            foreach (int part in Parts) Check(PlayerPrefs.GetInt(Key(id, part), -1) == 0, id + ": mutation failed");
            Restore(snapshot); ReloadProfile();
            Check(profile.SavedPowertrainMigrated && PlayerPrefs.GetInt(baselineKey, -1) == baselineUnits,
                id + ": snapshot lost the legacy baseline");
            foreach (int part in Parts)
            {
                int expected = Array.IndexOf(Vehicles, id) + 1;
                Check(profile.GetLevel(part) == expected && profile.GetSavedLevel(part) == expected &&
                    PlayerPrefs.GetInt(Key(id, part), -1) == expected, id + ": snapshot lost part " + part);
            }
            // Removing every engine part must remove the inherited power budget,
            // and reconstructing the saved build must recover that exact budget.
            float savedBaseline = profile.BuildPowertrainSetup(true).LegacyBaselineStage;
            Check(savedBaseline > 0f, id + ": stock-reset fixture lacks a nonzero legacy baseline");
            profile.BeginPreview();
            foreach (int part in EngineParts) profile.SetPreviewLevel(part, 0);
            CheckStockEngine(id);
            PowertrainSetup resetPreview = profile.BuildPowertrainSetup(false);
            yield return new WaitForFixedUpdate(); yield return null;
            Check(car.AppliedPowertrainSetup.HasValue && car.AppliedPowertrainSetup.Value.LegacyBaselineStage == 0f,
                id + ": stock reset was not applied to physics");
            foreach (int part in EngineParts) profile.SetPreviewLevel(part, profile.GetSavedLevel(part));
            Check(profile.BuildPowertrainSetup(false).LegacyBaselineStage == savedBaseline,
                id + ": returning to saved parts did not restore the saved baseline");
            profile.Cancel();
            // A comparison temporarily restores saved parts, then replays the
            // preview including metadata; the explicit reset must survive it.
            profile.BeginPreview();
            foreach (int part in EngineParts) profile.SetPreviewLevel(part, 0);
            Check(profile.RestorePowertrainPreviewState(resetPreview), id + ": reset preview metadata rejected");
            CheckStockEngine(id);
            profile.Cancel();
            Check(profile.BuildPowertrainSetup(false).LegacyBaselineStage == savedBaseline,
                id + ": cancel did not restore saved baseline");

            // A migrated legacy build can have every visible engine part at
            // stock while its old global upgrade still supplies a baseline.
            profile.BeginPreview();
            Check(profile.ResetEnginePreviewToStock(), id + ": explicit stock reset failed");
            profile.Commit();
            PlayerPrefs.SetInt(baselineKey, baselineUnits); ReloadProfile();
            Check(profile.BuildPowertrainSetup(true).LegacyBaselineStage > 0f,
                id + ": hidden-baseline reset fixture not created");
            profile.BeginPreview();
            Check(profile.ResetEnginePreviewToStock(), id + ": explicit hidden-baseline reset failed");
            CheckStockEngine(id);
            PowertrainSetup explicitReset = profile.BuildPowertrainSetup(false);
            profile.Cancel(); profile.BeginPreview();
            Check(profile.RestorePowertrainPreviewState(explicitReset), id + ": explicit reset was lost during comparison");
            CheckStockEngine(id);
            profile.Cancel();
            Check(profile.BuildPowertrainSetup(false).LegacyBaselineStage > 0f, id + ": explicit reset cancel lost saved basis");
            profile.BeginPreview(); Check(profile.ResetEnginePreviewToStock(), id + ": explicit stock reset failed on commit"); profile.Commit();
            Check(PlayerPrefs.GetInt(baselineKey, -1) == 0, id + ": committed stock reset retained old basis");
            yield return new WaitForFixedUpdate(); yield return null;
            Check(car.AppliedPowertrainSetup.HasValue && car.AppliedPowertrainSetup.Value.LegacyBaselineStage == 0f,
                id + ": committed stock reset did not reach physics");
            Restore(Copy(snapshot)); ReloadProfile();
            Debug.Log("ELITE PARTS STORAGE VEHICLE PASS: " + id);
        }

        object all = Copy(Capture());
        Check(Valid(all), "all-vehicle snapshot rejected");
        foreach (int invalid in new[] { -1, NeonTuningProfile.MaxPowertrainBaselineUnits + 1 })
        {
            object bad = Copy(all); bool found = false;
            foreach (object entry in Entries(bad))
            {
                string key = (string)entry.GetType().GetField("key").GetValue(entry);
                if (key != Prefix + Vehicles[0] + NeonTuningProfile.PowertrainBaselineSuffix) continue;
                entry.GetType().GetField("value").SetValue(entry, invalid); found = true; break;
            }
            Check(found && !Valid(bad), "invalid baseline was accepted: " + invalid);
        }
        foreach (string id in Vehicles) foreach (int part in Parts)
            Check(PlayerPrefs.GetInt(Key(id, part), -1) == Array.IndexOf(Vehicles, id) + 1,
                id + ": another vehicle changed stored part " + part);
        object old = Copy(all);
        IList entries = Entries(old);
        for (int i = entries.Count - 1; i >= 0; i--)
            if (IsNewPartEntry(entries[i])) entries.RemoveAt(i);
        Check(Valid(old), "older snapshot without categories 26–30 rejected");
        foreach (string id in Vehicles) foreach (int part in Parts)
            Check(PlayerPrefs.HasKey(Key(id, part)), "newer stored part missing before legacy restore");
        Restore(old);
        foreach (string id in Vehicles)
        {
            foreach (int part in Parts) Check(!PlayerPrefs.HasKey(Key(id, part)), id + ": old snapshot inherited part " + part);
            Check(!PlayerPrefs.HasKey(Prefix + id + NeonTuningProfile.PowertrainBaselineSuffix), id + ": old snapshot inherited migration marker");
            yield return Select(id);
            Check(!profile.SavedPowertrainMigrated, id + ": old snapshot did not restore legacy mode");
            Check(profile.GetLevel(16) == 1, id + ": old engine tuning lost during legacy restore");
            foreach (int part in Parts)
                Check(profile.GetLevel(part) == 0 && profile.GetSavedLevel(part) == 0, id + ": old snapshot did not default part " + part);
        }
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preference isolation lost");
        var save = FindFirstObjectByType<NeonSaveSystem>();
        Check(save != null && !save.TrySave(out _) && !save.TryLoad(out _) && !save.HasValidSave,
            "isolated save guard did not block real save access");
    }

    private IEnumerator Select(string id)
    {
        MethodInfo method = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", PrivateInstance, null,
            new[] { typeof(string), typeof(bool) }, null);
        bool success;
        if (method != null) success = (bool)method.Invoke(selection, new object[] { id, false });
        else
        {
            method = typeof(VillaVehicleSelection).GetMethod("ApplyModel", PrivateInstance, null, new[] { typeof(string) }, null);
            Check(method != null, "vehicle selection method missing");
            success = (bool)method.Invoke(selection, new object[] { id });
        }
        Check(success && selection.ActiveVehicleId == id, "vehicle selection failed: " + id);
        car.ResetDrivetrainForVehicleSelection(); car.ClearDriverInput(); car.EngineRunning = false;
        ReloadProfile();
        yield return null; yield return null;
        Check(profile.VehicleId == id, "profile did not follow vehicle: " + id);
    }
    private void ReloadProfile()
    {
        MethodInfo method = typeof(NeonTuningProfile).GetMethod("LoadVehicle", PrivateInstance);
        Check(method != null, "profile load method missing"); method.Invoke(profile, null);
    }
    private object Capture()
    {
        var save = FindFirstObjectByType<NeonSaveSystem>();
        Check(save != null, "save service missing");
        typeof(NeonSaveSystem).GetMethod("CacheReferences", PrivateInstance).Invoke(save, null);
        return typeof(NeonSaveSystem).GetMethod("Capture", PrivateInstance).Invoke(save, null);
    }
    private static object Copy(object snapshot) => JsonUtility.FromJson(JsonUtility.ToJson(snapshot), snapshot.GetType());
    private static bool Valid(object snapshot) =>
        (bool)typeof(NeonSaveSystem).GetMethod("Validate", PrivateStatic).Invoke(null, new[] { snapshot });
    private void Restore(object snapshot)
    {
        object[] args = { snapshot, false, null };
        Check((bool)typeof(NeonSaveSystem).GetMethod("ApplySnapshot", PrivateStatic).Invoke(null, args),
            "snapshot restore rejected: " + args[2]);
    }
    private static IList Entries(object snapshot) => (IList)snapshot.GetType().GetField("integers").GetValue(snapshot);
    private static bool IsNewPartEntry(object entry)
    {
        string key = (string)entry.GetType().GetField("key").GetValue(entry);
        if (!key.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        if (key.EndsWith(NeonTuningProfile.PowertrainBaselineSuffix, StringComparison.Ordinal)) return true;
        foreach (int part in Parts) if (key.EndsWith("." + part, StringComparison.Ordinal)) return true;
        return false;
    }
    private void CheckStockEngine(string id)
    {
        PowertrainSetup actual = profile.BuildPowertrainSetup(false);
        Check(actual.PreserveLegacyBudget && actual.LegacyBaselineStage == 0f, id + ": stock build retained legacy budget");
        foreach (int part in EngineParts) Check(profile.GetLevel(part) == 0, id + ": engine part remains installed: " + part);
        PowertrainSetup stock = new PowertrainSetup(id, 0);
        stock.Transmission = actual.Transmission;
        PowertrainMetrics actualMetrics = car.PreviewPowertrain(actual), stockMetrics = car.PreviewPowertrain(stock);
        for (int sample = 1; sample <= 20; sample++)
        {
            float rpm = stockMetrics.RedlineRpm * sample / 20f;
            Check(Mathf.Abs(actualMetrics.TorqueNmAtRpm(rpm) - stockMetrics.TorqueNmAtRpm(rpm)) < .001f,
                id + ": stock rebuild differs at " + rpm + " rpm");
        }
    }
    private static string Key(string id, int part) => Prefix + id + "." + part;
    private void Check(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    private void Update() { if (!done && EditorApplication.timeSinceStartup - began > 120d) Finish(false, "wall-clock timeout"); }
    private void Finish(bool pass, string message)
    {
        if (done) return;
        done = true; Time.timeScale = oldScale;
        if (pass) Debug.Log("ELITE PARTS STORAGE PASS: " + message);
        else Debug.LogError("ELITE PARTS STORAGE FAIL: " + message);
        NeonElitePartsStorageValidation.Finish(pass);
    }
}
#endif
