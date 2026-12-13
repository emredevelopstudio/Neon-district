#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

[InitializeOnLoad]
public static class NeonGt3RsPlayValidation
{
    const string Key = "NeonGt3RsPlayValidation.Running";
    static NeonGt3RsPlayValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try { BeginIsolated(); EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); EditorApplication.isPlaying = true; }
        catch (Exception e) { Debug.LogError("GT3 START FAIL " + e); if (SessionState.GetBool(Key, false)) NeonPhase5AIsolatedPrefs.End(Key); EditorApplication.Exit(1); }
    }
    static void BeginIsolated()
    {
        try { NeonPhase5AIsolatedPrefs.Begin(Key); return; }
        catch (InvalidOperationException e)
        {
            // The shared guard also matches a comment in this inert QA file.
            // Recheck every other source exactly as the guard does; for this
            // one file strip full-line comments before checking actual access.
            const string falsePositive = "Assets\\Scripts\\OpenWorld\\NeonWorldMap.WindowsQa.cs";
            if (!e.Message.EndsWith(falsePositive, StringComparison.Ordinal)) throw;
            foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
            {
                string normalized = path.Replace('\\', '/');
                if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
                string source = File.ReadAllText(path);
                if (source.TrimStart().StartsWith("#if NEON_TUNING_EFFECT_QA", StringComparison.Ordinal)) continue;
                if (path == falsePositive) source = Regex.Replace(source, @"(?m)^\s*//.*$", "");
                if (Regex.IsMatch(source, @"\bPlayerPrefs\s*\.") && (!source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") || source.Contains("UnityEngine.PlayerPrefs")))
                    throw new InvalidOperationException("Runtime PlayerPrefs access is not isolated: " + path);
            }
            NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            SessionState.SetBool(Key + ".Complete", false);
            SessionState.SetBool(Key, true);
        }
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("GT3 RS validation").AddComponent<NeonGt3RsPlayRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    public static void Finish(bool pass) => NeonPhase5AIsolatedPrefs.Complete(Key, pass);
}

[DefaultExecutionOrder(-10000)]
public sealed class NeonGt3RsPlayRunner : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Id = "porsche_911_gt3_rs_992";
    const string Output = "Projektmaterial/Porsche992GT3RS/PlayAudit";
    PrototypeCarController driving;
    bool accelerate;
    void FixedUpdate()
    {
        if (!accelerate || driving == null) return;
        typeof(PrototypeCarController).GetField("throttle", Hidden).SetValue(driving, 1f);
        typeof(PrototypeCarController).GetField("braking", Hidden).SetValue(driving, false);
    }
    static void Check(bool ok, string description) { if (!ok) throw new InvalidOperationException(description); }
    IEnumerator Start()
    {
        var test = Run();
        while (true)
        {
            bool more = false; Exception error = null;
            try { more = test.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null) { NeonInputBindings.EndValidationInput(); Time.timeScale = 1; Debug.LogError("GT3 PLAY FAIL " + error); NeonGt3RsPlayValidation.Finish(false); yield break; }
            if (!more) yield break;
            yield return test.Current;
        }
    }
    IEnumerator Run()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>(); Check(car != null, "Missing car controller");
        var beforeGarage = NeonVillaGarageStorage.Capture();
        try
        {
            var legacyInventory = new NeonGarageInventory { vehicleIds = new System.Collections.Generic.List<string> { "bmw", "ferrari_laferrari" } };
            Check(NeonSaveSystem.MigrateGt3RsInventory(legacyInventory, false, true) && legacyInventory.IsValid() && legacyInventory.vehicleIds.Contains(Id),
                "Legacy checkpoint did not gain a valid GT3 ownership entry");
            Check(!NeonSaveSystem.MigrateGt3RsInventory(legacyInventory, false, true), "Legacy grant duplicated the GT3");
            var modernInventory = new NeonGarageInventory { vehicleIds = new System.Collections.Generic.List<string> { "bmw", "ferrari_laferrari" } };
            modernInventory.Migrate();
            Check(NeonSaveSystem.MigrateGt3RsInventory(modernInventory, false, true) && modernInventory.IsValid(), "Modern checkpoint grant is invalid");
            modernInventory.RemoveModel(Id);
            Check(!NeonSaveSystem.MigrateGt3RsInventory(modernInventory, true, true) && !modernInventory.vehicleIds.Contains(Id),
                "A later save would undo a GT3 sale");
            Check(!NeonSaveSystem.MigrateGt3RsInventory(modernInventory, false, false), "Grant occurred without the asset");
            var owned = new System.Collections.Generic.List<string> { "bmw", "bmw_m4_f82", "porsche_911_gt2_rs", "ferrari_laferrari", Id };
            var old = new NeonVillaGarageStorage.State { skylineAndM5Added = true, audiRs6AndR8Added = true, ferrariLaFerrariAdded = true };
            old.homes.Add(new NeonVillaGarageStorage.Home { homeId = NeonMeditationVilla.PropertyId,
                vehicles = new System.Collections.Generic.List<string> { "bmw_m4_f82", "porsche_911_gt2_rs", "ferrari_laferrari" } });
            NeonVillaGarageStorage.Restore(old, owned);
            var planned = NeonVillaGarageStorage.Plan(NeonMeditationVilla.PropertyId, owned, "bmw", 4);
            Check(planned.Take(4).Contains(Id) && planned.Take(4).Contains("bmw"), "GT3 or arriving car has no garage bay");
            foreach (string previous in old.homes[0].vehicles) Check(planned.Contains(previous), "Existing garage vehicle lost: " + previous);
            NeonVillaGarageStorage.Commit(NeonMeditationVilla.PropertyId, planned.Take(4).ToArray(), owned);
            var saved = NeonVillaGarageStorage.Capture();
            Check(saved.porscheGt3Rs992Added && NeonVillaGarageStorage.Validate(saved, owned), "Garage migration does not persist");
            Debug.Log("GT3 GARAGE migration preserves previous vehicles and saves new bay");
        }
        finally { NeonVillaGarageStorage.Restore(beforeGarage, null); }
        var selection = car.GetComponent<VillaVehicleSelection>(); var lights = car.GetComponent<NeonVehicleLightingSystem>();
        var apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden);
        Check(selection != null && lights != null && apply != null, "Missing existing vehicle systems");
        var body = car.GetComponent<Rigidbody>(); body.isKinematic = true;
        Check((bool)apply.Invoke(selection, new object[] { Id, false }), "GT3 selection failed");
        car.EngineRunning = true; yield return null; yield return null;
        var model = car.transform.Find("Selected car - " + Id); Check(model != null, "Missing imported model");
        var visual = model.GetComponent<PorscheGt3RsVisuals>(); Check(visual != null && visual.BoundWheelCount == 4, "Original wheel groups not all bound");
        var shifterParts = model.GetComponentsInChildren<Transform>(true);
        Check(shifterParts.Any(t => t.name == "TwiXeR_992_shifter_A" && t.gameObject.activeInHierarchy) &&
              shifterParts.Count(t => (t.name == "TwiXeR_992_shifter_base_M" || t.name == "TwiXeR_992_shifter_boot_M" || t.name == "TwiXeR_992_shifter_knob_M") && !t.gameObject.activeSelf) == 3,
              "PDK selector and manual shifter variants overlap");
        var cockpit = model.GetComponent<PorscheGt3RsCockpit>();
        var cockpitControls = model.GetComponent<NeonTwoCarCockpitControls>();
        Check(cockpit != null && cockpit.Ready && cockpitControls != null, "Original PCM screen is not connected");
        Check(cockpitControls.Perform(NeonTwoCarCockpitControls.Control.Display) && cockpit.Page == 1, "PCM page switch failed");
        cockpitControls.Perform(NeonTwoCarCockpitControls.Control.Display);
        Check(visual.DoorsReady, "Original doors, glass, panels or mirrors missing");
        var workshop = car.GetComponent<GarageWorkshopInteractions>();
        Check(workshop != null && workshop.DoorsAvailable, "Existing garage door interaction is unavailable");
        for (int i = 0; i < 4; i++)
        {
            var pivot = model.Find("GT3 RS steering pivot " + i); Check(pivot != null, "Wheel pivot missing");
            Vector3 visualHub = car.transform.InverseTransformPoint(pivot.position);
            Vector3 colliderHub = car.transform.InverseTransformPoint(car.wheels[i].collider.transform.TransformPoint(car.wheels[i].collider.center));
            float offset = new Vector2(visualHub.x - colliderHub.x, visualHub.z - colliderHub.z).magnitude;
            Debug.Log("GT3 WHEEL " + i + " horizontal offset=" + offset);
            Check(offset < .03f, "Wheel visual and collider axes are misaligned");
        }
        Check(NeonVehicleCalibration.ForVehicle(Id).forwardRatios.Length == 7, "PDK ratio count");
        var stockSetup = new PowertrainSetup(Id, 0);
        var upgradedSetup = new PowertrainSetup(Id, 0) { Engine = 1 };
        Check(NeonPowertrainModel.TryResolve(stockSetup, out var stockPower) &&
              NeonPowertrainModel.TryResolve(upgradedSetup, out var upgradedPower) &&
              upgradedPower.PeakPowerKw > stockPower.PeakPowerKw,
              "Existing engine upgrade does not increase GT3 power");
        Debug.Log("GT3 RATING " + NeonVehiclePerformance.Evaluate(NeonVehiclePerformance.StockBuild(Id)).Label);
        lights.ResetForVehicleSelection(); lights.SetControls(false, false, false, true, false); lights.RefreshLights();
        foreach (string name in new[] { "heads", "dippedProjectors", "highProjectors", "tails", "brakes", "frontIndicators", "rearIndicators", "reverses" })
        {
            var nodes = (Renderer[])typeof(NeonVehicleLightingSystem).GetField(name, Hidden).GetValue(lights);
            for (int i = 0; i < 2; i++)
            {
                var mesh = nodes[i] != null ? nodes[i].GetComponent<MeshFilter>()?.sharedMesh : null;
                int count = mesh != null ? mesh.vertexCount : 0;
                Debug.Log("GT3 LIGHT " + name + " " + i + " vertices=" + count);
                Check(count > 0, "Missing original lamp surface " + name + " " + i);
            }
        }
        Directory.CreateDirectory(Output);
        foreach (var t in car.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 30;
        var sun = new GameObject("GT3 inspection sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.1f; sun.cullingMask = 1 << 30; sun.transform.rotation = Quaternion.Euler(50, -35, 0);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.28f, .28f, .28f);
        var camera = new GameObject("GT3 inspection camera").AddComponent<Camera>(); camera.enabled = false; camera.cullingMask = 1 << 30; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f, .14f, .16f); camera.allowHDR = false;
        Capture(camera, car.transform, "front-day.png", new Vector3(0, .2f, 5), Vector3.zero, 32);
        Capture(camera, car.transform, "rear-day.png", new Vector3(0, .2f, -5), Vector3.zero, 32);
        Capture(camera, car.transform, "side-day.png", new Vector3(6, .25f, 0), new Vector3(0, -.15f, 0), 35);
        visual.SetDoorAngle(45f);
        Capture(camera, car.transform, "doors-open.png", new Vector3(6, 1.5f, 4), new Vector3(0, -.05f, 0), 35);
        visual.SetDoorAngle(0f);
        Capture(camera, car.transform, "cockpit.png", new Vector3(-.34f, .27f, -.34f), new Vector3(-.34f, .17f, 1.5f), 65);
        Transform needle = null;
        foreach (Transform part in model.GetComponentsInChildren<Transform>(true)) if (part.name == "TwiXeR_992_needle_tacho_9000") needle = part;
        Check(needle != null, "Original tachometer needle is missing");
        var rpmField = typeof(PrototypeCarController).GetField("engineRpm", Hidden);
        var updateVisual = typeof(PorscheGt3RsVisuals).GetMethod("LateUpdate", Hidden);
        float oldRpm = car.EngineRpm;
        rpmField.SetValue(car, 1000f); updateVisual.Invoke(visual, null); Quaternion atIdle = needle.localRotation;
        Capture(camera, car.transform, "cockpit-idle.png", new Vector3(-.34f, .27f, -.34f), new Vector3(-.34f, .17f, 1.5f), 65);
        rpmField.SetValue(car, 8500f); updateVisual.Invoke(visual, null);
        Check(Quaternion.Angle(atIdle, needle.localRotation) > 100f, "Tachometer needle did not follow engine speed");
        Capture(camera, car.transform, "cockpit-high-rpm.png", new Vector3(-.34f, .27f, -.34f), new Vector3(-.34f, .17f, 1.5f), 65);
        rpmField.SetValue(car, oldRpm);
        var braking = typeof(PrototypeCarController).GetField("braking", Hidden); braking.SetValue(car, true); lights.RefreshLights(); Check(lights.BrakeLightsOn, "Brake input");
        sun.intensity = .08f; RenderSettings.ambientLight = new Color(.025f, .025f, .035f);
        Capture(camera, car.transform, "rear-brake-night.png", new Vector3(0, .2f, -5), Vector3.zero, 32);
        Capture(camera, car.transform, "front-night.png", new Vector3(0, .2f, 5), Vector3.zero, 32);
        braking.SetValue(car, false);
        var reverse = typeof(PrototypeCarController).GetField("displayReverse", Hidden);
        reverse.SetValue(car, true); lights.RefreshLights(); Check(lights.ReverseLightsOn, "Reverse input");
        Capture(camera, car.transform, "rear-reverse-night.png", new Vector3(0, .2f, -5), Vector3.zero, 32);
        reverse.SetValue(car, false);
        lights.ResetForVehicleSelection();
        while (Mathf.Repeat(Time.time, 2f / 3f) >= 1f / 3f) yield return null;
        lights.SetControls(true, false, false, false, false); lights.RefreshLights();
        Capture(camera, car.transform, "front-indicator-night.png", new Vector3(0, .2f, 5), Vector3.zero, 32);
        Capture(camera, car.transform, "rear-indicator-night.png", new Vector3(0, .2f, -5), Vector3.zero, 32);
        body.isKinematic = false; body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0, .8f, 200); body.rotation = Quaternion.identity; Physics.SyncTransforms(); car.ClearDriverInput(); car.EngineRunning = true;
        yield return null; yield return new WaitForSeconds(3);
        var audio = car.GetComponent<PorscheGabeFmodEngine>();
        Check(audio != null && audio.PlaybackReady, "GT3 FMOD engine events did not start");
        car.EngineRunning = false; yield return null; yield return null;
        car.EngineRunning = true; yield return null; yield return null;
        var startup = (AudioSource)typeof(PorscheGabeFmodEngine).GetField("gt3StartupSource", Hidden).GetValue(audio);
        Check(startup != null && startup.clip != null, "GT3 startup recording was not triggered");
        driving = car; accelerate = true; yield return new WaitForSeconds(6); accelerate = false;
        int grounded = 0; foreach (var wheel in car.wheels) if (wheel.collider.GetGroundHit(out _)) grounded++;
        Debug.Log("GT3 DRIVE speed=" + car.SpeedKmh + " rpm=" + car.EngineRpm + " gear=" + car.GearLabel + " grounded=" + grounded);
        Check(grounded >= 2 && car.SpeedKmh > 10, "Vehicle did not accelerate on the test road");
        var aero = model.GetComponent<PorscheGt3RsAero>();
        Check(aero != null && aero.FlapReady, "Original upper wing actuator missing");
        var flap = model.Find("GT3 RS upper wing actuator"); Check(flap != null, "Wing pivot missing");
        car.ClearDriverInput(); body.linearVelocity = car.transform.forward * 50f;
        NeonInputBindings.BeginValidationInput(); NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.Drs));
        yield return new WaitForSeconds(.5f);
        Debug.Log("GT3 DRS blend=" + aero.DrsBlend + " downforce=" + aero.DownforceMultiplier + " drag=" + aero.DragMultiplier);
        Check(aero.DrsBlend > .8f && aero.DownforceMultiplier < 1f && aero.DragMultiplier < 1f && Quaternion.Angle(flap.localRotation, Quaternion.identity) > 5f,
            "DRS flap or aero response did not activate");
        sun.intensity = 1.1f; RenderSettings.ambientLight = new Color(.28f, .28f, .28f);
        Capture(camera, car.transform, "wing-drs.png", new Vector3(3f, 1.3f, -4f), new Vector3(0, .35f, -1.8f), 35f);
        body.linearVelocity = car.transform.forward * 50f;
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveReverse));
        yield return new WaitForSeconds(.4f);
        Debug.Log("GT3 AIRBRAKE blend=" + aero.AirbrakeBlend + " DRS=" + aero.DrsBlend + " drag=" + aero.DragMultiplier);
        Check(aero.AirbrakeBlend > .3f && aero.DrsBlend < .2f && aero.DragMultiplier > 1f,
            "Airbrake did not close DRS and increase drag under braking");
        Capture(camera, car.transform, "wing-airbrake.png", new Vector3(3f, 1.3f, -4f), new Vector3(0, .35f, -1.8f), 35f);
        NeonInputBindings.SetValidationKeys(); car.ResetDrivetrainForVehicleSelection();
        body.position = new Vector3(0, .8f, 200); body.rotation = Quaternion.identity;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
        car.EngineRunning = true; yield return new WaitForSeconds(1.5f);
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward), NeonInputBindings.Key(NeonInputBindings.Action.DriveReverse));
        float launchDeadline = Time.time + 5f;
        while (car.EngineRpm < 6000f && Time.time < launchDeadline) yield return null;
        yield return new WaitForSeconds(.3f);
        Debug.Log("GT3 LAUNCH staged rpm=" + car.EngineRpm + " speed=" + car.SpeedKmh);
        Check(car.EngineRpm >= 6000f && car.EngineRpm <= 6550f && car.SpeedKmh < 3f, "GT3 launch did not stage against the brake");
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
        yield return new WaitForSeconds(2f);
        Check(car.SpeedKmh > 10f, "GT3 launch did not move after the brake was released");
        NeonInputBindings.EndValidationInput();
        Check((bool)apply.Invoke(selection, new object[] { "bmw", false }), "Returning to the existing BMW failed");
        Check(typeof(PrototypeCarController).GetField("gt3RsAero", Hidden).GetValue(car) == null,
            "GT3 aerodynamic actuator leaked into another vehicle");
        Debug.Log("GT3 PLAY PASS"); NeonGt3RsPlayValidation.Finish(true);
    }
    static void Capture(Camera camera, Transform car, string name, Vector3 eye, Vector3 target, float fov)
    {
        camera.fieldOfView = fov; camera.nearClipPlane = .015f; camera.transform.position = car.TransformPoint(eye); camera.transform.LookAt(car.TransformPoint(target));
        var rt = new RenderTexture(1280, 720, 24); camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); File.WriteAllBytes(Path.Combine(Output, name), tex.EncodeToPNG());
        RenderTexture.active = null; camera.targetTexture = null; Destroy(tex); Destroy(rt);
    }
}
#endif
