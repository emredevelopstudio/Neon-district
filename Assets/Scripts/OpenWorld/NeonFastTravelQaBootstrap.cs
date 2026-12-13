#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
#if NEON_FAST_TRAVEL_QA && !UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Compiled only into the separately identified QA player.
internal static class NeonFastTravelQaBootstrap
{
    internal static string OutageMode
    {
        get
        {
            foreach (string arg in System.Environment.GetCommandLineArgs())
                if (arg == "-fasttravel-outage-normal") return "normal";
                else if (arg == "-fasttravel-outage-interrupted") return "interrupted";
                else if (arg == "-fasttravel-outage-normal-automatic") return "normal-automatic";
                else if (arg == "-fasttravel-outage-interrupted-automatic") return "interrupted-automatic";
            string marker = Path.Combine(Application.dataPath, "FastTravelOutageTest.mode");
            if (!File.Exists(marker)) return null;
            string mode = File.ReadAllText(marker).Trim();
            return mode == "normal" || mode == "interrupted" || mode == "normal-automatic" || mode == "interrupted-automatic" ? mode : null;
        }
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Seed()
    {
        if (Application.companyName != "NeonDistrictFastTravelQA" || Application.productName != "NeonDistrictFastTravelQA") return;
        const string owned = "NeonDistrict.Garage.OwnedVehicles.v1";
        const string active = "NeonDistrict.Garage.ActiveVehicle.v1";
        if (!PlayerPrefs.HasKey(owned)) PlayerPrefs.SetString(owned, "{\"vehicleIds\":[\"bmw\",\"bmw_m4_f82\"]}");
        if (!PlayerPrefs.HasKey(active)) PlayerPrefs.SetString(active, "bmw_m4_f82");
        PlayerPrefs.Save();
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void StartFixture()
    {
        if (Application.companyName == "NeonDistrictFastTravelQA" && Application.productName == "NeonDistrictFastTravelQA")
        {
            new GameObject("Fast travel QA startup").AddComponent<NeonFastTravelQaStartup>();
            if (OutageMode != null)
            {
                Application.runInBackground = true;
                new GameObject("Fast travel outage validation").AddComponent<NeonFastTravelOutageValidation>();
            }
            foreach (string argument in System.Environment.GetCommandLineArgs())
            {
                if (argument == "-neon-fasttravel-validation")
                    new GameObject("Fast travel Windows validation").AddComponent<NeonFastTravelWindowsValidation>();
                if (argument == "-fasttravel-menu-validation")
                {
                    Application.runInBackground = true;
                    new GameObject("Fast travel menu validation").AddComponent<NeonFastTravelMenuValidation>();
                }
            }
        }
    }
}

internal sealed class NeonFastTravelQaStartup : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null; yield return null;
        if (NeonFastTravelQaBootstrap.OutageMode != null) { Destroy(gameObject); yield break; }
        foreach (string arg in System.Environment.GetCommandLineArgs())
            if (arg == "-fasttravel-menu-validation" || arg == "-fasttravel-outage-normal" || arg == "-fasttravel-outage-interrupted") { Destroy(gameObject); yield break; }
        if (PlayerPrefs.GetInt("NeonDistrict.FastTravelQA.Started", 0) != 0) { Destroy(gameObject); yield break; }
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        if (pause != null && pause.MainMenuOpen)
        {
            typeof(NeonPauseMenu).GetMethod("Resume", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(pause, null);
            if (NeonSaveSystem.Instance != null) NeonSaveSystem.Instance.BeginSession();
            var car = FindFirstObjectByType<PrototypeCarController>();
            var body = car != null ? car.GetComponent<Rigidbody>() : null;
            if (body != null)
            {
                body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
                body.position = new Vector3(0f, .8f, -95f); body.rotation = Quaternion.identity;
                body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms(); body.WakeUp();
            }
            PlayerPrefs.SetInt("NeonDistrict.FastTravelQA.Started", 1); PlayerPrefs.Save();
        }
        Destroy(gameObject);
    }
}

// Dedicated real-save fixture. Its explicit automatic modes exercise recovery
// without GUI input; all other modes require actual visible button interaction.
internal sealed class NeonFastTravelOutageValidation : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Fail(string reason)
    { Debug.LogError("FAST TRAVEL OUTAGE UI FAIL: " + reason); Application.Quit(1); }
    private IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        string mode = NeonFastTravelQaBootstrap.OutageMode;
        bool interrupted = mode.StartsWith("interrupted"), automatic = mode.EndsWith("-automatic");
        float deadline = Time.realtimeSinceStartup + 90f;
        NeonPauseMenu menu = null;
        while (Time.realtimeSinceStartup < deadline)
        {
            menu = FindFirstObjectByType<NeonPauseMenu>();
            if (menu != null && menu.MainMenuOpen && NeonPauseMenu.IsPaused) break;
            yield return null;
        }
        var save = NeonSaveSystem.Instance;
        var car = FindFirstObjectByType<PrototypeCarController>();
        var map = FindFirstObjectByType<NeonWorldMap>();
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (menu == null || save == null || car == null || map == null || streamer == null ||
            NeonSaveSystem.IsDiagnosticRun || !menu.MainMenuOpen || !menu.StartInHouse())
        { Fail("main menu or real save session unavailable"); yield break; }
        var path = (string)typeof(NeonSaveSystem).GetProperty("PrimaryPath", Private).GetValue(save);
        string backup = path + ".bak";
        if (File.Exists(path) || File.Exists(backup)) { Fail("isolated test path already exists"); yield break; }
        map.SetWaypoint(new Vector2(100f, 100f));
        if (!save.TrySave(out string firstMessage)) { Fail("first save: " + firstMessage); yield break; }
        map.SetWaypoint(new Vector2(200f, 200f));
        if (!save.TrySave(out string secondMessage) || !save.HasValidSave || !File.Exists(backup))
        { Fail("second save/backup: " + secondMessage); yield break; }
        byte[] before = File.ReadAllBytes(path), beforeBackup = File.ReadAllBytes(backup);
        if (System.Convert.ToBase64String(before) == System.Convert.ToBase64String(beforeBackup))
        { Fail("primary and backup must represent distinct snapshots"); yield break; }
        var walker = car.GetComponent<GarageFirstPerson>();
        var villa = car.GetComponent<VillaGarageTransition>();
        typeof(GarageFirstPerson).GetMethod("EnterCar", Private).Invoke(walker, null);
        if (walker.IsOnFoot || !villa.LeaveVilla()) { Fail("fixture could not leave villa"); yield break; }
        // Start the transition in the same frame: leaving the villa requests an
        // autosave, which is valid before travel but must be blocked during it.
        if (!map.OpenFastTravel()) { Fail("fast travel map unavailable"); yield break; }
        var method = typeof(NeonWorldMap).GetMethod("Travel", Private);
        var anchor = typeof(NeonWorldMap).GetField("travelAnchor", Private);
        map.StartCoroutine((IEnumerator)method.Invoke(map, new object[] { NeonFastTravelPoints.All[0] }));
        deadline = Time.realtimeSinceStartup + 30f;
        while (anchor.GetValue(map) == null && Time.realtimeSinceStartup < deadline) yield return null;
        if (anchor.GetValue(map) == null) { Fail("streaming anchor unavailable"); yield break; }
        streamer.enabled = false;
        if (interrupted) map.enabled = false;
        map.SetWaypoint(new Vector2(400f, 400f));
        NeonSaveSystem.RequestAutosave();
        if (save.TrySave(out string blockedMessage) || !blockedMessage.Contains("Schnellreise"))
        { Fail("transition did not reject actual save: " + blockedMessage); yield break; }
        var firstScene = SceneManager.GetActiveScene().handle;
        Debug.Log("FAST TRAVEL OUTAGE UI READY: " + mode +
            ", real primary and backup saved; save blocked, awaiting " + (automatic ? "programmatic abort" : "visible button interaction"));
        deadline = Time.realtimeSinceStartup + 300f;
        bool requested = false;
        while (SceneManager.GetActiveScene().handle.Equals(firstScene) && Time.realtimeSinceStartup < deadline)
        {
            if (automatic && !requested)
            {
                Component owner = interrupted ? GameObject.Find("Fast travel recovery")?.GetComponent(typeof(NeonFastTravelRecovery)) : map;
                if (owner != null && (bool)owner.GetType().GetField("recoveryTimedOut", Private).GetValue(owner))
                {
                    owner.GetType().GetField("abortRequested", Private).SetValue(owner, true);
                    Debug.Log("FAST TRAVEL OUTAGE AUTOMATION: timeout reached; abort requested programmatically");
                    requested = true;
                }
            }
            yield return null;
        }
        if (SceneManager.GetActiveScene().handle.Equals(firstScene)) { Fail("visible abort was not completed in time"); yield break; }
        menu = null;
        while (Time.realtimeSinceStartup < deadline)
        {
            menu = FindFirstObjectByType<NeonPauseMenu>();
            if (menu != null && menu.MainMenuOpen && NeonPauseMenu.IsPaused) break;
            yield return null;
        }
        bool primarySame = File.Exists(path) && System.Convert.ToBase64String(before) == System.Convert.ToBase64String(File.ReadAllBytes(path));
        bool backupSame = File.Exists(backup) && System.Convert.ToBase64String(beforeBackup) == System.Convert.ToBase64String(File.ReadAllBytes(backup));
        if (menu == null || !menu.MainMenuOpen || !primarySame || !backupSame)
        { Fail("main menu=" + (menu != null && menu.MainMenuOpen) + ", primary identical=" + primarySame + ", backup identical=" + backupSame); yield break; }
        Debug.Log("FAST TRAVEL OUTAGE SAVE PASS: primary and backup byte-identical after " + (automatic ? "programmatic" : "visible") + " abort");
        var menuScene = SceneManager.GetActiveScene().handle;
        typeof(NeonPauseMenu).GetMethod("Activate", Private).Invoke(menu, new object[] { 1 });
        while (SceneManager.GetActiveScene().handle.Equals(menuScene) && Time.realtimeSinceStartup < deadline) yield return null;
        bool loaded = false;
        while (Time.realtimeSinceStartup < deadline)
        {
            var newCar = FindFirstObjectByType<PrototypeCarController>();
            var newVilla = newCar != null ? newCar.GetComponent<VillaGarageTransition>() : null;
            var newMap = FindFirstObjectByType<NeonWorldMap>();
            if (newVilla != null && newVilla.InVilla && newMap != null && newMap.HasWaypoint &&
                Vector2.Distance(newMap.Waypoint, new Vector2(200f, 200f)) < .1f) { loaded = true; break; }
            yield return null;
        }
        if (!loaded) { Fail("continue did not restore the saved villa and GPS waypoint"); yield break; }
        Debug.Log("FAST TRAVEL OUTAGE CONTINUE PASS: saved villa and GPS waypoint restored");
        Application.Quit(0);
    }
}

