#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class NeonFastTravelValidation
{
    private const string Running = "NeonFastTravelValidation.Running";
    static NeonFastTravelValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    public static void BuildWindows()
    {
        const string path = "Builds/MapGPS20Test/NeonDistrictFastTravelQA.exe";
        if (!Directory.Exists("Builds/MapGPS20Test"))
            throw new InvalidOperationException("Existing map test destination unavailable.");
        string oldCompany = PlayerSettings.companyName, oldProduct = PlayerSettings.productName;
        try
        {
            PlayerSettings.companyName = "NeonDistrictFastTravelQA";
            PlayerSettings.productName = "NeonDistrictFastTravelQA";
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { NeonOpenWorldEditor.ScenePath }, locationPathName = path,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None,
                extraScriptingDefines = new[] { "NEON_FAST_TRAVEL_QA" }
            });
            if (result.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Fast travel QA build failed: " + result.summary.result);
            Debug.Log("FAST TRAVEL WINDOWS BUILD PASS: " + path);
        }
        finally { PlayerSettings.companyName = oldCompany; PlayerSettings.productName = oldProduct; }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Fast travel validation").AddComponent<NeonFastTravelValidationRunner>();
        if (state == PlayModeStateChange.EnteredEditMode)
        { SessionState.SetBool(Running, false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory(); }
    }
}

