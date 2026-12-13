#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Manages the isolated track session without moving the streamed world.</summary>
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody))]
public sealed class NeonRidgeSession : MonoBehaviour
{
    private static readonly Vector3 Entrance = NeonRidgeEntrance.Center;
    public const string RecordPrefix = "NeonDistrict.NeonRidge.v1.";
    private PrototypeCarController car;
    private Rigidbody body;
    private VillaVehicleSelection selection;
    private GarageVehicleCollection collection;
    private GarageFirstPerson walker;
    private VillaGarageTransition villa;
    private NeonWorldStreamer streamer;
    private Transform oldTarget;
    private GameObject streamAnchor, trackRoot;
    private Scene trackScene;
    private NeonRidgeCircuit circuit;
    private NeonInstancedGrass meadow;
    private bool loadingTrack, entryLatched;
    private NeonRidgeEntrance entranceGate;
    private NeonRidgeTiming timing;
    private NeonRidgeTiming.RaceMode mode = NeonRidgeTiming.RaceMode.Free;
    private int laps = 3, lastCompleted;
    private bool menu, inSession, waitingForStart, results;
    private double previousTime;
    private readonly NeonRaceStart raceStart = new NeonRaceStart();
    private Vector3 previousPosition, returnPosition, returnVelocity, returnAngular;
    private Quaternion returnRotation;
    private RigidbodyConstraints returnConstraints;
    private PrototypeCarController.DrivetrainState returnDrivetrain;
    private PrototypeCarController.HandlingMode returnHandling;
    private VehicleNitro nitro;
    private VehicleNitro.NitroState returnNitro;
    private NeonVehicleLightingSystem lights;
    private NeonVehicleLightingSystem.LightingState returnLighting;
    private PrototypeFollowCamera follow;
    private bool followWasEnabled;
    private PrototypeTimeTrial worldTrial;
    private bool worldTrialWasEnabled;
    private bool pointerCaptured, previousCursorVisible;
    private CursorLockMode previousCursorLock;
    internal event Action<string, double> CompletedStoryLap;
    public bool SessionActive => inSession;
    public bool MenuOpen => inSession && (menu || results || loadingTrack);
    private string selectedId, notice, raceClass, timedRaceResult;
    private NeonLapRules rules;
    [SerializeField] private NeonLapRules.Settings penaltySettings = new NeonLapRules.Settings();
    private float noticeUntil;
    private NeonRidgeVehiclePreview preview;
    private bool previewAvailable;
    private Vector2 menuScroll;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void SubscribeSceneLoads()
    {
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
    }
    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (var car in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (car.gameObject.scene == scene && car.GetComponent<NeonRidgeSession>() == null)
                car.gameObject.AddComponent<NeonRidgeSession>();
    }
    private void Awake()
    {
        car = GetComponent<PrototypeCarController>(); body = GetComponent<Rigidbody>();
        walker = GetComponent<GarageFirstPerson>(); villa = GetComponent<VillaGarageTransition>();
        selection = GetComponent<VillaVehicleSelection>();
    }
    private void Start()
    {
        collection = FindFirstObjectByType<GarageVehicleCollection>(); streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (walker == null) walker = GetComponent<GarageFirstPerson>();
        if (villa == null) villa = GetComponent<VillaGarageTransition>();
        entranceGate = FindFirstObjectByType<NeonRidgeEntrance>();
        if (entranceGate == null)
        {
            entranceGate = new GameObject("Neon Ridge entrance").AddComponent<NeonRidgeEntrance>();
            entranceGate.Build(streamer != null ? streamer.roadMaterial : null);
        }
    }
    private bool Eligible()
    {
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (walker == null) walker = GetComponent<GarageFirstPerson>();
        if (villa == null) villa = GetComponent<VillaGarageTransition>();
        if (collection == null) collection = FindFirstObjectByType<GarageVehicleCollection>();
        if (streamer == null) streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (car == null || body == null || selection == null || selection.CustomerLoanActive || collection == null || walker == null || walker.IsOnFoot || walker.VehicleMenuOpen ||
            (villa != null && villa.InVilla) || NeonPauseMenu.IsPaused || Time.timeScale <= 0f) return false;
        var tuning = GetComponent<VehicleTuning>();
        return tuning == null || !tuning.ShopOpen;
    }
    private bool AtEntrance()
    {
        if (body == null) return false;
        Vector3 delta = body.position - Entrance;
        return delta.x * delta.x + delta.z * delta.z < 18f * 18f && Mathf.Abs(delta.y) < 3f;
    }
    private void Update()
    {
        if(loadingTrack){car.ClearDriverInput();return;}
        if (!inSession)
        {
            bool atEntrance = AtEntrance();
            if (!atEntrance) entryLatched = false;
            if (atEntrance && !entryLatched && Eligible())
            {
                // Both meetings use the existing apron. Honour its on-screen race
                // interaction while a story checkpoint can bring a driver here.
                if (NeonNightRun.MeetingAtRaceGate || NeonSceneAwakens.JourneyAtRaceGate || NeonSceneAwakens.RidgePassageRequested)
                {
                    if (NeonInputBindings.GetDown(NeonInputBindings.Action.Interact)) OpenEntranceCore(false);
                    return;
                }
                Vector3 movement = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
                Vector3 towards = Vector3.ProjectOnPlane(Entrance - body.position, Vector3.up);
                if (movement.sqrMagnitude < .25f || Vector3.Dot(movement, towards) > 0f) OpenEntranceCore(false);
            }
            return;
        }
        if (menu || results)
        {
            car.ClearDriverInput();
            if (Input.GetKeyDown(KeyCode.Escape)) ContinueDriving();
            return;
        }
        if (raceStart.Holding) return;
        if (!NeonPauseMenu.IsPaused && NeonInputBindings.GetDown(NeonInputBindings.Action.Interact)) OpenRaceMenu();
    }
    private void FixedUpdate()
    {
        if (!inSession || menu || results || loadingTrack || circuit == null || timing == null || timing.Finished || NeonPauseMenu.IsPaused) return;
        double now = NeonRaceClock.Now;
        Vector3 p = body.position;
        if (raceStart.Holding)
        {
            if (raceStart.Tick(now))
            {
                timing.BeginFromGrid(now);
                previousPosition = p;
                previousTime = now;
                ObserveTiming(p);
            }
            return;
        }
        if (mode == NeonRidgeTiming.RaceMode.Free) { previousPosition = p; previousTime = now; return; }
        ObserveTiming(p);
        if (waitingForStart)
        {
            Vector3 point = circuit.Point(0), forward = Vector3.ProjectOnPlane(circuit.Forward(0), Vector3.up).normalized;
            float a = Vector3.Dot(previousPosition - point, forward), b = Vector3.Dot(p - point, forward);
            if (a < 0 && b >= 0 && b > a)
            {
                float t = a / (a - b); Vector3 crossing = Vector3.Lerp(previousPosition, p, t);
                Vector3 side = new Vector3(-forward.z, 0, forward.x);
                if (Mathf.Abs(Vector3.Dot(crossing - point, side)) < 7f && Mathf.Abs(crossing.y - point.y) < 5f)
                { timing.Begin(previousTime + (now - previousTime) * t); waitingForStart = false; }
            }
        }
        else
        {
            Nearest(p,out float station,out _);
            timing.AddPenalty(rules.Sample(p,station,circuit.Length,NeonLapRules.OutsideWheels(car,Allowed),now,Mathf.Approximately(Time.timeScale,1f)));
            if(rules.Invalid || raceClass!=NeonRaceLeaderboard.CurrentClass(car))timing.Invalidate();
            int attemptVersion=timing.AttemptVersion;
            timing.Advance(previousPosition, p, previousTime, now);
            if(timing.AttemptVersion!=attemptVersion)rules.Reset();
            if (timing.LapsCompleted != lastCompleted)
            {
                lastCompleted = timing.LapsCompleted;
                if (mode == NeonRidgeTiming.RaceMode.TimeAttack || mode == NeonRidgeTiming.RaceMode.TimedRace)
                    CompletedStoryLap?.Invoke(selectedId, timing.LastLap);
                if (mode == NeonRidgeTiming.RaceMode.TimeAttack && !double.IsInfinity(timing.BestLap)) Record("lap", timing.LastRawLap, timing.LastPenalty);
                rules.Reset();
            }
            if (timing.Finished)
            {
                FinishTimedRace();
                results = true; Freeze(); ShowPointer(); ShowPreview();
            }
        }
        previousPosition = p; previousTime = now;
    }
    private void ObserveTiming(Vector3 position)
    {
        if (mode == NeonRidgeTiming.RaceMode.Training) return;
        string course = mode == NeonRidgeTiming.RaceMode.TimedRace ? "ridge.race." + laps : "ridge.lap";
        NeonRankedClient.Observe(course, selectedId, car, position, timing.Started, timing.AwaitingStartLine);
    }
    public static Vector3 GridPosition(NeonRidgeCircuit track)
    {
        Vector3 before = track.Point(-1);
        Vector3 line = track.Point(0);
        return Vector3.MoveTowards(line, before, NeonRaceStart.GridDistance) + Vector3.up * .9f;
    }
    private void MoveToGrid()
    {
        Vector3 heading = circuit.Point(0) - circuit.Point(-1);
        Move(GridPosition(circuit), Quaternion.LookRotation(Vector3.ProjectOnPlane(heading, Vector3.up), Vector3.up));
    }
    public bool OpenEntrance() => OpenEntranceCore(true);
    public bool OpenFastTravelEntrance() => OpenEntranceCore(false);
    private bool OpenEntranceCore(bool requireEntrance)
    {
        if (inSession || (requireEntrance && !AtEntrance()) || !Eligible() || !selection.BeginRaceSelection()) return false;
        entryLatched = true;
        inSession = menu = true; selectedId = selection.ActiveVehicleId;
        returnPosition = body.position; returnRotation = body.rotation; returnVelocity = body.linearVelocity; returnAngular = body.angularVelocity;
        returnConstraints = body.constraints; returnDrivetrain = car.CaptureDrivetrainState(); returnHandling = car.SelectedHandlingMode;
        nitro = GetComponent<VehicleNitro>(); if (nitro != null) returnNitro = nitro.CaptureState();
        lights = GetComponent<NeonVehicleLightingSystem>(); if (lights != null) returnLighting = lights.CaptureState();
        worldTrial = GetComponent<PrototypeTimeTrial>(); worldTrialWasEnabled = worldTrial != null && worldTrial.enabled;
        if (worldTrialWasEnabled) worldTrial.enabled = false;
        if (entranceGate != null) entranceGate.SetSessionOpen(true);
        Freeze(); ShowPointer(); ShowPreview(); return true;
    }
    // Direct menu confirmation owns the race-car selection and loading path.
    public bool StartDirect(string vehicleId, bool timed)
    {
        if (!OpenEntranceCore(false)) return false;
        if (!selection.TrySelectRaceVehicle(vehicleId, collection)) { Leave(); return false; }
        selectedId = vehicleId;
        mode = timed ? NeonRidgeTiming.RaceMode.TimeAttack : NeonRidgeTiming.RaceMode.Free;
        if (StartRace()) return true;
        Leave(); return false;
    }
    internal bool StartLateShift(string vehicleId, int lapCount, bool inRaceMenu)
    {
        if (inRaceMenu) return MenuOpen && StartTimedRace(lapCount);
        if (!OpenEntranceCore(false)) return false;
        selectedId = vehicleId;
        if (StartTimedRace(lapCount)) return true;
        Leave();
        return false;
    }
    private void ContinueDriving()
    {
        if (circuit == null) { Leave(); return; }
        menu = results = false;
        HidePreview(); RestorePointer(); body.constraints = returnConstraints; body.WakeUp();
        previousPosition = body.position; previousTime = NeonRaceClock.Now;
    }
    private void ShowPreview()
    {
        if (preview == null) preview = new NeonRidgeVehiclePreview();
        previewAvailable = preview.SetVehicle(selectedId);
    }
    private void HidePreview()
    {
        if (preview != null) preview.Dispose();
        preview = null; previewAvailable = false;
    }
    private void SelectMenuVehicle(string id)
    {
        if (id == selectedId) return;
        if (!selection.TrySelectRaceVehicle(id, collection)) { Notice("Fahrzeugmodell nicht verfügbar"); return; }
        selectedId = id;
        ShowPreview();
    }
    private void ShowPointer()
    {
        if (!pointerCaptured)
        {
            if (follow == null) follow = FindFirstObjectByType<PrototypeFollowCamera>();
            followWasEnabled = follow != null && follow.enabled;
            if (followWasEnabled) follow.enabled = false;
            previousCursorLock = Cursor.lockState; previousCursorVisible = Cursor.visible; pointerCaptured = true;
        }
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
    }
    private void RestorePointer()
    {
        if (!pointerCaptured) return;
        Cursor.lockState = previousCursorLock; Cursor.visible = previousCursorVisible; pointerCaptured = false;
        if (follow != null && followWasEnabled) follow.enabled = true;
    }
    private void Freeze()
    {
        car.ClearDriverInput(); body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.constraints = RigidbodyConstraints.FreezeAll;
    }
    private bool EnsureTrack()
    {
        if (circuit != null) return true;
        try
        {
            if (streamer != null)
            {
                oldTarget = streamer.player; streamAnchor = new GameObject("Ridge exterior streaming anchor");
                streamAnchor.transform.position = returnPosition; streamer.player = streamAnchor.transform;
            }
            trackScene = SceneManager.CreateScene("Neon Ridge Raceway runtime");
            trackRoot = new GameObject("Neon Ridge Raceway"); SceneManager.MoveGameObjectToScene(trackRoot, trackScene);
            circuit = trackRoot.AddComponent<NeonRidgeCircuit>(); circuit.Build(streamer != null ? streamer.roadMaterial : null, new Vector3(0, 2500, 0));
            trackRoot.AddComponent<NeonRidgeEnvironment>().Build(circuit, streamer != null ? streamer.groundMaterial : null,
                streamer != null ? streamer.treeBarkMaterial : null, streamer != null ? streamer.treeFoliageMaterial : null,
                streamer != null ? streamer.cityConcreteMaterial : null);
            meadow=NeonInstancedGrass.InstallLocalSurface(trackRoot.transform,transform);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("Ridge track creation failed: " + e);
            if (streamer != null && oldTarget != null) streamer.player = oldTarget;
            if (streamAnchor != null) Destroy(streamAnchor); streamAnchor = null;
            if (trackRoot != null) Destroy(trackRoot); trackRoot = null; circuit = null;
            if (trackScene.IsValid() && trackScene.isLoaded) SceneManager.UnloadSceneAsync(trackScene);
            Notice("Rennstrecke konnte nicht geladen werden"); return false;
        }
    }
    public bool StartRace()
    {
        if (!inSession || loadingTrack) return false;
        if (!selection.TrySelectRaceVehicle(selectedId, collection)) { Notice("Fahrzeugmodell nicht verfügbar"); return false; }
        if (!EnsureTrack()) return false;
        NeonRankedClient.CancelAttempt();
        var gates = new NeonRidgeTiming.Gate[120];
        for (int i = 0; i < gates.Length; i++) { int n = i * NeonRidgeCircuit.Samples / gates.Length; gates[i] = new NeonRidgeTiming.Gate(circuit.Point(n), circuit.Forward(n)); }
        timing = new NeonRidgeTiming(mode, laps, gates); rules = new NeonLapRules(penaltySettings); raceClass = NeonRaceLeaderboard.CurrentClass(car); lastCompleted = 0; results = false; menu = false; HidePreview(); RestorePointer();
        MoveToGrid();
        car.EngineRunning = true; Freeze();
        loadingTrack=true;StartCoroutine(PrepareTrackView(true));
        return true;
    }

