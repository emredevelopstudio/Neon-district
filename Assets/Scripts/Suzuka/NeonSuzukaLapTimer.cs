using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Ordered direction-aware timing on the actual 3D centerline. The height test
// keeps the two levels of Suzuka's crossing from awarding the wrong gate.
public sealed class NeonSuzukaLapTimer : MonoBehaviour
{
    internal const float SignalHeight = 5.25f;
    private NeonRingTiming timing;
    private PrototypeCarController car;
    private Rigidbody body;
    private GarageFirstPerson walker;
    private VillaVehicleSelection selection;
    private VehicleTuning tuning;
    private Vector3 previous;
    private double previousTime;
    private string vehicle,driver;
    private int laps;
    private bool onRoad, entryLatched, timedSelected, borrowedVehicle, directLoading;
    private PrototypeCarController.DrivetrainState originalDrivetrain;
    private PrototypeCarController.HandlingMode originalHandling;
    private VehicleNitro originalNitroComponent;
    private VehicleNitro.NitroState originalNitro;
    private NeonVehicleLightingSystem originalLightsComponent;
    private NeonVehicleLightingSystem.LightingState originalLighting;
    private string raceNotice;
    [SerializeField] private NeonLapRules.Settings penaltySettings = new NeonLapRules.Settings();
    private NeonLapRules rules;
    private string raceClass;
    private readonly NeonRaceStart raceStart = new NeonRaceStart();
    private readonly List<Behaviour> suspended = new List<Behaviour>();
    private float savedTimeScale;
    private CursorLockMode savedCursorLock;
    private bool savedCursorVisible;
    internal bool RaceMenuOpen { get; private set; }
    internal static int MenuClosedFrame { get; private set; } = -1;
    internal static bool OwnsTimeTrialAt(Vector3 position) =>
        NeonSuzukaRuntime.Instance != null && NeonSuzukaRuntime.Instance.Ready && NeonSuzukaSite.Contains(position);

    internal bool DroneBlocked => RaceMenuOpen || directLoading || timedSelected || raceStart.Holding || (timing != null && timing.Started);
    private bool ControlsAvailable => !NeonCustomerDeliveryController.LoanRunning && car != null && body != null && !body.isKinematic && car.isActiveAndEnabled &&
        (walker == null || !walker.IsOnFoot) && (tuning == null || !tuning.ShopOpen) && !NeonPauseMenu.IsPaused &&
        !NeonWorldMap.TransitionActive && !NeonWorldLoading.IsLoading && Time.timeScale > 0f;

    private bool CanStartFromGrid()
    {
        if (!ControlsAvailable || timing == null || timing.Started || !onRoad || car.SpeedKmh > 5f) return false;
        Vector3 offset = body.position - NeonSuzukaCircuit.Point(0f);
        Vector3 forward = Vector3.ProjectOnPlane(NeonSuzukaCircuit.Forward(0f), Vector3.up).normalized;
        float beforeLine = -Vector3.Dot(offset, forward);
        return beforeLine >= 2f && beforeLine <= 45f &&
            Mathf.Abs(Vector3.Dot(offset, Vector3.Cross(Vector3.up, forward))) < NeonSuzukaCircuit.RoadWidth * .5f &&
            Vector3.Dot(body.transform.forward, forward) > .75f;
    }