public sealed class NeonFastTravelValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private PrototypeCarController drivingCar;
    private bool drive;
    private static void Finish(bool pass, string message)
    {
        Debug.Log("FAST TRAVEL VALIDATION " + (pass ? "PASS: " : "FAIL: ") + message);
        EditorApplication.Exit(pass ? 0 : 1);
    }
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var map = FindFirstObjectByType<NeonWorldMap>();
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (car == null || map == null || !map.isActiveAndEnabled || streamer == null)
        { Finish(false, "missing scene systems"); yield break; }
        var selection = car.GetComponent<VillaVehicleSelection>();
        MethodInfo model = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
        if (selection == null || model == null || !(bool)model.Invoke(selection, new object[] { "bmw_m4_f82", false }))
        { Finish(false, "F82 model setup failed"); yield break; }
        var tuning = car.GetComponent<VehicleTuning>();
        if (tuning == null) { Finish(false, "vehicle tuning unavailable"); yield break; }
        tuning.SetGearCount(7); tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Nitro, 2);
        if (tuning.GearCount != 7 || tuning.NitroLevel != 2)
        { Finish(false, "F82 tuning test setup failed"); yield break; }
        var trial = car.GetComponent<PrototypeTimeTrial>();
        if (trial != null && trial.IsModeActive) trial.SetTimeTrialActive(false);
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        if (pause == null) { Finish(false, "pause menu missing"); yield break; }
        typeof(NeonPauseMenu).GetMethod("Pause", Private).Invoke(pause, null);
        if (!NeonPauseMenu.IsPaused) { Finish(false, "pause did not open"); yield break; }
        typeof(NeonPauseMenu).GetMethod("Activate", Private).Invoke(pause, new object[] { 2 });
        if (NeonPauseMenu.IsPaused || !map.IsOpen)
        { Finish(false, "pause did not hand off to the existing fast-travel map"); yield break; }
        typeof(NeonWorldMap).GetMethod("CloseMap", Private).Invoke(map, null);
        var body = car.GetComponent<Rigidbody>();
        var travelMethod = typeof(NeonWorldMap).GetMethod("Travel", Private);
        var traveling = typeof(NeonWorldMap).GetField("traveling", Private);
        if (travelMethod == null || traveling == null || body == null)
        { Finish(false, "travel API missing"); yield break; }
        foreach (var point in NeonFastTravelPoints.All)
        {
            if (!point.AlwaysUnlocked)
            {
                if (point.Unlocked) { Finish(false, point.Id + " initially unlocked"); yield break; }
                NeonFastTravelPoints.Discover(point.Position);
                if (!point.Unlocked) { Finish(false, point.Id + " discovery failed"); yield break; }
            }
            if (!map.OpenFastTravel()) { Finish(false, point.Id + " map could not open"); yield break; }
            map.SetWaypoint(new Vector2(100f, 100f));
            map.StartCoroutine((IEnumerator)travelMethod.Invoke(map, new object[] { point }));
            float deadline = Time.realtimeSinceStartup + 90f;
            while ((bool)traveling.GetValue(map) && Time.realtimeSinceStartup < deadline) yield return null;
            if ((bool)traveling.GetValue(map) || map.IsOpen || Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(point.Position.x, point.Position.z)) > 5f ||
                map.HasWaypoint || selection.ActiveVehicleId != "bmw_m4_f82" || tuning.GearCount != 7 || tuning.NitroLevel != 2 || !car.enabled)
            { Finish(false, point.Id + " travel failed; position=" + body.position + ", open=" + map.IsOpen + ", notice=" + typeof(NeonWorldMap).GetField("travelNotice", Private).GetValue(map)); yield break; }
            Debug.Log("FAST TRAVEL DESTINATION PASS: " + point.Id + " " + body.position);
        }
        // A physical obstruction must abort and restore the original position.
        Vector3 beforeBlocked = body.position;
        var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.name = "Fast travel test obstruction";
        obstacle.transform.position = NeonFastTravelPoints.All[0].Position + Vector3.up;
        obstacle.transform.localScale = new Vector3(3f, 2f, 5f); Physics.SyncTransforms();
        if (!map.OpenFastTravel()) { Finish(false, "blocked-destination map unavailable"); yield break; }
        map.StartCoroutine((IEnumerator)travelMethod.Invoke(map, new object[] { NeonFastTravelPoints.All[0] }));
        float blockedDeadline = Time.realtimeSinceStartup + 90f;
        while ((bool)traveling.GetValue(map) && Time.realtimeSinceStartup < blockedDeadline) yield return null;
        Destroy(obstacle);
        if ((bool)traveling.GetValue(map) || !map.IsOpen || body.isKinematic || Vector3.Distance(body.position, beforeBlocked) > .1f)
        { Finish(false, "blocked destination did not safely restore origin"); yield break; }
        typeof(NeonWorldMap).GetMethod("CloseMap", Private).Invoke(map, null);
        // Interrupt after the destination anchor is installed; recovery must
        // reload the original neighbourhood and return control while map is disabled.
        Vector3 beforeInterrupt = body.position;
        if (!map.OpenFastTravel()) { Finish(false, "interruption test map unavailable"); yield break; }
        map.StartCoroutine((IEnumerator)travelMethod.Invoke(map, new object[] { NeonFastTravelPoints.All[2] }));
        var anchorField = typeof(NeonWorldMap).GetField("travelAnchor", Private);
        float interruptDeadline = Time.realtimeSinceStartup + 90f;
        while (anchorField.GetValue(map) == null && Time.realtimeSinceStartup < interruptDeadline) yield return null;
        map.enabled = false;
        while ((!car.enabled || body.isKinematic) && Time.realtimeSinceStartup < interruptDeadline) yield return null;
        if (!car.enabled || body.isKinematic || Vector3.Distance(body.position, beforeInterrupt) > .2f)
        { Finish(false, "interrupted travel did not restore vehicle and control"); yield break; }
        map.enabled = true;
        Debug.Log("FAST TRAVEL SAFETY PASS: blocked destination and interrupted transition returned safely to origin");
        Vector3 beforeOutage = body.position;
        if (!map.OpenFastTravel()) { Finish(false, "stream outage map unavailable"); yield break; }
        map.StartCoroutine((IEnumerator)travelMethod.Invoke(map, new object[] { NeonFastTravelPoints.All[2] }));
        float outageDeadline = Time.realtimeSinceStartup + 90f;
        while (anchorField.GetValue(map) == null && Time.realtimeSinceStartup < outageDeadline) yield return null;
        streamer.enabled = false; map.enabled = false;
        yield return new WaitForSecondsRealtime(2f);
        if (car.enabled || !body.isKinematic || Time.timeScale != 0f)
        { streamer.enabled = true; Finish(false, "stream outage released an unsafe vehicle"); yield break; }
        streamer.enabled = true;
        while ((!car.enabled || body.isKinematic) && Time.realtimeSinceStartup < outageDeadline) yield return null;
        if (!car.enabled || body.isKinematic || Vector3.Distance(body.position, beforeOutage) > .2f)
        { Finish(false, "stream restoration did not return control at origin"); yield break; }
        map.enabled = true;
        Debug.Log("FAST TRAVEL STREAM OUTAGE PASS: vehicle held until streaming resumed and origin was ready");
        var save = NeonSaveSystem.Instance;
        NeonEditorTestPlayerPrefs.SetString("NeonDistrict.Garage.OwnedVehicles.v1", "{\"vehicleIds\":[\"bmw\",\"bmw_m4_f82\"]}");
        NeonEditorTestPlayerPrefs.SetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw_m4_f82");
        var capture = typeof(NeonSaveSystem).GetMethod("Capture", Private);
        var validate = typeof(NeonSaveSystem).GetMethod("Validate", BindingFlags.Static | BindingFlags.NonPublic);
        var apply = typeof(NeonSaveSystem).GetMethod("ApplySnapshot", BindingFlags.Static | BindingFlags.NonPublic);
        object snapshot = capture.Invoke(save, null);
        if (!(bool)validate.Invoke(null, new[] { snapshot })) { Finish(false, "save snapshot invalid"); yield break; }
        var savedPoint = NeonFastTravelPoints.All[1];
        NeonEditorTestPlayerPrefs.DeleteKey(savedPoint.Key);
        object[] args = { snapshot, false, null };
        if (!(bool)apply.Invoke(null, args) || !savedPoint.Unlocked)
        { Finish(false, "save snapshot failed to restore discovery"); yield break; }
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if (follow == null || !follow.enabled || Vector3.Distance(follow.transform.position, body.position) > 80f)
        { Finish(false, "camera did not follow destination"); yield break; }
        car.EngineRunning = true; Vector3 start = body.position; drivingCar = car; drive = true;
        yield return new WaitForSeconds(4f);
        drive = false;
        float distance = Vector3.Distance(start, body.position);
        if (distance < 5f || car.SpeedKmh < 3f)
        { Finish(false, "F82 could not drive after travel, distance=" + distance + ", speed=" + car.SpeedKmh); yield break; }
        map.SetWaypoint(new Vector2(500f, 750f));
        if (!map.HasWaypoint) { Finish(false, "GPS waypoint after travel unavailable"); yield break; }
        try { NeonGpsRouteValidation.Run(); }
        catch (Exception e) { Finish(false, "GPS regression: " + e.Message); yield break; }
        // Drive the real chassis across each city point's discovery boundary.
        // Only the starting position is prepared; unlocking is performed by Map.Update.
        foreach (int cityIndex in new[] { 3, 4 })
        {
            var city = NeonFastTravelPoints.All[cityIndex];
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            body.position = new Vector3(city.Position.x, .8f, city.Position.z - 100f);
            body.rotation = Quaternion.identity; body.transform.SetPositionAndRotation(body.position, body.rotation);
            Physics.SyncTransforms(); body.WakeUp();
            yield return new WaitForSeconds(1f);
            NeonEditorTestPlayerPrefs.DeleteKey(city.Key);
            if (city.Unlocked) { Finish(false, city.Id + " test key could not be cleared"); yield break; }
            drivingCar = car; car.EngineRunning = true; drive = true;
            float cityDeadline = Time.realtimeSinceStartup + 15f;
            while (!city.Unlocked && Time.realtimeSinceStartup < cityDeadline) yield return null;
            drive = false;
            if (!city.Unlocked) { Finish(false, city.Id + " driving visit failed at " + body.position); yield break; }
            Debug.Log("FAST TRAVEL CITY VISIT PASS: " + city.Id + ", position=" + body.position + ", speed=" + car.SpeedKmh);
        }
        // Exit the car near the villa, then move the real CharacterController
        // into the workshop's discovery radius while the parked car stays outside it.
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, .8f, 0f); body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
        yield return new WaitForSeconds(1f);
        var walker = car.GetComponent<GarageFirstPerson>();
        var exitCar = typeof(GarageFirstPerson).GetMethod("ExitCar", Private);
        if (walker == null || exitCar == null) { Finish(false, "walking controller unavailable"); yield break; }
        exitCar.Invoke(walker, null);
        if (!walker.IsOnFoot || walker.PlayerTransform == null) { Finish(false, "could not exit car for pedestrian discovery"); yield break; }
        var walkingBody = walker.PlayerTransform.GetComponent<CharacterController>();
        var workshopPoint = NeonFastTravelPoints.All[1];
        NeonEditorTestPlayerPrefs.DeleteKey(workshopPoint.Key);
        if (Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(workshopPoint.Position.x, workshopPoint.Position.z)) <= 70f)
        { Finish(false, "parked car is within the workshop discovery radius"); yield break; }
        yield return new WaitForSeconds(.7f);
        if (workshopPoint.Unlocked) { Finish(false, "workshop unlocked before pedestrian entered radius"); yield break; }
        if (walkingBody == null) { Finish(false, "walking CharacterController missing"); yield break; }
        for (int i = 0; i < 35; i++) { walkingBody.Move(Vector3.back); yield return null; }
        yield return new WaitForSeconds(.7f);
        if (!workshopPoint.Unlocked || !walker.IsOnFoot || car.enabled ||
            Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(workshopPoint.Position.x, workshopPoint.Position.z)) <= 70f)
        { Finish(false, "pedestrian discovery failed; pedestrian=" + walker.PlayerTransform.position + ", car=" + body.position); yield break; }
        Debug.Log("FAST TRAVEL PEDESTRIAN PASS: real walker crossed discovery radius while car remained outside");
        typeof(GarageFirstPerson).GetMethod("EnterCar", Private).Invoke(walker, null);
        var ridge = car.GetComponent<NeonRidgeSession>();
        if (ridge == null) { Finish(false, "race session unavailable"); yield break; }
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = NeonRidgeEntrance.Center + Vector3.up * .8f; body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
        if (!ridge.OpenEntrance() || !ridge.SessionActive || map.CanFastTravel || map.OpenFastTravel())
        { Finish(false, "fast travel not locked in race entrance session"); yield break; }
        typeof(NeonRidgeSession).GetField("mode", Private).SetValue(ridge, NeonRidgeTiming.RaceMode.TimedRace);
        if (!ridge.StartRace() || !ridge.SessionActive || ridge.MenuOpen || body.position.y < 2400f || map.CanFastTravel || map.OpenFastTravel())
        { Finish(false, "fast travel not locked during an actual race"); yield break; }
        if (!ridge.Leave() || ridge.SessionActive) { Finish(false, "race session cleanup failed"); yield break; }
        Debug.Log("FAST TRAVEL RACE PASS: entrance and actual timed race both block fast travel");
        // A permanently unavailable streamer must not strand the player or
        // permit a snapshot of the suspended transition. This tests the exit
        // logic programmatically; it does not exercise the visible buttons.
        if (!map.OpenFastTravel()) { Finish(false, "permanent outage map unavailable"); yield break; }
        save.BeginSession();
        map.StartCoroutine((IEnumerator)travelMethod.Invoke(map, new object[] { NeonFastTravelPoints.All[2] }));
        float permanentDeadline = Time.realtimeSinceStartup + 90f;
        while (anchorField.GetValue(map) == null && Time.realtimeSinceStartup < permanentDeadline) yield return null;
        if (anchorField.GetValue(map) == null) { Finish(false, "permanent outage anchor unavailable"); yield break; }
        streamer.enabled = false; map.enabled = false;
        yield return null;
        var recoveryObject = GameObject.Find("Fast travel recovery");
        var recoveryType = typeof(NeonWorldMap).Assembly.GetType("NeonFastTravelRecovery");
        var recovery = recoveryObject != null ? recoveryObject.GetComponent(recoveryType) : null;
        if (recovery == null) { Finish(false, "permanent outage recovery unavailable"); yield break; }
        recoveryType.GetField("deadline", Private).SetValue(recovery, 0f);
        yield return null;
        object[] captureArgs = { null };
        bool canCapture = (bool)typeof(NeonSaveSystem).GetMethod("CanCapture", Private).Invoke(save, captureArgs);
        if (!(bool)recoveryType.GetField("recoveryTimedOut", Private).GetValue(recovery) || canCapture ||
            car.enabled || !body.isKinematic || Time.timeScale != 0f)
        { Finish(false, "permanent outage did not retain safe suspended state or block saving"); yield break; }
        var menuType = typeof(NeonWorldMap).Assembly.GetType("NeonFastTravelFailureMenu");
        object menu = Activator.CreateInstance(menuType, true);
        var request = menuType.GetMethod("Request", Private);
        var cancel = menuType.GetMethod("Cancel", Private);
        var confirm = menuType.GetMethod("Confirm", Private);
        if ((bool)confirm.Invoke(menu, null)) { Finish(false, "unconfirmed abort accepted"); yield break; }
        request.Invoke(menu, null); cancel.Invoke(menu, null);
        if ((bool)confirm.Invoke(menu, null)) { Finish(false, "cancelled abort accepted"); yield break; }
        request.Invoke(menu, null);
        if (!(bool)confirm.Invoke(menu, null)) { Finish(false, "confirmed abort rejected"); yield break; }
        var oldScene = SceneManager.GetActiveScene().handle;
        DontDestroyOnLoad(gameObject);
        recoveryType.GetField("abortRequested", Private).SetValue(recovery, true);
        yield return null;
        yield return null;
        var sessionField = typeof(NeonSaveSystem).GetField("sessionActive", BindingFlags.Static | BindingFlags.NonPublic);
        var transitionProperty = typeof(NeonWorldMap).GetProperty("TransitionActive", BindingFlags.Static | BindingFlags.NonPublic);
        if (SceneManager.GetActiveScene().handle.Equals(oldScene) || (bool)sessionField.GetValue(null) ||
            (bool)transitionProperty.GetValue(null) || Time.timeScale <= 0f)
        { Finish(false, "permanent outage exit did not safely reload the scene and end the save session"); yield break; }
        Debug.Log("FAST TRAVEL PERMANENT OUTAGE PASS: save blocked, two-step confirmation enforced, scene reloaded without save");
        Finish(true, "F82, pause handoff, discovery, five destination trips, blocked/interrupted recovery, chunk loading, wheel stability, camera, driving, waypoint and isolated snapshot roundtrip; programmatic invocation, not real UI/input");
    }
    private void LateUpdate()
    {
        if (!drive || drivingCar == null) return;
        var type = typeof(PrototypeCarController);
        type.GetField("throttle", Private).SetValue(drivingCar, 1f);
        type.GetField("steering", Private).SetValue(drivingCar, 0f);
        type.GetField("braking", Private).SetValue(drivingCar, false);
        type.GetField("handbraking", Private).SetValue(drivingCar, false);
    }
}
#endif
