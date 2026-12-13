using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// Enabled only by the dedicated, save-isolated diagnostic command line.
[DefaultExecutionOrder(-10000)]
public sealed class NeonGt3RsWindowsQa : MonoBehaviour
{
    const string Id = "porsche_911_gt3_rs_992";
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    string output;
    PrototypeCarController car;
    bool accelerate, stageLaunch, launchRun;
    float accelerationStart, hundredSeconds = -1f;
    float nextTrace;
    readonly StringBuilder accelerationTrace = new StringBuilder("mode,seconds,speed_kmh,rpm,gear,engine_torque_nm,grounded\n");
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (!Application.isEditor && SceneManager.GetActiveScene().path == "Assets/OpenWorld/NeonDistrictOpenWorld.unity" &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-gt3rs-qa") >= 0)
            new GameObject("GT3 RS Windows QA").AddComponent<NeonGt3RsWindowsQa>();
    }
    void FixedUpdate()
    {
        if (car == null) return;
        if (stageLaunch)
        {
            typeof(PrototypeCarController).GetField("throttle", Hidden).SetValue(car, 1f);
            typeof(PrototypeCarController).GetField("braking", Hidden).SetValue(car, true);
            typeof(PrototypeCarController).GetField("brakePedalScale", Hidden).SetValue(car, 1f);
            typeof(PrototypeCarController).GetField("gt3LaunchStaging", Hidden).SetValue(car, true);
            return;
        }
        if (!accelerate) return;
        typeof(PrototypeCarController).GetField("throttle", Hidden).SetValue(car, 1f);
        typeof(PrototypeCarController).GetField("braking", Hidden).SetValue(car, false);
        typeof(PrototypeCarController).GetField("gt3LaunchStaging", Hidden).SetValue(car, false);
        if (hundredSeconds < 0f && car.SpeedKmh >= 100f) hundredSeconds = Time.fixedTime - accelerationStart;
        if (Time.fixedTime >= nextTrace)
        {
            nextTrace = Time.fixedTime + .2f;
            int grounded = 0; foreach (var wheel in car.wheels) if (wheel.collider.GetGroundHit(out _)) grounded++;
            var c = System.Globalization.CultureInfo.InvariantCulture;
            accelerationTrace.Append(launchRun ? "LaunchSimulation" : car.CurrentHandlingMode.ToString()).Append(',').Append((Time.fixedTime - accelerationStart).ToString("F2", c)).Append(',')
                .Append(car.SpeedKmh.ToString("F2", c)).Append(',').Append(car.EngineRpm.ToString("F0", c)).Append(',')
                .Append(car.GearLabel).Append(',').Append(car.CurrentEngineTorqueNm.ToString("F1", c)).Append(',').Append(grounded).AppendLine();
        }
    }
    IEnumerator Start()
    {
        var routine = Run();
        while (true)
        {
            bool more = false; Exception error = null;
            try { more = routine.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null)
            {
                Debug.LogError("GT3 WINDOWS FAIL " + error);
                if (!string.IsNullOrEmpty(output)) File.WriteAllText(Path.Combine(output, "FAILED.txt"), error.ToString());
                Application.Quit(1); yield break;
            }
            if (!more) yield break;
            yield return routine.Current;
        }
    }
    static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    IEnumerator Run()
    {
        var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-neon-gt3rs-output");
        output = Path.GetFullPath(index >= 0 && index + 1 < args.Length ? args[index + 1] : "GT3RSWindowsQA");
        Directory.CreateDirectory(output); Application.runInBackground = true;
        for (int i = 0; i < 60; i++) yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun, "Save isolation missing");
        car = FindFirstObjectByType<PrototypeCarController>();
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        Check(car != null && collection != null, "Vehicle or garage missing");
        // Diagnostic players deliberately never grant the new car in the
        // real save. Add it to this in-memory test collection if needed.
        Check(collection.TryAddOwnedVehicle(Id) && collection.OwnedVehicleIds.Contains(Id), "GT3 test ownership missing");
        var selection = car.GetComponent<VillaVehicleSelection>(); var lights = car.GetComponent<NeonVehicleLightingSystem>();
        var apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden);
        var body = car.GetComponent<Rigidbody>(); body.isKinematic = true;
        Check((bool)apply.Invoke(selection, new object[] { Id, false }), "Selection failed");
        car.EngineRunning = true; yield return null; yield return null;
        var model = car.transform.Find("Selected car - " + Id);
        Check(model != null && model.GetComponent<PorscheGt3RsVisuals>()?.BoundWheelCount == 4, "Four original wheels not connected");
        for (int i = 0; i < 4; i++)
        {
            var roll = model.Find("GT3 RS steering pivot " + i)?.Find("GT3 RS rolling pivot " + i);
            Check(roll != null, "GT3 rolling pivot missing " + i);
            var adapters = new System.Collections.Generic.List<Transform>();
            foreach (Transform child in roll) if (child.name == "GT3 RS visual wheel size") adapters.Add(child);
            Check(adapters.Count == 2, "GT3 rim/tyre size adapters missing " + i);
            float rim = WheelBounds(adapters[0]).size.y;
            float tyre = WheelBounds(adapters[1]).size.y;
            float expectedTyre = car.wheels[i].collider.radius * 2f * Mathf.Abs(car.wheels[i].collider.transform.lossyScale.y);
            Debug.Log("GT3 WHEEL DIAMETER " + i + " rim=" + rim + " tyre=" + tyre + " collider=" + expectedTyre);
            Check(rim > .48f && rim < .59f && Mathf.Abs(tyre - expectedTyre) < .035f, "GT3 visible wheel diameter mismatch " + i);
        }
        var cockpit = model.GetComponent<PorscheGt3RsCockpit>(); var controls = model.GetComponent<NeonTwoCarCockpitControls>();
        Check(cockpit != null && cockpit.Ready && controls != null, "GT3 PCM display unavailable");
        Check(controls.Perform(NeonTwoCarCockpitControls.Control.Display) && cockpit.Page == 1, "GT3 PCM page switch failed");
        controls.Perform(NeonTwoCarCockpitControls.Control.Display);
        Check(NeonVehicleCalibration.TryForVehicle(Id, out var profile) && profile.forwardRatios.Length == 7, "Seven-speed profile missing");
        lights.ResetForVehicleSelection(); lights.SetControls(false, false, false, true, false); lights.RefreshLights();
        Check(lights.HeadlightsOn, "Headlight control failed");
        var slots = (System.Collections.IList)typeof(NeonVehicleLightingSystem).GetField("originalOpticSlots", Hidden).GetValue(lights);
        int gt3DrlSlots = 0;
        foreach (var slot in slots) if (slot.GetType().GetField("kind").GetValue(slot).ToString() == "VehicleRunning") gt3DrlSlots++;
        Check(gt3DrlSlots == 2, "GT3 original four-point diode materials not bound on both sides");
        var engine = car.GetComponent<PorscheGabeFmodEngine>();
        float deadline = Time.realtimeSinceStartup + 15f;
        while (engine != null && !engine.PlaybackReady && Time.realtimeSinceStartup < deadline) yield return null;
        Check(engine != null && engine.PlaybackReady, "GT3 soundbank did not start");
        car.EngineRunning = false; yield return null; yield return null;
        car.EngineRunning = true; yield return null; yield return null;
        var startup = (AudioSource)typeof(PorscheGabeFmodEngine).GetField("gt3StartupSource", Hidden).GetValue(engine);
        Check(startup != null && startup.clip != null, "GT3 startup recording was not triggered");
        body.isKinematic = false; body.position = new Vector3(0, .8f, 200); body.rotation = Quaternion.identity;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
        yield return new WaitForSeconds(3);
        body.isKinematic = true;
        var main = Camera.main; Check(main != null, "Main camera missing");
        var camera = new GameObject("GT3 QA capture").AddComponent<Camera>(); camera.CopyFrom(main); camera.enabled = false; camera.nearClipPlane = .02f;
        var lighting = FindFirstObjectByType<NeonCityLighting>(); Check(lighting != null, "Day/night system missing");
        lighting.SetNight(false); while (lighting.IsTransitioning) yield return null;
        yield return new WaitForSeconds(1);
        lights.SetControls(false, false, false, true, false);
        var walkerField = typeof(NeonVehicleLightingSystem).GetField("walker", Hidden);
        var savedWalker = walkerField.GetValue(lights); walkerField.SetValue(lights, null); lights.RefreshLights();
        Check(lights.DaytimeRunningLightsOn, "GT3 daytime lights unavailable");
        Capture(camera, "day-drl-close.png", new Vector3(0f, .28f, 4.2f), new Vector3(0, .03f, 1.5f), 26f);
        walkerField.SetValue(lights, savedWalker); lights.SetControls(false, false, false, true, false); lights.RefreshLights();
        Capture(camera, "day-front.png", new Vector3(3.5f, 1.5f, 5.4f), new Vector3(0, 0, 0));
        Capture(camera, "day-side.png", new Vector3(6f, .3f, 0f), new Vector3(0, -.15f, 0), 35f);
        Capture(camera, "day-rear.png", new Vector3(-3.5f, 1.5f, -5.4f), new Vector3(0, 0, 0));
        Capture(camera, "cockpit.png", new Vector3(-.34f, .27f, -.34f), new Vector3(-.34f, .17f, 1.5f), 65f);
        lighting.SetNight(true); while (lighting.IsTransitioning) yield return null;
        lights.ResetForVehicleSelection(); lights.SetControls(false, false, false, true, false); lights.RefreshLights();
        Check(lights.HeadlightsOn, "Night headlight control failed"); yield return new WaitForSeconds(1);
        Capture(camera, "night-front.png", new Vector3(3.5f, 1.5f, 5.4f), new Vector3(0, 0, 0));
        Capture(camera, "night-rear.png", new Vector3(-3.5f, 1.5f, -5.4f), new Vector3(0, 0, 0));
        // A hidden Windows player may not render its normal window. Explicitly
        // render a 1080p frame every iteration so the diagnostic measures a
        // real offscreen scene rather than an idle, uncapped update loop.
        var performanceTarget = new RenderTexture(1920, 1080, 24); camera.targetTexture = performanceTarget;
        float warmUntil = Time.realtimeSinceStartup + 5f;
        while (Time.realtimeSinceStartup < warmUntil) { camera.Render(); yield return null; }
        var times = new List<float>(); float until = Time.realtimeSinceStartup + 15f;
        while (Time.realtimeSinceStartup < until) { camera.Render(); yield return null; if (Time.unscaledDeltaTime > 0f) times.Add(Time.unscaledDeltaTime); }
        camera.targetTexture = null; Destroy(performanceTarget);
        times.Sort(); float average = times.Count / times.Sum();
        int count = Mathf.Max(1, Mathf.CeilToInt(times.Count * .01f));
        float low = count / times.Skip(times.Count - count).Sum();
        long privateBytes = System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64;
        string metrics = "Resolution=" + Screen.width + "x" + Screen.height + "\nAverageFPS=" + average + "\nOnePercentLowFPS=" + low + "\nManagedBytes=" + GC.GetTotalMemory(false) + "\nUnityAllocatedBytes=" + UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() + "\nProcessPrivateBytes=" + privateBytes + "\nSkyReflectionReady=" + lighting.SkyReflectionReady + "\nScenario=stationary GT3 on test road at night, 1080p offscreen camera, 15 seconds; not a normal-window or city-driving benchmark\n";
        bool bothReached100 = true;
        foreach (var mode in new[] { PrototypeCarController.HandlingMode.Arcade, PrototypeCarController.HandlingMode.Simulation })
        {
            car.SetHandlingMode(mode); car.ResetDrivetrainForVehicleSelection();
            body.isKinematic = false; body.position = new Vector3(0, .8f, 200); body.rotation = Quaternion.identity;
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
            car.ClearDriverInput(); car.EngineRunning = true; yield return new WaitForSeconds(2);
            hundredSeconds = -1f; accelerationStart = Time.fixedTime; accelerate = true;
            yield return new WaitForSeconds(8); accelerate = false;
            metrics += mode + "_0-100Seconds=" + hundredSeconds + "\n" + mode + "_EndSpeedKmh=" + car.SpeedKmh + "\n";
            bothReached100 &= hundredSeconds > 0f;
        }
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Simulation); car.ResetDrivetrainForVehicleSelection();
        body.position = new Vector3(0, .8f, 200); body.rotation = Quaternion.identity;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
        car.ClearDriverInput(); car.EngineRunning = true; yield return new WaitForSeconds(2);
        stageLaunch = true; float stageDeadline = Time.time + 5f;
        while (car.EngineRpm < 6400f && Time.time < stageDeadline) yield return null;
        yield return new WaitForSeconds(.3f); float stagedRpm = car.EngineRpm;
        stageLaunch = false; launchRun = true; hundredSeconds = -1f; accelerationStart = Time.fixedTime; accelerate = true;
        yield return new WaitForSeconds(8); accelerate = false;
        metrics += "LaunchStagedRPM=" + stagedRpm + "\nLaunchSimulation_0-100Seconds=" + hundredSeconds + "\n";
        File.WriteAllText(Path.Combine(output, "METRICS.txt"), metrics);
        File.WriteAllText(Path.Combine(output, "ACCEL.csv"), accelerationTrace.ToString());
        Check(bothReached100, "GT3 did not reach 100 km/h in both handling modes during the straight-line test");
        Check(stagedRpm >= 6000f && stagedRpm <= 6550f && hundredSeconds > 0f, "GT3 launch-control test failed");
        Debug.Log("GT3 WINDOWS QA PASS"); Application.Quit(0);
    }
    static Bounds WheelBounds(Transform root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        Check(renderers.Length > 0, "GT3 wheel renderer missing");
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }
    void Capture(Camera camera, string filename, Vector3 eye, Vector3 target, float fov = 35f)
    {
        camera.transform.position = car.transform.TransformPoint(eye); camera.transform.LookAt(car.transform.TransformPoint(target)); camera.fieldOfView = fov;
        var rt = new RenderTexture(1920, 1080, 24); camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply(); File.WriteAllBytes(Path.Combine(output, filename), tex.EncodeToPNG());
        RenderTexture.active = null; camera.targetTexture = null; Destroy(tex); Destroy(rt);
    }
}
