using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit diagnostic for the Mercedes-AMG GT 63 S in the Windows player only
// (-neon-amg-qa). The normal save system is isolated by the diagnostic run.
// Checks parts, captures day/night/lamp/flame/nitro images, measures
// acceleration (stock, nitro, tuned), audio state, frame time, draw calls,
// material and console errors.
// Runs before the vehicle (as the Supra QA) so injected inputs are consumed.
[DefaultExecutionOrder(-10000)]
public sealed class NeonAmgGt63WindowsQa : MonoBehaviour
{
    const string Id = MercedesAmgGt63Visuals.Id;
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    PrototypeCarController car;
    VehicleNitro nitro;
    bool accelerate, forceNitro, braking;
    string folder;
    readonly StringBuilder report = new StringBuilder();
    readonly List<string> errors = new List<string>();
    readonly List<float> frameTimes = new List<float>();
    bool sampleFrames, keepRunning;
    // -neon-amg-testdrive: set up the AMG on the test track and hand over control.
    static bool TestDrive => Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-amg-testdrive") >= 0;
    // -neon-amg-cockpit: driving-camera cockpit images of several cars for comparison.
    static bool CockpitCompare => Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-amg-cockpit") >= 0;
    static readonly Vector3 TrackOrigin = new Vector3(20000f, 0f, -1800f);
    internal static readonly MethodInfo UpdateBoost = typeof(VehicleNitro).GetMethod("UpdateBoost", Hidden);
    AmgQaNitroHold nitroForce;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (!Application.isEditor && SceneManager.GetActiveScene().path == "Assets/OpenWorld/NeonDistrictOpenWorld.unity" &&
            (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-amg-qa") >= 0 || TestDrive || CockpitCompare))
            new GameObject("AMG GT 63 S Windows QA").AddComponent<NeonAmgGt63WindowsQa>();
    }

    void OnEnable() { Application.logMessageReceived += OnLog; }
    void OnDisable() { Application.logMessageReceived -= OnLog; }
    void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            if (errors.Count < 200) errors.Add(type + ": " + message);
    }

    void Update()
    {
        // A stalled world restore must not freeze the vehicle test.
        if (keepRunning && Time.timeScale != 1f) { Time.timeScale = 1f; AudioListener.pause = false; }
        if (sampleFrames && Time.unscaledDeltaTime > 0f) frameTimes.Add(Time.unscaledDeltaTime);
        // Same entry point as holding the nitro key; VehicleNitro still applies
        // every gate (throttle, engine, charge) and the torque/thrust bonus.
        if (nitroForce != null) nitroForce.on = forceNitro;
    }

    void FixedUpdate()
    {
        if (car == null) return;
        if (accelerate) { Set("throttle", 1f); Set("braking", false); }
        else if (braking) { Set("throttle", 0f); Set("braking", true); }
    }
    void Set(string field, object value) { var f = typeof(PrototypeCarController).GetField(field, Hidden); if (f != null) f.SetValue(car, value); }
    static void Check(bool ok, string detail) { if (!ok) throw new InvalidOperationException(detail); }
    void Line(string text) { report.AppendLine(text); Debug.Log("AMG QA " + text); }

    IEnumerator Start()
    {
        var run = Run();
        while (true)
        {
            bool more = false; Exception error = null;
            try { more = run.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null)
            {
                Debug.LogError("AMG GT63S WINDOWS QA FAIL " + error);
                if (folder != null) { File.WriteAllText(Path.Combine(folder, "FAILED.txt"), error + "\n\n" + report); }
                Application.Quit(1); yield break;
            }
            if (!more) yield break;
            yield return run.Current;
        }
    }

