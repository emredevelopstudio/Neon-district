#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>A drive-in session on the physical open-world circuit. Never swaps the car or physics profile.</summary>
[DefaultExecutionOrder(-8000)]
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody))]
public sealed class NeonRingSession : MonoBehaviour
{
    public const string RecordPrefix = "NeonDistrict.NeonRing.v1.";
    // The grid is before checkpoint zero, so the first forward crossing starts a timed lap.
    public static Vector3 StartPosition => NeonRingCircuit.Surface(-NeonRaceStart.GridDistance, 0f) + Vector3.up * .8f;
    public static Quaternion StartRotation => Quaternion.LookRotation(NeonRingCircuit.Forward(-NeonRaceStart.GridDistance), Vector3.up);
    public bool SessionActive { get; private set; }
    public bool MenuOpen { get; private set; }
    public bool IsTimed { get; private set; }
    public NeonRingTiming Timing { get; private set; }
    public bool BlocksFastTravel => MenuOpen || (SessionActive && IsTimed);
    // A driver can continue from the entry menu without starting a session.
    // Distinguish the elevated circuit from ordinary roads directly beneath it.
    public bool CanResetOnCircuit
    {
        get
        {
            if (body == null || body.isKinematic || MenuOpen) return false;
            if (SessionActive) return true;
            if (!NeonRingSite.Contains(body.position, 15f)) return false;
            NeonRingCircuit.Nearest(body.position, out float station, out float lateral);
            if (Mathf.Abs(lateral) > NeonRingCircuit.OuterWidth(station) + 4f) return false;
            return Mathf.Abs(body.position.y - NeonRingCircuit.Surface(station, lateral).y) <= 3f;
        }
    }
    public int ClosedFrame { get; private set; } = -1;
    private PrototypeCarController car;
    private Rigidbody body;
    private PrototypeTimeTrial worldTrial;
    private bool trialWasEnabled, entryLatched, directLoading, pendingTravelEntrance;
    private readonly NeonRaceStart raceStart = new NeonRaceStart();
    private readonly List<Behaviour> suspended = new List<Behaviour>();
    private RigidbodyConstraints savedConstraints;
    private CursorLockMode savedLock;
    private bool savedCursor;
    private Vector3 previousPosition;
    private double previousTime;
    private string vehicleId, raceClass;
    [SerializeField] private NeonLapRules.Settings penaltySettings = new NeonLapRules.Settings();
    private NeonLapRules rules;
    private int recordedLaps;
    private float nextMenuAllowed;
    private GUIStyle titleStyle, textStyle, headingStyle;
    private Vector2 menuScroll;
    private bool borrowedVehicle;
    private VillaVehicleSelection raceSelection;
    private PrototypeCarController.DrivetrainState savedDrivetrain;
    private PrototypeCarController.HandlingMode savedHandling;
    private VehicleNitro savedNitroComponent;
    private VehicleNitro.NitroState savedNitro;
    private NeonVehicleLightingSystem savedLightsComponent;
    private NeonVehicleLightingSystem.LightingState savedLights;
    private string selectionNotice, entranceNotice, resetNotice;
    private float resetNoticeUntil;

