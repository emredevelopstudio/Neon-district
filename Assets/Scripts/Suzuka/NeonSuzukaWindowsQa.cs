using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

/// <summary>Opt-in Windows checks using production physics and the diagnostic save guard.</summary>
[DefaultExecutionOrder(11000)]
public sealed class NeonSuzukaWindowsQa : MonoBehaviour
{
    const string Flag = "-neon-suzuka-qa";
    const string StartGridFlag = "-neon-suzuka-start-qa";
    const string BarrierFlag = "-neon-suzuka-barrier-qa";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] sealed class Result
    {
        public bool passed, diagnostic, startupReady, circuitReady, localLoadingReady, upperSupport, lowerSupport;
        public bool gridArrival, raceMenuOpened, raceMenuResumedDriving, gridTimeTrialStarted, startLineCrossed;
        public string error, vehicle, gpu, unity;
        public int settledContacts, physicsSteps, groundedSteps, supportProbes, groundConnectionProbes, sharedAsphaltRenderers, visibleCaptures;
        public float elapsed, maxSpeed, distance, maxLateral, bridgeClearance, maxGroundGap;
        public List<string> images = new List<string>();
        public List<BarrierImpact> barrierImpacts = new List<BarrierImpact>();
    }
    [Serializable] sealed class BarrierImpact
    {
        public string location;
        public float impactKmh, maxRiseM, minWallClearanceM, maxAirborneSeconds;
        public int chassisContacts;
    }
    readonly Result result = new Result();
    PrototypeCarController car; Rigidbody body;
    FieldInfo throttle, steering, braking, handbrake;
    string output; double started, nextStatus; bool done, driving, startGridOnly, barrierOnly; float lastStation; int airborne;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (Application.isEditor || (Array.IndexOf(args, Flag) < 0 && Array.IndexOf(args, StartGridFlag) < 0 &&
            Array.IndexOf(args, BarrierFlag) < 0)) return;
        new GameObject("Suzuka opt-in Windows acceptance").AddComponent<NeonSuzukaWindowsQa>();
    }
    IEnumerator Start()
    {
        started = Time.realtimeSinceStartupAsDouble; nextStatus = started + 15d; Application.runInBackground = true;
        string[] args = Environment.GetCommandLineArgs();
        startGridOnly = Array.IndexOf(args, StartGridFlag) >= 0;
        barrierOnly = Array.IndexOf(args, BarrierFlag) >= 0;
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "-neon-suzuka-qa-output" || args[i] == "-neon-suzuka-output") output = args[i + 1];
        if (string.IsNullOrEmpty(output)) output = Path.Combine(Application.persistentDataPath, "Suzuka-QA");
        output = Path.GetFullPath(output); Directory.CreateDirectory(output);
        result.gpu = SystemInfo.graphicsDeviceName + " / " + SystemInfo.graphicsDeviceType; result.unity = Application.unityVersion;
        // Flatten nested enumerators so failures in PrepareLocal are reported too.
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        while (stack.Count > 0 && !done)
        {
            IEnumerator work = stack.Peek(); bool more = false; object next = null; Exception error = null;
            try { more = work.MoveNext(); if (more) next = work.Current; } catch (Exception e) { error = e; }
            if (error != null) { Finish(false, error.ToString()); break; }
            if (!more) { (work as IDisposable)?.Dispose(); stack.Pop(); continue; }
            if (next is IEnumerator nested) stack.Push(nested); else yield return next;
        }
        while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
    }
    IEnumerator Run()
    {
        Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
        yield return null; yield return null;
        result.diagnostic = NeonSaveSystem.IsDiagnosticRun;
        Require(result.diagnostic, "Production save protection inactive");
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        while (pause == null || !pause.MainMenuOpen) { pause = FindFirstObjectByType<NeonPauseMenu>(); yield return null; }
        // The garage menu defers world loading until a game is selected.
        if (NeonWorldLoading.ReleaseCount == 0) yield return NeonWorldLoading.PrepareForMenu();
        while (NeonWorldLoading.IsLoading) yield return null;
        Require(NeonWorldLoading.Succeeded, "Startup preparation failed: " + NeonWorldLoading.Error);
        result.startupReady = true;
        car = FindFirstObjectByType<PrototypeCarController>(); Require(car != null, "Production vehicle missing");
        body = car.GetComponent<Rigidbody>(); Require(body != null, "Production Rigidbody missing");
        if (pause != null && NeonPauseMenu.IsPaused) typeof(NeonPauseMenu).GetMethod("Resume", Private).Invoke(pause, null);
        Time.timeScale = 1f;
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Private).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Could not leave house");
        var selection = car.GetComponent<VillaVehicleSelection>(); Require(selection != null, "Vehicle selector missing");
        MethodInfo apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
        Require(apply != null, "Production model selection unavailable");
        ParameterInfo[] parameters = apply.GetParameters(); var arguments = new object[parameters.Length];
        arguments[0] = barrierOnly ? "porsche_911_gt2_rs" : "bmw_m4_f82"; arguments[1] = false;
        for (int i = 2; i < parameters.Length; i++) arguments[i] = parameters[i].DefaultValue;
        Require((bool)apply.Invoke(selection, arguments), "Diagnostic vehicle selection failed");
        result.vehicle = selection.ActiveVehicleId;
        car.ResetDrivetrainForVehicleSelection(); car.EngineRunning = true; car.ClearDriverInput(); car.enabled = true;
        typeof(PrototypeCarController).GetField("manualTransmission", Private)?.SetValue(car, false);
        throttle = typeof(PrototypeCarController).GetField("throttle", Private); steering = typeof(PrototypeCarController).GetField("steering", Private);
        braking = typeof(PrototypeCarController).GetField("braking", Private); handbrake = typeof(PrototypeCarController).GetField("handbraking", Private);
        Require(throttle != null && steering != null && braking != null && handbrake != null, "Production input interface unavailable");
        if (barrierOnly)
        {
            yield return CheckBarrierImpacts();
            Finish(true, null);
            yield break;
        }
        if (startGridOnly)
        {
            yield return CheckGridArrival();
            Finish(true, null);
            yield break;
        }
        body.isKinematic = false; body.constraints = RigidbodyConstraints.FreezeAll;
        Pose(NeonSuzukaCircuit.PitSpawn, NeonSuzukaCircuit.PitSpawnRotation);
        Require(NeonSuzukaRuntime.EnsureAvailable() && NeonSuzukaRuntime.Instance.Ready, "Suzuka runtime failed to load");
        result.circuitReady = true;
        yield return NeonWorldLoading.PrepareLocal(NeonSuzukaRuntime.Instance.Grass, NeonSuzukaCircuit.PitSpawn);
        Require(NeonWorldLoading.Succeeded && !NeonWorldLoading.IsLoading, "Local meadow preparation failed: " + NeonWorldLoading.Error);
        result.localLoadingReady = true;
        body.constraints = RigidbodyConstraints.None;
        float deadline = Time.realtimeSinceStartup + 5f;
        while (Contacts() < 3 && Time.realtimeSinceStartup < deadline) { Inputs(0, 0, true); yield return new WaitForFixedUpdate(); }
        result.settledContacts = Contacts(); Require(result.settledContacts >= 3, "F82 did not settle on the pit spawn");
        yield return Capture("Suzuka-Windows-Pit.png", body.position - body.transform.forward * 8f + Vector3.up * 3.4f, body.position + body.transform.forward * 12f, 62f);
        foreach(var renderer in NeonSuzukaRuntime.Instance.Circuit.GetComponentsInChildren<MeshRenderer>())
        {
            if(!renderer.name.StartsWith("Suzuka racing surface",StringComparison.Ordinal)&&renderer.name!="Suzuka pit lane"&&renderer.name!="Suzuka access road"&&renderer.name!="Suzuka garage service apron")continue;
            Require(Array.IndexOf(renderer.sharedMaterials,NeonRoadSurface.Shared)>=0,"Suzuka asphalt differs from the public map: "+renderer.name);
            result.sharedAsphaltRenderers++;
        }
        Require(result.sharedAsphaltRenderers>30,"Whole-course shared asphalt inspection incomplete");
        Collider road = null;
        foreach (var candidate in NeonSuzukaRuntime.Instance.Circuit.GetComponentsInChildren<MeshCollider>())
            if (candidate.name == "Suzuka continuous road collider") road = candidate;
        Require(road != null, "Continuous circuit collider missing in player");
        for (float s = 0; s < NeonSuzukaCircuit.Length; s += 25f)
        foreach (float lateral in new[] { -7.55f, -5f, 0f, 5f, 7.55f })
        {
            Vector3 p=NeonSuzukaCircuit.Surface(s,lateral);Support(road,p);result.supportProbes++;
            if(!NeonSuzukaEarthworks.OnBridge(s,3f))GroundConnection(p);
        }
        for(int i=0;i<NeonSuzukaCircuit.PitLine.Count;i+=8)GroundConnection(NeonSuzukaCircuit.PitLine[i]);
        for(int i=0;i<NeonSuzukaCircuit.AccessLine.Count;i+=8)
        {Vector3 p=NeonSuzukaCircuit.AccessSurface(i,0);if(p.x>5004)GroundConnection(p);}
        Vector3 lower = NeonSuzukaCircuit.Point(NeonSuzukaCircuit.UnderpassStation), upper = NeonSuzukaCircuit.Point(NeonSuzukaCircuit.BridgeStation);
        Support(road, lower); result.lowerSupport = true; Support(road, upper); result.upperSupport = true;
        bool backfaces = Physics.queriesHitBackfaces;
        try
        {
            Physics.queriesHitBackfaces = true; result.bridgeClearance = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(lower + Vector3.up * .1f, Vector3.up, 20f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.transform.IsChildOf(NeonSuzukaRuntime.Instance.Circuit.transform)) result.bridgeClearance = Mathf.Min(result.bridgeClearance, hit.point.y - lower.y);
        }
        finally { Physics.queriesHitBackfaces = backfaces; }
        Require(!float.IsInfinity(result.bridgeClearance) && result.bridgeClearance > 5f, "Player underpass clearance " + result.bridgeClearance);
        body.constraints=RigidbodyConstraints.FreezeAll;
        yield return InspectSector("Suzuka-Windows-Bridge.png",NeonSuzukaCircuit.UnderpassStation,
            lower-NeonSuzukaCircuit.Forward(NeonSuzukaCircuit.UnderpassStation)*52f+Vector3.up*17f,upper,62f);
        Vector3 junction=NeonSuzukaCircuit.Surface(NeonSuzukaCircuit.AccessJoinStation,-30f)-NeonSuzukaCircuit.Forward(NeonSuzukaCircuit.AccessJoinStation)*12f;
        float floor=NeonSuzukaCircuit.GroundHeight(junction.x,junction.z);
        foreach(var hit in Physics.RaycastAll(junction+Vector3.up*40f,Vector3.down,100f))
            if(hit.collider.name==NeonSuzukaEarthworks.BankName||hit.collider.name=="Suzuka grass terrain")floor=Mathf.Max(floor,hit.point.y);
        junction.y=floor+1.5f;
        yield return InspectSector("Suzuka-Windows-Ground-Junction.png",NeonSuzukaCircuit.AccessJoinStation,junction,NeonSuzukaCircuit.Point(NeonSuzukaCircuit.AccessJoinStation+22f),68f);
        foreach(float sector in new[]{500f,1100f,1780f,2690f,3560f,4880f,5240f})
        {
            Vector3 eye=NeonSuzukaCircuit.Point(sector)-NeonSuzukaCircuit.Forward(sector)*28f+NeonSuzukaCircuit.Side(sector)*3f+Vector3.up*3f;
            yield return InspectSector("Suzuka-Road-Sector-"+sector.ToString("F0")+".png",sector,eye,NeonSuzukaCircuit.Point(sector+28f),65f);
        }
        Pose(NeonSuzukaCircuit.Point(75f) + Vector3.up * .8f, Quaternion.LookRotation(NeonSuzukaCircuit.Forward(75f)));
        yield return NeonWorldLoading.PrepareLocal(NeonSuzukaRuntime.Instance.Grass,body.position);
        body.constraints=RigidbodyConstraints.None;
        deadline = Time.realtimeSinceStartup + 5f;
        while (Contacts() < 3 && Time.realtimeSinceStartup < deadline) { Inputs(0, 0, true); yield return new WaitForFixedUpdate(); }
        Require(Contacts() >= 3, "F82 did not settle on the start straight");
        lastStation = 75f; driving = true; deadline = Time.realtimeSinceStartup + 18f;
        while (driving && !done && Time.realtimeSinceStartup < deadline) yield return null;
        driving = false; Inputs(0, 0, true);
        Require(result.distance >= 80f && result.maxSpeed >= 20f, "Engine-driven acceptance too short/slow");
        Require(result.physicsSteps > 30 && result.groundedSteps >= result.physicsSteps * .95f, "Insufficient wheel contact during driving");
        body.constraints = RigidbodyConstraints.FreezeAll;
        yield return Capture("Suzuka-Windows-Driving.png", body.position - body.transform.forward * 8f + Vector3.up * 3.4f, body.position + body.transform.forward * 12f, 62f);
        Finish(true, null);
    }

    IEnumerator CheckBarrierImpacts()
    {
        body.constraints = RigidbodyConstraints.FreezeAll;
        Pose(NeonSuzukaCircuit.StartGridPosition, NeonSuzukaCircuit.StartGridRotation);
        Require(NeonSuzukaRuntime.EnsureAvailable(), "Circuit did not load for impact test");
        var circuit = NeonSuzukaRuntime.Instance.Circuit;
        result.circuitReady = circuit.Built;
        yield return NeonWorldLoading.PrepareLocal(NeonSuzukaRuntime.Instance.Grass, body.position);
        Require(NeonWorldLoading.Succeeded, "Suzuka impact test loading failed");
        result.localLoadingReady = true;

        int layerMask = LayerMask.GetMask(NeonSuzukaScenery.BarrierLayerName);
        Require(layerMask != 0 && body.collisionDetectionMode == CollisionDetectionMode.ContinuousDynamic,
            "Player or barrier has the wrong collision configuration");
        foreach (var wheel in car.wheels)
            Require((wheel.collider.excludeLayers.value & layerMask) == layerMask, "A tyre can still take support from a wall");

        var monitor = car.gameObject.AddComponent<NeonSuzukaBarrierContactProbe>();
        monitor.BarrierMask = layerMask;
        car.EngineRunning = false;
        yield return CheckImpact(circuit, monitor, "Startgerade-Stossfuge", 144f, 17f, 220f, false);
        yield return CheckImpact(circuit, monitor, "Startgerade-Streifer", 216f, 17f, 165f, true);
        yield return CheckImpact(circuit, monitor, "S-Kurven", 1116f, 17f, 105f, false);
        yield return CheckImpact(circuit, monitor, "Boxenmauer", 169f, -15f, 70f, false);
        yield return CheckImpact(circuit, monitor, "Brucke", 4692f, 17f, 130f, false);
        Destroy(monitor);
    }

    IEnumerator CheckImpact(NeonSuzukaCircuit circuit, NeonSuzukaBarrierContactProbe monitor, string label,
        float station, float lateral, float speedKmh, bool glancing)
    {
        Vector3 edge = NeonSuzukaCircuit.Surface(station, lateral);
        Vector3 towardWall = NeonSuzukaCircuit.Side(station) * Mathf.Sign(lateral);
        Vector3 roadForward = Vector3.ProjectOnPlane(NeonSuzukaCircuit.Forward(station), Vector3.up).normalized;
        Vector3 direction = glancing ? (towardWall * .45f + roadForward * .89f).normalized : towardWall;
        Vector3 sample = edge - direction * (glancing ? 8f : 4.5f);
        bool supported = false;
        float groundY = float.NegativeInfinity;
        foreach (var hit in Physics.RaycastAll(sample + Vector3.up * 3f, Vector3.down, 6f, ~monitor.BarrierMask, QueryTriggerInteraction.Ignore))
            if (hit.collider.transform.IsChildOf(circuit.transform) && hit.normal.y > .7f)
            { groundY = Mathf.Max(groundY, hit.point.y); supported = true; }
        Require(supported, "Impact approach is not on track ground: " + label);
        sample.y = groundY + .8f;

        body.constraints = RigidbodyConstraints.FreezeAll;
        Pose(sample, Quaternion.LookRotation(direction));
        body.constraints = RigidbodyConstraints.None;
        float settleUntil = Time.time + .55f;
        while (Time.time < settleUntil) { Inputs(0, 0, true); yield return new WaitForFixedUpdate(); }
        Require(Contacts() >= 3, "Could not settle on the approach: " + label);
        Inputs(0, 0, false);
        foreach (var wheel in car.wheels) wheel.collider.brakeTorque = 0f;
        monitor.Hits = 0;
        float launchHeight = body.position.y;
        var impact = new BarrierImpact { location = label, impactKmh = speedKmh, minWallClearanceM = float.PositiveInfinity };
        result.barrierImpacts.Add(impact);
        body.linearVelocity = direction * (speedKmh / 3.6f);
        float end = Time.time + (glancing ? .7f : .8f), airborneSeconds = 0f;
        while (Time.time < end)
        {
            yield return new WaitForFixedUpdate();
            impact.minWallClearanceM = Mathf.Min(impact.minWallClearanceM, Vector3.Dot(edge - body.position, towardWall));
            impact.maxRiseM = Mathf.Max(impact.maxRiseM, body.position.y - launchHeight);
            airborneSeconds = Contacts() == 0 ? airborneSeconds + Time.fixedDeltaTime : 0f;
            impact.maxAirborneSeconds = Mathf.Max(impact.maxAirborneSeconds, airborneSeconds);
        }
        impact.chassisContacts = monitor.Hits;
        Require(monitor.Hits > 0 && impact.minWallClearanceM > 0f &&
            impact.maxRiseM < .8f && impact.maxAirborneSeconds < .25f,
            "Barrier did not contain the impact: " + JsonUtility.ToJson(impact));
        body.constraints = RigidbodyConstraints.FreezeAll;
        if (label == "Startgerade-Stossfuge")
            yield return Capture("Suzuka-Wandkontakt.png", body.position - direction * 8f + Vector3.up * 3.4f,
                edge + Vector3.up * .6f, 62f);
    }

    IEnumerator CheckGridArrival()
    {
        var map = FindFirstObjectByType<NeonWorldMap>();
        var timer = FindFirstObjectByType<NeonSuzukaLapTimer>();
        var mapType = typeof(NeonWorldMap);
        var selectMarker = mapType.GetMethod("SelectFastTravelMarker", Private);
        var circuitCaption = mapType.GetMethod("CircuitCaption", Private);
        const BindingFlags staticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
        var mapPanel = mapType.GetMethod("LargeMapPanel", staticPrivate);
        var mapViewport = mapType.GetMethod("LargeMapViewport", staticPrivate);
        var projectMarker = mapType.GetMethod("WorldToScreen", staticPrivate);
        var center = mapType.GetField("center", Private);
        var span = mapType.GetField("worldSpan", Private);
        var timingField = typeof(NeonSuzukaLapTimer).GetField("timing", Private);
        Require(map != null && timer != null && selectMarker != null && circuitCaption != null && mapPanel != null && mapViewport != null &&
            projectMarker != null && center != null && span != null && timingField != null,
            "Suzuka map or timing entry unavailable");
        float deadline = Time.realtimeSinceStartup + 15f;
        while (!map.CanFastTravel && Time.realtimeSinceStartup < deadline) yield return null;
        Require(map.OpenFastTravel(), "Could not open fast travel: " + map.FastTravelBlockedReason);
        yield return new WaitForEndOfFrame();
        var viewport = (Rect)mapViewport.Invoke(null, new[] { mapPanel.Invoke(null, null), (object)0f });
        Vector3 entrance = NeonSuzukaCircuit.Entrance;
        var marker = (Vector2)projectMarker.Invoke(null, new[] { (object)new Vector2(entrance.x, entrance.z), viewport, center.GetValue(map), span.GetValue(map) });
        Require(viewport.Contains(marker), "Suzuka marker absent from the world map");
        var sign = (Rect)circuitCaption.Invoke(map, new object[] { viewport, marker, "SUZUKA CIRCUIT" });
        selectMarker.Invoke(map, new object[] { sign.center, viewport });
        Require(NeonWorldMap.TransitionActive, "Suzuka marker did not start fast travel immediately");
        while (NeonWorldMap.TransitionActive) yield return null;
        Require(!map.IsOpen && !NeonWorldMap.TransitionActive && !body.isKinematic &&
            Vector3.Distance(body.position, NeonSuzukaCircuit.StartGridPosition) < 2f &&
            Vector3.Dot(body.transform.forward, NeonSuzukaCircuit.StartGridRotation * Vector3.forward) > .95f && Contacts() >= 3,
            "Fast travel did not place the supported car on the Suzuka grid");
        result.gridArrival = true;
        var timing = (NeonRingTiming)timingField.GetValue(timer);
        Require(timer.RaceMenuOpen && !car.enabled && Time.timeScale == 0f && Cursor.visible && timing != null && !timing.Started,
            "Suzuka race menu did not open with the car held and timing idle");
        result.raceMenuOpened = true;
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(output, "Suzuka-Rennmenue.png"));
        yield return null;
        timer.CloseRaceMenu();
        Require(!timer.RaceMenuOpen && car.enabled && Time.timeScale > 0f && !timing.Started,
            "Leaving the Suzuka race menu did not restore driving controls");
        result.raceMenuResumedDriving = true;
        timer.OpenRaceMenu();
        Require(timer.StartFromRaceMenu(), "Suzuka race menu did not start timing at the grid");
        timing = (NeonRingTiming)timingField.GetValue(timer);
        Require(!timer.RaceMenuOpen && car.enabled && Time.timeScale > 0f && !timing.Started,
            "Confirmed time trial did not restore driving with its timer idle at the grid");
        // The production engine must move the car before the clock starts. The
        // grid is before checkpoint zero, so departure must not award a lap.
        NeonSuzukaCircuit.Nearest(body.position, out lastStation, out _);
        driving = true;
        deadline = Time.realtimeSinceStartup + 18f;
        while (!timing.Started && driving && !done && Time.realtimeSinceStartup < deadline) yield return null;
        Require(timing.Started && timing.NextCheckpoint == 0 && timing.LapsCompleted == 0,
            "Engine-driven departure did not start the clock before the line");
        result.gridTimeTrialStarted = true;
        while (timing.NextCheckpoint == 0 && driving && !done && Time.realtimeSinceStartup < deadline) yield return null;
        driving = false;
        Inputs(0, 0, true);
        Require(timing.NextCheckpoint == 1 && timing.LapsCompleted == 0 && timing.LapValid,
            "Crossing the Suzuka line did not begin a valid first lap");
        result.startLineCrossed = true;
    }
    void Update()
    {
        if (done) return;
        double now = Time.realtimeSinceStartupAsDouble;
        if (now >= nextStatus)
        {
            nextStatus = now + 15d;
            var pause = FindFirstObjectByType<NeonPauseMenu>();
            Debug.Log($"SUZUKA WINDOWS QA STATUS elapsed={now-started:F1}s loading={NeonWorldLoading.IsLoading} stage={NeonWorldLoading.Stage} progress={NeonWorldLoading.Progress:F3} releases={NeonWorldLoading.ReleaseCount} loadingSucceeded={NeonWorldLoading.Succeeded} loadingError={NeonWorldLoading.Error} mainMenu={(pause != null && pause.MainMenuOpen)} circuitReady={(NeonSuzukaRuntime.Instance != null && NeonSuzukaRuntime.Instance.Ready)} startupAccepted={result.startupReady} localAccepted={result.localLoadingReady} driving={driving}");
        }
        if (now - started > 300d) Finish(false, "Suzuka acceptance exceeded 300 seconds");
    }
    void LateUpdate()
    {
        if (!driving || done) return;
        try
        {
            NeonSuzukaCircuit.Nearest(body.position, out float station, out float lateral);
            result.distance += Mathf.Repeat(station - lastStation + NeonSuzukaCircuit.Length * .5f, NeonSuzukaCircuit.Length) - NeonSuzukaCircuit.Length * .5f;
            lastStation = station; result.maxSpeed = Mathf.Max(result.maxSpeed, car.SpeedKmh); result.maxLateral = Mathf.Max(result.maxLateral, Mathf.Abs(lateral));
            Require(Mathf.Abs(lateral) < 5f && body.position.y > NeonSuzukaCircuit.Point(station).y - .2f && airborne < 10, "Vehicle left the supported start corridor");
            Vector3 target = NeonSuzukaCircuit.Point(station + 14f) - body.position;
            float angle = Vector3.SignedAngle(body.transform.forward, Vector3.ProjectOnPlane(target, Vector3.up), Vector3.up);
            Inputs(car.SpeedKmh < 48f ? .6f : 0f, car.SteeringInputForAngle(angle), car.SpeedKmh > 55f);
            if (result.distance >= 80f) driving = false;
        }
        catch (Exception e) { Finish(false, e.ToString()); }
    }
    void FixedUpdate()
    {
        if (!driving || done) return; result.physicsSteps++;
        if (Contacts() >= 3) { result.groundedSteps++; airborne = 0; } else airborne++;
    }
    int Contacts() { int n = 0; if (car != null) foreach (var wheel in car.wheels) if (wheel?.collider != null && wheel.collider.GetGroundHit(out _)) n++; return n; }
    void Inputs(float gas, float turn, bool brake) { throttle.SetValue(car, gas); steering.SetValue(car, turn); braking.SetValue(car, brake); handbrake.SetValue(car, false); }
    void Pose(Vector3 p, Quaternion q) { body.linearVelocity = body.angularVelocity = Vector3.zero; body.position = p; body.rotation = q; body.transform.SetPositionAndRotation(p, q); Physics.SyncTransforms(); }
    static void Support(Collider road, Vector3 p) { Require(road.Raycast(new Ray(p + Vector3.up * .35f, Vector3.down), out var hit, .8f) && Mathf.Abs(hit.point.y - p.y) < .06f && hit.normal.y > .7f, "Player road collision absent/wrong at " + p); }
    void GroundConnection(Vector3 p)
    {
        float highest=float.NegativeInfinity;
        foreach(var hit in Physics.RaycastAll(p+Vector3.up*.02f,Vector3.down,20f,~0,QueryTriggerInteraction.Ignore))
            if(hit.collider.name==NeonSuzukaEarthworks.BankName)highest=Mathf.Max(highest,hit.point.y);
        Require(!float.IsNegativeInfinity(highest),"Player embankment absent at "+p);
        float gap=p.y-highest;result.maxGroundGap=Mathf.Max(result.maxGroundGap,gap);result.groundConnectionProbes++;
        Require(gap>=-.015f&&gap<.24f,"Player asphalt separated from road bed at "+p+" gap="+gap);
    }
    IEnumerator InspectSector(string name,float station,Vector3 eye,Vector3 target,float fov)
    {
        Pose(NeonSuzukaCircuit.Point(station)+Vector3.up*.8f,Quaternion.LookRotation(NeonSuzukaCircuit.Forward(station)));
        yield return NeonWorldLoading.PrepareLocal(NeonSuzukaRuntime.Instance.Grass,body.position);
        Require(NeonWorldLoading.Succeeded&&!NeonWorldLoading.IsLoading,"Sector loading failed: "+station);
        yield return Capture(name,eye,target,fov);
    }
    IEnumerator Capture(string name, Vector3 eye, Vector3 target, float fov)
    {
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();Require(follow!=null,"Production follow camera missing");
        var camera=follow.GetComponent<Camera>();Require(camera!=null,"Production camera missing");
        bool enabled=follow.enabled;float oldFov=camera.fieldOfView,oldFar=camera.farClipPlane;
        follow.enabled=false;camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
        camera.fieldOfView=fov;camera.farClipPlane=4000f;
        try
        {
            for(int frame=0;frame<45;frame++)yield return null;
            yield return new WaitForEndOfFrame();
            Texture2D pixels=ScreenCapture.CaptureScreenshotAsTexture();Require(pixels!=null,"Actual framebuffer unavailable");
            try
            {
                var colors=pixels.GetPixels32();int low=255,high=0,visible=0,sampled=0;
                for(int i=0;i<colors.Length;i+=127){int v=Mathf.Max(colors[i].r,colors[i].g,colors[i].b);low=Mathf.Min(low,v);high=Mathf.Max(high,v);if(v>24)visible++;sampled++;}
                Require(high-low>24&&visible>sampled*.025f,"Blank actual-frame capture: "+name);
                string path=Path.Combine(output,name);File.WriteAllBytes(path,pixels.EncodeToPNG());result.images.Add(path);result.visibleCaptures++;
            }
            finally{Destroy(pixels);}
        }
        finally{camera.fieldOfView=oldFov;camera.farClipPlane=oldFar;follow.enabled=enabled;}
    }
    static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
    void Finish(bool passed, string error)
    {
        if (done) return; done = true; driving = false; result.passed = passed; result.error = error; result.elapsed = (float)(Time.realtimeSinceStartupAsDouble - started);
        if (car != null) car.ClearDriverInput();
        try { File.WriteAllText(Path.Combine(output, "Suzuka-Windows-QA.json"), JsonUtility.ToJson(result, true)); } catch (Exception e) { passed = false; Debug.LogError(e); }
        if (passed) Debug.Log("SUZUKA WINDOWS QA PASS " + JsonUtility.ToJson(result)); else Debug.LogError("SUZUKA WINDOWS QA FAIL " + JsonUtility.ToJson(result));
        Application.Quit(passed ? 0 : 1);
    }
}

// Only attached during the opt-in impact check, on the production chassis.
internal sealed class NeonSuzukaBarrierContactProbe : MonoBehaviour
{
    internal int BarrierMask, Hits;
    private void OnCollisionEnter(Collision collision)
    {
        if ((BarrierMask & (1 << collision.collider.gameObject.layer)) != 0) Hits++;
    }
}