// Exercises the real save/return/load menu actions with a dedicated QA save file.
internal sealed class NeonFastTravelMenuValidation : MonoBehaviour
{
    private static void Fail(string reason)
    { Debug.LogError("FAST TRAVEL MENU RELOAD FAIL: " + reason); Application.Quit(1); }
    private IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        float deadline = Time.realtimeSinceStartup + 30f;
        NeonPauseMenu menu = null;
        while (Time.realtimeSinceStartup < deadline)
        {
            menu = FindFirstObjectByType<NeonPauseMenu>();
            if (menu != null && menu.MainMenuOpen && NeonPauseMenu.IsPaused) break;
            yield return null;
        }
        if (menu == null || !menu.MainMenuOpen || !menu.StartInHouse())
        { Fail("initial menu or house start unavailable"); yield break; }
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var pause = typeof(NeonPauseMenu).GetMethod("Pause", flags);
        var activate = typeof(NeonPauseMenu).GetMethod("Activate", flags);
        if (pause == null || activate == null) { Fail("menu actions unavailable"); yield break; }
        pause.Invoke(menu, null);
        if (!NeonPauseMenu.IsPaused) { Fail("could not pause in house"); yield break; }
        var firstScene = SceneManager.GetActiveScene().handle;
        activate.Invoke(menu, new object[] { 4 }); // actual Save and "Zum Hauptmenü"
        deadline = Time.realtimeSinceStartup + 60f;
        while (SceneManager.GetActiveScene().handle == firstScene && Time.realtimeSinceStartup < deadline) yield return null;
        if (SceneManager.GetActiveScene().handle == firstScene) { Fail("return action did not reload scene"); yield break; }
        menu = null;
        while (Time.realtimeSinceStartup < deadline)
        {
            menu = FindFirstObjectByType<NeonPauseMenu>();
            if (menu != null && menu.MainMenuOpen && NeonPauseMenu.IsPaused) break;
            yield return null;
        }
        if (menu == null || !menu.MainMenuOpen || !NeonPauseMenu.IsPaused)
        { Fail("main menu did not reopen after return"); yield break; }
        Debug.Log("FAST TRAVEL MENU RETURN PASS: real save action reopened the main menu");
        var menuScene = SceneManager.GetActiveScene().handle;
        activate.Invoke(menu, new object[] { 1 }); // actual "Fortsetzen" and load
        deadline = Time.realtimeSinceStartup + 60f;
        while (SceneManager.GetActiveScene().handle == menuScene && Time.realtimeSinceStartup < deadline) yield return null;
        if (SceneManager.GetActiveScene().handle == menuScene) { Fail("continue did not load save"); yield break; }
        bool continued = false;
        while (Time.realtimeSinceStartup < deadline)
        {
            var car = FindFirstObjectByType<PrototypeCarController>();
            var villa = car != null ? car.GetComponent<VillaGarageTransition>() : null;
            var walker = car != null ? car.GetComponent<GarageFirstPerson>() : null;
            if (villa != null && villa.InVilla && walker != null && walker.IsOnFoot && !NeonPauseMenu.IsPaused)
            { continued = true; break; }
            yield return null;
        }
        if (!continued) { Fail("continue did not restore the house and walking state"); yield break; }
        Debug.Log("FAST TRAVEL MENU CONTINUE PASS: real load returned to the villa on foot");
        Application.Quit(0);
    }
}