    IEnumerator Run()
    {
        var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-neon-amg-output");
        folder = Path.GetFullPath(index >= 0 && index + 1 < args.Length ? args[index + 1] : "AmgGt63WindowsQA");
        Directory.CreateDirectory(folder); Application.runInBackground = true;
        for (int i = 0; i < 90; i++) yield return null;
        // The streamed world may fail its pinned-resource check (map migration
        // in progress); the saved-position restore then suspends the vehicle
        // and aborts to the menu. Wait for that, then resume the vehicle only.
        float waitUntil = Time.realtimeSinceStartup + 150f;
        while (NeonSaveSystem.PositionRestoreActive && Time.realtimeSinceStartup < waitUntil) yield return null;
        RecoverVehicle();
        keepRunning = true;
        Line("TimeScaleAtStart=" + Time.timeScale + " WorldStreamerErrors=" + errors.FindAll(e => e.Contains("Map world resource changed")).Count);
        BuildTestTrack();
        Check(NeonSaveSystem.IsDiagnosticRun, "Save isolation unavailable");
        car = FindFirstObjectByType<PrototypeCarController>(); var collection = FindFirstObjectByType<GarageVehicleCollection>();
        Check(car != null && collection != null && collection.TryAddOwnedVehicle(Id), "AMG ownership unavailable");
        nitro = car.GetComponent<VehicleNitro>();
        nitroForce = car.gameObject.AddComponent<AmgQaNitroHold>(); nitroForce.Bind(car, nitro);
        var selection = car.GetComponent<VillaVehicleSelection>(); var apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden);
        var body = car.GetComponent<Rigidbody>(); body.isKinematic = true;
        Check(selection != null && apply != null && (bool)apply.Invoke(selection, new object[] { Id, false }), "AMG selection failed");
        car.ResetDrivetrainForVehicleSelection();
        car.EngineRunning = true; yield return null; yield return null; yield return null;
        if (CockpitCompare)
        {
            yield return CompareCockpits(collection, selection, apply, body);
            File.WriteAllText(Path.Combine(folder, "RESULT.txt"), report.ToString());
            Application.Quit(0); yield break;
        }
        if (TestDrive)
        {
            body.isKinematic = false; Place(body, TrackOrigin + new Vector3(0f, .8f, 0f), 0f);
            car.ClearDriverInput(); car.EngineRunning = true; yield return new WaitForSeconds(1f);
            car.RequestDrivetrain(NeonVehicleCalibration.ForVehicle(Id).stockDrivetrain);
            var day = FindFirstObjectByType<NeonCityLighting>(); if (day != null) day.SetNight(false);
            Line("AMG test drive ready on the test track (control handed to the player)");
            File.WriteAllText(Path.Combine(folder, "TESTDRIVE.txt"), report.ToString());
            yield break; // keepRunning stays on: the stalled world restore cannot pause the drive
        }
        var model = car.transform.Find("Selected car - " + Id);
        var visual = model != null ? model.GetComponent<MercedesAmgGt63Visuals>() : null;
        Check(visual != null && visual.ConnectedWheelCount == 4, "AMG wheels not connected");
        Check(visual.SteeringWheel != null, "AMG steering wheel missing");
        var audio = car.GetComponent<MercedesAmgGt63EngineAudio>(); Check(audio != null && audio.Ready, "AMG engine samples unavailable");
        var exhaust = car.GetComponent<MercedesAmgGt63Exhaust>(); Check(exhaust != null, "AMG exhaust effects missing");
        yield return null;
        Check(exhaust.OutletCount == 4, "AMG exhaust outlets: " + exhaust.OutletCount);
        Line("Vehicle=" + VillaVehicleSelection.DisplayName(Id) + " drivetrain=" + car.CurrentDrivetrain + " maxRpm=" + car.MaxEngineRpm);
        var cal = NeonVehicleCalibration.ForVehicle(Id);
        Line("Calibration torque=" + cal.peakTorqueNm + "Nm power=" + cal.peakPowerKw + "kW (" + Mathf.Round(cal.peakPowerKw / .73549875f) + " PS) mass=" + cal.massKg + " gears=" + cal.forwardRatios.Length + " elitePower=" + Mathf.Round(cal.ComponentPowerAtStage(4) / .73549875f) + "PS eliteTorque=" + cal.ComponentTorqueAtStage(4));

