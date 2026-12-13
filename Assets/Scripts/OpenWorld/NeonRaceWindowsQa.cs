using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

// Windows acceptance runner. Install only into the isolated worktree after
// the editor test process has finished. Run the player with:
// -neon-race-ui-qa -neon-race-ui-output "<absolute output directory>" -neon-skip-menu
// Launch through a wrapper that backs up/restores the game's PlayerPrefs and
// verifies saved-game hashes; the -neon- flag enables diagnostic save protection.
[DefaultExecutionOrder(-10000)]
public sealed class NeonRaceWindowsQa : MonoBehaviour
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    [Serializable] private sealed class CaseResult
    {
        public string track, mode, vehicle, wizardScreenshot, entryScreenshot, wizardScreenshotIssue, entryScreenshotIssue;
        public bool started, correctMode, correctVehicle, atGrid, entryMenu, returnedToDrive, sessionEnded, wizardScreenshotVerified, entryScreenshotVerified;
        public bool minimapVisible, resetAtGrid, clockReset, redHeld, greenStarted, launchCrossing;
        public float gridDistance;
    }
    [Serializable] private sealed class Result
    {
        public bool passed, functionalPassed, screenshotVerified, visualReviewRequired, diagnostic;
        public string reason, graphics, visualStatus;
        public float seconds;
        public List<CaseResult> cases = new List<CaseResult>();
    }
    private static bool installed;
    private readonly Result result = new Result();
    private string output;
    private bool done, allModes;
    private double started;
    private PrototypeCarController car;
    private Rigidbody body;
    private FieldInfo throttle;
    private float testGas;
    private NeonPauseMenu pause;
    private object session;
    private int cameraRenderedFrame = -1, guiRepaintFrame = -1;

    private void OnEnable() { RenderPipelineManager.endCameraRendering += CameraRendered; }
    private void OnDisable() { RenderPipelineManager.endCameraRendering -= CameraRendered; }
    private void CameraRendered(ScriptableRenderContext context, Camera rendered)
    {
        if (rendered != null && rendered.isActiveAndEnabled && rendered.targetTexture == null && rendered.cameraType == CameraType.Game)
            cameraRenderedFrame = Time.frameCount;
    }
    private void OnGUI()
    {
        if (Event.current != null && Event.current.type == EventType.Repaint) guiRepaintFrame = Time.frameCount;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState() { installed = false; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (installed || Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-race-ui-qa") < 0) return;
        installed = true;
        var owner = new GameObject("Race Windows acceptance");
        DontDestroyOnLoad(owner);
        owner.AddComponent<NeonRaceWindowsQa>();
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static object Field(object target, string name)
    {
        var field = target.GetType().GetField(name, Flags);
        Require(field != null, target.GetType().Name + "." + name + " field missing");
        return field.GetValue(target);
    }
    private static object Invoke(object target, string name, params object[] args)
    {
        var method = target.GetType().GetMethod(name, Flags);
        Require(method != null, target.GetType().Name + "." + name + " method missing");
        try { return method.Invoke(target, args); }
        catch (TargetInvocationException e) { throw e.InnerException ?? e; }
    }
    private bool MenuOpen(string track)
    {
        if (track == "ridge") return ((NeonRidgeSession)session).MenuOpen;
        if (track == "ring") return ((NeonRingSession)session).MenuOpen;
        var property = session.GetType().GetProperty("RaceMenuOpen", Flags);
        Require(property != null, "Suzuka menu property missing");
        return (bool)property.GetValue(session);
    }
    private IEnumerator Start()
    {
        started = Time.realtimeSinceStartupAsDouble;
        Application.runInBackground = true;
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-neon-race-ui-output") output = args[i + 1];
        if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output)) { Finish(false, "Provide an absolute -neon-race-ui-output"); yield break; }
        Directory.CreateDirectory(output);
        result.graphics = SystemInfo.graphicsDeviceName + " / " + SystemInfo.graphicsDeviceType;
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        while (stack.Count > 0 && !done)
        {
            IEnumerator current = stack.Peek(); object next = null; bool more = false; Exception error = null;
            try { more = current.MoveNext(); if (more) next = current.Current; }
            catch (Exception e) { error = e; }
            if (error != null) { Finish(false, error.ToString()); yield break; }
            if (!more) { (current as IDisposable)?.Dispose(); stack.Pop(); continue; }
            if (next is IEnumerator nested) stack.Push(nested); else yield return next;
        }
        if (!done) Finish(true, null);
    }
    private IEnumerator Run()
    {
        result.diagnostic = NeonSaveSystem.IsDiagnosticRun;
        Require(result.diagnostic, "Production save protection inactive");
        allModes = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-race-ui-full-matrix") >= 0;
        string[] tracks = { "ridge", "ring", "suzuka" };
        for (int i = 0; i < (allModes ? tracks.Length * 2 : tracks.Length); i++)
        {
            if (i > 0)
            {
                Time.timeScale = 1f;
                var load = SceneManager.LoadSceneAsync(0, LoadSceneMode.Single);
                Require(load != null, "Scene reload unavailable");
                while (!load.isDone) yield return null;
                yield return null;
            }
            int trackIndex = allModes ? i / 2 : i;
            var item = new CaseResult { track = tracks[trackIndex], mode = allModes ? (i % 2 == 0 ? "timed" : "free") : i == 2 ? "free" : "timed" };
            result.cases.Add(item);
            yield return TestOne(item, trackIndex);
        }
    }
    private IEnumerator TestOne(CaseResult item, int trackIndex)
    {
        yield return null; yield return null;
        double deadline = Time.realtimeSinceStartupAsDouble + 90;
        while ((car = FindFirstObjectByType<PrototypeCarController>()) == null ||
               (pause = FindFirstObjectByType<NeonPauseMenu>()) == null || NeonWorldLoading.IsLoading)
        { Require(Time.realtimeSinceStartupAsDouble < deadline, "World initialization timeout"); yield return null; }
        body = car.GetComponent<Rigidbody>(); Require(body != null, "Car Rigidbody missing");
        throttle = typeof(PrototypeCarController).GetField("throttle", Flags);
        Require(throttle != null, "Controller throttle field missing");
        if (!pause.MainMenuOpen) pause.ShowMainMenu(null);
        Require(pause.MainMenuOpen, "Main menu unavailable");
        Invoke(pause, "ActivateGarageItem", 1);
        Require((bool)Field(pause, "raceWizardOpen") && (int)Field(pause, "raceStep") == 0, "Race track selection missing");
        Invoke(pause, "RaceWizardChoose", trackIndex);
        Require((int)Field(pause, "raceStep") == 1, "Vehicle selection missing");
        var vehicles = (List<string>)Field(pause, "raceVehicles");
        Require(vehicles.Count > 0, "No available player vehicle");
        var selection = car.GetComponent<VillaVehicleSelection>();
        Require(selection != null, "Player vehicle selection missing");
        int vehicleIndex = vehicles.IndexOf(selection.ActiveVehicleId);
        if (vehicleIndex < 0) vehicleIndex = 0;
        item.vehicle = vehicles[vehicleIndex];
        Invoke(pause, "RaceWizardChoose", vehicleIndex);
        Require((int)Field(pause, "raceStep") == 2, "Mode selection missing");
        Invoke(pause, "RaceWizardChoose", item.mode == "timed" ? 0 : 1);
        Require((int)Field(pause, "raceStep") == 3, "Explicit start confirmation missing");
        item.wizardScreenshot = "NeonRace-" + item.track + (allModes ? "-" + item.mode : "") + "-wizard.png";
        yield return Capture(item.wizardScreenshot, (verified, issue) => { item.wizardScreenshotVerified = verified; item.wizardScreenshotIssue = issue; });
        Invoke(pause, "RaceWizardChoose", 0);
        Require(!NeonPauseMenu.IsPaused, "Direct race rejected: " + Field(pause, "notice"));
        if (item.track == "ridge") session = car.GetComponent<NeonRidgeSession>();
        else if (item.track == "ring") session = car.GetComponent<NeonRingSession>();
        else session = FindFirstObjectByType<NeonSuzukaLapTimer>();
        Require(session != null, "Race session missing");
        deadline = Time.realtimeSinceStartupAsDouble + 150;
        while (MenuOpen(item.track) || NeonWorldLoading.IsLoading ||
               (item.track == "suzuka" && (bool)Field(session, "directLoading")))
        { Require(Time.realtimeSinceStartupAsDouble < deadline, "Direct race loading timeout"); yield return null; }
        item.started = true;
        item.correctVehicle = selection.ActiveVehicleId == item.vehicle;
        Require(item.correctVehicle, "Selected vehicle differs from prepared car");
        bool timed = item.mode == "timed";
        if (item.track == "ridge")
        {
            var timing = Field(session, "timing") as NeonRidgeTiming;
            var circuit = FindFirstObjectByType<NeonRidgeCircuit>();
            item.correctMode = timing != null && timing.Mode == (timed ? NeonRidgeTiming.RaceMode.TimeAttack : NeonRidgeTiming.RaceMode.Free);
            item.atGrid = circuit != null && Vector3.Distance(body.position, NeonRidgeSession.GridPosition(circuit)) < 8f;
        }
        else if (item.track == "ring")
        {
            var ring = (NeonRingSession)session;
            item.correctMode = ring.SessionActive && ring.IsTimed == timed;
            item.atGrid = Vector3.Distance(body.position, NeonRingSession.StartPosition) < 8f;
        }
        else
        {
            item.correctMode = (bool)Field(session, "timedSelected") == timed;
            item.atGrid = Vector3.Distance(body.position, NeonSuzukaCircuit.StartGridPosition) < 8f;
        }
        Require(item.correctMode && item.atGrid, "Race mode or start position incorrect");
        item.minimapVisible=NeonWorldMap.MinimapVisibleFor(car);
        Require(item.minimapVisible,"Circuit minimap unavailable");
        var start = (NeonRaceStart)Field(session, "raceStart");
        if (timed) yield return CheckSignal(item, start, true);
        else Require(!start.Holding, "Free driving was held by the starting signal");
        // Diagnostic reposition only, outside the separate physical-lap suite.
        // Exercise the ordinary HUD reset after leaving the grid, not a custom
        // reset implementation or a pose correction inside a measured lap.
        body.position+=car.transform.forward*20f;
        car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
        Invoke(session,item.track=="suzuka"?"RestartAttempt":"ResetToTrack");
        deadline=Time.realtimeSinceStartupAsDouble+150;
        while(MenuOpen(item.track)||NeonWorldLoading.IsLoading)
        {Require(Time.realtimeSinceStartupAsDouble<deadline,"Circuit reset preparation timeout");yield return null;}
        Vector3 grid=item.track=="ridge"?NeonRidgeSession.GridPosition(FindFirstObjectByType<NeonRidgeCircuit>()):
            item.track=="ring"?NeonRingSession.StartPosition:NeonSuzukaCircuit.StartGridPosition;
        item.resetAtGrid=Vector3.Distance(body.position,grid)<2f;
        var resetRidge=item.track=="ridge"?Field(session,"timing") as NeonRidgeTiming:null;
        var resetRing=item.track=="ring"?((NeonRingSession)session).Timing:item.track=="suzuka"?Field(session,"timing") as NeonRingTiming:null;
        item.clockReset=resetRidge!=null?!resetRidge.Started&&resetRidge.LapsCompleted==0:
            resetRing!=null?!resetRing.Started&&resetRing.LapsCompleted==0:!timed;
        Require(item.resetAtGrid&&item.clockReset,"Reset did not restore a fresh attempt behind the start line");
        if (timed) yield return CheckSignal(item, start, false);
        Invoke(session, item.track == "ridge" ? "OpenRaceMenu" : item.track == "ring" ? "OpenMenu" : "OpenRaceMenu");
        item.entryMenu = MenuOpen(item.track);
        Require(item.entryMenu, "Shared circuit menu did not open");
        item.entryScreenshot = "NeonRace-" + item.track + (allModes ? "-" + item.mode : "") + "-entry.png";
        yield return Capture(item.entryScreenshot, (verified, issue) => { item.entryScreenshotVerified = verified; item.entryScreenshotIssue = issue; });
        Invoke(session, item.track == "ridge" ? "ContinueDriving" : item.track == "ring" ? "CloseMenu" : "CloseRaceMenu");
        item.returnedToDrive = !MenuOpen(item.track);
        Require(item.returnedToDrive, "Continue did not restore the driving view");
        // Explicitly release the production session before a scene change;
        // do not rely on scene teardown to restore a borrowed race vehicle.
        item.sessionEnded = (bool)Invoke(session, item.track == "suzuka" ? "EndDirectSession" : "Leave");
        Require(item.sessionEnded, "Race session did not release its vehicle and state");
        Debug.Log("NEON RACE WINDOWS PASS track=" + item.track + " mode=" + item.mode + " vehicle=" + item.vehicle);
    }
    private IEnumerator CheckSignal(CaseResult item, NeonRaceStart start, bool drive)
    {
        var ridge = item.track == "ridge" ? FindFirstObjectByType<NeonRidgeCircuit>() : null;
        Vector3 line = ridge != null ? ridge.Point(0) : item.track == "ring" ? NeonRingCircuit.Point(0f) : NeonSuzukaCircuit.Point(0f);
        Vector3 heading = ridge != null ? ridge.Forward(0) : item.track == "ring" ? NeonRingCircuit.Forward(0f) : NeonSuzukaCircuit.Forward(0f);
        heading = Vector3.ProjectOnPlane(heading, Vector3.up).normalized;
        Vector3 grid = body.position;
        item.gridDistance = Vector3.Dot(line - grid, heading);
        Require(item.gridDistance > 4f && item.gridDistance < 7f, "Car center is not directly behind the line");
        var ridgeTimer = ridge != null ? (NeonRidgeTiming)Field(session, "timing") : null;
        var ringTimer = session is NeonRingSession ring ? ring.Timing : ridge == null ? (NeonRingTiming)Field(session, "timing") : null;
        bool Started() => ridgeTimer != null ? ridgeTimer.Started : ringTimer != null && ringTimer.Started;
        bool Awaiting() => ridgeTimer != null ? ridgeTimer.AwaitingStartLine : ringTimer != null && ringTimer.AwaitingStartLine;
        double Elapsed(double now) => ridgeTimer != null ? ridgeTimer.CurrentLap(now) : ringTimer.CurrentLap(now);
        var signal = (NeonRaceSignal)Field(start, "signal");
        Require(signal != null && signal.GetComponentsInChildren<MeshRenderer>().Length == 5 &&
            signal.GetComponentInChildren<Collider>() == null, "Start gantry lenses missing or obstructing the road");
        Require(start.Holding && body.constraints == RigidbodyConstraints.FreezeAll &&
            signal.Displayed.r > signal.Displayed.g && !Started(), "Red did not hold a fresh timer and car");
        if (drive)
        {
            // Request throttle through the controller, while the real grid hold prevents motion.
            testGas = 1f;
            for (int step = 0; step < 16; step++)
            {
                yield return new WaitForFixedUpdate();
                Require(start.Holding && !Started() && Vector3.Distance(grid, body.position) < .04f,
                    "Car moved or clock started under red");
            }
            testGas = 0f;
            car.ClearDriverInput();
            bool redCaptured = false;
            yield return Capture("NeonRace-" + item.track + "-red.png", (ok, issue) => redCaptured = ok);
            Require(redCaptured && start.Holding, "No native red signal frame");
        }
        item.redHeld = true;
        double deadline = Time.realtimeSinceStartupAsDouble + 20d;
        while (start.Holding)
        {
            Require(!Started() && Time.realtimeSinceStartupAsDouble < deadline, "Clock ran under red or signal failed to release");
            yield return new WaitForFixedUpdate();
        }
        Require(Started() && Awaiting() && signal.Displayed.g > signal.Displayed.r &&
            body.constraints != RigidbodyConstraints.FreezeAll && Vector3.Distance(grid, body.position) < .5f,
            "Green, timer and release did not start together with the car still behind the line");
        item.greenStarted = true;
        if (!drive) yield break;
        bool greenCaptured = false;
        yield return Capture("NeonRace-" + item.track + "-green.png", (ok, issue) => greenCaptured = ok);
        Require(greenCaptured, "No native green signal frame");
        double elapsed = Elapsed(NeonRaceClock.Now);
        Require(elapsed > 0d, "Clock did not run before the line crossing");
        testGas = .7f;
        deadline = Time.realtimeSinceStartupAsDouble + 20d;
        while (Awaiting())
        {
            Require(Time.realtimeSinceStartupAsDouble < deadline, "Car could not drive across the line after green");
            yield return new WaitForFixedUpdate();
        }
        testGas = 0f;
        car.ClearDriverInput();
        item.launchCrossing = (ridgeTimer != null ? ridgeTimer.LapsCompleted == 0 && ridgeTimer.LapValid : ringTimer.LapsCompleted == 0 && ringTimer.LapValid) &&
            Elapsed(NeonRaceClock.Now) >= elapsed;
        Require(item.launchCrossing, "First line crossing reset the timer, invalidated the lap or counted a finish");
    }

    // Capture only after a real gameplay camera render and an IMGUI repaint.
    // The attempt is a separate coroutine so even a hidden window that never
    // receives WaitForEndOfFrame cannot trap the functional test indefinitely.
    private IEnumerator CaptureAtEndOfFrame(Action<Texture2D, string> completed)
    {
        yield return new WaitForEndOfFrame();
        Texture2D image = null; string error = null;
        try { image = ScreenCapture.CaptureScreenshotAsTexture(); }
        catch (Exception e) { error = e.Message; }
        completed(image, error);
    }
    private IEnumerator Capture(string filename, Action<bool, string> completed)
    {
        const double timeoutSeconds = 12d;
        double deadline = Time.realtimeSinceStartupAsDouble + timeoutSeconds;
        int startingFrame = Time.frameCount;
        string lastIssue = "No gameplay camera and UI repaint completed in the capture window";
        while (Time.realtimeSinceStartupAsDouble < deadline)
        {
            if (cameraRenderedFrame < startingFrame || guiRepaintFrame < startingFrame)
            { yield return null; continue; }
            Texture2D image = null; string captureIssue = null; bool finished = false;
            Coroutine attempt = StartCoroutine(CaptureAtEndOfFrame((texture, issue) =>
                { image = texture; captureIssue = issue; finished = true; }));
            while (!finished && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            if (!finished)
            {
                StopCoroutine(attempt);
                lastIssue = "Player window did not produce an end-of-frame screenshot";
                break;
            }
            bool valid = false;
            try
            {
                if (image == null || image.width <= 100 || image.height <= 100)
                    lastIssue = captureIssue ?? "Screenshot returned no usable image";
                else
                {
                    var pixels = image.GetPixels32(); int dark = 0, light = 0;
                    for (int i = 0; i < pixels.Length; i += Math.Max(1, pixels.Length / 4000))
                    {
                        int luma = pixels[i].r + pixels[i].g + pixels[i].b;
                        if (luma < 60) dark++; if (luma > 140) light++;
                    }
                    if (dark <= 5 || light <= 5) lastIssue = "Screenshot was blank or had no visible contrast";
                    else { File.WriteAllBytes(Path.Combine(output, filename), image.EncodeToPNG()); valid = true; }
                }
            }
            catch (Exception e) { lastIssue = "Screenshot read/write failed: " + e.Message; }
            finally { if (image != null) Destroy(image); }
            if (valid) { completed(true, null); yield break; }
            yield return null;
        }
        string issueText = filename + ": " + lastIssue;
        Debug.LogWarning("NEON RACE WINDOWS SCREENSHOT UNVERIFIED " + issueText);
        completed(false, issueText);
    }
    private void FixedUpdate()
    {
        if (testGas > 0f && car != null) throttle.SetValue(car, testGas);
    }
    private void Update()
    {
        if (!done && Time.realtimeSinceStartupAsDouble - started > 720) Finish(false, "Race Windows QA timed out");
    }
    private void Finish(bool pass, string reason)
    {
        if (done) return; done = true; result.functionalPassed = pass;
        result.screenshotVerified = result.cases.Count == (allModes ? 6 : 3);
        foreach (var item in result.cases) result.screenshotVerified &= item.wizardScreenshotVerified && item.entryScreenshotVerified;
        result.visualReviewRequired = result.screenshotVerified;
        result.visualStatus = result.screenshotVerified ? (result.cases.Count * 2) + " nonblank menu screenshots captured; visual content requires review" :
            "One or more screenshots unavailable or blank; visual result unverified";
        result.passed = pass && result.screenshotVerified;
        result.reason = !pass ? reason : result.screenshotVerified ? null : "Functional scenarios passed, but screenshot verification failed";
        result.seconds = (float)(Time.realtimeSinceStartupAsDouble - started);
        if (car != null) car.ClearDriverInput();
        if (!string.IsNullOrEmpty(output) && Path.IsPathRooted(output))
        {
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "NeonRace-Windows-QA.json"), JsonUtility.ToJson(result, true));
        }
        Debug.Log("NEON RACE WINDOWS FUNCTION " + (pass ? "PASS" : "FAIL") + "; VISUAL " +
            (result.screenshotVerified ? "CAPTURED - REVIEW REQUIRED" : "UNVERIFIED") + " " + result.reason);
        Application.Quit(result.passed ? 0 : 1);
    }
}
