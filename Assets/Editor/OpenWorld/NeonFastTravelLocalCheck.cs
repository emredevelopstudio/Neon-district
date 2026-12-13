#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Automated Play Mode check. It uses reflection rather than physical input.
[InitializeOnLoad]
public static class NeonFastTravelLocalCheck
{
    private const string Running = "NeonFastTravelLocalCheck.Running";
    static NeonFastTravelLocalCheck() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity", OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (SessionState.GetBool(Running, false) && state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Fast travel local check").AddComponent<NeonFastTravelLocalRunner>();
    }
    internal static void Finish(bool passed, string message)
    {
        Debug.Log("FAST TRAVEL LOCAL " + (passed ? "PASS: " : "FAIL: ") + message);
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
        EditorApplication.Exit(passed ? 0 : 1);
    }
}
public sealed class NeonFastTravelLocalRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        for (int i = 0; i < 10; i++) yield return null;
        var car = FindFirstObjectByType<PrototypeCarController>();
        var map = FindFirstObjectByType<NeonWorldMap>();
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (car == null || map == null || !map.isActiveAndEnabled || streamer == null)
        { NeonFastTravelLocalCheck.Finish(false, "scene services unavailable"); yield break; }
        var body = car.GetComponent<Rigidbody>();
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var method = typeof(NeonWorldMap).GetMethod("Travel", flags);
        var traveling = typeof(NeonWorldMap).GetField("traveling", flags);
        if (method == null || traveling == null || !map.OpenFastTravel())
        { NeonFastTravelLocalCheck.Finish(false, "map or travel entry unavailable"); yield break; }
        map.StartCoroutine((IEnumerator)method.Invoke(map, new object[] { NeonFastTravelPoints.All[0] }));
        float deadline = Time.realtimeSinceStartup + 120f;
        while ((bool)traveling.GetValue(map) && Time.realtimeSinceStartup < deadline) yield return null;
        Vector3 target = NeonFastTravelPoints.All[0].Position;
        if ((bool)traveling.GetValue(map) || map.IsOpen || body.isKinematic || !car.enabled ||
            Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(target.x, target.z)) > 5f)
        { NeonFastTravelLocalCheck.Finish(false, "villa arrival failed: " + body.position); yield break; }
        var restoreType = typeof(NeonSaveSystem).Assembly.GetType("NeonSavedPositionRestore");
        var restoreMethod = restoreType != null ? restoreType.GetMethod("Restore", flags) : null;
        var succeeded = restoreType != null ? restoreType.GetProperty("Succeeded", flags) : null;
        if (restoreMethod == null || succeeded == null)
        { NeonFastTravelLocalCheck.Finish(false, "saved-position restore missing"); yield break; }
        var restore = gameObject.AddComponent(restoreType);
        var saved = NeonFastTravelPoints.All[3];
        yield return StartCoroutine((IEnumerator)restoreMethod.Invoke(restore, new object[] { saved.Position, Quaternion.Euler(0, saved.Heading, 0) }));
        if (!(bool)succeeded.GetValue(restore) || body.isKinematic || !car.enabled ||
            Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(saved.Position.x, saved.Position.z)) > 5f)
        { NeonFastTravelLocalCheck.Finish(false, "saved-position restore failed: " + body.position); yield break; }
        foreach (var point in NeonFastTravelPoints.All)
        {
            NeonFastTravelPoints.Discover(point.Position);
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            if (!point.Unlocked || !map.OpenFastTravel())
            { NeonFastTravelLocalCheck.Finish(false, "destination unavailable: " + point.Id); yield break; }
            map.StartCoroutine((IEnumerator)method.Invoke(map, new object[] { point }));
            deadline = Time.realtimeSinceStartup + 120f;
            while ((bool)traveling.GetValue(map) && Time.realtimeSinceStartup < deadline) yield return null;
            if ((bool)traveling.GetValue(map) || map.IsOpen || body.isKinematic || !car.enabled ||
                Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(point.Position.x, point.Position.z)) > 5f)
            { NeonFastTravelLocalCheck.Finish(false, "destination failed: " + point.Id + " at " + body.position); yield break; }
            Debug.Log("FAST TRAVEL DESTINATION CHECK PASS: " + point.Id);
        }
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        if (!map.OpenFastTravel()) { NeonFastTravelLocalCheck.Finish(false, "blocked-target map unavailable"); yield break; }
        Vector3 origin = body.position;
        GameObject obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.name = "Fast travel local test obstacle";
        obstacle.transform.position = NeonFastTravelPoints.All[0].Position + Vector3.up;
        obstacle.transform.localScale = new Vector3(3f, 2f, 5f); Physics.SyncTransforms();
        map.StartCoroutine((IEnumerator)method.Invoke(map, new object[] { NeonFastTravelPoints.All[0] }));
        deadline = Time.realtimeSinceStartup + 120f;
        while ((bool)traveling.GetValue(map) && Time.realtimeSinceStartup < deadline) yield return null;
        Destroy(obstacle);
        if ((bool)traveling.GetValue(map) || !map.IsOpen || body.isKinematic || Vector3.Distance(body.position, origin) > .2f)
        { NeonFastTravelLocalCheck.Finish(false, "blocked destination did not restore the origin"); yield break; }
        typeof(NeonWorldMap).GetMethod("CloseMap", flags).Invoke(map, null);
        var selection = car.GetComponent<VillaVehicleSelection>();
        var tuning = car.GetComponent<VehicleTuning>();
        var profile = car.GetComponent<NeonTuningProfile>();
        var changeModel = typeof(VillaVehicleSelection).GetMethod("ApplyModel", flags);
        if (selection == null || tuning == null || profile == null || changeModel == null ||
            !(bool)changeModel.Invoke(selection, new object[] { "bmw_m4_f82" }))
        { NeonFastTravelLocalCheck.Finish(false, "vehicle change unavailable"); yield break; }
        for (int i = 0; i < 4; i++) yield return null;
        // Test setup places the selected vehicle in the workshop. The following
        // calls use the same shop actions as its UI; no keyboard input is claimed.
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = NeonTuningWorkshop.BayCenter + Vector3.up * .8f; body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        var walker = car.GetComponent<GarageFirstPerson>();
        var exitCar = typeof(GarageFirstPerson).GetMethod("ExitCar", flags);
        if (walker == null || exitCar == null) { NeonFastTravelLocalCheck.Finish(false, "workshop walker unavailable"); yield break; }
        exitCar.Invoke(walker, null);
        if (!walker.IsOnFoot)
        {
            Vector3 probe = car.transform.TransformPoint(new Vector3(-1.9f, 0f, 0f));
            var hits = Physics.RaycastAll(probe + Vector3.up * 2f, Vector3.down, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            string surfaces = ""; foreach (var hit in hits) surfaces += hit.collider.name + "@" + hit.point.y.ToString("F2") + ";";
            NeonFastTravelLocalCheck.Finish(false, "workshop exit position unavailable: car=" + car.transform.position + " probe=" + probe + " hits=" + surfaces); yield break;
        }
        if (!walker.TryTransferFoot(new Vector3(-44f, .16f, -82f), Quaternion.identity))
        { NeonFastTravelLocalCheck.Finish(false, "workbench test position obstructed"); yield break; }
        if (!profile.Available(10)) { NeonFastTravelLocalCheck.Finish(false, "paint unavailable"); yield break; }
        if (!tuning.TryOpenShop()) { NeonFastTravelLocalCheck.Finish(false, "workbench shop entry unavailable"); yield break; }
        var selectMain = typeof(VehicleTuning).GetMethod("SelectMainCategory", flags);
        var selectItem = typeof(VehicleTuning).GetMethod("SelectMenuItem", flags);
        var changeLevel = typeof(VehicleTuning).GetMethod("ChangeLevel", flags);
        var preview = typeof(VehicleTuning).GetField("settingPreview", flags);
        var closeShop = typeof(VehicleTuning).GetMethod("CloseShop", flags);
        if (selectMain == null || selectItem == null || changeLevel == null || preview == null || closeShop == null)
        { NeonFastTravelLocalCheck.Finish(false, "shop controls unavailable"); yield break; }
        deadline = Time.realtimeSinceStartup + 120f;
        while (tuning.WorkshopTransitioning && Time.realtimeSinceStartup < deadline) yield return null;
        if (tuning.WorkshopTransitioning) { NeonFastTravelLocalCheck.Finish(false, "initial workshop transition timed out"); yield break; }
        selectMain.Invoke(tuning, new object[] { 3 });
        deadline = Time.realtimeSinceStartup + 120f;
        while (tuning.WorkshopTransitioning && Time.realtimeSinceStartup < deadline) yield return null;
        if (tuning.WorkshopTransitioning) { NeonFastTravelLocalCheck.Finish(false, "paint station transition timed out"); yield break; }
        selectItem.Invoke(tuning, new object[] { 10 });
        changeLevel.Invoke(tuning, new object[] { 1 }); changeLevel.Invoke(tuning, new object[] { 1 });
        selectMain.Invoke(tuning, new object[] { 1 });
        deadline = Time.realtimeSinceStartup + 120f;
        while (tuning.WorkshopTransitioning && Time.realtimeSinceStartup < deadline) yield return null;
        if (tuning.WorkshopTransitioning) { NeonFastTravelLocalCheck.Finish(false, "performance station transition timed out"); yield break; }
        selectItem.Invoke(tuning, new object[] { NeonTuningProfile.CategoryCount });
        changeLevel.Invoke(tuning, new object[] { 1 }); changeLevel.Invoke(tuning, new object[] { 1 });
        selectItem.Invoke(tuning, new object[] { NeonTuningProfile.CategoryCount + 1 });
        int[] values = (int[])preview.GetValue(tuning);
        for (int i = 0; i < 10 && values[1] != 7; i++)
            changeLevel.Invoke(tuning, new object[] { values[1] < 7 ? 1 : -1 });
        if (values[1] != 7) { NeonFastTravelLocalCheck.Finish(false, "gear control did not reach the selected value"); yield break; }
        closeShop.Invoke(tuning, new object[] { true });
        deadline = Time.realtimeSinceStartup + 120f;
        while (tuning.ShopOpen && Time.realtimeSinceStartup < deadline) yield return null;
        if (tuning.ShopOpen || tuning.GearCount != 7 || tuning.NitroLevel != 2 || profile.GetLevel(10) != 2)
        { NeonFastTravelLocalCheck.Finish(false, "shop confirmation or exit failed"); yield break; }
        Vector3 nearby = body.position + Vector3.left * 2.5f; nearby.y = .15f;
        if (!walker.TryTransferFoot(nearby, Quaternion.identity) || !walker.TryEnterNearbyVehicle())
        { NeonFastTravelLocalCheck.Finish(false, "workshop vehicle re-entry failed"); yield break; }
        for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        if (!map.OpenFastTravel()) { NeonFastTravelLocalCheck.Finish(false, "post-tuning map unavailable"); yield break; }
        map.StartCoroutine((IEnumerator)method.Invoke(map, new object[] { NeonFastTravelPoints.All[0] }));
        deadline = Time.realtimeSinceStartup + 120f;
        while ((bool)traveling.GetValue(map) && Time.realtimeSinceStartup < deadline) yield return null;
        if ((bool)traveling.GetValue(map) || map.IsOpen || Vector3.Distance(body.position, NeonFastTravelPoints.All[0].Position) > 5f)
        { NeonFastTravelLocalCheck.Finish(false, "post-tuning location change failed"); yield break; }
        var save = FindFirstObjectByType<NeonSaveSystem>();
        var saveType = typeof(NeonSaveSystem);
        var capture = saveType.GetMethod("Capture", flags);
        const BindingFlags staticFlags = BindingFlags.Static | BindingFlags.NonPublic;
        var write = saveType.GetMethod("WriteVerified", staticFlags);
        var read = saveType.GetMethod("TryRead", staticFlags);
        var apply = saveType.GetMethod("ApplySnapshot", staticFlags);
        var consume = saveType.GetMethod("TryConsumeVehiclePosition", staticFlags);
        if (save == null || capture == null || write == null || read == null || apply == null || consume == null)
        { NeonFastTravelLocalCheck.Finish(false, "save methods unavailable"); yield break; }
        string path = Path.Combine(Application.dataPath, "..", "Projektmaterial", ".map-save-test-" + Guid.NewGuid().ToString("N") + ".json");
        object snapshot = capture.Invoke(save, null);
        Vector3 savedPosition = body.position;
        object[] savedPose = { Vector3.zero, Quaternion.identity };
        bool roundtrip = false;
        try
        {
            write.Invoke(null, new object[] { path, path + ".bak", JsonUtility.ToJson(snapshot) });
            profile.BeginPreview(); profile.SetPreviewLevel(10, 1); profile.Commit();
            tuning.SetGearCount(4); tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Nitro, 0);
            changeModel.Invoke(selection, new object[] { "bmw" });
            object[] readArgs = { path, null };
            if ((bool)read.Invoke(null, readArgs))
            {
                object[] applyArgs = { readArgs[1], false, null };
                roundtrip = (bool)apply.Invoke(null, applyArgs) && (bool)consume.Invoke(null, savedPose) &&
                    NeonEditorTestPlayerPrefs.GetString("NeonDistrict.Garage.ActiveVehicle.v1") == "bmw_m4_f82" &&
                    NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.VehicleTuning.GearCount.bmw_m4_f82") == 7 &&
                    NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.VehicleTuning.Nitro.bmw_m4_f82") == 2 &&
                    NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.Workshop.Profile.v1.bmw_m4_f82.10") == 2 &&
                    Vector3.Distance((Vector3)savedPose[0], savedPosition) < .01f;
            }
        }
        finally { if (File.Exists(path)) File.Delete(path); if (File.Exists(path + ".bak")) File.Delete(path + ".bak"); }
        if (!roundtrip) { NeonFastTravelLocalCheck.Finish(false, "vehicle, tuning, paint or position save roundtrip failed"); yield break; }
        NeonFastTravelLocalCheck.Finish(true, "all destinations, blocked-target recovery and isolated vehicle/workbench shop/paint/gears/nitro/travel/save roundtrip; programmatic Play Mode, setup placement, no physical input");
    }
}
#endif