        // --- model integrity
        int renderers = 0, lod0Tris = 0, bad = 0; var badNames = new List<string>();
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            renderers++;
            foreach (var m in r.sharedMaterials)
                if (m == null || m.shader == null || m.shader.name.Contains("InternalError") || !m.shader.isSupported) { bad++; if (badNames.Count < 10) badNames.Add(r.name); }
            var f = r.GetComponent<MeshFilter>();
            if (f != null && f.sharedMesh != null && !r.name.Contains("LOD1")) lod0Tris += f.sharedMesh.triangles.Length / 3;
        }
        Line("Renderers=" + renderers + " LOD0Triangles=" + lod0Tris + " MaterialErrors=" + bad + (bad > 0 ? " " + string.Join(",", badNames) : ""));
        Check(bad == 0, "Material errors on " + string.Join(",", badNames));
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        foreach (string field in new[] { "heads", "tails", "brakes", "reverses", "dippedProjectors", "highProjectors", "frontIndicators", "rearIndicators" })
        {
            var arr = (Renderer[])typeof(NeonVehicleLightingSystem).GetField(field, Hidden).GetValue(lights);
            int tris = 0; foreach (var r in arr) { var f = r != null ? r.GetComponent<MeshFilter>() : null; if (f != null && f.sharedMesh != null) tris += f.sharedMesh.triangles.Length / 3; }
            Line("Lamp " + field + " triangles=" + tris);
            Check(tris > 0, "Lamp surface missing: " + field);
        }
        var center = (Renderer)typeof(NeonVehicleLightingSystem).GetField("centerBrake", Hidden).GetValue(lights);
        Line("Lamp centerBrake=" + (center != null));

        // --- settle on the road; body calibration
        body.isKinematic = false; Place(body, TrackOrigin + new Vector3(0f, .8f, 0f), 0f); yield return new WaitForSeconds(3.5f);
        Line("BodyCalibrated=" + visual.BodyCalibrated + " BodyOffset=" + visual.BodyOffset.ToString("F3"));
        for (int i = 0; i < exhaust.Outlets.Count; i++)
            Line("ExhaustOutlet" + i + " carLocal=" + car.transform.InverseTransformPoint(exhaust.Outlets[i].position).ToString("F3"));
        foreach (var w in car.wheels) { w.collider.GetWorldPose(out Vector3 p, out _); Line("Wheel " + w.collider.name + " carLocal=" + car.transform.InverseTransformPoint(p).ToString("F3")); }
        body.isKinematic = true;
        var main = Camera.main; Check(main != null, "Main camera unavailable");
        var cam = new GameObject("AMG QA camera").AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false;
        var city = FindFirstObjectByType<NeonCityLighting>(); Check(city != null, "Day/night system unavailable");

        // --- day
        city.SetNight(false); while (city.IsTransitioning) yield return null; yield return new WaitForSeconds(1.5f);
        lights.ResetForVehicleSelection(); lights.RefreshLights(); yield return null;
        Capture(cam, "day-front34.png", new Vector3(3.6f, 1.4f, 5.6f), new Vector3(0, -.1f, 0));
        Capture(cam, "day-rear34.png", new Vector3(-3.6f, 1.4f, -5.8f), new Vector3(0, -.1f, 0));
        Capture(cam, "day-side.png", new Vector3(-7.5f, .9f, 0f), new Vector3(0, -.1f, 0), 38f);
        Capture(cam, "day-front.png", new Vector3(0f, .6f, 6.5f), new Vector3(0, -.1f, 0), 32f);
        Capture(cam, "day-exhaust.png", new Vector3(-.9f, -.1f, -4.2f), new Vector3(-.55f, -.38f, -2.45f), 30f);
        Capture(cam, "day-wheel.png", new Vector3(-2.6f, -.1f, 2.6f), new Vector3(-.9f, -.35f, 1.55f), 32f);
        Capture(cam, "cockpit.png", new Vector3(-.405f, .36f, -.085f), new Vector3(-.36f, .22f, 1.5f), 68f);
        // Draw calls / triangles attributable to the car: same view, car hidden.
        yield return MeasureCarCost(cam, model);

        // --- night lighting
        city.SetNight(true); while (city.IsTransitioning) yield return null;
        lights.ResetForVehicleSelection(); lights.SetControls(false, false, false, true, false); lights.RefreshLights(); yield return new WaitForSeconds(1f);
        Check(lights.HeadlightsOn, "Headlights unavailable");
        Capture(cam, "night-lowbeam.png", new Vector3(3.6f, 1.3f, 5.6f), Vector3.zero);
        Capture(cam, "night-tail.png", new Vector3(-3.6f, 1.3f, -5.8f), Vector3.zero);
        Capture(cam, "night-plate.png", new Vector3(-.6f, .3f, -4.0f), new Vector3(0, -.15f, -2.4f), 30f);
        lights.SetControls(false, false, false, false, true); lights.RefreshLights(); Check(lights.HighBeamOn, "High beam control failed");
        yield return null; Capture(cam, "night-highbeam.png", new Vector3(3.6f, 1.3f, 5.6f), Vector3.zero);
        lights.SetControls(false, false, false, false, true); lights.RefreshLights();
        lights.SetControls(false, false, true, false, false); lights.RefreshLights(); Check(lights.HazardOn, "Hazard control failed");
        while (!NeonVehicleLightProfile.BlinkOn) yield return null; yield return null;
        Capture(cam, "night-hazard-rear.png", new Vector3(-3.6f, 1.3f, -5.8f), Vector3.zero);
        Capture(cam, "night-hazard-front.png", new Vector3(3.6f, 1.3f, 5.6f), Vector3.zero);
        Capture(cam, "night-hazard-mirror.png", new Vector3(3.2f, 1.1f, .4f), new Vector3(.95f, .35f, -.6f), 30f);
        lights.SetControls(false, false, true, false, false); lights.RefreshLights();
        Set("braking", true); lights.RefreshLights(); Line("BrakeLightsOn=" + lights.BrakeLightsOn);
        Check(lights.BrakeLightsOn, "Brake signal failed");
        Capture(cam, "night-brake.png", new Vector3(-3.6f, 1.3f, -5.8f), Vector3.zero);
        Set("braking", false);
        Set("displayReverse", true); lights.RefreshLights(); Line("ReverseLightsOn=" + lights.ReverseLightsOn);
        Capture(cam, "night-reverse.png", new Vector3(-3.6f, 1.3f, -5.8f), Vector3.zero);
        Set("displayReverse", false); lights.RefreshLights();
        city.SetNight(false); while (city.IsTransitioning) yield return null; lights.ResetForVehicleSelection(); yield return new WaitForSeconds(.5f);
        Capture(cam, "day-drl.png", new Vector3(2.4f, .5f, 5.2f), new Vector3(0, -.1f, 1.8f), 34f);
        city.SetNight(true); while (city.IsTransitioning) yield return null; lights.ResetForVehicleSelection(); lights.SetControls(false, false, false, true, false); yield return new WaitForSeconds(.5f);

        // --- flames and nitro at the four outlets
        exhaust.QaFlame(1f); yield return null; yield return null;
        Capture(cam, "night-backfire-flame.png", new Vector3(-1.6f, .1f, -5.0f), new Vector3(0, -.35f, -2.45f), 34f);
        yield return new WaitForSeconds(.6f);
        Set("throttle", 1f); forceNitro = true; yield return null; yield return null;
        Capture(cam, "night-nitro-onset.png", new Vector3(-1.6f, .1f, -5.0f), new Vector3(0, -.35f, -2.45f), 34f);
        yield return new WaitForSeconds(.5f);
        Line("NitroBoostingWhileForced=" + (nitro != null && nitro.IsBoosting) + " NitroActivations=" + exhaust.NitroActivations);
        Capture(cam, "night-nitro.png", new Vector3(-1.6f, .1f, -5.0f), new Vector3(0, -.35f, -2.45f), 34f);
        Capture(cam, "night-nitro-side.png", new Vector3(-3.2f, .4f, -3.6f), new Vector3(0, -.35f, -2.6f), 40f);
        forceNitro = false; Set("throttle", 0f); yield return new WaitForSeconds(.5f);
        city.SetNight(false); while (city.IsTransitioning) yield return null; lights.ResetForVehicleSelection();

        // --- driving: stock, nitro, tuned
        yield return FindStraight(body);
        yield return Run0To(body, "Stock", false);
        if (nitro != null) { typeof(VehicleNitro).GetField("charge", Hidden)?.SetValue(nitro, 1f); }
        yield return Run0To(body, "Nitro", true);
        bool tuned = car.RequestPowertrainSetup(new PowertrainSetup(Id, 4));
        Line("TunedSetupAccepted=" + tuned);
        yield return Run0To(body, "Tuned", false);
        car.ClearPowertrainSetup();

        // --- audio: perspective switch
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if (follow != null) typeof(PrototypeFollowCamera).GetField("firstPerson", Hidden)?.SetValue(follow, true);
        yield return new WaitForSeconds(.6f);
        Line("AudioInsideActive=" + audio.Active + " rpm=" + audio.DrivenRpm.ToString("F0"));
        if (follow != null) typeof(PrototypeFollowCamera).GetField("firstPerson", Hidden)?.SetValue(follow, false);

        frameTimes.Sort(); float total = 0f; foreach (float t in frameTimes) total += t;
        int slowCount = Mathf.Max(1, Mathf.CeilToInt(frameTimes.Count * .01f)); float slow = 0f;
        for (int i = frameTimes.Count - slowCount; i < frameTimes.Count; i++) if (i >= 0) slow += frameTimes[i];
        Line("DrivingFrames=" + frameTimes.Count + " MeanFps=" + (total > 0f ? frameTimes.Count / total : 0f).ToString("F1") + " Low1PctFps=" + (slow > 0f ? slowCount / slow : 0f).ToString("F1"));
        var bankEngine = car.GetComponent<MercedesAmgGt63FmodEngine>();
        Line("M177Bank playbackReady=" + (bankEngine != null && bankEngine.PlaybackReady) + " backfires=" + (bankEngine != null ? bankEngine.BackfireCount : -1) + " gearEvents=" + (bankEngine != null ? bankEngine.ShiftCount : -1) + " recordedLoopsMuted=" + audio.ExternalEngine);
        Line("Audio pops=" + audio.PopCount + " shifts=" + audio.ShiftCount + " starts=" + audio.StartCount + " flames=" + exhaust.FlameCount);
        int foreign = errors.FindAll(e => e.Contains("Map world resource changed")).Count;
        Line("ConsoleErrors=" + errors.Count + " (of which world/map resource errors outside the vehicle: " + foreign + ")");
        foreach (var e in errors) report.AppendLine("  " + e);
        File.WriteAllText(Path.Combine(folder, "RESULT.txt"), report.ToString());
        Debug.Log("AMG GT63S WINDOWS QA PASS"); Application.Quit(0);
    }

    IEnumerator MeasureCarCost(Camera cam, Transform model)
    {
        ProfilerRecorder draws = default, tris = default, batches = default;
        try { draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1); } catch { }
        try { tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 1); } catch { }
        try { batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count", 1); } catch { }
        var main = Camera.main; Vector3 pos = main.transform.position; Quaternion rot = main.transform.rotation;
        var follow = FindFirstObjectByType<PrototypeFollowCamera>(); bool followed = follow != null && follow.enabled;
        if (follow != null) follow.enabled = false;
        main.transform.position = car.transform.TransformPoint(new Vector3(3.6f, 1.4f, 5.6f)); main.transform.LookAt(car.transform.TransformPoint(new Vector3(0, -.1f, 0)));
        var rs = model.GetComponentsInChildren<Renderer>(true);
        long[] d = new long[2], t = new long[2], b = new long[2]; float[] ms = new float[2];
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var r in rs) r.forceRenderingOff = pass == 1;
            for (int i = 0; i < 20; i++) yield return null;
            long sd = 0, st = 0, sb = 0; float sm = 0f;
            for (int i = 0; i < 60; i++) { yield return null; sd += draws.Valid ? draws.LastValue : 0; st += tris.Valid ? tris.LastValue : 0; sb += batches.Valid ? batches.LastValue : 0; sm += Time.unscaledDeltaTime; }
            d[pass] = sd / 60; t[pass] = st / 60; b[pass] = sb / 60; ms[pass] = sm / 60f * 1000f;
        }
        foreach (var r in rs) r.forceRenderingOff = false;
        Line("CarView DrawCalls with/without=" + d[0] + "/" + d[1] + " Batches=" + b[0] + "/" + b[1] + " Triangles=" + t[0] + "/" + t[1] + " FrameMs=" + ms[0].ToString("F1") + "/" + ms[1].ToString("F1") + " recordersValid=" + draws.Valid);
        main.transform.SetPositionAndRotation(pos, rot); if (follow != null) follow.enabled = followed;
        draws.Dispose(); tris.Dispose(); batches.Dispose();
        // Distant view: the LOD1 body should be active.
        var group = model.GetComponent<LODGroup>();
        Line("LODGroup=" + (group != null) + " lodCount=" + (group != null ? group.lodCount : 0));
    }

    Vector3 straightStart; float straightYaw; bool straightFound;
    IEnumerator FindStraight(Rigidbody body)
    {
        var candidates = new[] { (TrackOrigin + new Vector3(0f, .8f, 0f), 0f), (new Vector3(3996.5f, .8f, -1100f), 180f), (new Vector3(0f, .8f, 200f), 0f) };
        foreach (var c in candidates)
        {
            Place(body, c.Item1, c.Item2); body.isKinematic = true;
            yield return new WaitForSeconds(4f); // let the streamed world load
            Vector3 dir = Quaternion.Euler(0, c.Item2, 0) * Vector3.forward; int clear = 0; float baseY = float.NaN;
            for (int k = 0; k <= 70; k++)
            {
                Vector3 p = c.Item1 + dir * (k * 10f);
                if (!Physics.Raycast(p + Vector3.up * 40f, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore)) break;
                if (hit.collider.attachedRigidbody == body) continue;
                if (float.IsNaN(baseY)) baseY = hit.point.y;
                if (Mathf.Abs(hit.point.y - baseY) > 2.5f || hit.normal.y < .97f) break;
                clear++;
            }
            Line("StraightCandidate " + c.Item1 + " clear=" + clear * 10 + "m");
            if (clear >= 60 && !float.IsNaN(baseY)) { straightStart = new Vector3(c.Item1.x, baseY + .9f, c.Item1.z); straightYaw = c.Item2; straightFound = true; break; }
        }
        if (!straightFound) { straightStart = candidates[1].Item1; straightYaw = 0f; Line("No verified straight; using " + straightStart); }
    }

    IEnumerator Run0To(Rigidbody body, string label, bool withNitro)
    {
        Place(body, straightStart, straightYaw); body.isKinematic = false;
        car.ClearDriverInput(); car.EngineRunning = true; yield return new WaitForSeconds(1.5f);
        // Factory 4MATIC+: request the stock drivetrain at standstill (as the
        // physics lab harness does); it is applied at the next safe boundary.
        car.RequestDrivetrain(NeonVehicleCalibration.ForVehicle(Id).stockDrivetrain); yield return new WaitForSeconds(1f);
        Vector3 start = body.position; float t0 = Time.time, t100 = -1f, t200 = -1f, maxKmh = 0f; int shifts0 = car.GetComponent<MercedesAmgGt63EngineAudio>().ShiftCount;
        int pops0 = car.GetComponent<MercedesAmgGt63EngineAudio>().PopCount;
        accelerate = true; forceNitro = withNitro; sampleFrames = true;
        while (Time.time - t0 < 14f)
        {
            float v = car.SpeedKmh; maxKmh = Mathf.Max(maxKmh, v);
            if (t100 < 0f && v >= 100f) t100 = Time.time - t0;
            if (t200 < 0f && v >= 200f) { t200 = Time.time - t0; break; }
            if ((body.position - start).magnitude > 680f) break;
            yield return null;
        }
        accelerate = false; forceNitro = false; sampleFrames = false;
        float dist = (body.position - start).magnitude;
        yield return new WaitForSeconds(1.2f); // lift-off: crackle window
        var audio = car.GetComponent<MercedesAmgGt63EngineAudio>();
        braking = true; float tb = Time.time; while (car.SpeedKmh > 2f && Time.time - tb < 10f) yield return null; braking = false; Set("braking", false);
        int grounded = 0; foreach (var w in car.wheels) if (w.collider.GetGroundHit(out _)) grounded++;
        Line(label + " 0-100=" + (t100 < 0 ? "n/a" : t100.ToString("F2") + "s") + " 0-200=" + (t200 < 0 ? "n/a" : t200.ToString("F2") + "s") + " max=" + maxKmh.ToString("F0") +
             "km/h dist=" + dist.ToString("F0") + "m shifts=" + (audio.ShiftCount - shifts0) + " popsAfterLift=" + (audio.PopCount - pops0) + " grounded=" + grounded +
             " redline=" + car.MaxEngineRpm.ToString("F0") + " drive=" + car.CurrentDrivetrain);
        Check(maxKmh > 60f, label + " run did not accelerate");
    }

    IEnumerator CompareCockpits(GarageVehicleCollection collection, VillaVehicleSelection selection, MethodInfo apply, Rigidbody body)
    {
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        var city = FindFirstObjectByType<NeonCityLighting>(); if (city != null) { city.SetNight(false); while (city.IsTransitioning) yield return null; }
        body.isKinematic = true; Place(body, TrackOrigin + new Vector3(0f, .8f, 0f), 0f);
        bool driving = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-amg-drive-cockpit") >= 0;
        foreach (string id in driving ? new[] { Id, "bmw_m4_f82" } : new[] { Id, "c63_coupe" })
        {
            if (!collection.TryAddOwnedVehicle(id)) { Line("Cockpit " + id + " unavailable"); continue; }
            if (selection.ActiveVehicleId != id && !(bool)apply.Invoke(selection, new object[] { id, false })) { Line("Cockpit " + id + " selection failed"); continue; }
            car.EngineRunning = true;
            typeof(PrototypeFollowCamera).GetField("firstPerson", Hidden)?.SetValue(follow, true);
            typeof(PrototypeFollowCamera).GetMethod("SetObstructionsVisible", Hidden)?.Invoke(follow, new object[] { false });
            for (int i = 0; i < 90; i++) yield return null;
            var cam = Camera.main;
            if (driving)
            {
                // Same straight, same throttle: frames at speed show shimmer/z-fighting.
                body.isKinematic = false; Place(body, TrackOrigin + new Vector3(0f, .8f, 0f), 0f);
                car.ClearDriverInput(); car.EngineRunning = true; yield return new WaitForSeconds(1.5f);
                accelerate = true; float t0 = Time.time; while (car.SpeedKmh < 90f && Time.time - t0 < 12f) yield return null;
                typeof(PrototypeFollowCamera).GetField("firstPerson", Hidden)?.SetValue(follow, true);
                typeof(PrototypeFollowCamera).GetMethod("SetObstructionsVisible", Hidden)?.Invoke(follow, new object[] { false });
                float pitch = (float)(typeof(PrototypeFollowCamera).GetField("cockpitPitch", Hidden)?.GetValue(follow) ?? 0f);
                Light sun = RenderSettings.sun;
                if (sun == null) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional && l.isActiveAndEnabled) { sun = l; break; }
                var carRenderers = car.GetComponentsInChildren<Renderer>(true);
                // Variants isolate the source of shading that changes between frames.
                foreach (string variant in id == Id ? new[] { "", "nosun", "fill0", "fill70" } : new[] { "", "nosun" })
                {
                    var sunShadows = sun != null ? sun.shadows : LightShadows.None;
                    if (variant == "noshadow" && sun != null) sun.shadows = LightShadows.None;
                    if (variant == "nosun" && sun != null) sun.enabled = false;
                    if (variant == "fill0") MercedesAmgGt63Visuals.CabinDaylightStrength = 0f;
                    if (variant == "fill70") MercedesAmgGt63Visuals.CabinDaylightStrength = .7f;
                    if (variant == "noprobe") foreach (var r in carRenderers) r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    int frames = variant == "" ? 6 : 3;
                    for (int f = 0; f < frames; f++)
                    {
                        // Consecutive frames from the driver's eye at speed: shading that
                        // changes between them is the reported "wavy" interior.
                        yield return new WaitForEndOfFrame();
                        cam = Camera.main;
                        cam.transform.SetPositionAndRotation(car.transform.TransformPoint(follow.DriverEyeLocal), car.transform.rotation * Quaternion.Euler(pitch, 0f, 0f));
                        cam.fieldOfView = PrototypeFollowCamera.CockpitFieldOfView; cam.nearClipPlane = .05f;
                        var rtd = new RenderTexture(1920, 1080, 24); cam.targetTexture = rtd; cam.Render(); RenderTexture.active = rtd;
                        var td = new Texture2D(1920, 1080, TextureFormat.RGB24, false); td.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); td.Apply();
                        File.WriteAllBytes(Path.Combine(folder, "drive-" + id + (variant == "" ? "" : "-" + variant) + "-" + f + ".png"), td.EncodeToPNG());
                        RenderTexture.active = null; cam.targetTexture = null; Destroy(td); Destroy(rtd);
                    }
                    if (sun != null) { sun.shadows = sunShadows; sun.enabled = true; } MercedesAmgGt63Visuals.CabinDaylightStrength = .35f;
                    if (variant == "noprobe") foreach (var r in carRenderers) r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.BlendProbes;
                }
                Line("Drive cockpit sun=" + (sun != null ? sun.name + " shadows=" + sun.shadows + " cookie=" + (sun.cookie != null) : "none") +
                     " shadowDistance=" + QualitySettings.shadowDistance + " ambient=" + RenderSettings.ambientMode);
                var liveCluster = car.GetComponentInChildren<MercedesAmgGt63Cluster>(); accelerate = false; Line("Drive cockpit " + id + (liveCluster != null ? " cluster=" + liveCluster.Ready + " shows " + liveCluster.DisplaySpeed + "km/h " + liveCluster.DisplayRpm + "rpm gear " + liveCluster.DisplayGear : "") + " speed=" + car.SpeedKmh.ToString("F0") + " eye=" + follow.DriverEyeLocal.ToString("F3") + " cam=" + cam.name);
                braking = true; float tb = Time.time; while (car.SpeedKmh > 2f && Time.time - tb < 10f) yield return null; braking = false; Set("braking", false);
                body.isKinematic = true; Place(body, TrackOrigin + new Vector3(0f, .8f, 0f), 0f);
                continue;
            }
            var rt = new RenderTexture(1920, 1080, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine(folder, "cockpit-" + id + ".png"), tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null; Destroy(tex); Destroy(rt);
            string wheel = "";
            var amg = car.transform.Find("Selected car - " + Id)?.GetComponent<MercedesAmgGt63Visuals>();
            if (id == Id && amg != null && amg.SteeringWheel != null)
            {
                Vector3 w = car.transform.InverseTransformPoint(amg.SteeringWheel.position);
                wheel = " wheelCentre=" + w.ToString("F3") + " eyeToWheel=" + (w - follow.DriverEyeLocal).magnitude.ToString("F3");
            }
            Line("Cockpit " + id + " eye=" + follow.DriverEyeLocal.ToString("F3") + " fov=" + cam.fieldOfView.ToString("F1") + wheel);
            if (id == Id && amg != null)
            {
                // Road-wheel angle (deg) -> steering wheel turned by 13.5x; positive = right turn.
                foreach (float a in new[] { -12f, 12f, 30f })
                {
                    amg.QaSteeringAngle = a; for (int i = 0; i < 5; i++) yield return null;
                    var rt2 = new RenderTexture(1920, 1080, 24); cam.targetTexture = rt2; cam.Render(); RenderTexture.active = rt2;
                    var t2 = new Texture2D(1920, 1080, TextureFormat.RGB24, false); t2.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); t2.Apply();
                    File.WriteAllBytes(Path.Combine(folder, "steer-" + a.ToString("0") + ".png"), t2.EncodeToPNG());
                    RenderTexture.active = null; cam.targetTexture = null; Destroy(t2); Destroy(rt2);
                }
                amg.QaSteeringAngle = null;
            }
        }
    }

    void RecoverVehicle()
    {
        var menu = FindFirstObjectByType<NeonPauseMenu>();
        bool paused = NeonPauseMenu.IsPaused;
        if (menu != null && paused) typeof(NeonPauseMenu).GetMethod("Resume", Hidden)?.Invoke(menu, null);
        var c = FindFirstObjectByType<PrototypeCarController>(); int enabledCount = 0;
        if (c != null)
            foreach (var b in new Behaviour[] { c, c.GetComponent<VehicleTuning>(), c.GetComponent<VehicleNitro>(), c.GetComponent<PrototypeDrivingHUD>(),
                c.GetComponent<VillaGarageTransition>(), c.GetComponent<VillaVehicleSelection>(), c.GetComponent<GarageWorkshopInteractions>(),
                c.GetComponent<GarageVehicleUI>(), FindFirstObjectByType<PrototypeFollowCamera>() })
                if (b != null && !b.enabled) { b.enabled = true; enabledCount++; }
        Time.timeScale = 1f; AudioListener.pause = false;
        Line("RecoveredFromStalledWorld paused=" + paused + " stillPaused=" + NeonPauseMenu.IsPaused + " reEnabled=" + enabledCount + " restoreActive=" + NeonSaveSystem.PositionRestoreActive);
    }

    // Flat 3.6 km asphalt strip far outside the map: independent of the
    // streamed world, which currently fails its pinned-resource check.
    void BuildTestTrack()
    {
        var track = GameObject.CreatePrimitive(PrimitiveType.Cube); track.name = "AMG QA test track";
        track.transform.position = TrackOrigin + new Vector3(0f, -.5f, 1800f); track.transform.localScale = new Vector3(40f, 1f, 3700f);
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader != null)
        {
            var m = new Material(shader); m.SetColor("_BaseColor", new Color(.09f, .09f, .095f)); m.SetFloat("_Smoothness", .25f);
            track.GetComponent<Renderer>().sharedMaterial = m;
        }
        for (int i = -1; i <= 1; i += 2)
        {
            var line = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(line.GetComponent<Collider>());
            line.transform.position = TrackOrigin + new Vector3(i * 4f, .005f, 1800f); line.transform.localScale = new Vector3(.15f, .01f, 3700f);
            if (shader != null) { var lm = new Material(shader); lm.SetColor("_BaseColor", new Color(.8f, .8f, .78f)); line.GetComponent<Renderer>().sharedMaterial = lm; }
        }
    }

    void Place(Rigidbody body, Vector3 position, float yaw)
    {
        bool k = body.isKinematic; body.isKinematic = true;
        body.position = position; body.rotation = Quaternion.Euler(0f, yaw, 0f);
        body.transform.SetPositionAndRotation(position, body.rotation);
        Physics.SyncTransforms();
        body.isKinematic = k;
        if (!k) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
    }

    void Capture(Camera camera, string file, Vector3 eye, Vector3 target, float fov = 35f)
    {
        camera.transform.position = car.transform.TransformPoint(eye); camera.transform.LookAt(car.transform.TransformPoint(target)); camera.fieldOfView = fov; camera.nearClipPlane = .02f;
        var rt = new RenderTexture(1920, 1080, 24); camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
        File.WriteAllBytes(Path.Combine(folder, file), tex.EncodeToPNG());
        RenderTexture.active = null; camera.targetTexture = null; Destroy(tex); Destroy(rt);
    }
}

// Holds the nitro "key" for the QA: runs right after VehicleNitro (order 0)
// and before the AMG audio (105) and exhaust (110) read IsBoosting.
[DefaultExecutionOrder(1)]
public sealed class AmgQaNitroHold : MonoBehaviour
{
    internal bool on;
    PrototypeCarController car; VehicleNitro nitro;
    internal void Bind(PrototypeCarController c, VehicleNitro n) { car = c; nitro = n; }
    void Update()
    {
        if (!on || nitro == null || car == null || NeonAmgGt63WindowsQa.UpdateBoost == null) return;
        typeof(PrototypeCarController).GetField("throttle", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(car, 1f);
        NeonAmgGt63WindowsQa.UpdateBoost.Invoke(nitro, new object[] { true, 0f });
    }
}