    internal void OpenRaceMenu()
    {
        InitializePlayer();
        if (RaceMenuOpen || raceStart.Holding || !ControlsAvailable || (!OwnsTimeTrialAt(body.position) && !NearEntrance())) return;
        if (!NeonSuzukaRuntime.EnsureAvailable()) { raceNotice = "Rennstrecke wird geladen"; return; }
        if (timing == null) ResetTiming(selection != null ? selection.ActiveVehicleId : "bmw");
        entryLatched = true;
        RaceMenuOpen = true;
        savedTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        car.ClearDriverInput();
        Suspend(car);
        Suspend(car.GetComponent<VehicleNitro>());
        Suspend(car.GetComponent<PrototypeDrivingHUD>());
        Suspend(FindFirstObjectByType<PrototypeFollowCamera>());
        savedCursorLock = Cursor.lockState;
        savedCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void Suspend(Behaviour component)
    {
        if (component == null || !component.enabled) return;
        suspended.Add(component);
        component.enabled = false;
    }

    internal void CloseRaceMenu()
    {
        if (!RaceMenuOpen) return;
        RaceMenuOpen = false;
        MenuClosedFrame = Time.frameCount;
        foreach (var component in suspended)
            if (component != null) component.enabled = true;
        suspended.Clear();
        Time.timeScale = savedTimeScale;
        Cursor.lockState = savedCursorLock;
        Cursor.visible = savedCursorVisible;
        Input.ResetInputAxes();
    }

    internal bool StartFromRaceMenu() => StartModeFromRaceMenu(true);
    internal bool StartModeFromRaceMenu(bool timed)
    {
        if (!RaceMenuOpen || directLoading || !GridClear()) { raceNotice = "Startplatz belegt – bitte kurz warten"; return false; }
        bool alreadyThere = Vector3.Distance(body.position, NeonSuzukaCircuit.StartGridPosition) < 3f;
        Vector3 origin = body.position; Quaternion rotation = body.rotation;
        if (timed || !alreadyThere) PlaceOnGrid();
        if (alreadyThere) { BeginSelectedMode(timed); return true; }
        directLoading = true; StartCoroutine(PrepareMenuStart(timed, origin, rotation)); return true;
    }
    private IEnumerator PrepareMenuStart(bool timed, Vector3 origin, Quaternion rotation)
    {
        yield return NeonWorldLoading.Prepare(NeonSuzukaCircuit.StartGridPosition);
        if (NeonWorldLoading.Succeeded && RaceMenuOpen)
        { directLoading = false; BeginSelectedMode(timed); yield break; }
        PlaceAt(origin, rotation);
        do { yield return NeonWorldLoading.Prepare(origin); } while (!NeonWorldLoading.Succeeded);
        directLoading = false; raceNotice = "Rennstrecke konnte nicht geladen werden";
        NeonLateShift.Finish("suzuka", 0, false);
    }
    private void BeginSelectedMode(bool timed)
    {
        NeonRankedClient.CancelAttempt();
        ResetTiming(selection != null ? selection.ActiveVehicleId : "bmw");
        timedSelected = timed;
        CloseRaceMenu();
        if (timed) ArmStart();
    }
    private void InitializePlayer()
    {
        if (car != null && body != null) return;
        car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null) { body = car.GetComponent<Rigidbody>(); walker = car.GetComponent<GarageFirstPerson>();
            selection = car.GetComponent<VillaVehicleSelection>(); tuning = car.GetComponent<VehicleTuning>(); }
    }
    private bool NearEntrance()
    {
        if (body == null) return false;
        Vector3 d = body.position - NeonSuzukaCircuit.Entrance;
        return d.x*d.x + d.z*d.z < 24f*24f && Mathf.Abs(d.y) < 5f;
    }
    private bool GridClear()
    {
        if (!NeonSuzukaRuntime.EnsureAvailable()) return false;
        Vector3 grid = NeonSuzukaCircuit.StartGridPosition;
        Physics.SyncTransforms(); bool road = false;
        foreach (var hit in Physics.RaycastAll(grid + Vector3.up*2f, Vector3.down, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (hit.collider != null && hit.collider.GetComponentInParent<NeonSuzukaCircuit>() != null && Mathf.Abs(hit.point.y-(grid.y-.8f)) < .2f) road = true;
        if (!road) return false;
        foreach (var hit in Physics.OverlapBox(grid + Vector3.up*.6f, new Vector3(1.35f,.7f,3f), NeonSuzukaCircuit.StartGridRotation, ~0, QueryTriggerInteraction.Ignore))
            if (hit != null && hit.attachedRigidbody != body && !hit.transform.IsChildOf(body.transform) && !Physics.GetIgnoreLayerCollision(body.gameObject.layer,hit.gameObject.layer)) return false;
        return true;
    }
    private void PlaceOnGrid() => PlaceAt(NeonSuzukaCircuit.StartGridPosition, NeonSuzukaCircuit.StartGridRotation);
    private void PlaceAt(Vector3 position, Quaternion rotation)
    {
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        Vector3 oldPosition = body.position; Quaternion turn = rotation * Quaternion.Inverse(body.rotation);
        bool moveCamera = follow != null && !follow.transform.IsChildOf(body.transform);
        Vector3 cameraPosition = moveCamera ? follow.transform.position : Vector3.zero;
        Quaternion cameraRotation = moveCamera ? follow.transform.rotation : Quaternion.identity;
        car.ClearDriverInput(); body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = position; body.rotation = rotation;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        if (moveCamera) follow.transform.SetPositionAndRotation(body.position + turn*(cameraPosition-oldPosition), turn*cameraRotation);
        Physics.SyncTransforms(); body.WakeUp(); previous = body.position; previousTime = NeonRaceClock.Now;
    }
    public bool StartDirect(string vehicleId, bool timed)
    {
        InitializePlayer();
        if (!ControlsAvailable || RaceMenuOpen || directLoading || raceStart.Holding || selection == null || !GridClear()) return false;
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        if (!selection.CanSelectRaceVehicle(vehicleId, collection)) return false;
        if (vehicleId != selection.ActiveVehicleId)
        {
            if (!selection.BeginRaceSelection()) return false;
            originalDrivetrain = car.CaptureDrivetrainState(); originalHandling = car.SelectedHandlingMode;
            originalNitroComponent = car.GetComponent<VehicleNitro>();
            if (originalNitroComponent != null) originalNitro = originalNitroComponent.CaptureState();
            originalLightsComponent = car.GetComponent<NeonVehicleLightingSystem>();
            if (originalLightsComponent != null) originalLighting = originalLightsComponent.CaptureState();
            if (!selection.TrySelectRaceVehicle(vehicleId, collection)) { selection.EndRaceSelection(); return false; }
            borrowedVehicle = true;
        }
        Vector3 originalPosition = body.position; Quaternion originalRotation = body.rotation;
        NeonRankedClient.CancelAttempt();
        var constraints = body.constraints; PlaceOnGrid(); body.constraints = RigidbodyConstraints.FreezeAll;
        directLoading = true; StartCoroutine(PrepareDirectStart(timed, originalPosition, originalRotation, constraints)); return true;
    }
    internal bool StartLateShift(string vehicleId, bool inRaceMenu) =>
        inRaceMenu ? StartModeFromRaceMenu(true) : StartDirect(vehicleId, true);
    private IEnumerator PrepareDirectStart(bool timed, Vector3 origin, Quaternion rotation, RigidbodyConstraints constraints)
    {
        yield return NeonWorldLoading.Prepare(NeonSuzukaCircuit.StartGridPosition);
        if (NeonWorldLoading.Succeeded)
        {
            directLoading = false; body.constraints = constraints; body.WakeUp();
            ResetTiming(selection != null ? selection.ActiveVehicleId : "bmw");
            timedSelected = timed;
            if (timed) ArmStart();
            yield break;
        }
        PlaceAt(origin, rotation);
        do { yield return NeonWorldLoading.Prepare(origin); } while (!NeonWorldLoading.Succeeded);
        directLoading = false; body.constraints = constraints; body.WakeUp();
        RestoreBorrowedVehicle(); raceNotice = "Rennstrecke konnte nicht geladen werden";
        NeonLateShift.Finish("suzuka", 0, false);
    }
    private bool RestoreBorrowedVehicle()
    {
        if (!borrowedVehicle) return true;
        if (selection == null || !selection.EndRaceSelection()) return false;
        car.RestoreDrivetrainState(originalDrivetrain); car.SetHandlingMode(originalHandling);
        if (originalNitroComponent != null) originalNitroComponent.RestoreState(originalNitro);
        if (originalLightsComponent != null) originalLightsComponent.RestoreState(originalLighting);
        borrowedVehicle = false; return true;
    }
    public bool EndDirectSession()
    {
        if (directLoading || RaceMenuOpen || !RestoreBorrowedVehicle()) return false;
        raceStart.Cancel();
        timedSelected = false; timing = null;
        NeonRankedClient.CancelAttempt();
        return true;
    }
    private void OnDisable() { raceStart.Cancel(); CloseRaceMenu(); RestoreBorrowedVehicle(); }
    private void Update()
    {
        InitializePlayer();
        if (RaceMenuOpen)
        {
            if (Input.GetKeyDown(KeyCode.Escape) && !directLoading) CloseRaceMenu();
            return;
        }
        if (!NearEntrance()) entryLatched = false;
        else if (!entryLatched && ControlsAvailable)
        {
            Vector3 movement = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            if (movement.sqrMagnitude < .25f || Vector3.Dot(movement, Vector3.right) > 0f) OpenRaceMenu();
        }
        if (NeonInputBindings.GetDown(NeonInputBindings.Action.TimeTrial) && ControlsAvailable) OpenRaceMenu();
    }
    public static NeonRingTiming.Gate[] Gates()
    {
        var gates=new NeonRingTiming.Gate[168];
        for(int i=0;i<gates.Length;i++){float s=NeonSuzukaCircuit.Length*i/gates.Length;gates[i]=new NeonRingTiming.Gate(NeonSuzukaCircuit.Point(s),NeonSuzukaCircuit.Forward(s),9.3f);}
        return gates;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register(){SceneManager.sceneLoaded-=Install;SceneManager.sceneLoaded+=Install;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initial()=>Install(SceneManager.GetActiveScene(),LoadSceneMode.Single);
    private static void Install(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity")return;
        foreach(var root in scene.GetRootGameObjects())if(root.GetComponentInChildren<NeonSuzukaLapTimer>(true)!=null)return;
        var go=new GameObject("Suzuka validated lap timing");SceneManager.MoveGameObjectToScene(go,scene);go.AddComponent<NeonSuzukaLapTimer>();
    }
    private void ArmStart()
    {
        raceStart.Arm(body, car, NeonSuzukaRuntime.Instance.Circuit,
            NeonSuzukaCircuit.Point(0f), NeonSuzukaCircuit.Forward(0f), SignalHeight, 1f, .17f);
    }

    private void FixedUpdate()
    {
        if (RaceMenuOpen) return;
        InitializePlayer();
        if(car==null || body==null)return;
        if (!ControlsAvailable || !OwnsTimeTrialAt(body.position))
        {
            onRoad = false;
            if (!NeonWorldLoading.IsLoading && !directLoading && !OwnsTimeTrialAt(body.position))
            { raceStart.Cancel(); timedSelected = false; RestoreBorrowedVehicle(); NeonLateShift.Finish("suzuka", 0, false); }
            timing = null;
            return;
        }
        UpdateRoadPosition();
        string id=selection!=null?selection.ActiveVehicleId:"bmw";
        if(timing==null || vehicle!=id || driver!=NeonRaceLeaderboard.Driver)
        {
            ResetTiming(id);
            return;
        }
        double now=NeonRaceClock.Now;
        if (!timedSelected) { previous=body.position; previousTime=now; return; }
        if (!timing.Started) raceClass = NeonRaceLeaderboard.CurrentClass(car);
        if (raceStart.Holding)
        {
            if (raceStart.Tick(now))
            {
                timing.BeginFromGrid(now);
                previous = body.position;
                previousTime = now;
                NeonRankedClient.Observe("suzuka.lap", vehicle, car, previous, true, true);
            }
            return;
        }
        NeonSuzukaCircuit.Nearest(body.position, out float station, out _);
        double penalty = timing.Started ? rules.Sample(body.position, station, NeonSuzukaCircuit.Length,
            NeonLapRules.OutsideWheels(car, Allowed), now, Mathf.Approximately(Time.timeScale, 1f)) : 0;
        timing.AddPenalty(penalty);
        if (rules.Invalid || raceClass != NeonRaceLeaderboard.CurrentClass(car)) timing.Invalidate();
        NeonRankedClient.Observe("suzuka.lap", vehicle, car, body.position, timing.Started,timing.AwaitingStartLine);
        int attemptVersion = timing.AttemptVersion;
        timing.Advance(previous,body.position,previousTime,now);
        if (timing.AttemptVersion != attemptVersion) rules.Reset();
        if (timing.HadInvalidLap) NeonLateShift.Lap("suzuka", 0, true);
        if(timing.LapsCompleted>laps)
        {
            laps=timing.LapsCompleted;NeonRaceLeaderboard.Record("suzuka.lap",vehicle,timing.LastRawLap,timing.LastPenalty,raceClass);rules.Reset();
            NeonLateShift.Lap("suzuka", timing.LastLap, false);
        }
        previous=body.position;previousTime=now;
    }

    private void UpdateRoadPosition()
    {
        NeonSuzukaCircuit.Nearest(body.position, out float station, out float lateral);
        onRoad = Mathf.Abs(lateral) < 8.1f && Mathf.Abs(body.position.y - NeonSuzukaCircuit.Point(station).y) < 3f;
    }

    private void ResetTiming(string vehicleId)
    {
        timing = new NeonRingTiming(Gates());
        rules = new NeonLapRules(penaltySettings); raceClass = NeonRaceLeaderboard.CurrentClass(car);
        vehicle = vehicleId;
        driver = NeonRaceLeaderboard.Driver;
        laps = 0;
        previous = body.position;
        previousTime = NeonRaceClock.Now;
    }

    private bool Allowed(Vector3 point)
    {
        NeonSuzukaCircuit.Nearest(point, out float station, out float lateral);
        return Mathf.Abs(lateral) <= 8.1f + penaltySettings.edgeTolerance &&
            Mathf.Abs(point.y - NeonSuzukaCircuit.Surface(station, lateral).y) < 3f;
    }
    internal void RestartAttempt()
    {
        if (body == null) return;
        NeonLateShift.Finish("suzuka", 0, false);
        raceStart.Cancel();
        PlaceOnGrid();
        ResetTiming(selection != null ? selection.ActiveVehicleId : "bmw");
        NeonRankedClient.CancelAttempt();
        if (timedSelected) ArmStart();
    }
    private void DrawRaceMenu()
    {
        var choice = NeonRaceMenuUI.Draw("suzuka", raceNotice);
        if (directLoading) return;
        if (NeonRaceMenuUI.DrawClubStarts("suzuka", car)) return;
        if (choice == NeonRaceMenuUI.Choice.Continue && !directLoading) CloseRaceMenu();
        else if (choice == NeonRaceMenuUI.Choice.TimeTrial || choice == NeonRaceMenuUI.Choice.FreeDrive)
        { NeonLateShift.Finish("suzuka", 0, false); StartModeFromRaceMenu(choice == NeonRaceMenuUI.Choice.TimeTrial); }
    }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (RaceMenuOpen)
        {
            DrawRaceMenu();
            return;
        }
        if (!ControlsAvailable || timing == null || !OwnsTimeTrialAt(body.position)) return;
        raceStart.Draw();
        if (raceStart.Holding) return;
        if (CanStartFromGrid())
        {
            float scale = Mathf.Clamp(Screen.height / 720f, .8f, 1.5f);
            var button = new Rect(Screen.width - 280f * scale, 14f * scale, 266f * scale, 36f * scale);
            if (GUI.Button(button, "Suzuka starten [" + NeonInputBindings.Label(NeonInputBindings.Action.TimeTrial) + "]"))
                OpenRaceMenu();
            return;
        }
        if (!timing.Started) return;
        var style=new GUIStyle(GUI.skin.box){fontSize=16};
        int ms=(int)System.Math.Min(86400000,timing.CurrentLap(NeonRaceClock.Now)*1000);
        GUI.Box(new Rect(Screen.width*.5f-240,20,480,38),"SUZUKA · "+NeonRaceLeaderboard.Time(ms)+(timing.LapValid?" · +"+timing.Penalty.ToString("F3")+" s":" · Runde ungültig"),style);
        if (rules != null && NeonRaceClock.Now < rules.NoticeUntil)
            GUI.Box(new Rect(Screen.width*.5f-240,64,480,32),rules.Notice,style);
        if (NeonVillaPresence.Active != null)
            GUI.Box(new Rect(Screen.width*.5f-240,100,480,32),NeonRankedClient.Status,style);
    }
}