    internal bool StartTimedRace(int lapCount)
    {
        if (!NeonRidgeTiming.SupportsTimedRace(lapCount)) return false;
        var previousMode = mode;
        int previousLaps = laps;
        mode = NeonRidgeTiming.RaceMode.TimedRace;
        laps = lapCount;
        if (StartRace()) return true;
        mode = previousMode;
        laps = previousLaps;
        return false;
    }
    IEnumerator PrepareTrackView(bool newRace)
    {
        try
        {
            yield return NeonWorldLoading.PrepareLocal(meadow,body.position);
            if(!inSession||circuit==null)yield break;
            if(!NeonWorldLoading.Succeeded)
            {
                NeonLateShift.Finish("ridge", 0, false);
                menu=true;Freeze();ShowPointer();ShowPreview();Notice("Rennstrecken-Vegetation konnte nicht vollständig geladen werden");yield break;
            }
            body.constraints = returnConstraints;
            body.WakeUp();
            if (newRace) waitingForStart = mode == NeonRidgeTiming.RaceMode.Training;
            previousPosition = body.position;
            previousTime = NeonRaceClock.Now;
            if (newRace && (mode == NeonRidgeTiming.RaceMode.TimeAttack || mode == NeonRidgeTiming.RaceMode.TimedRace))
                raceStart.Arm(body, car, circuit, circuit.Point(0), circuit.Forward(0), 4.52f, .76f, .28f);
        }
        finally {loadingTrack=false;}
    }
    private void OpenRaceMenu() { if (!inSession || raceStart.Holding) return; menu = true; results = false; Freeze(); ShowPointer(); ShowPreview(); }
    public bool ReturnToPaddock()
    {
        if (!inSession || loadingTrack || circuit == null || mode != NeonRidgeTiming.RaceMode.Training) return false;
        if (timing != null && timing.Started) timing.Invalidate();
        Move(circuit.PitSpawn, circuit.PitRotation); menu = results = false;
        HidePreview(); RestorePointer(); Freeze();loadingTrack=true;StartCoroutine(PrepareTrackView(false));
        previousPosition = body.position; previousTime = NeonRaceClock.Now;
        return true;
    }
    // The normal HUD reset must never move the borrowed car into the world
    // while the track session and temporary vehicle are still active.
    public void ResetToTrack()
    {
        if (!inSession || loadingTrack || circuit == null || menu || results) return;
        NeonLateShift.Finish("ridge", 0, false);
        rules?.Reset(); timing = null; waitingForStart = mode != NeonRidgeTiming.RaceMode.Free;
        NeonRankedClient.CancelAttempt();
        var restartGates = new NeonRidgeTiming.Gate[120];
        for(int i=0;i<restartGates.Length;i++){int k=i*NeonRidgeCircuit.Samples/restartGates.Length;restartGates[i]=new NeonRidgeTiming.Gate(circuit.Point(k),circuit.Forward(k));}
        timing=new NeonRidgeTiming(mode,laps,restartGates); lastCompleted=0;
        raceStart.Cancel();
        MoveToGrid();
        Freeze();loadingTrack=true;StartCoroutine(PrepareTrackView(true));
        previousPosition = body.position; previousTime = NeonRaceClock.Now;
        Notice("Neuer Versuch – Zeit und Strafen zurückgesetzt");
    }
    private void Move(Vector3 position, Quaternion rotation)
    {
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = position; body.rotation = rotation; body.transform.SetPositionAndRotation(position, rotation);
        Physics.SyncTransforms(); body.WakeUp(); Input.ResetInputAxes();
    }
    public bool Leave()
    {
        if (!inSession) return true;
        // The opaque loading screen owns the borrowed car until its finally
        // restores controllers; do not destroy that surface during preparation.
        if(loadingTrack)return false;
        if (!selection.EndRaceSelection()) { Notice("Ursprüngliches Fahrzeug konnte nicht wiederhergestellt werden"); return false; }
        NeonLateShift.Finish("ridge", 0, false);
        raceStart.Cancel();
        Move(returnPosition, returnRotation); body.constraints = returnConstraints; body.linearVelocity = returnVelocity; body.angularVelocity = returnAngular;
        if (entranceGate != null) entranceGate.SetSessionOpen(false);
        car.RestoreDrivetrainState(returnDrivetrain); car.SetHandlingMode(returnHandling);
        if (nitro != null) nitro.RestoreState(returnNitro);
        if (lights != null) lights.RestoreState(returnLighting);
        if (worldTrial != null && worldTrialWasEnabled) worldTrial.enabled = true;
        if (streamer != null && oldTarget != null) streamer.player = oldTarget;
        if (streamAnchor != null) Destroy(streamAnchor); streamAnchor = null;
        if (trackRoot != null) Destroy(trackRoot); trackRoot = null; circuit = null;
        if (trackScene.IsValid() && trackScene.isLoaded) SceneManager.UnloadSceneAsync(trackScene);
        inSession = menu = results = waitingForStart = false; timing = null; HidePreview(); RestorePointer();
        NeonSaveSystem.RequestAutosave(); return true;
    }
    private void OnDisable() => raceStart.Cancel();

