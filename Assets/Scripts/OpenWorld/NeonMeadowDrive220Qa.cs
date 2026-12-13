using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

// Opt-in real engine/WheelCollider acceptance. No velocity/position writes after
// setup, no nitro, no changed vehicle power, and no diagnostic save writes.
[DefaultExecutionOrder(14500)]
public sealed class NeonMeadowDrive220Qa : MonoBehaviour
{
    const string Flag = "-neon-meadow-drive220-qa";
    const float TargetKmh = 225, RequiredKmh = 220, RequiredSeconds = 10;
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static string requestedOutput;
    [Serializable] public sealed class Report
    {
        public string build, gpu, graphics, vehicle, reason, image, setupStage, setupState, physicsSimulationMode;
        public string method = "Actual BMW F82 engine and WheelColliders on the production highway. Cruise target 225 km/h; acceptance requires actual speed >=220 km/h with at least two grounded wheels for ten continuous physics seconds. The production loading gate prepares the route. Every movement framebuffer is sampled from the first frame, with no startup-frame exclusion. One setup teleport; no position or velocity writes during driving. Native daylight and game framebuffer. No nitro or power changes.";
        public bool passed, completed, saveProtected, preloadPassed, speedPassed, imageValid;
        public float targetKmh = TargetKmh, requiredKmh = RequiredKmh, maxActualKmh, screenshotKmh;
        public float distance, maxLaneDeviation, longestHighSpeedPhysicsSeconds, longestHighSpeedWallSeconds;
        public int frames, physicsSamples, highSpeedPhysicsSamples, missingFrames, maxMissing, firstExpected, firstMissing;
        public int chunkCrossings, peakPending, peakPatches, peakGrassDraws, minimumWheelContacts = 4, releaseWheelContacts;
        public double preloadSeconds, setupSeconds, seconds, physicsSeconds, meanFps, medianFrameMs, p95FrameMs, maximumFrameMs, peakGrassCpuMs;
        public long peakCacheBytes;
        public Vector3 start, finish;
        public List<string> issues = new List<string>();
    }
    readonly Report report = new Report();
    readonly List<double> frameTimes = new List<double>();
    PrototypeCarController car;
    Rigidbody body;
    NeonInstancedGrass grass;
    NeonWorldStreamer streamer;
    Camera camera;
    FieldInfo throttle, steering, brake, handbrake;
    StreamWriter csv;
    string output, routeEndReason;
    double started, physicsStarted, stablePhysicsSince = -1, stableWallSince = -1, nextFlush;
    double setupStarted, setupDeadline, nextSetupLog;
    Vector3 setupPosition;
    bool checkingSetupPose;
    Vector2Int previousCell;
    bool driving, finished;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        string[] args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args,Flag);
        if (Application.isEditor || at < 0 || at + 1 >= args.Length) return;
        requestedOutput = Path.GetFullPath(args[at+1]);
        new GameObject("Physical 220 kmh meadow acceptance").AddComponent<NeonMeadowDrive220Qa>();
    }
    IEnumerator Start()
    {
        output = requestedOutput; Directory.CreateDirectory(output);
        Application.runInBackground = true;
        report.build = Application.buildGUID; report.gpu = SystemInfo.graphicsDeviceName;
        report.graphics = SystemInfo.graphicsDeviceType.ToString(); report.saveProtected = NeonSaveSystem.IsDiagnosticRun;
        report.physicsSimulationMode = Physics.simulationMode.ToString();
        setupStarted = Time.realtimeSinceStartupAsDouble; setupDeadline = setupStarted + 240;
        SetupStage("startup");
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        try
        {
            while (stack.Count > 0 && !finished)
            {
                if (!driving && !report.completed && routeEndReason == null && Time.realtimeSinceStartupAsDouble > setupDeadline)
                { Finish(false,"Diagnostic setup deadline exceeded at "+report.setupStage+"; "+SetupState()); break; }
                IEnumerator work = stack.Peek(); bool more = false; object next = null; Exception failure = null;
                try { more = work.MoveNext(); if (more) next = work.Current; } catch (Exception error) { failure = error; }
                if (failure != null) { Finish(false,failure.ToString()); break; }
                if (!more) { (work as IDisposable)?.Dispose(); stack.Pop(); continue; }
                if (next is IEnumerator nested) { stack.Push(nested); continue; }
                yield return next;
            }
            if (!finished)
            {
                report.completed = true;
                bool passed = report.speedPassed && report.missingFrames == 0 && report.frames > 30 &&
                    report.firstExpected > 0 && report.firstMissing == 0 && report.chunkCrossings > 0 && report.imageValid && report.issues.Count == 0;
                Finish(passed,routeEndReason ?? "Physical route completed; see actual speed, readiness and performance evidence.");
            }
        }
        finally { while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose(); }
    }
    IEnumerator Run()
    {
        Require(report.saveProtected,"Diagnostic save guard missing");
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null,"Real graphics device required");
        // A previous editor validation can leak Script mode into a shared build.
        // Never hide that broken player by simulating or changing its physics here.
        Require(Physics.simulationMode == SimulationMode.FixedUpdate,
            "Windows player physics is "+Physics.simulationMode+"; normal gameplay requires FixedUpdate. Rebuild with correct production physics settings.");
        Require(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-skip-menu") >= 0,"Use -neon-skip-menu for diagnostic route setup");
        for (int frame = 0; frame < 50; frame++) yield return null;
        car = FindFirstObjectByType<PrototypeCarController>(); streamer = FindFirstObjectByType<NeonWorldStreamer>();
        grass = FindFirstObjectByType<NeonInstancedGrass>(); camera = Camera.main;
        Require(car != null && streamer != null && grass != null && camera != null,"Production components missing");
        Require(!grass.IsLocalSurface,"Physical highway diagnostic selected local circuit grass");
        body = car.GetComponent<Rigidbody>(); Require(body != null,"Vehicle Rigidbody missing");
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        if (pause != null && NeonPauseMenu.IsPaused) typeof(NeonPauseMenu).GetMethod("Resume",Private).Invoke(pause,null);
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar",Private).Invoke(walker,null);
        Require(walker == null || !walker.IsOnFoot,"Could not leave walking mode");
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla)
        {
            var door = NeonExteriorGarageDoor.EnsureCreated();
            if (door != null) Require(door.PrepareOpenForLoad(),"Could not prepare garage exit");
            Require(villa.LeaveVilla(),"Could not leave villa");
        }
        if (villa != null) villa.enabled = false;
        // Let new visual components finish Start and deferred old-model removal
        // before the single route placement. Freeze the existing setup location.
        body.isKinematic = false; body.constraints = RigidbodyConstraints.FreezeAll;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        RigidbodyInterpolation interpolation = body.interpolation;
        body.interpolation = RigidbodyInterpolation.None;
        SetupStage("vehicle selection");
        var selector = car.GetComponent<VillaVehicleSelection>();
        Require(selector != null && (bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private).Invoke(selector,new object[]{"bmw_m4_f82",false}),"BMW F82 unavailable");
        report.vehicle = selector.ActiveVehicleId;
        typeof(PrototypeCarController).GetField("manualTransmission",Private).SetValue(car,false);
        throttle = Field("throttle"); steering = Field("steering"); brake = Field("braking"); handbrake = Field("handbraking");
        var follow = FindFirstObjectByType<PrototypeFollowCamera>(); if (follow != null) follow.enabled = false;
        var trial = car.GetComponent<PrototypeTimeTrial>(); if (trial != null) trial.enabled = false;
        if (pause != null) pause.enabled = false;
        FindFirstObjectByType<NeonCityLighting>()?.SetNight(false);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
        Time.timeScale = 1; streamer.player = car.transform;
        for (int frame = 0; frame < 2; frame++) { Inputs(0,0,true); yield return null; }
        report.start = NeonPhase5A3Highway.LanePoint(-3300,-1,1);
        body.isKinematic = false; body.constraints = RigidbodyConstraints.FreezeAll;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        setupPosition = report.start + Vector3.up*.85f;
        Quaternion setupRotation = Quaternion.LookRotation(NeonPhase5A3Highway.LanePoint(-3290,-1,1)-report.start);
        body.position = setupPosition; body.rotation = setupRotation;
        body.transform.SetPositionAndRotation(setupPosition,setupRotation);
        Physics.SyncTransforms();
        car.ClearDriverInput(); car.ResetDrivetrainForVehicleSelection(); car.EngineRunning = true; Inputs(0,0,true);
        checkingSetupPose = true;
        PoseCamera();
        SetupStage("route neighbourhood");
        double neighbourhoodDeadline = Time.realtimeSinceStartupAsDouble+30;
        while (!NeonWorldMap.NeighborhoodReady(streamer,setupPosition))
        {
            ValidateSetupPose();
            Require(Time.realtimeSinceStartupAsDouble <= neighbourhoodDeadline,"Route neighbourhood did not load within 30 seconds; "+SetupState());
            LogSetup(); yield return null;
        }
        ValidateSetupPose(); SetupStage("production vegetation gate");
        setupDeadline = Time.realtimeSinceStartupAsDouble+190;
        yield return NeonWorldLoading.Prepare(setupPosition);
        Require(NeonWorldLoading.Succeeded && string.IsNullOrEmpty(NeonWorldLoading.Error),"Production route preload failed: "+NeonWorldLoading.Error);
        ValidateSetupPose();
        report.preloadSeconds = NeonWorldLoading.LastLoadSeconds; report.preloadPassed = true;
        // Release only vertical suspension settling; no powered travel yet.
        checkingSetupPose = false; SetupStage("suspension settling");
        setupDeadline = Time.realtimeSinceStartupAsDouble+30;
        Require(car.isActiveAndEnabled && !body.isKinematic && body.useGravity && body.detectCollisions,
            "Vehicle physics was not restored after loading; "+SetupState());
        body.constraints = RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
        // Match the ordinary production teleport handoff; no velocity is added.
        body.WakeUp();
        for (int frame = 0; frame < 40; frame++) { Inputs(0,0,true); yield return new WaitForFixedUpdate(); }
        report.releaseWheelContacts = WheelContacts();
        Require(report.releaseWheelContacts >= 2,"No grounded suspension after setup; "+SetupState());
        PoseCamera(); Require(grass.AreaReady(body.position,camera,out int expected,out int missing) && expected > 0 && missing == 0,"Grass incomplete at physical route release");
        Require(Screen.width == 1920 && Screen.height == 1080,"Expected 1920x1080 game framebuffer");
        csv = new StreamWriter(Path.Combine(output,"Physical-220-frames.csv"));
        csv.WriteLine("frame,wallSeconds,physicsSeconds,targetKmh,actualKmh,physicsHighSpeedSeconds,distanceMetres,frameMs,expectedVisible,missingVisible,grassCpuMs,pending,patches,lookAheadMetres,cacheBytes,wheelContacts");
        previousCell = NeonWorldStreamer.Cell(body.position); started = Time.realtimeSinceStartupAsDouble; physicsStarted = Time.fixedTimeAsDouble;
        report.start = body.position; body.interpolation = interpolation; body.constraints = RigidbodyConstraints.None;
        body.WakeUp();
        SetupStage("driving released");
        driving = true; Inputs(1,0,false);
        // Record the first released framebuffer, even if its speed is still zero.
        while (driving && !finished) yield return null;
        if (finished) yield break;
        report.finish = body.position;
        yield return Capture();
        Inputs(0,0,true);
        Summarize();
    }
    static FieldInfo Field(string name)
    {
        var field = typeof(PrototypeCarController).GetField(name,Private);
        Require(field != null,"Vehicle input field missing: "+name); return field;
    }
    void Update()
    {
        if (finished || driving || routeEndReason != null || setupDeadline <= 0) return;
        try
        {
            Require(Time.realtimeSinceStartupAsDouble <= setupDeadline,"Diagnostic setup deadline exceeded at "+report.setupStage+"; "+SetupState());
            if(checkingSetupPose)ValidateSetupPose();
            LogSetup();
        }
        catch (Exception error) { Finish(false,error.ToString()); }
    }
    void ValidateSetupPose()
    {
        Require(body != null && streamer != null && streamer.isActiveAndEnabled && streamer.player == car.transform,"Setup stream target changed; "+SetupState());
        Require(Vector3.Distance(body.position,setupPosition)<.2f && Vector3.Distance(body.transform.position,setupPosition)<.2f,"Setup pose moved before driving release; "+SetupState());
    }
    string SetupState()
    {
        if (body == null || streamer == null) return "Production components pending";
        return $"requested={setupPosition}; body={body.position}; transform={body.transform.position}; target={(streamer.player!=null?streamer.player.name:"null")}; targetPosition={(streamer.player!=null?streamer.player.position:Vector3.zero)}; loadedChunks={streamer.LoadedCount}; neighbourhood={NeonWorldMap.NeighborhoodReady(streamer,setupPosition)}; timeScale={Time.timeScale}; simulationMode={Physics.simulationMode}; carEnabled={car!=null&&car.isActiveAndEnabled}; kinematic={body.isKinematic}; sleeping={body.IsSleeping()}; gravity={body.useGravity}; collisions={body.detectCollisions}; wheelContacts={WheelContacts()}; constraints={body.constraints}; loadingStage={NeonWorldLoading.Stage}";
    }
    void SetupStage(string stage)
    { report.setupStage=stage; nextSetupLog=0; LogSetup(); }
    void LogSetup()
    {
        if(Time.realtimeSinceStartupAsDouble<nextSetupLog)return;
        nextSetupLog=Time.realtimeSinceStartupAsDouble+5;
        report.setupSeconds=Time.realtimeSinceStartupAsDouble-setupStarted;report.setupState=SetupState();
        Debug.Log("PHYSICAL MEADOW SETUP "+report.setupStage+": "+report.setupState);Save();
    }
    void FixedUpdate()
    {
        if (!driving || finished || car == null) return;
        int contacts = WheelContacts(); report.physicsSamples++;
        report.minimumWheelContacts = Math.Min(report.minimumWheelContacts,contacts);
        // Physics sampling, not a 95% target tolerance or a single speed peak.
        if (car.SpeedKmh >= RequiredKmh && contacts >= 2)
        {
            report.highSpeedPhysicsSamples++;
            if (stablePhysicsSince < 0) { stablePhysicsSince = Time.fixedTimeAsDouble; stableWallSince = Time.realtimeSinceStartupAsDouble; }
            report.longestHighSpeedPhysicsSeconds = Mathf.Max(report.longestHighSpeedPhysicsSeconds,(float)(Time.fixedTimeAsDouble-stablePhysicsSince));
            report.longestHighSpeedWallSeconds = Mathf.Max(report.longestHighSpeedWallSeconds,(float)(Time.realtimeSinceStartupAsDouble-stableWallSince));
            if (Time.fixedTimeAsDouble-stablePhysicsSince >= RequiredSeconds && Time.realtimeSinceStartupAsDouble-stableWallSince >= RequiredSeconds)
                report.speedPassed = true;
        }
        else { stablePhysicsSince = stableWallSince = -1; }
    }
    void LateUpdate()
    {
        if (!driving || finished) return;
        try
        {
            double now = Time.realtimeSinceStartupAsDouble; float kmh = car.SpeedKmh;
            Vector3 road = NeonPhase5A3Highway.LanePoint(body.position.x,-1,1);
            float deviation = Mathf.Abs(body.position.z-road.z);
            report.maxLaneDeviation = Mathf.Max(report.maxLaneDeviation,deviation);
            report.maxActualKmh = Mathf.Max(report.maxActualKmh,kmh);
            float look = Mathf.Clamp(5+kmh*.25f,8,65);
            Vector3 aim = NeonPhase5A3Highway.LanePoint(body.position.x+look,-1,1);
            Vector3 local = car.transform.InverseTransformPoint(aim+Vector3.up*.8f);
            float angle = Mathf.Atan2(2*car.Wheelbase*local.x,Mathf.Max(1,local.x*local.x+local.z*local.z))*Mathf.Rad2Deg;
            Inputs(kmh < TargetKmh-.5f ? Mathf.Clamp(.20f+(TargetKmh-kmh)*.10f,.2f,1) : 0,car.SteeringInputForAngle(angle),kmh > TargetKmh+2);
            PoseCamera();
            grass.Coverage(camera,out int expected,out int missing); Require(expected > 0,"Empty grass coverage sample");
            if (report.frames == 0) { report.firstExpected = expected; report.firstMissing = missing; }
            report.frames++; frameTimes.Add(Time.unscaledDeltaTime*1000.0);
            if (missing > 0) report.missingFrames++;
            report.maxMissing = Math.Max(report.maxMissing,missing); report.peakPending = Math.Max(report.peakPending,grass.PendingCount);
            report.peakPatches = Math.Max(report.peakPatches,grass.PatchCount); report.peakGrassDraws = Math.Max(report.peakGrassDraws,grass.DrawCalls);
            report.peakCacheBytes = Math.Max(report.peakCacheBytes,grass.CacheBytes); report.peakGrassCpuMs = Math.Max(report.peakGrassCpuMs,grass.MainThreadMs);
            Vector2Int cell = NeonWorldStreamer.Cell(body.position); if (cell != previousCell) { report.chunkCrossings++; previousCell = cell; }
            report.seconds = now-started; report.physicsSeconds = Time.fixedTimeAsDouble-physicsStarted; report.distance = body.position.x-report.start.x;
            csv.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0},{1:F6},{2:F6},{3:F2},{4:F3},{5:F3},{6:F3},{7:F3},{8},{9},{10:F3},{11},{12},{13:F3},{14},{15}",
                Time.frameCount,report.seconds,report.physicsSeconds,TargetKmh,kmh,stablePhysicsSince < 0 ? 0 : Time.fixedTimeAsDouble-stablePhysicsSince,report.distance,
                Time.unscaledDeltaTime*1000.0,expected,missing,grass.MainThreadMs,grass.PendingCount,grass.PatchCount,grass.Ahead,grass.CacheBytes,WheelContacts()));
            if (now >= nextFlush) { nextFlush = now+1; csv.Flush(); Save(); }
            if (deviation > 5 || body.position.y < road.y-2)
            { Issue("Vehicle left highway lane or lost road support"); EndRoute("Physical route failed: lane/support lost"); }
            else if (report.speedPassed && report.distance >= 1000 && report.chunkCrossings > 0)
                EndRoute("Actual speed >=220 km/h held for ten continuous grounded physics seconds; target was 225 km/h. All movement frames were checked for grass readiness.");
            else if (report.seconds > 150 || report.physicsSeconds > 120 || body.position.x > 1700)
            { Issue("Required sustained actual 220 km/h was not achieved within route/time limit"); EndRoute("Physical speed acceptance failed"); }
        }
        catch (Exception error) { Finish(false,error.ToString()); }
    }
    int WheelContacts()
    {
        int count = 0; if (car.wheels != null) foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) count++;
        return count;
    }
    void Inputs(float gas,float turn,bool braking)
    { throttle?.SetValue(car,gas); steering?.SetValue(car,turn); brake?.SetValue(car,braking); handbrake?.SetValue(car,false); }
    void PoseCamera()
    {
        camera.transform.SetPositionAndRotation(body.position-car.transform.forward*6+Vector3.up*2.8f,
            Quaternion.LookRotation(car.transform.forward*14-Vector3.up*1.4f)); camera.fieldOfView = 60;
    }
    void EndRoute(string reason) { driving = false; routeEndReason = reason; csv?.Flush(); }
    IEnumerator Capture()
    {
        yield return new WaitForEndOfFrame(); Texture2D pixels = null;
        try
        {
            pixels = ScreenCapture.CaptureScreenshotAsTexture();
            Require(pixels != null && pixels.width == 1920 && pixels.height == 1080,"Physical route framebuffer missing");
            report.image = "Physical-220-actual-framebuffer.png"; report.screenshotKmh = car.SpeedKmh;
            File.WriteAllBytes(Path.Combine(output,report.image),pixels.EncodeToPNG()); report.imageValid = true;
        }
        finally { if (pixels != null) Destroy(pixels); }
    }
    void Summarize()
    {
        if (frameTimes.Count == 0) return;
        frameTimes.Sort(); double total = 0; foreach (double value in frameTimes) total += value;
        report.meanFps = frameTimes.Count*1000/total; report.medianFrameMs = frameTimes[frameTimes.Count/2];
        report.p95FrameMs = frameTimes[Mathf.CeilToInt(frameTimes.Count*.95f)-1]; report.maximumFrameMs = frameTimes[frameTimes.Count-1];
        if (report.missingFrames > 0) Issue("Missing grass on "+report.missingFrames+" physical movement frames; maximum missing tiles="+report.maxMissing);
    }
    static void Require(bool condition,string message) { if (!condition) throw new InvalidOperationException(message); }
    void Issue(string message) { if (!report.issues.Contains(message)) report.issues.Add(message); }
    void Save() { if (output != null) File.WriteAllText(Path.Combine(output,"Physical-220-QA.json"),JsonUtility.ToJson(report,true)); }
    void Finish(bool passed,string reason)
    {
        if (finished) return; finished = true; driving = false; report.passed = passed; report.reason = reason;
        if (!passed) Issue(reason); Inputs(0,0,true); csv?.Flush(); csv?.Dispose(); csv = null; Summarize(); Save();
        Debug.Log("PHYSICAL MEADOW 220 QA "+(passed ? "PASS " : "FAIL ")+reason); Application.Quit(passed ? 0 : 1);
    }
    void OnDestroy() { csv?.Dispose(); }
}