    private void Awake() { car = GetComponent<PrototypeCarController>(); body = GetComponent<Rigidbody>(); }
    private bool Eligible()
    {
        if (NeonCustomerDeliveryController.LoanRunning || car == null || body == null || body.isKinematic || !car.isActiveAndEnabled ||
            Time.timeScale <= 0f || NeonPauseMenu.IsPaused || NeonWorldMap.TransitionActive) return false;
        var ridge = GetComponent<NeonRidgeSession>();
        var walker = GetComponent<GarageFirstPerson>();
        var villa = GetComponent<VillaGarageTransition>();
        var tuning = GetComponent<VehicleTuning>();
        var map = FindFirstObjectByType<NeonWorldMap>();
        return (ridge == null || !ridge.SessionActive) && (walker == null || (!walker.IsOnFoot && !walker.VehicleMenuOpen)) &&
            (villa == null || !villa.InVilla) && (tuning == null || !tuning.ShopOpen) && (map == null || !map.IsOpen);
    }
    private bool NearEntrance(float radius)
    {
        Vector3 d = body.position - NeonRingCircuit.Entrance;
        return d.x * d.x + d.z * d.z < radius * radius && Mathf.Abs(d.y) < 4f;
    }
    private bool HeadingIntoEntrance()
    {
        var access = NeonRingCircuit.AccessLine;
        Vector3 inward = Vector3.ProjectOnPlane(access[1] - access[0], Vector3.up).normalized;
        Vector3 movement = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
        if (movement.sqrMagnitude < .25f) movement = Vector3.ProjectOnPlane(body.transform.forward, Vector3.up);
        return movement.sqrMagnitude > .01f && Vector3.Dot(movement.normalized, inward) > .15f;
    }
    private bool StartGridClear()
    {
        Vector3 start = StartPosition;
        bool roadFound = false;
        foreach (RaycastHit hit in Physics.RaycastAll(start + Vector3.up * 2f, Vector3.down, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (hit.collider != null && hit.collider.GetComponentInParent<NeonRingCircuit>() != null && Mathf.Abs(hit.point.y - (start.y - .8f)) < .08f)
                roadFound = true;
        if (!roadFound) return false;
        foreach (Collider hit in Physics.OverlapBox(start + Vector3.up * .6f, new Vector3(1.35f, .7f, 3f), StartRotation, ~0, QueryTriggerInteraction.Ignore))
            if (hit != null && hit.attachedRigidbody != body && !hit.transform.IsChildOf(body.transform) &&
                !Physics.GetIgnoreLayerCollision(body.gameObject.layer, hit.gameObject.layer)) return false;
        return true;
    }
    private void Update()
    {
        if (MenuOpen)
        {
            car.ClearDriverInput();
            if (!directLoading && Input.GetKeyDown(KeyCode.Escape)) CloseMenu();
            return;
        }
        if (body == null || raceStart.Holding) return;
        if (pendingTravelEntrance)
        {
            Vector3 fromArrival = body.position - NeonRingSite.FastTravelPosition;
            if (fromArrival.x * fromArrival.x + fromArrival.z * fromArrival.z > 45f * 45f)
            { pendingTravelEntrance = false; entranceNotice = null; }
            else if (!SessionActive && Eligible() && Time.unscaledTime >= nextMenuAllowed)
            {
                if (OpenEntranceCore(false)) pendingTravelEntrance = false;
                else nextMenuAllowed = Time.unscaledTime + .75f;
                return;
            }
        }
        if (!NearEntrance(45f) && !pendingTravelEntrance) { entryLatched = false; entranceNotice = null; }
        if (SessionActive && !NeonRingSite.Contains(body.position, 110f)) Leave();
        if (!Eligible() || Time.unscaledTime < nextMenuAllowed) return;
        bool atEntrance = NearEntrance(18f);
        if (atEntrance && !entryLatched && !SessionActive && HeadingIntoEntrance())
        {
            if (!OpenEntrance()) nextMenuAllowed = Time.unscaledTime + .5f;
            return;
        }
        if (car.SpeedKmh < 10f && NeonInputBindings.GetDown(NeonInputBindings.Action.Interact) &&
            (atEntrance || (SessionActive && NeonRingCircuit.NearestDistance(body.position) < 30f)))
        {
            if (atEntrance && !SessionActive) OpenEntrance(); else OpenMenu();
        }
    }
    public bool OpenEntrance() => OpenEntranceCore(true);
    public bool OpenFastTravelEntrance()
    {
        if (OpenEntranceCore(false)) { pendingTravelEntrance = false; return true; }
        pendingTravelEntrance = true;
        nextMenuAllowed = Time.unscaledTime + .75f;
        if (string.IsNullOrEmpty(entranceNotice)) entranceNotice = "Streckeneingang wird vorbereitet – bitte kurz warten";
        return false;
    }
    private bool OpenEntranceCore(bool requireEntrance)
    {
        if (SessionActive || (requireEntrance && !NearEntrance(24f)) || !Eligible()) return false;
        if (!NeonRingRuntime.EnsureAvailable()) { entranceNotice = "Startplatz wird geladen – bitte kurz warten"; return false; }
        Physics.SyncTransforms();
        if (!StartGridClear()) { entranceNotice = "Startplatz belegt – bitte kurz warten"; return false; }
        entranceNotice = null;
        PlaceAtStart(false);
        OpenMenu();
        if (MenuOpen)
        {
            entryLatched = true;
            if (!NeonRingRuntime.Instance.EnvironmentReady)
            { directLoading = true; StartCoroutine(PrepareEntrance()); }
        }
        return MenuOpen;
    }
    private IEnumerator WaitForEnvironment()
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 90d;
        while (NeonRingRuntime.Instance != null && !NeonRingRuntime.Instance.EnvironmentReady &&
            NeonRingRuntime.Instance.EnvironmentLoading && Time.realtimeSinceStartupAsDouble < deadline)
            yield return null;
    }
    private IEnumerator PrepareEntrance()
    {
        yield return NeonWorldLoading.Prepare(StartPosition);
        yield return WaitForEnvironment();
        directLoading = false;
        if (!NeonWorldLoading.Succeeded || NeonRingRuntime.Instance == null || !NeonRingRuntime.Instance.EnvironmentReady)
        { CloseMenu(); ShowResetNotice("Streckenumgebung konnte nicht geladen werden"); }
    }
    // Refresh the active follow controller after a reset so its cached previous
    // target position cannot apply the long teleport displacement a second time.
    private void PlaceAtStart(bool liveFollow)
    {
        Vector3 oldPosition = body.position;
        Quaternion turn = StartRotation * Quaternion.Inverse(body.rotation);
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        bool moveCamera = follow != null && !follow.transform.IsChildOf(body.transform);
        Vector3 cameraPosition = moveCamera ? follow.transform.position : Vector3.zero;
        Quaternion cameraRotation = moveCamera ? follow.transform.rotation : Quaternion.identity;
        bool refreshFollow = liveFollow && moveCamera && follow.isActiveAndEnabled && follow.target == body.transform;
        if (refreshFollow) follow.enabled = false;
        car.ClearDriverInput(); body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = StartPosition; body.rotation = StartRotation;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        if (moveCamera) follow.transform.SetPositionAndRotation(body.position + turn * (cameraPosition - oldPosition), turn * cameraRotation);
        Physics.SyncTransforms(); body.WakeUp();
        if (refreshFollow) follow.enabled = true;
        previousPosition = body.position; previousTime = NeonRaceClock.Now;
    }
    public bool StartDirect(string vehicleId, bool timed)
    {
        if (SessionActive && !Leave()) return false;
        if (MenuOpen || !Eligible() || NeonWorldLoading.IsLoading || !NeonRingRuntime.EnsureAvailable()) return false;
        Physics.SyncTransforms();
        if (!StartGridClear()) { ShowResetNotice("Startplatz belegt – bitte kurz warten"); return false; }
        Vector3 originalPosition = body.position; Quaternion originalRotation = body.rotation;
        OpenMenu();
        if (!MenuOpen || !SelectRaceVehicle(vehicleId)) { CloseMenu(); return false; }
        PlaceAtStart(false);
        directLoading = true;
        StartCoroutine(PrepareDirectStart(timed, originalPosition, originalRotation));
        return true;
    }
    internal bool StartLateShift(string vehicleId, bool inRaceMenu) =>
        inRaceMenu || SessionActive ? StartSession(true) : StartDirect(vehicleId, true);
    private IEnumerator PrepareDirectStart(bool timed, Vector3 originalPosition, Quaternion originalRotation)
    {
        yield return NeonWorldLoading.Prepare(StartPosition);
        yield return WaitForEnvironment();
        if (NeonWorldLoading.Succeeded && MenuOpen && NeonRingRuntime.Instance != null && NeonRingRuntime.Instance.EnvironmentReady)
        {
            directLoading = false;
            if (!StartSession(timed)) NeonLateShift.Finish("ring", 0, false);
            yield break;
        }
        body.position = originalPosition; body.rotation = originalRotation;
        body.transform.SetPositionAndRotation(originalPosition, originalRotation); Physics.SyncTransforms();
        // Keep the vehicle frozen until the original world area is ready again.
        do { yield return NeonWorldLoading.Prepare(originalPosition); } while (!NeonWorldLoading.Succeeded);
        directLoading = false; CloseMenu(); ShowResetNotice("Rennstrecke konnte nicht geladen werden");
        NeonLateShift.Finish("ring", 0, false);
    }
    private void OpenMenu()
    {
        if (MenuOpen || raceStart.Holding || !Eligible()) return;
        if (Timing != null) Timing.Invalidate();
        MenuOpen = true; savedConstraints = body.constraints;
        car.ClearDriverInput(); body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.constraints = RigidbodyConstraints.FreezeAll;
        Suspend(car); Suspend(GetComponent<VehicleNitro>()); Suspend(GetComponent<PrototypeDrivingHUD>());
        Suspend(GetComponent<VehicleTuning>()); Suspend(GetComponent<GarageFirstPerson>());
        Suspend(GetComponent<GarageVehicleUI>()); Suspend(GetComponent<VillaVehicleSelection>());
        Suspend(FindFirstObjectByType<PrototypeFollowCamera>());
        savedLock = Cursor.lockState; savedCursor = Cursor.visible;
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
    }
    private void Suspend(Behaviour behaviour)
    {
        if (behaviour == null || !behaviour.enabled) return;
        suspended.Add(behaviour); behaviour.enabled = false;
    }
    private void CloseMenu()
    {
        if (!MenuOpen) return;
        if (!SessionActive && !RestoreBorrowedVehicle()) return;
        MenuOpen = false; ClosedFrame = Time.frameCount;
        if (body != null) { body.constraints = savedConstraints; body.WakeUp(); }
        foreach (Behaviour behaviour in suspended) if (behaviour != null) behaviour.enabled = true;
        suspended.Clear();
        Cursor.lockState = savedLock; Cursor.visible = savedCursor;
        if (car != null) car.ClearDriverInput();
        nextMenuAllowed = Time.unscaledTime + .35f;
        if (body != null) { previousPosition = body.position; previousTime = NeonRaceClock.Now; }
    }
    // A temporary race choice never replaces the persistent road-car choice.
    public bool SelectRaceVehicle(string id)
    {
        if (!MenuOpen) return false;
        var selection = GetComponent<VillaVehicleSelection>();
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        if (selection == null || !selection.CanSelectRaceVehicle(id, collection)) return false;
        if (id == selection.ActiveVehicleId) return true;
        if (!borrowedVehicle)
        {
            if (!selection.BeginRaceSelection()) return false;
            raceSelection = selection;
            savedDrivetrain = car.CaptureDrivetrainState(); savedHandling = car.SelectedHandlingMode;
            savedNitroComponent = GetComponent<VehicleNitro>();
            if (savedNitroComponent != null) savedNitro = savedNitroComponent.CaptureState();
            savedLightsComponent = GetComponent<NeonVehicleLightingSystem>();
            if (savedLightsComponent != null) savedLights = savedLightsComponent.CaptureState();
            borrowedVehicle = true;
        }
        if (!selection.TrySelectRaceVehicle(id, collection)) { selectionNotice = "Fahrzeugmodell nicht verfügbar"; return false; }
        selectionNotice = null;
        return true;
    }
    private bool RestoreBorrowedVehicle()
    {
        if (!borrowedVehicle) return true;
        if (raceSelection == null || !raceSelection.EndRaceSelection())
        { selectionNotice = "Ursprüngliches Fahrzeug konnte nicht wiederhergestellt werden"; return false; }
        car.RestoreDrivetrainState(savedDrivetrain); car.SetHandlingMode(savedHandling);
        if (savedNitroComponent != null) savedNitroComponent.RestoreState(savedNitro);
        if (savedLightsComponent != null) savedLightsComponent.RestoreState(savedLights);
        borrowedVehicle = false; raceSelection = null; selectionNotice = null;
        return true;
    }
    public bool StartSession(bool timed)
    {
        if (directLoading || (!MenuOpen && !Eligible())) return false;
        if (!NeonRingRuntime.EnsureAvailable() || !NeonRingRuntime.Instance.EnvironmentReady) return false;
        if (timed)
        {
            if (!StartGridClear()) { selectionNotice = "Startplatz belegt – bitte kurz warten"; return false; }
            raceStart.Cancel();
            PlaceAtStart(!MenuOpen);
        }
        if (!SessionActive)
        {
            worldTrial = GetComponent<PrototypeTimeTrial>(); trialWasEnabled = worldTrial != null && worldTrial.enabled;
            if (worldTrial != null) worldTrial.enabled = false;
        }
        NeonRankedClient.CancelAttempt();
        SessionActive = true; IsTimed = timed; recordedLaps = 0;
        var selection = GetComponent<VillaVehicleSelection>();
        vehicleId = selection != null ? selection.ActiveVehicleId : "bmw";
        const int count = 168;
        var gates = new NeonRingTiming.Gate[count];
        for (int i = 0; i < count; i++)
        {
            float s = NeonRingCircuit.Length * i / count;
            gates[i] = new NeonRingTiming.Gate(NeonRingCircuit.Point(s), NeonRingCircuit.Forward(s), 8.5f);
        }
        Timing = timed ? new NeonRingTiming(gates) : null;
        rules = new NeonLapRules(penaltySettings); raceClass = NeonRaceLeaderboard.CurrentClass(car);
        CloseMenu();
        if (timed) ArmStart(); else raceStart.Cancel();
        previousPosition = body.position; previousTime = NeonRaceClock.Now;
        return true;
    }
    private void ArmStart()
    {
        raceStart.Arm(body, car, NeonRingRuntime.Instance.Circuit,
            NeonRingCircuit.Point(0f), NeonRingCircuit.Forward(0f), 6.38f, .9f, .102f);
    }
    private void FixedUpdate()
    {
        if (!SessionActive || MenuOpen || !IsTimed || Timing == null || NeonPauseMenu.IsPaused) return;
        var walker = GetComponent<GarageFirstPerson>();
        var selection = GetComponent<VillaVehicleSelection>();
        double now = NeonRaceClock.Now;
        Vector3 position = body.position;
        bool validDriver = (walker == null || !walker.IsOnFoot) && (selection == null || selection.ActiveVehicleId == vehicleId);
        if (!validDriver) Timing.Invalidate();
        if (raceStart.Holding)
        {
            if (raceStart.Tick(now))
            {
                Timing.BeginFromGrid(now);
                if (!validDriver) Timing.Invalidate();
                previousPosition = position;
                previousTime = now;
                NeonRankedClient.Observe("ring.lap", vehicleId, car, position, true, true);
            }
            return;
        }
        if (Timing.Started)
        {
            NeonRingCircuit.Nearest(position, out float station, out _);
            Timing.AddPenalty(rules.Sample(position, station, NeonRingCircuit.Length,
                NeonLapRules.OutsideWheels(car, Allowed), now, Mathf.Approximately(Time.timeScale, 1f)));
            if (rules.Invalid || raceClass != NeonRaceLeaderboard.CurrentClass(car)) Timing.Invalidate();
        }
        NeonRankedClient.Observe("ring.lap", vehicleId, car, position, Timing.Started, Timing.AwaitingStartLine);
        int attemptVersion = Timing.AttemptVersion;
        if (validDriver || Timing.Started) Timing.Advance(previousPosition, position, previousTime, now);
        if (Timing.AttemptVersion != attemptVersion) rules.Reset();
        if (Timing.HadInvalidLap) NeonLateShift.Lap("ring", 0, true);
        if (Timing.LapsCompleted > recordedLaps)
        {
            recordedLaps = Timing.LapsCompleted;
            NeonRaceLeaderboard.Record("ring.lap",vehicleId,Timing.LastRawLap,Timing.LastPenalty,raceClass);
            if (NeonVillaPresence.Active == null) SaveBest(vehicleId, Timing.LastLap, false);
            rules.Reset();
            NeonLateShift.Lap("ring", Timing.LastLap, false);
        }
        previousPosition = position; previousTime = now;
    }
    public static void SaveBest(string id, double seconds, bool record = true)
    {
        if (NeonSaveSystem.IsDiagnosticRun || string.IsNullOrEmpty(id) || double.IsNaN(seconds) || seconds <= 0d || seconds > 86400d) return;
        string key = RecordPrefix + id + ".lap";
        int value = Math.Max(1, (int)Math.Round(seconds * 1000d));
        if (record) NeonRaceLeaderboard.Record("ring.lap", id, seconds);
        int old = PlayerPrefs.GetInt(key, 0);
        if (old != 0 && value >= old) return;
        PlayerPrefs.SetInt(key, value); PlayerPrefs.Save(); NeonSaveSystem.RequestAutosave();
    }
    public bool Leave()
    {
        if (!RestoreBorrowedVehicle()) return false;
        NeonLateShift.Finish("ring", 0, false);
        CloseMenu();
        raceStart.Cancel();
        if (Timing != null) Timing.Invalidate();
        SessionActive = false; IsTimed = false; Timing = null;
        if (worldTrial != null && trialWasEnabled) worldTrial.enabled = true;
        worldTrial = null; trialWasEnabled = false;
        NeonSaveSystem.RequestAutosave(); return true;
    }
    public void ResetToTrack()
    {
        if (!CanResetOnCircuit) return;
        if (!NeonRingRuntime.EnsureAvailable()) { ShowResetNotice("Startplatz wird geladen – bitte kurz warten"); return; }
        Physics.SyncTransforms();
        if (!StartGridClear()) { ShowResetNotice("Startplatz belegt – bitte kurz warten"); return; }
        NeonLateShift.Finish("ring", 0, false);
        PlaceAtStart(true);
        if (Timing != null) Timing.Reset();
        rules?.Reset(); recordedLaps = 0;
        NeonRankedClient.CancelAttempt();
        if (IsTimed && Timing != null) ArmStart();
        resetNotice = null; resetNoticeUntil = 0f;
    }
    private void ShowResetNotice(string text) { resetNotice = text; resetNoticeUntil = Time.unscaledTime + 3f; }
    private bool Allowed(Vector3 point)
    {
        NeonRingCircuit.Nearest(point,out float station,out float lateral);
        return Mathf.Abs(lateral)<=7.3f+penaltySettings.edgeTolerance && Mathf.Abs(point.y-NeonRingCircuit.Surface(station,lateral).y)<3f;
    }
    private void OnDisable() => raceStart.Cancel();
    private void OnDestroy()
    {
        // Scene teardown owns its controllers; never resume destroyed scene state.
        if (MenuOpen) { Cursor.lockState = savedLock; Cursor.visible = savedCursor; }
        suspended.Clear();
    }
    private static string VehicleName(string id)
    {
        switch (id)
        {
            case "bmw": return "BMW M3 E92";
            case "c63_coupe": return "Mercedes C63";
            case "bmw_m4_f82": return "BMW M4 F82";
            case "bmw_m4_g82": return "BMW M4 G82";
            case "lamborghini_svj": return "Lamborghini Aventador SVJ";
            default: return id;
        }
    }
    public static string Format(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return "--:--.---";
        long ms = (long)Math.Round(Math.Max(0d, seconds) * 1000d);
        return $"{ms / 60000:00}:{ms / 1000 % 60:00}.{ms % 1000:000}";
    }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (car == null || body == null || NeonPauseMenu.IsPaused) return;
        if (titleStyle == null)
        {
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 27, fontStyle = FontStyle.Bold };
            headingStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
            textStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
        }
        if (MenuOpen)
        {
            var choice = NeonRaceMenuUI.Draw("ring", selectionNotice);
            if (directLoading) return;
            if (NeonRaceMenuUI.DrawClubStarts("ring", car)) return;
            if (SessionActive && GUI.Button(new Rect(Screen.width - 218f, 18f, 200f, 34f), "Session beenden")) { Leave(); return; }
            if (choice == NeonRaceMenuUI.Choice.Continue) CloseMenu();
            else if (choice == NeonRaceMenuUI.Choice.TimeTrial || choice == NeonRaceMenuUI.Choice.FreeDrive)
            { NeonLateShift.Finish("ring", 0, false); StartSession(choice == NeonRaceMenuUI.Choice.TimeTrial); }
            return;
        }
        if (SessionActive)
        {
            var map = FindFirstObjectByType<NeonWorldMap>();
            if (map != null && map.IsOpen) return;
            Rect panel = new Rect(Mathf.Max(205f, (Screen.width - 550f) * .5f), 24f, Mathf.Min(550f, Screen.width - 220f), 105f);
            if (IsTimed && raceStart.Draw(Timing.Started ? Format(Timing.CurrentLap(NeonRaceClock.Now)) : null)) return;
            GUI.Box(panel, "");
            GUI.Label(new Rect(panel.x + 14f, panel.y + 8f, panel.width - 28f, 24f), IsTimed ? "NEON RING · ZEITRENNEN" : "NEON RING · FREIES FAHREN", headingStyle);
            string state = !IsTimed ? "Boxengasse und Ausfahrt offen" : Timing.Started
                ? "Runde " + Format(Timing.CurrentLap(NeonRaceClock.Now)) + "  ·  +" + Timing.Penalty.ToString("F3") + " s  ·  " + (Timing.LapValid ? "Gültig" : "Ungültig – nächste Runde zählt")
                : raceStart.Holding ? "Auf Grün warten" : "Start-Ziel-Linie in Fahrtrichtung überqueren";
            GUI.Label(new Rect(panel.x + 14f, panel.y + 35f, panel.width - 28f, 24f), state, textStyle);
            if (rules != null && NeonRaceClock.Now < rules.NoticeUntil) GUI.Box(new Rect(panel.x,panel.yMax+5,panel.width,30),rules.Notice);
            string detail = IsTimed ? "Runden " + Timing.LapsCompleted + "  ·  Bestzeit " + Format(PlayerPrefs.GetInt(RecordPrefix + vehicleId + ".lap", 0) > 0 ? PlayerPrefs.GetInt(RecordPrefix + vehicleId + ".lap", 0) / 1000d : double.PositiveInfinity) : "Anhalten + " + NeonInputBindings.Label(NeonInputBindings.Action.Interact) + " für Streckenmenü";
            if (resetNotice != null && Time.unscaledTime < resetNoticeUntil) detail = resetNotice;
            GUI.Label(new Rect(panel.x + 14f, panel.y + 62f, panel.width - 28f, 35f), detail, textStyle);
        }
        else if (resetNotice != null && Time.unscaledTime < resetNoticeUntil)
            GUI.Box(new Rect((Screen.width - 430f) * .5f, Screen.height - 105f, 430f, 40f), resetNotice);
        else if (pendingTravelEntrance && Eligible())
            GUI.Box(new Rect((Screen.width - 500f) * .5f, Screen.height - 105f, 500f, 40f),
                entranceNotice ?? "Streckeneingang wird vorbereitet – bitte kurz warten");
        else if (NearEntrance(55f) && Eligible())
            GUI.Box(new Rect((Screen.width - 430f) * .5f, Screen.height - 105f, 430f, 40f), entranceNotice ?? "Neon Ring Circuit · Einfahrt zum Startplatz");
    }
}