    private void FinishTimedRace()
    {
        timedRaceResult = "Ergebnis · " + Format(timing.TotalTime);
        if (!timing.RaceValid)
        {
            NeonLateShift.Finish("ridge", 0, false);
            timedRaceResult = "Ungültiges Rennen · keine Credits";
            return;
        }
        var save = NeonSaveSystem.Instance;
        if (NeonSaveSystem.LocalGarage == null)
        {
            if (!NeonSaveSystem.IsDiagnosticRun && NeonVillaPresence.Active == null)
                WriteLegacyTime("race." + laps, timing.TotalTime);
            return;
        }
        if (save == null || !save.AwardRidgeTimedRace(laps, selectedId, timing.RawTotalTime, timing.RacePenalty, raceClass,
            out int credits, out bool best))
        {
            NeonLateShift.Finish("ridge", timing.TotalTime * 1000d, true);
            timedRaceResult = "Ergebnis konnte nicht gespeichert werden";
            return;
        }
        timedRaceResult = $"{(best ? "Bestzeit" : "Ergebnis")} · {Format(timing.TotalTime)} · +{credits:N0} Cr";
        NeonLateShift.Finish("ridge", timing.TotalTime * 1000d, true);
    }

    private void Record(string suffix, double raw, double penalty = 0)
    {
        double seconds=raw+penalty;
        if (NeonSaveSystem.IsDiagnosticRun || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0 || seconds > 86400) return;
        NeonRaceLeaderboard.Record("ridge." + suffix, selectedId, raw, penalty, raceClass);
        if (NeonVillaPresence.Active != null) return;
        WriteLegacyTime(suffix, seconds);
    }