// Only the isolated QA build contains this runner. The unlock is a test setup;
// the actual streaming, teleport, wheel contacts and camera are game systems.
internal sealed class NeonFastTravelWindowsValidation : MonoBehaviour
{
    private PrototypeCarController drivingCar;
    private bool drive;
    private IEnumerator Start()
    {
        yield return null; yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var map = FindFirstObjectByType<NeonWorldMap>();
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        if (car == null || map == null || streamer == null || body == null || selection == null || selection.ActiveVehicleId != "bmw_m4_f82")
        { Fail("F82 or world systems unavailable"); yield break; }
        var trial = car.GetComponent<PrototypeTimeTrial>();
        if (trial != null && trial.IsModeActive) trial.SetTimeTrialActive(false);
        var point = NeonFastTravelPoints.All[2];
        bool unloadedBefore = !NeonWorldMap.NeighborhoodReady(streamer, point.Position);
        float distance = Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(point.Position.x, point.Position.z));
        NeonFastTravelPoints.Discover(point.Position); // Explicitly prepared unlock in QA-only storage.
        if (!point.Unlocked || !unloadedBefore || distance < 1000f || !map.OpenFastTravel())
        { Fail("test setup: distance=" + distance + ", unloaded=" + unloadedBefore); yield break; }
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var method = typeof(NeonWorldMap).GetMethod("Travel", flags);
        var active = typeof(NeonWorldMap).GetField("traveling", flags);
        if (method == null || active == null) { Fail("travel API unavailable"); yield break; }
        map.StartCoroutine((IEnumerator)method.Invoke(map, new object[] { point }));
        float deadline = Time.realtimeSinceStartup + 120f;
        while ((bool)active.GetValue(map) && Time.realtimeSinceStartup < deadline) yield return null;
        int grounded = 0;
        if (car.wheels != null) foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) grounded++;
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if ((bool)active.GetValue(map) || map.IsOpen || !car.enabled || body.isKinematic ||
            Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(point.Position.x, point.Position.z)) > 5f ||
            !NeonWorldMap.NeighborhoodReady(streamer, point.Position) || grounded < 3 ||
            follow == null || !follow.enabled || Vector3.Distance(follow.transform.position, body.position) > 80f)
        { Fail("arrival failed: " + body.position + ", grounded=" + grounded); yield break; }
        Debug.Log("FAST TRAVEL WINDOWS LONG PASS: prepared unlock, distance=" + distance.ToString("F0") +
            "m, target=" + body.position + ", nine-chunk neighborhood ready, grounded=" + grounded + ", F82 and camera active");
        // Synthetic input drives the real player physics after the teleport.
        // It does not exercise Windows keyboard events or the input bindings.
        map.SetWaypoint(new Vector2(2000f, 1500f));
        var routeAvailable = typeof(NeonWorldMap).GetField("routeAvailable", flags);
        if (!map.HasWaypoint || routeAvailable == null || !(bool)routeAvailable.GetValue(map))
        { Fail("GPS route unavailable after arrival"); yield break; }
        Vector3 driveStart = body.position;
        car.EngineRunning = true; drivingCar = car; drive = true;
        yield return new WaitForSeconds(8f);
        drive = false;
        float driven = Vector3.Distance(driveStart, body.position);
        grounded = 0;
        if (car.wheels != null) foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) grounded++;
        if (driven < 30f || car.SpeedKmh < 5f || grounded < 2 || Vector3.Dot(body.transform.up, Vector3.up) < .9f ||
            !car.enabled || body.isKinematic || !follow.enabled || Vector3.Distance(follow.transform.position, body.position) > 80f ||
            !map.HasWaypoint || !(bool)routeAvailable.GetValue(map))
        { Fail("synthetic drive failed: distance=" + driven + ", speed=" + car.SpeedKmh + ", grounded=" + grounded + ", position=" + body.position); yield break; }
        Debug.Log("FAST TRAVEL WINDOWS DRIVE PASS: synthetic throttle for 8s, distance=" + driven.ToString("F1") +
            "m, speed=" + car.SpeedKmh.ToString("F1") + "km/h, grounded=" + grounded + ", GPS and camera active");
        Application.Quit(0);
    }
    private void LateUpdate()
    {
        if (!drive || drivingCar == null) return;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(PrototypeCarController);
        type.GetField("throttle", flags).SetValue(drivingCar, 1f);
        type.GetField("steering", flags).SetValue(drivingCar, 0f);
        type.GetField("braking", flags).SetValue(drivingCar, false);
        type.GetField("handbraking", flags).SetValue(drivingCar, false);
    }
    private static void Fail(string reason)
    { Debug.LogError("FAST TRAVEL WINDOWS LONG FAIL: " + reason); Application.Quit(1); }
}
#endif
