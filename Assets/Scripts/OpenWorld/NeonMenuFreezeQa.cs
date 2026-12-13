using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit Windows-only diagnostic; no production save is read or written.
public sealed class NeonMenuFreezeQa : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    PrototypeCarController car;
    bool drive;
    string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-freeze-qa") < 0 || FindAnyObjectByType<NeonMenuFreezeQa>() != null) return;
        var obj = new GameObject("Main menu Porsche freeze diagnostic"); DontDestroyOnLoad(obj); obj.AddComponent<NeonMenuFreezeQa>();
    }
    IEnumerator Start()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-neon-menu-proof") output = args[i + 1];
        if (string.IsNullOrEmpty(output)) { Application.Quit(1); yield break; }
        Directory.CreateDirectory(output); Application.runInBackground = true;
        double limit = Time.realtimeSinceStartupAsDouble + 360;
        while (FindAnyObjectByType<NeonPauseMenu>() == null && Time.realtimeSinceStartupAsDouble < limit) yield return null;
        NeonMenuPreloader.EnsureStarted();
        while ((!NeonMenuPreloader.Ready || FindAnyObjectByType<NeonPauseMenu>() == null) && NeonMenuPreloader.Error == null && Time.realtimeSinceStartupAsDouble < limit) yield return null;
        if (!NeonMenuPreloader.Ready) { Finish(false, "Menu preload: " + NeonMenuPreloader.Error); yield break; }
        var menu = FindAnyObjectByType<NeonPauseMenu>();
        if (menu == null || !menu.MainMenuOpen) { Finish(false, "Main menu not active"); yield break; }
        var initialLighting = FindAnyObjectByType<NeonCityLighting>();
        var initialSettings = FindAnyObjectByType<NeonGameSettings>();
        if (initialLighting == null || initialSettings == null) { Finish(false, "Initial day/night controller unavailable"); yield break; }
        initialLighting.SetNight(false);
        if (!initialSettings.ToggleNightMode() || !initialLighting.IsNight) { Finish(false, "Night mode unavailable in main menu"); yield break; }
        bool exterior = Array.IndexOf(args, "-neon-exterior-qa") >= 0;
        if (exterior)
        {
            typeof(NeonSaveSystem).GetField("pendingPosition", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true);
            bool suzuka = Array.IndexOf(args, "-neon-suzuka-restore-qa") >= 0;
            typeof(NeonSaveSystem).GetField("pendingVehiclePosition", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, suzuka ? new Vector3(7176.5278f, 13.0113f, -1615.5906f) : new Vector3(0, .8f, 0));
            typeof(NeonSaveSystem).GetField("pendingVehicleYaw", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, suzuka ? 140.9308f : 0f);
        }
        else typeof(NeonSaveSystem).GetField("pendingInterior", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null,
            new VillaGarageTransition.SavedInteriorState { poiLayoutRevision=NeonExactPoiLayout.ActiveRevision, carPosition = VillaInteriorEnvironment.GarageEntry, carYaw = 0, onFoot = false });
        NeonStartMenu.ContinueAfterReload = true;
        typeof(NeonPauseMenu).GetMethod("Resume", Private).Invoke(menu, null);
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        yield return null;
        while ((NeonStartMenu.ContinueAfterReload || NeonWorldLoading.IsLoading) && Time.realtimeSinceStartupAsDouble < limit) yield return null;
        car = FindAnyObjectByType<PrototypeCarController>();
        var loadedLighting = FindAnyObjectByType<NeonCityLighting>();
        var loadedSettings = FindAnyObjectByType<NeonGameSettings>();
        if (loadedLighting == null || loadedSettings == null || !loadedLighting.IsNight || !loadedSettings.ToggleNightMode() || loadedLighting.IsNight)
        { Finish(false, "Day/night state did not survive world reload or toggle"); yield break; }
        var villa = car != null ? car.GetComponent<VillaGarageTransition>() : null;
        var walker = car != null ? car.GetComponent<GarageFirstPerson>() : null;
        if (car == null || villa == null || (!exterior && !villa.InVilla) || walker == null || Time.timeScale <= 0 || NeonPauseMenu.IsPaused)
        { Finish(false, "After main menu: scale=" + Time.timeScale + "; paused=" + NeonPauseMenu.IsPaused + "; loading=" + NeonWorldLoading.IsLoading); yield break; }
        var house = FindAnyObjectByType<VillaInteriorEnvironment>();
        if (house == null || house.GarageFloor == null || house.GetComponentsInChildren<Renderer>().Length < 20)
        { Finish(false, "Villa geometry missing after scene reload"); yield break; }
        if (exterior)
        {
            var camera = Camera.main;
            var follow = FindAnyObjectByType<PrototypeFollowCamera>();
            var grass = FindAnyObjectByType<NeonInstancedGrass>();
            if (camera == null || grass == null || !grass.ResourcesReady)
            { Finish(false, "Outdoor camera or grass missing"); yield break; }
            bool followEnabled = follow != null && follow.enabled;
            if (followEnabled) follow.enabled = false;
            Vector3 cameraPosition = camera.transform.position; Quaternion cameraRotation = camera.transform.rotation;
            camera.transform.position = new Vector3(10, 10, -35);
            camera.transform.rotation = Quaternion.LookRotation(new Vector3(-26, 3, 2) - camera.transform.position);
            for (int i = 0; i < 4; i++) yield return null;
            grass.Coverage(camera, out int required, out int missing);
            Debug.Log("VILLA RELOAD VISUAL QA: renderers=" + house.GetComponentsInChildren<Renderer>().Length +
                "; grassInstances=" + grass.Instances + "; grassDrawCalls=" + grass.DrawCalls + "; missing=" + missing + "/" + required);
            ScreenCapture.CaptureScreenshot(Path.Combine(output, "Villa-after-reload.png"));
            yield return new WaitForEndOfFrame();
            camera.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
            if (followEnabled) follow.enabled = true;
        }
        var selector = car.GetComponent<VillaVehicleSelection>();
        if (!exterior)
        {
            if (walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Private).Invoke(walker, null);
            var door = NeonExteriorGarageDoor.EnsureCreated();
            if (door == null || !door.PrepareOpenForLoad() || !villa.LeaveVilla()) { Finish(false, "Garage departure unavailable"); yield break; }
        }
        var select = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
        if (selector == null || !(bool)select.Invoke(selector, new object[] { "porsche_911_gt2_rs", false })) { Finish(false, "GT2 unavailable"); yield break; }
        menu = FindAnyObjectByType<NeonPauseMenu>();
        typeof(NeonPauseMenu).GetMethod("Pause", Private).Invoke(menu, null);
        if (!NeonPauseMenu.IsPaused || menu.MainMenuOpen || Time.timeScale != 0) { Finish(false, "Pause did not open correctly"); yield break; }
        if (!loadedSettings.ToggleNightMode() || !loadedLighting.IsNight || !loadedSettings.ToggleNightMode() || loadedLighting.IsNight)
        { Finish(false, "Day/night toggle failed while paused"); yield break; }
        Debug.Log("NIGHT MODE QA PASS: main menu, scene reload and pause settings");
        typeof(NeonPauseMenu).GetMethod("Activate", Private).Invoke(menu, new object[] { 3 });
        if (!(bool)typeof(NeonPauseMenu).GetField("settingsOpen", Private).GetValue(menu)) { Finish(false, "Pause settings did not open"); yield break; }
        yield return null;
        typeof(NeonPauseMenu).GetMethod("Resume", Private).Invoke(menu, null);
        if (NeonPauseMenu.IsPaused || Time.timeScale <= 0) { Finish(false, "Pause did not resume"); yield break; }
        if (exterior)
        {
            var map = FindAnyObjectByType<NeonWorldMap>();
            if (map == null || !map.TryOpenMap() || !map.IsOpen || Time.timeScale != 0)
            { Finish(false, "World map did not open"); yield break; }
            map.SetWaypoint(new Vector2(250, 250));
            if (!map.HasWaypoint) { Finish(false, "World map waypoint could not be set"); yield break; }
            yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(output, "Weltkarte.png"));
            yield return new WaitForEndOfFrame();
            map.ClearWaypoint();
            typeof(NeonWorldMap).GetMethod("CloseMap", Private).Invoke(map, null);
            if (map.IsOpen || Time.timeScale <= 0) { Finish(false, "World map did not resume game"); yield break; }
            Debug.Log("WORLD MAP MENU QA PASS: open, waypoint, clear and resume");
        }
        var body = car.GetComponent<Rigidbody>();
        car.ResetDrivetrainForVehicleSelection(); car.EngineRunning = true;
        float fixedBefore = Time.fixedTime; Vector3 start = body.position; drive = true;
        double end = Time.realtimeSinceStartupAsDouble + 8;
        while (Time.realtimeSinceStartupAsDouble < end) yield return null;
        drive = false;
        float metres = Vector3.ProjectOnPlane(body.position - start, Vector3.up).magnitude;
        bool ok = Time.timeScale > 0 && Time.fixedTime - fixedBefore > 2 && Physics.simulationMode == SimulationMode.FixedUpdate && car.enabled && !body.isKinematic && body.constraints != RigidbodyConstraints.FreezeAll && metres > 2;
        Finish(ok, "fixedSeconds=" + (Time.fixedTime - fixedBefore) + "; timeScale=" + Time.timeScale + "; carEnabled=" + car.enabled + "; constraints=" + body.constraints + "; metres=" + metres + "; speed=" + car.SpeedKmh);
    }
    void LateUpdate()
    {
        if (!drive || car == null) return;
        typeof(PrototypeCarController).GetField("throttle", Private).SetValue(car, 1f);
        typeof(PrototypeCarController).GetField("braking", Private).SetValue(car, false);
        typeof(PrototypeCarController).GetField("handbraking", Private).SetValue(car, false);
    }
    void Finish(bool ok, string detail)
    {
        File.WriteAllText(Path.Combine(output, "MainMenu-GT2.txt"), (ok ? "PASS " : "FAIL ") + detail);
        Debug.Log("MAIN MENU GT2 FREEZE QA " + (ok ? "PASS " : "FAIL ") + detail);
        Application.Quit(ok ? 0 : 1);
    }
}
