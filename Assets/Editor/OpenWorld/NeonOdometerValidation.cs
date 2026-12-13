#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonOdometerValidation
{
    private const string Key = "NeonOdometerValidation.Running";
    static NeonOdometerValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Key);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception ex)
        {
            Debug.LogError("ODOMETER NOT STARTED " + ex);
            if (SessionState.GetBool(Key, false)) NeonPhase5AIsolatedPrefs.End(Key);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Odometer validation").AddComponent<NeonOdometerValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    public static void Finish(bool passed) { NeonPhase5AIsolatedPrefs.Complete(Key, passed); }
}

public sealed class NeonOdometerValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private IEnumerator Start()
    {
        var test = RunTest();
        while (true)
        {
            bool more = false; Exception failure = null;
            try { more = test.MoveNext(); } catch (Exception ex) { failure = ex; }
            if (failure != null) { Debug.LogError("ODOMETER FAIL " + failure); NeonOdometerValidation.Finish(false); yield break; }
            if (!more) yield break;
            yield return test.Current;
        }
    }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private IEnumerator RunTest()
    {
        yield return null; yield return null;
        var car = FindFirstObjectByType<PrototypeCarController>();
        Check(car != null, "car missing");
        var body = car.GetComponent<Rigidbody>(); body.isKinematic = true;
        var selection = car.GetComponent<VillaVehicleSelection>();
        var odometer = car.GetComponent<NeonVehicleOdometer>();
        Check(selection != null && odometer != null, "vehicle odometer not installed");
        odometer.enabled = false;
        var select = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
        var sample = typeof(NeonVehicleOdometer).GetMethod("Sample", Private);
        Action<Vector3, bool> point = (p, driving) => sample.Invoke(odometer, new object[] { p, 10f, .1f, driving });
        Check((bool)select.Invoke(selection, new object[] { "bmw", false }), "BMW selection failed");
        odometer.ReloadReadings();
        point(Vector3.zero, true);
        for (int i = 1; i <= 1000; i++) point(new Vector3(0, 0, i), true);
        for (int i = 1; i <= 125; i++) point(new Vector3(0, 0, 1000 - i), true);
        Check(Math.Abs(odometer.TotalKilometres - 1.125d) < .00001d, "forward/reverse route distance");
        point(new Vector3(0, 50, 875), true);
        point(new Vector3(5000, 50, 875), true);
        point(new Vector3(5100, 50, 875), false);
        point(new Vector3(5200, 50, 875), true);
        Check(Math.Abs(odometer.TotalKilometres - 1.125d) < .00001d, "teleport/pause/vertical movement added mileage");
        Check(odometer.DisplayText == "000001,1 km", "German LCD format");
        Check((bool)select.Invoke(selection, new object[] { "c63_coupe", false }), "C63 selection failed");
        point(Vector3.zero, true);
        for (int i = 1; i <= 250; i++) point(new Vector3(i, 0, 0), true);
        Check(Math.Abs(odometer.TotalKilometres - .25d) < .00001d, "second vehicle distance");
        Check((bool)select.Invoke(selection, new object[] { "bmw", false }), "BMW return failed");
        Check(Math.Abs(odometer.TotalKilometres - 1.125d) < .00001d, "vehicle switch lost reading");
        odometer.Flush(); odometer.ReloadReadings();
        Check(Math.Abs(odometer.TotalKilometres - 1.125d) < .00001d && Math.Abs(odometer.KilometresFor("c63_coupe") - .25d) < .00001d, "stored per-vehicle readings");
        ValidateSnapshots(odometer);
        Debug.Log("ODOMETER LOGIC PASS: forward/reverse, independent vehicles, teleports, monotonic old/missing/new snapshots, new-game preservation, backup recovery and stale-cache protection");
        odometer.Flush();
        Destroy(odometer); yield return null;
        odometer = car.gameObject.AddComponent<NeonVehicleOdometer>(); odometer.enabled = false;
        Check(odometer.TotalKilometres == 13d, "recreated odometer did not restore persisted mileage");

        foreach (string id in new[] { "bmw", "bmw_m4_f82", "bmw_m4_g82", "c63_coupe", "bugatti_chiron", "porsche_911_turbo_s", "bmw_m8_f92", "porsche_911_gt2_rs", "lamborghini_svj" })
        {
            NeonEditorTestPlayerPrefs.SetInt(NeonVehicleOdometer.KeyPrefix + id, id == "bmw" ? 13000 : 123456);
            odometer.ReloadReadings();
            Check((bool)select.Invoke(selection, new object[] { id, false }), "cockpit selection " + id);
            yield return null; yield return null;
            Check(car.transform.Find("Selected car - " + id).Find("Kilometerstand LCD") == null, "obsolete cockpit bar " + id);
            Check(odometer.DisplayText == (id == "bmw" ? "000013,0 km" : "000123,4 km"), "selected vehicle reading " + id);
            Check(car.GetComponent<PrototypeDrivingHUD>() != null, "shared driving HUD missing " + id);
        }
        Check((bool)select.Invoke(selection, new object[] { "bmw", false }), "BMW physics selection");
        NeonSaveSystem.Instance.EndSession();
        Check(!NeonSaveSystem.SessionRunning, "session-independent driving fixture");
        body.position = new Vector3(0, .8f, 200); body.rotation = Quaternion.identity;
        body.isKinematic = false; car.EngineRunning = false; car.ClearDriverInput();
        for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
        body.linearVelocity = Vector3.forward * 12f; body.WakeUp();
        odometer.enabled = true; odometer.ResetTracking();
        double beforeDistance = odometer.TotalKilometres;
        Vector3 startPosition = body.position;
        for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
        float actualMetres = Vector3.Distance(startPosition, body.position);
        double countedMetres = (odometer.TotalKilometres - beforeDistance) * 1000d;
        Check(countedMetres > 2d && Math.Abs(countedMetres - actualMetres) < .8d, "live physics distance mismatch: actual=" + actualMetres + ", counted=" + countedMetres);
        Debug.Log("ODOMETER PHYSICS PASS: save session inactive; open-world actual=" + actualMetres + "m, counted=" + countedMetres + "m");
        body.linearVelocity = Vector3.zero; body.isKinematic = true;

        var circuit = new GameObject("Odometer Suzuka test circuit").AddComponent<NeonSuzukaCircuit>(); circuit.Build();
        body.position = NeonSuzukaCircuit.Point(80f) + Vector3.up * .8f;
        body.rotation = Quaternion.LookRotation(NeonSuzukaCircuit.Forward(80f), Vector3.up);
        body.isKinematic = false; Physics.SyncTransforms(); odometer.ResetTracking();
        for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
        body.linearVelocity = NeonSuzukaCircuit.Forward(80f) * 12f; body.WakeUp();
        beforeDistance = odometer.TotalKilometres; startPosition = body.position;
        for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
        Vector3 trackDelta = body.position - startPosition; trackDelta.y = 0;
        actualMetres = trackDelta.magnitude; countedMetres = (odometer.TotalKilometres - beforeDistance) * 1000d;
        Check(countedMetres > 2d && Math.Abs(countedMetres - actualMetres) < 1d, "Suzuka mileage mismatch: actual=" + actualMetres + ", counted=" + countedMetres);
        Debug.Log("ODOMETER SUZUKA PASS: save session inactive; actual=" + actualMetres + "m, counted=" + countedMetres + "m");
        body.linearVelocity = Vector3.zero; body.isKinematic = true;
        typeof(NeonVehicleOdometer).GetField("nextFlush", Private).SetValue(odometer, Time.unscaledTime - 1f);
        yield return null;
        Check(NeonEditorTestPlayerPrefs.GetInt(NeonVehicleOdometer.KeyPrefix + "bmw") >= 13000 + 4, "driving mileage not persisted");
        Check(odometer.TotalKilometres * 1000d - NeonEditorTestPlayerPrefs.GetInt(NeonVehicleOdometer.KeyPrefix + "bmw") < 1.1d, "periodic persistence left the driving total unsaved");
        Debug.Log("ODOMETER PASS: lifetime mileage on all 10 cars; live open-world/Suzuka physics without a save session; reload/recreation/older saves/new game cannot decrease mileage");
        NeonOdometerValidation.Finish(true);
    }
    private static void ValidateSnapshots(NeonVehicleOdometer odometer)
    {
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        string legacy = (string)typeof(NeonSaveStorageValidation).GetMethod("Payload", statics).Invoke(null, new object[] { false, true });
        Type snapshotType = typeof(NeonSaveSystem).GetNestedType("Snapshot", BindingFlags.NonPublic);
        var validate = typeof(NeonSaveSystem).GetMethod("Validate", statics);
        Check((bool)validate.Invoke(null, new[] { JsonUtility.FromJson(legacy, snapshotType) }), "legacy snapshot no longer valid");
        string prefix = "{\"key\":\"" + NeonVehicleOdometer.KeyPrefix + "bmw\",\"exists\":true,\"value\":";
        string payload = legacy.Replace("\"integers\":[", "\"integers\":[" + prefix + "1125},");
        object snapshot = JsonUtility.FromJson(payload, snapshotType);
        Check((bool)validate.Invoke(null, new[] { snapshot }), "snapshot rejects mileage");
        var apply = typeof(NeonSaveSystem).GetMethod("ApplySnapshot", statics);
        NeonEditorTestPlayerPrefs.SetInt(NeonVehicleOdometer.KeyPrefix + "bmw", 9000);
        odometer.ReloadReadings(); Check(odometer.TotalKilometres == 9d, "prepare restore");
        var sample = typeof(NeonVehicleOdometer).GetMethod("Sample", Private);
        sample.Invoke(odometer, new object[] { Vector3.zero, 10f, .1f, true });
        sample.Invoke(odometer, new object[] { Vector3.right, 10f, .1f, true });
        Check((bool)apply.Invoke(null, new object[] { snapshot, false, null }), "snapshot restore failed");
        Check(odometer.TotalKilometres == 9.001d, "older snapshot rewound live mileage");
        odometer.Flush();
        Check(NeonEditorTestPlayerPrefs.GetInt(NeonVehicleOdometer.KeyPrefix + "bmw") == 9001, "unsaved metres were lost while loading");
        object absent = JsonUtility.FromJson(payload.Replace("\"exists\":true,\"value\":1125", "\"exists\":false,\"value\":0"), snapshotType);
        Check((bool)apply.Invoke(null, new object[] { absent, false, null }) && odometer.TotalKilometres == 9.001d, "absent mileage entry cleared total");
        object noMileage = JsonUtility.FromJson(legacy, snapshotType);
        Check((bool)apply.Invoke(null, new object[] { noMileage, false, null }) && odometer.TotalKilometres == 9.001d, "legacy save cleared total");
        object higher = JsonUtility.FromJson(payload.Replace("1125", "12000"), snapshotType);
        typeof(NeonSaveSystem).GetMethod("MergeOdometerRecords", statics).Invoke(null, new[] { higher });
        odometer.ReloadReadings(); Check(odometer.TotalKilometres == 12d, "higher backup mileage was not recovered");
        object fresh = typeof(NeonSaveSystem).GetMethod("MenuPreferenceSnapshot", statics).Invoke(null, new object[] { new HashSet<string> { "bmw" }, true });
        bool freshContainsMileage = false;
        foreach (object entry in (IEnumerable)snapshotType.GetField("integers").GetValue(fresh))
            if ((string)entry.GetType().GetField("key").GetValue(entry) == NeonVehicleOdometer.KeyPrefix + "bmw")
                freshContainsMileage = (bool)entry.GetType().GetField("exists").GetValue(entry) && (int)entry.GetType().GetField("value").GetValue(entry) == 12000;
        Check(freshContainsMileage, "new-game snapshot omitted lifetime mileage");
        Check((bool)apply.Invoke(null, new object[] { fresh, false, null }) && odometer.TotalKilometres == 12d, "new game reset vehicle mileage");
        NeonEditorTestPlayerPrefs.SetInt(NeonVehicleOdometer.KeyPrefix + "bmw", 13000);
        odometer.Flush();
        Check(odometer.TotalKilometres == 13d && NeonEditorTestPlayerPrefs.GetInt(NeonVehicleOdometer.KeyPrefix + "bmw") == 13000, "stale live cache overwrote a higher stored reading");
        Check(!(bool)validate.Invoke(null, new[] { JsonUtility.FromJson(payload.Replace("1125", "-1"), snapshotType) }), "negative mileage accepted");
        string path = Path.GetFullPath("Projektmaterial/Kilometerzaehler/Speicher-Rundlauf.json"); Directory.CreateDirectory(Path.GetDirectoryName(path));
        typeof(NeonSaveSystem).GetMethod("WriteVerified", statics).Invoke(null, new object[] { path, path + ".bak", payload });
        object[] read = { path, null };
        Check((bool)typeof(NeonSaveSystem).GetMethod("TryRead", statics).Invoke(null, read), "verified snapshot roundtrip failed");
    }
}
#endif