    private void WriteLegacyTime(string suffix, double seconds)
    {
        int milliseconds = (int)Math.Round(seconds * 1000); string key = RecordPrefix + selectedId + "." + suffix;
        int old = PlayerPrefs.GetInt(key, 0);
        if (old == 0 || milliseconds < old) { PlayerPrefs.SetInt(key, milliseconds); PlayerPrefs.Save(); }
    }
    private void Nearest(Vector3 p,out float station,out float lateral)
    {
        float best=float.PositiveInfinity;station=0;lateral=0;float accumulated=0;
        for(int i=0;i<NeonRidgeCircuit.Samples;i++)
        {
            Vector3 a=circuit.Point(i),d=circuit.Point(i+1)-a;float length=d.magnitude;
            float t=Mathf.Clamp01(Vector3.Dot(p-a,d)/Mathf.Max(.001f,d.sqrMagnitude));Vector3 q=a+d*t;
            float sq=(p-q).sqrMagnitude;
            if(sq<best){best=sq;station=accumulated+t*length; lateral=Vector3.Dot(p-q,new Vector3(-d.z,0,d.x).normalized);}
            accumulated+=length;
        }
    }
    private bool Allowed(Vector3 point){Nearest(point,out _,out float lateral);return Mathf.Abs(lateral)<=6.1f+penaltySettings.edgeTolerance;}
    private string Best(string suffix)
    {
        int ms = PlayerPrefs.GetInt(RecordPrefix + selectedId + "." + suffix, 0);
        return ms > 0 ? Format(ms / 1000d) : "--:--.---";
    }
    private static string Format(double seconds)
    {
        if (double.IsInfinity(seconds) || double.IsNaN(seconds)) return "--:--.---";
        long ms = (long)Math.Round(Math.Max(0, seconds) * 1000d);
        return $"{ms / 60000:00}:{(ms / 1000) % 60:00}.{ms % 1000:000}";
    }
    private static string ModeName(NeonRidgeTiming.RaceMode value)
    {
        switch(value) { case NeonRidgeTiming.RaceMode.Free: return "Freies Fahren"; case NeonRidgeTiming.RaceMode.TimeAttack: return "Zeitfahren";
            case NeonRidgeTiming.RaceMode.TimedRace: return "Zeitrennen"; default: return "Training"; }
    }
    private static string Display(string id)
    {
        switch (id) { case "bmw": return "BMW M3 E92"; case "c63_coupe": return "Mercedes C63"; case "bmw_m4_f82": return "BMW M4 F82"; case "bmw_m4_g82": return "BMW M4 G82"; case "bugatti_chiron": return "Bugatti Chiron"; case "lamborghini_svj": return "Lamborghini Aventador SVJ"; case "porsche_911_turbo_s": return "Porsche 911 Turbo S"; default: return id; }
    }
    private void Notice(string text) { notice = text; noticeUntil = Time.unscaledTime + 5f; }
    private string GameDriveType()
    {
        bool front = false, rear = false;
        if (car.wheels != null) foreach (var wheel in car.wheels)
        {
            if (wheel == null || wheel.collider == null || !wheel.driven) continue;
            if (wheel.steering) front = true; else rear = true;
        }
        return front && rear ? "Allrad" : front ? "Frontantrieb" : rear ? "Heckantrieb" : "nicht verfügbar";
    }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (Time.unscaledTime < noticeUntil) GUI.Box(new Rect((Screen.width - 500) / 2f, 70, 500, 30), notice);
        if (!inSession)
        {
            if (body == null) return;
            if (AtEntrance() && Eligible() && (!NeonSceneAwakens.RidgePassageRequested || car.SpeedKmh<2)) GUI.Box(new Rect((Screen.width - 460) / 2f, 90, 460, 32), "NEON RIDGE RACEWAY – " + NeonInputBindings.Label(NeonInputBindings.Action.Interact) + " zum Betreten (anhalten)");
            return;
        }
        if (menu || results)
        {
            string message = Time.unscaledTime < noticeUntil ? notice : results ? timedRaceResult : null;
            var choice = NeonRaceMenuUI.Draw("ridge", message);
            if (!loadingTrack && NeonRaceMenuUI.DrawClubStarts("ridge", car)) return;
            if (circuit != null && GUI.Button(new Rect(Screen.width - 218f, 18f, 200f, 34f), "Zur Open World")) { Leave(); return; }
            int lapCount = NeonRaceMenuUI.TimedRaceLaps(choice);
            if (choice == NeonRaceMenuUI.Choice.Continue) ContinueDriving();
            else if (lapCount > 0) { NeonLateShift.Finish("ridge", 0, false); StartTimedRace(lapCount); }
            else if (choice == NeonRaceMenuUI.Choice.FreeDrive || choice == NeonRaceMenuUI.Choice.TimeTrial)
            {
                NeonLateShift.Finish("ridge", 0, false);
                mode = choice == NeonRaceMenuUI.Choice.TimeTrial ? NeonRidgeTiming.RaceMode.TimeAttack : NeonRidgeTiming.RaceMode.Free;
                StartRace();
            }
            return;
        }
        if (NeonPauseMenu.IsPaused || loadingTrack) return;
        raceStart.Draw();
        if (waitingForStart) GUI.Box(new Rect((Screen.width - 300)/2f, 90, 300, 30), "Startlinie überfahren");
        if (timing != null && timing.Started && !timing.Finished)
        {
            string lapCount = mode == NeonRidgeTiming.RaceMode.TimedRace ? (timing.LapsCompleted + 1) + "/" + laps : (timing.LapsCompleted + 1).ToString();
            string raceClock = mode == NeonRidgeTiming.RaceMode.TimedRace ? "  ·  Rennen " + Format(timing.RaceElapsed(NeonRaceClock.Now)) : "";
            GUI.Box(new Rect((Screen.width - 380f) * .5f, 80, 380, 130), "Runde " + lapCount + "  " + (timing.LapValid ? "" : "UNGÜLTIG") + "\nZeit " + Format(timing.CurrentLap(NeonRaceClock.Now)) + raceClock + "  +" + timing.Penalty.ToString("F3") + " s\nSession-Bestzeit " + Format(timing.BestLap) + "  ·  PB " + Best("lap") + "\nSektoren " + Format(timing.Sectors[0]) + "  " + Format(timing.Sectors[1]) + "  " + Format(timing.Sectors[2]));
        }
        if(rules!=null && NeonRaceClock.Now<rules.NoticeUntil)GUI.Box(new Rect((Screen.width - 480f) * .5f, 220, 480, 30),rules.Notice);
        // Keep race information clear of the reset, camera and assist controls.
        float hudScale = Mathf.Clamp(Screen.height / 720f, .8f, 1.5f);
        GUI.Box(new Rect((Screen.width - 260f) * .5f, Screen.height - 124f * hudScale, 260, 28), NeonInputBindings.Label(NeonInputBindings.Action.Interact) + ": Rennmenü");
    }
    private void OnDestroy() { if (inSession && selection != null && body != null) Leave(); HidePreview(); }
}
