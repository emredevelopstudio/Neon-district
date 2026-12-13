using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Offline scene photographs supply the map landscape without a live second
// camera. Production road geometry still supplies selection and GPS in metres.
[DefaultExecutionOrder(-9000)]
public sealed partial class NeonWorldMap : MonoBehaviour
{
    public bool IsOpen { get; private set; }
    public int ClosedFrame { get; private set; } = -1;
    public bool HasWaypoint { get; private set; }
    public Vector2 Waypoint { get; private set; }
    internal bool FirstDriveWaypoint { get; private set; }
    internal NeonGpsRoute ActiveGuidance => routeAvailable ? gps : null;
    internal bool MissionWaypoint { get; private set; }
    internal void GuideMission(Vector3 point)
    {
        WaypointLevel = NeonGpsRoute.TargetLevel.Ground;
        ApplyWaypoint(new Vector2(point.x, point.z), false);
        MissionWaypoint = true;
    }
    internal void ReleaseMissionWaypoint()
    {
        if (MissionWaypoint && !NeonCustomerDeliveryController.Running) ApplyClearWaypoint(false);
    }
    internal readonly struct DeliveryWaypoint
    {
        internal readonly bool Present, Mission, FirstDrive;
        internal readonly Vector2 Point;
        internal readonly NeonGpsRoute.TargetLevel Level;
        internal DeliveryWaypoint(NeonWorldMap map)
        { Present = map.HasWaypoint; Mission = map.MissionWaypoint; FirstDrive = map.FirstDriveWaypoint; Point = map.Waypoint; Level = map.WaypointLevel; }
    }
    internal DeliveryWaypoint CaptureDeliveryWaypoint() => new DeliveryWaypoint(this);
    internal void RestoreDeliveryWaypoint(DeliveryWaypoint waypoint)
    {
        WaypointLevel = waypoint.Level;
        if (waypoint.Present)
        {
            ApplyWaypoint(waypoint.Point, false, waypoint.FirstDrive);
            MissionWaypoint = waypoint.Mission;
        }
        else ApplyClearWaypoint(false);
    }
    internal string PersonalWaypointName
    {
        get
        {
            if (!HasWaypoint || MissionWaypoint || FirstDriveWaypoint) return null;
            foreach (var place in mapPlaces)
                if ((place.target - Waypoint).sqrMagnitude < 1f) return place.name + " anfahren";
            string area = PlanAreaName(Waypoint);
            return string.IsNullOrEmpty(area) || area == "Neon District" ? "Zum markierten Kartenpunkt fahren" : "Zum Wegpunkt in " + area + " fahren";
        }
    }
    internal NeonStoryConvoy PlanConvoy(Vector3 bay, Vector3 departure, Vector3 entrance, Vector3 end, int resume,
        Vector3? parkingDirection = null)
    {
        if (gps == null) return null;
        try { return NeonStoryConvoy.Plan(gps, bay, departure, entrance, end, resume, parkingDirection); }
        finally { if (HasWaypoint) RefreshRoute(); }
    }
    internal NeonStoryConvoy PlanConvoy(Vector3[] exit, Vector3[] roads, Vector3[] arrival, int resume)
    {
        if (gps == null) return null;
        try { return NeonStoryConvoy.Plan(gps, exit, roads, arrival, resume); }
        finally { if (HasWaypoint) RefreshRoute(); }
    }
    internal NeonPrologueRace PlanPrologueRace(NeonPrologueData.Race settings)
    {
        if (gps == null) return null;
        try { return NeonPrologueRace.Plan(settings, gps); }
        finally { if (HasWaypoint) RefreshRoute(); }
    }
    internal string DistrictAt(Vector3 position) => PlanAreaName(new Vector2(position.x, position.z));
    internal void GuideFirstDrive(Vector3 target)
    {
        WaypointLevel = NeonGpsRoute.TargetLevel.Ground;
        ApplyWaypoint(new Vector2(target.x, target.z), false, true);
    }
    public NeonGpsRoute.TargetLevel WaypointLevel { get; private set; }
    private NeonWorldMapGeometry geometry;
    private PrototypeCarController car;
    private GarageFirstPerson walker;
    private VillaGarageTransition villa;
    private VehicleTuning tuning;
    private GarageVehicleUI garageUi;
    private PrototypeFollowCamera follow;
    private NeonRidgeSession ridge;
    private NeonRingSession ring;
    private NeonNightRun nightRun;
    private bool focusRing;
    private Material material;
    private GUIStyle label, small, ringLabel, travelHint, mapButton, mapTitle, overviewLabel, miniInstruction, planMajorLabel;
    private readonly List<Behaviour> suspended = new List<Behaviour>();
    private float savedTimeScale, worldSpan = 3000f;
    private CursorLockMode savedLock;
    private bool savedCursor, dragging;
    private int dragControl;
    private Vector2 center, downPosition;
    private readonly Vector2[] clipA = new Vector2[12];
    private readonly Vector2[] clipB = new Vector2[12];
    private bool drawFailed;
    private NeonGpsRoute gps;
    private bool routeAvailable;
    private float nextRouteUpdate;
    private float miniHeading, headingVelocity, miniSpan = 320f, spanVelocity;
    private float miniSin, miniCos = 1f, miniClipRadius;
    private const int MiniClipSides = 32;
    private static readonly Vector2[] MiniClipNormals = BuildMiniClipNormals();
    private static readonly float MiniClipScale = .47f * Mathf.Cos(Mathf.PI / MiniClipSides);
    private bool headingInitialized;
    private bool initialMapView = true;
    private Texture2D miniDisc, miniFrame;
    private Texture2D terrainTexture;
    private readonly NeonMapIcons icons = new NeonMapIcons();
    private readonly Vector2[] screenClipA = new Vector2[64];
    private readonly Vector2[] screenClipB = new Vector2[64];
    private readonly List<NeonCityBuildings.BuildingSite> citySites = new List<NeonCityBuildings.BuildingSite>();
    private bool fastTravelMode, traveling;
    private int selectedTravelPoint = -1;
    private NeonFastTravelPoints.Point selectedRoadTravelPoint;
    private Vector2? roadTravelClick;
    private float roadTravelSnap;
    private NeonFastTravelPoints.Point SelectedTravelPoint => selectedRoadTravelPoint ??
        (selectedTravelPoint >= 0 ? NeonFastTravelPoints.All[selectedTravelPoint] : null);
    private string travelNotice;
    private string mapRequestNotice;
    private float mapRequestNoticeUntil;
    private float nextDiscovery;
    private float travelFade;
    private NeonWorldStreamer travelStreamer;
    private Rigidbody travelBody;
    private GameObject travelAnchor;
    private Vector3 travelOrigin;
    private Quaternion travelOriginRotation;
    private RigidbodyConstraints travelOriginConstraints;
    private bool recoveryScheduled;
    private bool recoveryTimedOut, abortRequested;
    private NeonFastTravelFailureMenu recoveryMenu;
    internal static bool TransitionActive { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetTransitionState()
    {
        TransitionActive = false;
        minimapAreaFrame = -1;
        minimapAreaCar = null;
    }

    private static int minimapAreaFrame = -1;
    private static PrototypeCarController minimapAreaCar;
    private static bool minimapAreaResult;

    // Keep the circuit map available even if the general minimap setting is off.
    // The height check avoids enabling it for roads passing below the circuit.
    public static bool MinimapVisibleFor(PrototypeCarController player)
    {
        if (NeonGameSettings.MinimapEnabled) return true;
        if (player == null) return false;
        if (minimapAreaFrame == Time.frameCount && minimapAreaCar == player) return minimapAreaResult;
        minimapAreaFrame = Time.frameCount;
        minimapAreaCar = player;
        var session = player.GetComponent<NeonRingSession>();
        minimapAreaResult = session != null && session.SessionActive;
        Vector3 position = player.transform.position;
        if (!minimapAreaResult && NeonRingSite.Contains(position, 15f))
        {
            NeonRingCircuit.Nearest(position, out float station, out float lateral);
            minimapAreaResult = Mathf.Abs(lateral) <= NeonRingCircuit.OuterWidth(station) + 10f &&
                Mathf.Abs(position.y - NeonRingCircuit.Surface(station, lateral).y) <= 5f;
            if (!minimapAreaResult)
            {
                float access = NeonRingSite.AccessDistance(position, out float height);
                minimapAreaResult = access <= NeonRingCircuit.AccessWidth * .5f + 8f &&
                    Mathf.Abs(position.y - height) <= 5f;
            }
        }
        return minimapAreaResult;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallAfterFirstScene() { Install(SceneManager.GetActiveScene()); }

    private static void SceneLoaded(Scene scene, LoadSceneMode mode) { Install(scene); }

    private static void Install(Scene scene)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<NeonWorldMap>(true) != null) return;
        var mapObject = new GameObject("Open world map");
        SceneManager.MoveGameObjectToScene(mapObject, scene);
        mapObject.AddComponent<NeonWorldMap>();
    }

    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        walker = car != null ? car.GetComponent<GarageFirstPerson>() : null;
        villa = car != null ? car.GetComponent<VillaGarageTransition>() : null;
        tuning = car != null ? car.GetComponent<VehicleTuning>() : null;
        garageUi = car != null ? car.GetComponent<GarageVehicleUI>() : null;
        follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if (car == null)
        { Debug.LogWarning("World map unavailable: vehicle unavailable"); enabled = false; return; }
        ridge = car.GetComponent<NeonRidgeSession>();
        ring = car.GetComponent<NeonRingSession>();
        if(NeonMapRebuildMode.Enabled)
        {
            foreach(var b in NeonMapUrbanLayout.Shared.Buildings)if(b.Placed)
            {
                var actual=NeonMapBuildingPhysicalEnvelope.For(b);citySites.Add(new NeonCityBuildings.BuildingSite{center=actual.Center,width=actual.Size.x,depth=actual.Size.y,height=actual.Height,front=actual.Front,sourceId=b.Id});
            }
        }
        else for (int x = 4; x <= 5; x++) for (int z = 4; z <= 5; z++) citySites.AddRange(NeonCityBuildings.GetSites(x, z));
        if (!NeonWorldMapGeometry.TryCreate(out geometry, out string reason))
        { Debug.LogWarning("World map unavailable: " + reason); enabled = false; return; }
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null || !shader.isSupported)
        { Debug.LogWarning("World map unavailable: retained URP particle shader missing"); enabled = false; return; }
        material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        material.SetFloat("_Surface", 1f);
        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
        material.SetInt("_DstBlendAlpha", (int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.SetInt("_ZTest", (int)CompareFunction.Always);
        material.SetInt("_Cull", (int)CullMode.Off);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
        terrainTexture = Resources.Load<Texture2D>("NeonMap/WorldSurface");
        if (terrainTexture == null) terrainTexture = Resources.Load<Texture2D>("NeonMap/WorldTerrain");
        if (terrainTexture == null) Debug.LogWarning("Map terrain cache unavailable; using flat map background.");
        InitializeMasterPlan();
        PrepareMapDrawIndices();
        // The authored plan replaces the photographed atlas; keep the atlas only as a fallback.
        if (!PlanReady) InitializeCartography();
        else if (terrainTexture != null) { Resources.UnloadAsset(terrainTexture); terrainTexture = null; }
        gps = NeonGpsRoute.ForSceneMap();
        if (NeonSaveSystem.TryConsumeWaypoint(out bool hasSavedWaypoint, out Vector2 savedWaypoint, out int savedLevel))
        {
            WaypointLevel = (NeonGpsRoute.TargetLevel)Mathf.Clamp(savedLevel, 0, 2);
            if (hasSavedWaypoint) ApplyWaypoint(savedWaypoint, false);
            else ApplyClearWaypoint(false);
        }
    }

    private bool IsOutsideDriving => car != null && car.isActiveAndEnabled &&
        (ridge == null || !ridge.SessionActive) && (ring == null || !ring.MenuOpen) &&
        (walker == null || !walker.IsOnFoot) && (villa == null || !villa.InVilla) &&
        (tuning == null || !tuning.ShopOpen) && (walker == null || !walker.VehicleMenuOpen);

    public bool CanOpenMap => isActiveAndEnabled && geometry != null && !drawFailed && !IsOpen && !traveling &&
        car != null && car.gameObject.activeInHierarchy && (ridge == null || !ridge.SessionActive) && (ring == null || !ring.MenuOpen) &&
        (!car.TryGetComponent<NeonDriftZoneController>(out var drift) || !drift.MenuOpen) &&
        (walker == null || (!walker.IsOnFoot && !walker.VehicleMenuOpen)) &&
        (villa == null || (!villa.InVilla && !villa.IsEntrySequencePlaying && !villa.IsDirectDrivePending)) &&
        (tuning == null || !tuning.ShopOpen) && (garageUi == null || !garageUi.IsOpen);
    public bool TryOpenMap()
    {
        if (!CanOpenMap || Time.timeScale <= 0f) return false;
        OpenMap(); return true;
    }

    // The pause menu has temporarily disabled the controller, so eligibility
    // deliberately checks the game state rather than the component's enabled flag.
    public bool CanFastTravel => FastTravelBlockedReason == null;

    public string FastTravelBlockedReason
    {
        get
        {
            if (NeonPrologueData.Pending) return NeonPrologueData.Current?.travelBlocked ?? "";
            if (NeonCustomerDeliveryController.Running) return NeonCustomerDeliveryData.Current.ui.travelBlocked;
            if (NeonDealerTestDrive.Running) return "Schnellreise erst nach der Probefahrt.";
            if (car != null && car.TryGetComponent<NeonCitySprintController>(out var sprint) && sprint.IsActive)
                return "Zuerst den Innenstadt-Sprint beenden.";
            if (NeonLateShift.IsRunning) return "Zuerst den Showdown beenden.";
            if (NeonThursdayRuns.IsRunning) return "Zuerst die Donnerstagsfahrt beenden.";
            if (car == null || geometry == null || drawFailed) return "Schnellreise wird noch vorbereitet.";
            if (car.GetComponent<NeonCityHeatSystem>()?.PoliceTravelRestriction is string policeRestriction) return policeRestriction;
            if (traveling) return "Schnellreise wird bereits geladen.";
            if (car.TryGetComponent<NeonDriftZoneController>(out var drift) && drift.TimedRunActive)
                return "Zuerst den Drift-Zeitlauf beenden.";
            if ((ridge != null && ridge.SessionActive) || (ring != null && ring.BlocksFastTravel)) return "Zuerst das Rennen verlassen.";
            if (villa != null && villa.InVilla)
                return walker != null && walker.IsOnFoot ? "Schnellreise: In der Garage ins Auto steigen und ausfahren." : "Schnellreise: Zuerst mit dem Auto die Garage verlassen.";
            if (villa != null && (villa.IsEntrySequencePlaying || villa.IsDirectDrivePending)) return "Schnellreise: Ein- oder Ausfahrt abwarten.";
            if (walker != null && walker.IsOnFoot) return "Schnellreise: Zuerst draußen ins Auto einsteigen.";
            if ((walker != null && walker.VehicleMenuOpen) || (garageUi != null && garageUi.IsOpen)) return "Zuerst das Fahrzeugmenü schließen.";
            if (tuning != null && tuning.ShopOpen) return "Zuerst die Werkstatt schließen.";
            var body = car.GetComponent<Rigidbody>();
            var trial = car.GetComponent<PrototypeTimeTrial>();
            var selection = car.GetComponent<VillaVehicleSelection>();
            var workshop = car.GetComponent<GarageWorkshopInteractions>();
            if ((trial != null && trial.IsModeActive && !trial.IsFinished) || (selection != null && selection.RaceSelectionActive)) return "Zuerst das Rennen verlassen.";
            if (workshop != null && (workshop.LiftRaised || workshop.LiftMoving)) return "Zuerst die Hebebühne absenken.";
            if (body == null || body.isKinematic) return "Das Fahrzeug ist gerade nicht fahrbereit.";
            // Opening the map pauses physics. Its cached driving velocity cannot
            // settle there, so use actual support instead of a speed threshold.
            int grounded = 0;
            if (car.wheels != null) foreach (var wheel in car.wheels)
                if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out WheelHit hit) &&
                    hit.normal.y >= .65f && Vector3.Dot(car.transform.up, hit.normal) >= .7f) grounded++;
            return grounded >= 3 ? null : "Schnellreise benötigt sicheren Bodenkontakt.";
        }
    }

    public bool OpenFastTravel()
    {
        if (IsOpen || Time.timeScale <= 0f || !IsOutsideDriving || !CanFastTravel) return false;
        OpenMap(); fastTravelMode = true; selectedTravelPoint = -1; selectedRoadTravelPoint = null; roadTravelClick = null; return true;
    }

    private void Update()
    {
        SyncMapSceneRendering();
        if (NeonProloguePickup.Showing) return;
        if (geometry == null || drawFailed) return;
        AnimateMapView();
        if (traveling)
        {
            if (abortRequested) AbortToMainMenu(this, travelAnchor, savedTimeScale);
            return;
        }
        if (!NeonSaveSystem.IsDiagnosticRun && !IsOpen && Time.timeScale > 0f && !NeonPauseMenu.IsPaused && (ridge == null || !ridge.SessionActive) &&
            (villa == null || !villa.InVilla) && Time.unscaledTime >= nextDiscovery)
        {
            nextDiscovery = Time.unscaledTime + .5f;
            Transform visitor = walker != null && walker.IsOnFoot ? walker.PlayerTransform : car.transform;
            if (visitor != null && !NeonPrologueData.Pending) NeonFastTravelPoints.Discover(visitor.position);
        }
        if (IsOpen)
        {
            if (NeonInputBindings.GetDown(NeonInputBindings.Action.Map) || Input.GetKeyDown(KeyCode.Escape)) CloseMap();
        }
        else if (Time.timeScale > 0f && NeonInputBindings.GetDown(NeonInputBindings.Action.Map))
        {
            if (CanOpenMap) OpenMap();
            else { mapRequestNotice = FastTravelBlockedReason ?? "Zuerst das geöffnete Menü schließen."; mapRequestNoticeUntil = Time.unscaledTime + 6f; }
        }
        if (!IsOpen && HasWaypoint && gps != null && Time.unscaledTime >= nextRouteUpdate) RefreshRoute();
        if (IsOpen && Input.GetKeyDown(KeyCode.C)) { center = Position(car.transform.position); zoomAnimating = false; }
        if (IsOpen && Input.GetKeyDown(KeyCode.R)) { focusRing = !focusRing; FocusRaceway(focusRing); }
    }

    private void LateUpdate()
    {
        TrimHiddenCartography();
        if (car == null || IsOpen) return;
        float target = car.transform.eulerAngles.y;
        if (!headingInitialized) { miniHeading = target; headingInitialized = true; }
        // Short smoothing: the map follows turns closely without jitter.
        miniHeading = Mathf.SmoothDampAngle(miniHeading, target, ref headingVelocity, .06f, 1400f, Time.unscaledDeltaTime);
        float zoom = Mathf.Lerp(220f, 740f, Mathf.InverseLerp(20f, 300f, car.SpeedKmh));
        if (CurrentPoliceMap is { ZoneCount: > 0 } police) zoom = Mathf.Max(zoom, police.Radius * 3.1f);
        miniSpan = Mathf.SmoothDamp(miniSpan, zoom, ref spanVelocity, 1.2f, Mathf.Infinity, Time.unscaledDeltaTime);
    }

    private void OpenMap()
    {
        IsOpen = true; zoomAnimating = false;
        fastTravelMode = false; selectedTravelPoint = -1; selectedRoadTravelPoint = null; roadTravelClick = null; travelNotice = null; mapRequestNotice = null;
        if (initialMapView)
        {
            Rect mapBounds = PlanReady ? NeonMasterPlan.Frame : NeonSuzukaSite.MapBounds;
            center = mapBounds.center;
            Rect viewport = LargeMapViewport(LargeMapPanel(), out _);
            // Reserve room for marker icons at the edges of the full world.
            float innerWidth = Mathf.Max(1f, viewport.width - 40f), innerHeight = Mathf.Max(1f, viewport.height - 40f);
            worldSpan = Mathf.Max(mapBounds.width * viewport.width / innerWidth, mapBounds.height * viewport.width / innerHeight);
            initialMapView = false;
        }
        savedTimeScale = Time.timeScale;
        car.ClearDriverInput();
        // The simulation and all relevant control readers are suspended until
        // the map closes; the vehicle cannot respond to map mouse/keys.
        Time.timeScale = 0f;
        Suspend(car); Suspend(tuning); Suspend(car.GetComponent<VehicleNitro>());
        Suspend(car.GetComponent<PrototypeDrivingHUD>()); Suspend(car.GetComponent<PrototypeTimeTrial>());
        Suspend(car.GetComponent<GarageWorkshopInteractions>()); Suspend(garageUi);
        Suspend(villa); Suspend(walker); Suspend(FindFirstObjectByType<NeonCityLighting>()); Suspend(follow);
        // The follow camera releases temporary mouse-look on disable. Capture
        // the resulting state, not the transient lock that just ended.
        savedLock = Cursor.lockState; savedCursor = Cursor.visible;
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        if (HasWaypoint) RefreshRoute();
        SyncMapSceneRendering();
    }

    private void Suspend(Behaviour component)
    {
        if (component == null || !component.enabled) return;
        suspended.Add(component); component.enabled = false;
    }

    private void CloseMap()
    {
        RestoreMapSceneRendering();
        ReleaseMapPicture();
        if (!IsOpen) return;
        IsOpen = false; ClosedFrame = Time.frameCount;
        ReleaseDragControl();
        if (car != null) car.ClearDriverInput();
        foreach (var component in suspended) if (component != null) component.enabled = true;
        suspended.Clear();
        Time.timeScale = savedTimeScale;
        Cursor.lockState = savedLock; Cursor.visible = savedCursor;
        Input.ResetInputAxes();
    }

    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (NeonProloguePickup.Showing) return;
        if (!IsOpen && mapRequestNotice != null && Time.unscaledTime < mapRequestNoticeUntil)
        {
            EnsureStyles();
            float width = Mathf.Min(620f, Screen.width - 40f);
            var notice = new Rect((Screen.width - width) * .5f, Screen.height - 225f, width, 62f);
            GUI.Box(notice, ""); GUI.Label(new Rect(notice.x + 12f, notice.y + 8f, notice.width - 24f, notice.height - 16f), mapRequestNotice, travelHint);
        }
        if (traveling)
        {
            GUI.color = new Color(0f, 0f, 0f, travelFade); GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (travelFade > .95f) GUI.Label(new Rect(24f, Screen.height - 55f, Screen.width - 48f, 30f), travelNotice ?? "Schnellreise …");
            if (recoveryTimedOut && (recoveryMenu ??= new NeonFastTravelFailureMenu()).Draw()) abortRequested = true;
            return;
        }
        if (geometry == null || car == null || material == null || drawFailed) return;
        if (!IsOpen && Event.current.type == EventType.Repaint) DrawCareerObjective();
        if (!IsOpen && (!IsOutsideDriving || Time.timeScale <= 0f)) return;
        EnsureStyles();
        if (IsOpen) DrawLarge();
        else if (MinimapVisibleFor(car) && Event.current.type == EventType.Repaint) DrawMini();
    }

    private void DrawCareerObjective()
    {
        var layout = NeonCareerHud.For(car, this);
        if (!layout.Visible) return;
        if (nightRun == null) nightRun = car.GetComponent<NeonNightRun>();
        var objective = NeonMissionJournal.ActiveObjective(this, nightRun);
        string distance = null;
        if (objective.Target.HasValue)
        {
            Vector2 target = Position(objective.Target.Value);
            bool onFoot = walker != null && walker.IsOnFoot && walker.PlayerTransform != null;
            bool usesCurrentRoute = HasWaypoint && (MissionWaypoint || (target - Waypoint).sqrMagnitude < 1f);
            float metres = usesCurrentRoute && !onFoot && routeAvailable && gps != null ? gps.Distance :
                Vector2.Distance(Position(onFoot ? walker.PlayerTransform.position : car.transform.position), usesCurrentRoute ? Waypoint : target);
            if (float.IsFinite(metres)) distance = FormatDistance(metres);
        }
        NeonCareerCaption.DrawObjective(objective.Title, objective.Instruction, distance, layout);
    }

    private void EnsureStyles()
    {
        if (label != null) return;
        float scale = Mathf.Clamp(Screen.height / 1080f, .8f, 1.4f);
        label = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(16f * scale), fontStyle = FontStyle.Bold, normal = { textColor = new Color(.84f, .96f, 1f) } };
        small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(13f * scale), normal = { textColor = new Color(.78f, .87f, .92f) } };
        travelHint = new GUIStyle(small) { wordWrap = true, alignment = TextAnchor.MiddleCenter };
        ringLabel = new GUIStyle(label) { fontSize = Mathf.Max(13, label.fontSize), alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 8, 0, 0), normal = { textColor = new Color(1f, .84f, .44f) } };
        overviewLabel = new GUIStyle(small)
        {
            wordWrap = false, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow,
            padding = new RectOffset(0, 0, 0, 0)
        };
        miniInstruction = new GUIStyle(label)
        {
            alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Overflow,
            padding = new RectOffset(0, 0, 0, 0)
        };
        planMajorLabel = new GUIStyle(overviewLabel) { fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
        mapButton = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Clip };
        mapTitle = new GUIStyle(label) { fontSize = Mathf.RoundToInt(20f * scale), alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
    }

    private bool MapButton(Rect rect, string text, bool active = false, bool primary = false)
    {
        bool hover = GUI.enabled && rect.Contains(Event.current.mousePosition);
        bool pressed = GUI.Button(rect, GUIContent.none, GUIStyle.none);
        Color accent = NeonGarageMenuTheme.Accent;
        Color fill = primary && GUI.enabled ? accent : hover ? new Color(.12f, .21f, .25f) : NeonGarageMenuTheme.Paper;
        if (!GUI.enabled) fill = new Color(.045f, .065f, .075f, .85f);
        NeonGarageMenuTheme.Fill(rect, fill);
        Color line = active ? accent : NeonGarageMenuTheme.Line;
        NeonGarageMenuTheme.Fill(new Rect(rect.x, rect.y, rect.width, 1f), line);
        NeonGarageMenuTheme.Fill(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), line);
        NeonGarageMenuTheme.Fill(new Rect(rect.x, rect.y, 1f, rect.height), line);
        NeonGarageMenuTheme.Fill(new Rect(rect.xMax - 1f, rect.y, 1f, rect.height), line);
        Color old = mapButton.normal.textColor;
        mapButton.normal.textColor = !GUI.enabled ? NeonGarageMenuTheme.Muted : primary ? new Color(.025f, .11f, .11f) : NeonGarageMenuTheme.Ink;
        GUI.Label(rect, text, mapButton); mapButton.normal.textColor = old;
        return pressed;
    }

    private static Rect LargeMapPanel()
    {
        float margin = Mathf.Clamp(Screen.height * .022f, 10f, 24f);
        return new Rect(margin, margin, Screen.width - 2f * margin, Screen.height - 2f * margin);
    }

    private static Rect LargeMapViewport(Rect panel, out float legendWidth)
    { return PresentationViewport(panel, out legendWidth); }

    private void DrawLarge() { DrawPresentation(); }

    private void DrawMiniContents()
    {
        float size = Mathf.Clamp(Screen.height * .23f, 150f, 220f);
        Rect map = new Rect(Screen.safeArea.xMin + 20f, Screen.height - Screen.safeArea.yMin - size - 22f, size, size);
        float radians = miniHeading * Mathf.Deg2Rad;
        miniSin = Mathf.Sin(radians);
        miniCos = Mathf.Cos(radians);
        miniClipRadius = size * MiniClipScale;
        Vector2 lookAhead = new Vector2(miniSin, miniCos) * miniSpan * .12f;
        DrawMap(map, Position(car.transform.position) + lookAhead, miniSpan, false);
        if (HasWaypoint)
        {
            NeonGarageMenuTheme.Fill(new Rect(map.x + size * .28f, map.yMax - 27f, size * .44f, 23f), new Color(.02f, .045f, .055f, .86f));
            GUI.Label(new Rect(map.x + size * .28f, map.yMax - 27f, size * .44f, 23f), routeAvailable ? FormatDistance(gps.Distance) : "Keine Route", mapButton);
            bool signed = routeAvailable && gps.NextSign != null && gps.NextSignDistance <= gps.ManeuverDistance + 40f;
            string title = !routeAvailable ? "Route nicht verfügbar"
                : signed ? gps.NextSign : ManeuverSymbol(gps.Maneuver) + "  " + gps.Maneuver;
            float width = Mathf.Max(size, miniInstruction.CalcSize(new GUIContent(title)).x + 24f);
            Rect instruction = new Rect(map.x, map.y - 59f, width, 48f);
            NeonGarageMenuTheme.Fill(instruction, new Color(.025f, .065f, .075f, .95f));
            NeonGarageMenuTheme.Fill(new Rect(instruction.x, instruction.y, 4f, instruction.height), NeonGarageMenuTheme.Accent);
            GUI.Label(new Rect(instruction.x + 10f, instruction.y + 2f, width - 20f, 25f), title, miniInstruction);
            if (routeAvailable)
                GUI.Label(new Rect(instruction.x + 7f, instruction.y + 25f, width - 20f, 20f),
                    FormatDistance(signed ? gps.NextSignDistance : gps.ManeuverDistance), small);
        }
    }

    private static string FormatDistance(float metres) => metres >= 1000f ? (metres / 1000f).ToString("F1") + " km" : Mathf.RoundToInt(metres) + " m";
    private static string ManeuverSymbol(string maneuver) => maneuver == "Links abbiegen" ? "←" : maneuver == "Rechts abbiegen" ? "→" : maneuver == "Wenden" ? "↶" : "↑";

    private void RefreshRouteContents()
    {
        nextRouteUpdate = Time.unscaledTime + Mathf.Lerp(.8f, .25f, Mathf.InverseLerp(40f, 250f, car != null ? car.SpeedKmh : 0f));
        bool suzuka = IsCircuitWaypoint(NeonSuzukaCircuit.Entrance);
        bool circuit = suzuka || IsCircuitWaypoint(NeonRingCircuit.Entrance);
        Vector2 destination = suzuka ? Position(NeonEastLink.SuzukaArrival) : Waypoint;
        routeAvailable = HasWaypoint && gps != null && car != null &&
            (NeonCustomerDeliveryController.Active is NeonCustomerDeliveryController delivery && Waypoint == Position(delivery.Order.target) ?
                gps.CalculateCustomerDelivery(car.transform.position, delivery.Order.target)
                : NeonUsedCarMarket.Lot is { } lot && Waypoint == Position(lot.road) ?
                gps.CalculateCustomerDelivery(car.transform.position, lot.road)
                : NeonPrologueData.Pending && FirstDriveWaypoint &&
                    (NeonPrologueData.Stage is NeonPrologueData.Phase.Delivery or NeonPrologueData.Phase.Handoff) &&
                    Waypoint == Position(NeonPrologueData.Destination) ?
                gps.CalculatePrologue(car.transform.position)
                : NeonPrologueData.ChosenStarter && FirstDriveWaypoint && Waypoint == Position(NeonFirstDrive.GarageDoor) ?
                    gps.CalculatePrologueGarage(car.transform.position)
                : Waypoint == Position(NeonFontanellesLookout.ReturnBay) ? gps.CalculateLookoutReturn(car.transform.position)
                : FirstDriveWaypoint || NeonFontanellesLookout.OnAccess(car.transform.position) ?
                    gps.CalculateFirstDrive(car.transform.position, destination, FirstDriveWaypoint && Waypoint == Position(NeonFirstDrive.GarageDoor), WaypointLevel,circuit)
                : circuit ? gps.CalculateFastest(car.transform.position, destination, WaypointLevel)
                : gps.Calculate(car.transform.position, Waypoint, WaypointLevel));
    }

    private void HandleMapInput(Rect rect)
    {
        Event e = Event.current;
        if (e.type == EventType.ScrollWheel && rect.Contains(e.mousePosition))
        {
            ZoomAt(e.mousePosition, rect, Mathf.Pow(1.16f, e.delta.y)); e.Use();
        }
        else if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
        { zoomAnimating = false; dragging = true; downPosition = e.mousePosition; dragControl = GUIUtility.GetControlID(FocusType.Passive); GUIUtility.hotControl = dragControl; e.Use(); }
        else if (e.type == EventType.MouseDrag && e.button == 0 && dragging)
        {
            float mpp = worldSpan / rect.width;
            center += new Vector2(-e.delta.x * mpp, e.delta.y * mpp);
            ClampCenter(); e.Use();
        }
        else if (e.type == EventType.MouseUp && e.button == 0 && dragging)
        {
            if (Vector2.Distance(downPosition, e.mousePosition) < 5f && rect.Contains(e.mousePosition))
            {
                if (!SelectUnifiedMarker(e.mousePosition, rect))
                {
                    if (fastTravelMode) SelectFastTravelMarker(e.mousePosition, rect);
                    else SetWaypoint(ScreenToWorld(e.mousePosition, rect, center, worldSpan));
                }
            }
            ReleaseDragControl(); e.Use();
        }
        else if (e.type == EventType.MouseDown && e.button == 1 && rect.Contains(e.mousePosition))
        { ClearWaypoint(); selectedTravelPoint = -1; selectedRoadTravelPoint = null; roadTravelClick = null; travelNotice = null; e.Use(); }
    }

    private static Vector2 TravelMarkerPosition(NeonFastTravelPoints.Point point) =>
        Position(point.Id == NeonFastTravelPoints.SuzukaId ? NeonSuzukaCircuit.Entrance : point.Position);

    private void SelectFastTravelMarker(Vector2 mouse, Rect rect)
    {
        selectedTravelPoint = -1;
        selectedRoadTravelPoint = null; roadTravelClick = null; travelNotice = null;
        Vector2 clicked = ScreenToWorld(mouse, rect, center, worldSpan);
        float best = 20f;
        for (int i = 0; i < NeonFastTravelPoints.All.Length; i++)
        {
            var point = NeonFastTravelPoints.All[i];
            if (!point.Unlocked) continue;
            Vector2 marker = TravelMarkerPosition(point);
            Vector2 projected = Project(marker, rect, center, worldSpan, true);
            if (point.Id == NeonFastTravelPoints.SuzukaId)
            {
                if (!MarkerInset(rect).Contains(projected)) continue;
                if (Vector2.Distance(mouse, projected) > CircuitMarkerSize * .5f &&
                    !CircuitCaption(rect, projected, SuzukaMarkerName).Contains(mouse)) continue;
                selectedTravelPoint = i;
                break;
            }
            if (Vector2.Distance(clicked, marker) > 16f) continue;
            float distance = Vector2.Distance(mouse, projected);
            if (distance < best) { best = distance; selectedTravelPoint = i; }
        }
        if (selectedTravelPoint < 0)
            SelectRoadTravel(clicked, Mathf.Clamp(worldSpan / rect.width * 10f, 6f, 25f));
        else if (SelectedTravelPoint.Id == NeonFastTravelPoints.SuzukaId && CanFastTravel)
            StartCoroutine(Travel(SelectedTravelPoint));
    }

    private void SelectRoadTravel(Vector2 clicked, float snap)
    {
        selectedTravelPoint = -1; roadTravelClick = clicked; roadTravelSnap = snap;
        NeonRoadFastTravel.TrySelect(clicked, WaypointLevel, snap, out selectedRoadTravelPoint, out travelNotice);
    }

    private void ReleaseDragControl()
    {
        dragging = false;
        if (dragControl != 0 && GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
        dragControl = 0;
    }

    // Fast travel only waits for the cells a car can reach within the first
    // seconds; the rest of the ring streams in while driving, as usual.
    internal const float TravelReach = 400f;
    internal static bool NeighborhoodReady(NeonWorldStreamer streamer, Vector3 position, float reach = float.PositiveInfinity)
    {
        if (streamer == null || !streamer.isActiveAndEnabled) return false;
        if (NeonSuzukaSite.Contains(position))
        {
            if (!NeonSuzukaRuntime.EnsureAvailable() || NeonSuzukaRuntime.Instance == null || !NeonSuzukaRuntime.Instance.Ready) return false;
            if (position.x > -NeonWorldStreamer.WorldMin) return true;
        }
        Vector2Int cell = NeonWorldStreamer.Cell(position);
        for (int z = cell.y - 1; z <= cell.y + 1; z++) for (int x = cell.x - 1; x <= cell.x + 1; x++)
        {
            if (x < 0 || z < 0 || x >= 10 || z >= 10 || !NeonWorldBounds.StreamsChunk(x, z)) continue;
            if (!float.IsPositiveInfinity(reach))
            {
                float x0 = NeonWorldStreamer.WorldMin + x * NeonWorldStreamer.ChunkSize, z0 = NeonWorldStreamer.WorldMin + z * NeonWorldStreamer.ChunkSize;
                float dx = position.x - Mathf.Clamp(position.x, x0, x0 + NeonWorldStreamer.ChunkSize);
                float dz = position.z - Mathf.Clamp(position.z, z0, z0 + NeonWorldStreamer.ChunkSize);
                if (dx * dx + dz * dz > reach * reach) continue;
            }
            Transform chunk = streamer.transform.Find($"Chunk {x:D2}-{z:D2}");
            if (chunk == null || !chunk.gameObject.activeInHierarchy) return false;
        }
        return true;
    }

    private bool SafeTravelSurface(NeonFastTravelPoints.Point point, Rigidbody body, out Vector3 spawn)
    {
        return SafeTravelPose(point, body, out spawn, out _);
    }

    private bool SafeTravelPose(NeonFastTravelPoints.Point point, Rigidbody body, out Vector3 spawn, out Quaternion rotation)
    {
        spawn = point.Position;
        rotation = Quaternion.Euler(0f, point.Heading, 0f);
        var contacts = new List<Vector3>(4);
        Vector3 normal = Vector3.zero;
        foreach (float x in new[] { -.8f, .8f }) foreach (float z in new[] { -1.4f, 1.4f })
        {
            Vector3 sample = point.Position + rotation * new Vector3(x, 0f, z);
            RaycastHit[] hits = Physics.RaycastAll(sample + Vector3.up * 6f, Vector3.down, 12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue; RaycastHit ground = default; bool found = false;
            foreach (var hit in hits)
            {
                if (hit.collider == null || hit.collider.attachedRigidbody == body || hit.collider.transform.IsChildOf(car.transform)) continue;
                // Choose asphalt near the authored elevation, not an overpass,
                // pavement, building roof or a vehicle parked above the lane.
                if (!NeonRoadFastTravel.IsRoadSurface(hit.collider)) continue;
                float delta = Mathf.Abs(hit.point.y - (point.Position.y - .8f));
                if (delta <= 2f && delta < nearest) { nearest = delta; ground = hit; found = true; }
            }
            if (!found || ground.normal.y < .85f) return false;
            contacts.Add(ground.point); normal += ground.normal;
        }
        normal.Normalize();
        Vector3 surface = Vector3.zero;
        foreach (Vector3 contact in contacts) surface += contact * .25f;
        foreach (Vector3 contact in contacts)
            if (Mathf.Abs(Vector3.Dot(contact - surface, normal)) > .2f) return false;
        rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(rotation * Vector3.forward, normal), normal);
        spawn = surface + normal * .8f;
        Collider[] hitsInBox = Physics.OverlapBox(surface + normal * 1.25f,
            new Vector3(1.25f, .95f, 2.6f), rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (Collider hit in hitsInBox)
            if (hit != null && hit.attachedRigidbody != body && !hit.transform.IsChildOf(car.transform)) return false;
        return true;
    }

    private IEnumerator Travel(NeonFastTravelPoints.Point point)
    {
        RestoreMapSceneRendering();
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        Rigidbody body = car != null ? car.GetComponent<Rigidbody>() : null;
        if (!CanFastTravel || !point.Unlocked || body == null || body.isKinematic || streamer == null ||
            !streamer.isActiveAndEnabled || streamer.player != car.transform)
        { travelNotice = "Schnellreise momentan nicht verfügbar."; yield break; }
        traveling = true; TransitionActive = true; travelFade = 0f; travelNotice = "Ziel wird geladen …";
        recoveryTimedOut = false; abortRequested = false; recoveryMenu = null;
        recoveryScheduled = false; travelStreamer = streamer; travelBody = body; travelAnchor = null;
        car.ClearDriverInput();
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        Vector3 originalPosition = body.position; Quaternion originalRotation = body.rotation;
        RigidbodyConstraints originalConstraints = body.constraints;
        RigidbodyInterpolation originalInterpolation = body.interpolation;
        travelOrigin = originalPosition; travelOriginRotation = originalRotation; travelOriginConstraints = originalConstraints;
        bool completed = false;
        float travelStarted = Time.realtimeSinceStartup, streamSeconds = 0f, prepareSeconds = 0f, settleSeconds = 0f, poseSeconds = 0f, fadeOutSeconds = 0f, closeSeconds = 0f;
        Camera coveredCamera = null; int coveredMask = 0;
        void Uncover() { if (coveredCamera != null) coveredCamera.cullingMask = coveredMask; coveredCamera = null; }
        try
        {
        // An interpolated Transform can still expose the previous physics pose
        // after teleporting while the map has Time.timeScale == 0. The loading
        // gate prepares the gameplay camera from this Transform, so keep the
        // frozen body and its visible pose identical throughout the transition.
        body.interpolation = RigidbodyInterpolation.None;
        body.isKinematic = true;
        while (travelFade < 1f) { travelFade = Mathf.Min(1f, travelFade + Time.unscaledDeltaTime / .3f); yield return null; }
        float fadedOut = Time.realtimeSinceStartup; fadeOutSeconds = fadedOut - travelStarted;
        var anchor = new GameObject("Fast travel streaming anchor");
        travelAnchor = anchor;
        anchor.transform.SetPositionAndRotation(point.Position, Quaternion.Euler(0f, point.Heading, 0f)); streamer.player = anchor.transform;
        // The screen is opaque now: skip drawing the old surroundings and let
        // the streamer build the destination at full speed (not one slice per
        // frame as while driving).
        coveredCamera = Camera.main;
        if (coveredCamera != null) { coveredMask = coveredCamera.cullingMask; coveredCamera.cullingMask = 0; }
        streamer.CoveredBurst = !SlicedTravelStreaming;
        yield return null; // Show black before constructing destination chunks.
        float streamStarted = Time.realtimeSinceStartup, timeout = streamStarted + 60f;
        float reach = SlicedTravelStreaming ? float.PositiveInfinity : TravelReach;
        while (!NeighborhoodReady(streamer, point.Position, reach) && Time.realtimeSinceStartup < timeout) yield return null;
        streamSeconds = Time.realtimeSinceStartup - streamStarted;
        streamer.CoveredBurst = false; Uncover();
        yield return null; Physics.SyncTransforms();
        float streamed = Time.realtimeSinceStartup;
        Vector3 destination = default;
        Quaternion destinationRotation = Quaternion.Euler(0f, point.Heading, 0f);
        bool success = NeighborhoodReady(streamer, point.Position, reach) && SafeTravelPose(point, body, out destination, out destinationRotation);
        if (success && !Application.isBatchMode)
        {
            // Move the still-frozen body before preparing the final camera view.
            body.position = destination; body.rotation = destinationRotation;
            body.transform.SetPositionAndRotation(destination, destinationRotation);
            Physics.SyncTransforms();
            travelNotice = "Umgebung am Ziel wird vorbereitet …";
            float prepareStarted = Time.realtimeSinceStartup;
            poseSeconds = prepareStarted - streamed;
            yield return NeonWorldLoading.Prepare(point.Position, reach);
            prepareSeconds = Time.realtimeSinceStartup - prepareStarted;
            success = NeonWorldLoading.Succeeded;
        }
        if (success)
        {
            body.position = destination; body.rotation = destinationRotation;
            body.transform.SetPositionAndRotation(body.position, body.rotation);
            Physics.SyncTransforms(); body.isKinematic = false; body.constraints = originalConstraints;
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.WakeUp();
            if (car.wheels != null) foreach (var wheel in car.wheels) if (wheel != null && wheel.collider != null)
            { wheel.collider.motorTorque = 0f; wheel.collider.brakeTorque = 3000f; wheel.collider.steerAngle = 0f; }
            Time.timeScale = savedTimeScale;
            float settleStarted = Time.realtimeSinceStartup;
            float deadline = settleStarted + 8f, stableSince = -1f;
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForFixedUpdate();
                int grounded = 0;
                if (car.wheels != null) foreach (var wheel in car.wheels)
                    if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) grounded++;
                bool stable = grounded >= 3 && body.linearVelocity.magnitude < 1f && body.angularVelocity.magnitude < .5f && Vector3.Dot(body.transform.up, destinationRotation * Vector3.up) > .95f;
                if (!stable) stableSince = -1f;
                else if (stableSince < 0f) stableSince = Time.realtimeSinceStartup;
                else if (Time.realtimeSinceStartup - stableSince >= .4f) break;
            }
            success = stableSince >= 0f && Time.realtimeSinceStartup - stableSince >= .4f;
            settleSeconds = Time.realtimeSinceStartup - settleStarted;
            Time.timeScale = 0f;
            if (!success) body.isKinematic = true;
        }
        if (!success)
        {
            travelNotice = "Ziel nicht sicher – Rückkehr wird geladen …";
            anchor.transform.SetPositionAndRotation(originalPosition, originalRotation);
            float recoveryDeadline = Time.realtimeSinceStartup + 60f;
            while (!NeighborhoodReady(streamer, originalPosition))
            {
                if (Time.realtimeSinceStartup >= recoveryDeadline)
                { travelNotice = "Rückkehr wartet auf Welt-Streaming."; recoveryTimedOut = true; }
                yield return null;
            }
            yield return null;
            if (!Application.isBatchMode)
            {
                body.position = originalPosition; body.rotation = originalRotation;
                body.transform.SetPositionAndRotation(originalPosition, originalRotation);
                Physics.SyncTransforms();
                yield return NeonWorldLoading.Prepare(originalPosition);
                if (!NeonWorldLoading.Succeeded)
                {
                    AbortToMainMenu(this, anchor, savedTimeScale);
                    completed = true; yield break;
                }
            }
            body.position = originalPosition; body.rotation = originalRotation;
            body.transform.SetPositionAndRotation(originalPosition, originalRotation); Physics.SyncTransforms();
            body.isKinematic = false; body.constraints = originalConstraints;
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.WakeUp();
        }
        streamer.player = car.transform; Destroy(anchor);
        if (car.wheels != null) foreach (var wheel in car.wheels) if (wheel != null && wheel.collider != null)
        { wheel.collider.motorTorque = 0f; wheel.collider.brakeTorque = 0f; }
        if (!success) { traveling = false; TransitionActive = false; completed = true; travelNotice = "Schnellreise abgebrochen: Ziel nicht sicher."; yield break; }
        float closing = Time.realtimeSinceStartup;
        ClearWaypoint();
        CloseMap();
        // Camera gets a LateUpdate at the destination while controls remain held.
        car.enabled = false; yield return null;
        while (travelFade > 0f) { travelFade = Mathf.Max(0f, travelFade - Time.unscaledDeltaTime / .3f); yield return null; }
        car.enabled = true;
        closeSeconds = Time.realtimeSinceStartup - closing;
        LastTravelSeconds = Time.realtimeSinceStartup - travelStarted;
        Debug.Log($"FAST TRAVEL TIMING: target={point.Id}; total={LastTravelSeconds:F2}s; stream={streamSeconds:F2}s; prepare={prepareSeconds:F2}s; settle={settleSeconds:F2}s; fadeOut={fadeOutSeconds:F2}s; pose={poseSeconds:F2}s; close={closeSeconds:F2}s; burst={!SlicedTravelStreaming}");
        traveling = false; TransitionActive = false; completed = true; travelNotice = null; NeonSaveSystem.RequestAutosave();
        if (point.Id == NeonFastTravelPoints.SuzukaId)
            FindFirstObjectByType<NeonSuzukaLapTimer>()?.OpenRaceMenu();
        else if (point.Id == "raceway")
            car.GetComponent<NeonRidgeSession>()?.OpenFastTravelEntrance();
        else if (point.Id == "neon_ring")
            car.GetComponent<NeonRingSession>()?.OpenFastTravelEntrance();
        }
        finally
        {
            if (streamer != null) streamer.CoveredBurst = false;
            Uncover();
            if (body != null) body.interpolation = originalInterpolation;
            if (!completed) BeginInterruptedRecovery();
        }
    }

    // Wall time of the last completed fast travel (fade out to fade in).
    internal static float LastTravelSeconds { get; private set; }
    // Diagnostic comparison only: the previous one-slice-per-frame streaming.
    private static bool SlicedTravelStreaming =>
        System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-fasttravel-sliced") >= 0;

    private void BeginInterruptedRecovery()
    {
        if (recoveryScheduled || !traveling || travelBody == null) return;
        recoveryScheduled = true;
        var helper = new GameObject("Fast travel recovery").AddComponent<NeonFastTravelRecovery>();
        helper.Begin(this, travelStreamer, travelBody, travelAnchor, travelOrigin, travelOriginRotation, travelOriginConstraints, savedTimeScale);
    }

    internal void CompleteInterruptedRecovery()
    {
        traveling = false; TransitionActive = false; travelNotice = null;
        if (IsOpen) CloseMap();
        else { if (car != null) car.enabled = true; Time.timeScale = savedTimeScale; Input.ResetInputAxes(); }
    }

    // This exit deliberately discards unsaved progress. Never re-enable the car
    // or save while the world underneath it is unavailable.
    internal static void AbortToMainMenu(NeonWorldMap map, GameObject anchor, float resumeTimeScale)
    {
        if (map != null)
        {
            map.traveling = false; map.recoveryScheduled = true;
            // Scene destruction must not resume the suspended vehicle.
            map.IsOpen = false; map.suspended.Clear();
        }
        TransitionActive = false;
        if (NeonSaveSystem.Instance != null) NeonSaveSystem.Instance.EndSession();
        NeonStartMenu.ContinueAfterReload = false;
        if (anchor != null) Destroy(anchor);
        Time.timeScale = resumeTimeScale > 0f ? resumeTimeScale : 1f;
        AudioListener.pause = false;
        Input.ResetInputAxes();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    internal static void EndRecoveryWithoutMap() { TransitionActive = false; }

    private bool IsCircuitWaypoint(Vector3 entrance) => HasWaypoint && (Waypoint - Position(entrance)).sqrMagnitude < 1f;

    private void RouteToCircuit(Vector3 entrance)
    {
        WaypointLevel = NeonGpsRoute.TargetLevel.Ground;
        fastTravelMode = false;
        selectedTravelPoint = -1;
        selectedRoadTravelPoint = null;
        roadTravelClick = null;
        travelNotice = null;
        SetWaypoint(Position(entrance));
    }

    public void SetWaypoint(Vector2 worldXZ)
    {
        ApplyWaypoint(worldXZ, true);
    }
    internal void SetLateShiftWaypoint(Vector3 point)
    {
        WaypointLevel = NeonGpsRoute.TargetLevel.Ground;
        SetWaypoint(new Vector2(point.x, point.z));
    }
    internal void RouteToDestination(NeonDestinations.Site site)
    {
        WaypointLevel = NeonGpsRoute.TargetLevel.Ground;
        SetWaypoint(site.GpsTarget);
    }

    internal void RestoreOnlineWaypoint(NeonSaveSystem.OnlineCheckpoint checkpoint)
    {
        WaypointLevel = (NeonGpsRoute.TargetLevel)checkpoint.waypointLevel;
        if (checkpoint.hasWaypoint) ApplyWaypoint(checkpoint.waypoint, false);
        else ApplyClearWaypoint(false);
    }
    private void ApplyWaypoint(Vector2 worldXZ, bool requestSave, bool firstDrive = false)
    {
        MissionWaypoint = false;
        FirstDriveWaypoint = firstDrive;
        Rect bounds = NeonSuzukaSite.MapBounds;
        Waypoint = new Vector2(Mathf.Clamp(worldXZ.x, bounds.xMin, bounds.xMax), Mathf.Clamp(worldXZ.y, bounds.yMin, bounds.yMax));
        HasWaypoint = true;
        RefreshRoute();
        if (requestSave) NeonSaveSystem.RequestAutosave();
    }

    public void ClearWaypoint() { ApplyClearWaypoint(true); }
    private void ApplyClearWaypoint(bool requestSave)
    {
        MissionWaypoint = false;
        FirstDriveWaypoint = false;
        if (!HasWaypoint) return;
        HasWaypoint = false;
        routeAvailable = false;
        if (requestSave) NeonSaveSystem.RequestAutosave();
    }

    private void ClampCenter()
    {
        Rect bounds = NeonSuzukaSite.MapBounds;
        center.x = Mathf.Clamp(center.x, bounds.xMin, bounds.xMax); center.y = Mathf.Clamp(center.y, bounds.yMin, bounds.yMax);
    }

    private void FocusRaceway(bool showRing = false)
    {
        focusRing = showRing;
        zoomAnimating = false; visibleCategories[(int)NeonMapCategory.Race] = true;
        center = Position(showRing ? NeonRingCircuit.Entrance : NeonRidgeEntrance.Center);
        if (showRing)
        {
            Vector2 min = center, max = center;
            foreach (Vector3 point in NeonRingCircuit.Centerline) { min = Vector2.Min(min, Position(point)); max = Vector2.Max(max, Position(point)); }
            foreach (Vector3 point in NeonRingCircuit.AccessLine) { min = Vector2.Min(min, Position(point)); max = Vector2.Max(max, Position(point)); }
            Rect viewport = LargeMapViewport(LargeMapPanel(), out _);
            center = (min + max) * .5f;
            worldSpan = Mathf.Max(max.x - min.x, (max.y - min.y) * viewport.width / Mathf.Max(40f, viewport.height)) * 1.25f;
        }
        ClampCenter();
    }

    private void FocusSuzuka()
    {
        zoomAnimating = false; visibleCategories[(int)NeonMapCategory.Race] = true;
        Rect bounds = NeonSuzukaSite.Bounds;
        Rect viewport = LargeMapViewport(LargeMapPanel(), out _);
        center = bounds.center;
        worldSpan = Mathf.Max(bounds.width, bounds.height * viewport.width / Mathf.Max(40f, viewport.height)) * 1.15f;
        ClampCenter();
    }

    private static readonly Color HighwayMapColor = new Color(.39f, .66f, .99f);
    private static readonly Color EastLinkMapColor = new Color(.76f, .85f, .95f);
    private static readonly Color CircuitMapColor = new Color(1f, .72f, .34f);
    private static readonly Color RouteMapColor = new Color(.17f, .94f, 1f);
    private readonly Vector3[] corridorDrawLine = new Vector3[2];

    private void DrawMap(Rect viewport, Vector2 mapCenter, float span, bool large)
    {
        if (large && DrawMapLook(viewport, mapCenter, span))
        {
            DrawPoliceZones(viewport, mapCenter, span, true);
            // Markers always follow the cartography, the route and the names.
            DrawUnifiedMarkers(viewport);
            DrawNightHeatMarkers(viewport);
            DrawPoliceIcons(viewport, mapCenter, span, true);
            DrawVehicle(viewport, mapCenter, span, true);
            DrawMarkerHover(viewport);
            return;
        }
        if (!large) EnsureMiniTextures();
        bool overview = large && span > 5200f;
        GUI.color = large ? new Color(.037f, .065f, .082f, 1f) : Color.white;
        GUI.DrawTexture(viewport, large ? Texture2D.whiteTexture : miniDisc); GUI.color = Color.white;
        if (Event.current.type == EventType.Repaint)
        {
            float radius = span * (large ? Mathf.Max(1f, viewport.height / viewport.width) : 1.5f) * .75f;
            Rect world = Rect.MinMaxRect(mapCenter.x - radius, mapCenter.y - radius, mapCenter.x + radius, mapCenter.y + radius);
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
            GL.modelview = Matrix4x4.identity;
            bool planned = PlanReady;
            bool hasCartography = !planned && DrawCartography(viewport, mapCenter, span, large);
            if (!planned && !hasCartography && terrainTexture != null)
            {
                cartographyUvBounds = new Rect(-5000, -5000, 10000, 10000);
                material.SetTexture("_BaseMap", terrainTexture);
                if (material.SetPass(0))
                {
                    GL.Begin(GL.TRIANGLES);
                    GL.Color(overview ? new Color(.72f, .85f, .87f) : Color.white);
                    float extent = -NeonOpenWorldRoads.WorldMin;
                    Vector2 a = new Vector2(-extent, -extent), b = new Vector2(-extent, extent);
                    Vector2 c = new Vector2(extent, extent), d = new Vector2(extent, -extent);
                    DrawSurfaceTriangle(a, b, c, viewport, mapCenter, span, large, true);
                    DrawSurfaceTriangle(a, c, d, viewport, mapCenter, span, large, true);
                    GL.End();
                }
            }
            material.SetTexture("_BaseMap", Texture2D.whiteTexture);
            if (!material.SetPass(0)) { GL.PopMatrix(); drawFailed = true; if (IsOpen) CloseMap(); Debug.LogError("World map shader pass unavailable"); return; }
            GL.Begin(GL.TRIANGLES);
            if (planned) DrawMasterPlan(viewport, mapCenter, span, large, world);
            else if (!hasCartography)
            {
            // These bounds and footprints come from the same city generator as
            // the streamed world; no invented district shapes or landmarks.
            if (!overview && terrainTexture == null)
            {
                GL.Color(new Color(.16f, .20f, .20f, 1f));
                DrawWorldRect(Rect.MinMaxRect(-1000f, -1000f, 1000f, 1000f), viewport, mapCenter, span, large, world);
            }
            if (span < 1800f)
            {
                GL.Color(new Color(.30f, .33f, .31f, 1f));
                foreach (var site in citySites)
                    DrawWorldRect(new Rect(site.center.x - site.width * .5f, site.center.y - site.depth * .5f, site.width, site.depth), viewport, mapCenter, span, large, world);
            }
            // Keep the local network legible in the overview without competing
            // with the east link, motorway or active route.
            for (int pass = overview ? 1 : 0; pass < 2; pass++) foreach (Rect road in geometry.Rectangles)
            {
                float thin = Mathf.Min(road.width, road.height);
                bool regional = Mathf.Max(road.width, road.height) >= 700f;
                float pixels = overview ? (regional ? 1.4f : 1.2f) : 2.2f;
                float width = Mathf.Max(thin, pixels * span / viewport.width);
                if (pass == 0) width += 2f * span / viewport.width;
                bool vertical = road.height > road.width;
                Rect visibleRoad = vertical
                    ? Rect.MinMaxRect(road.center.x - width * .5f, road.yMin, road.center.x + width * .5f, road.yMax)
                    : Rect.MinMaxRect(road.xMin, road.center.y - width * .5f, road.xMax, road.center.y + width * .5f);
                GL.Color(pass == 0 ? new Color(.12f, .20f, .23f) : overview
                    ? (regional ? new Color(.25f, .34f, .37f) : new Color(.33f, .42f, .44f))
                    : thin >= 18f ? new Color(.69f, .71f, .65f) : new Color(.53f, .58f, .55f));
                DrawWorldRect(visibleRoad, viewport, mapCenter, span, large, world);
            }
            GL.Color(new Color(.58f, .63f, .59f, 1f));
            for (int i = 0; !overview && i + 2 < geometry.Triangles.Count; i += 3)
            {
                Vector2 a = geometry.Triangles[i], b = geometry.Triangles[i + 1], c = geometry.Triangles[i + 2];
                if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < world.xMin || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > world.xMax ||
                    Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < world.yMin || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > world.yMax) continue;
                DrawSurfaceTriangle(a, b, c, viewport, mapCenter, span, large);
            }
            float ordinaryWidth = overview ? 1.4f * span / viewport.width : 0f;
            GL.Color(overview ? new Color(.35f, .44f, .46f) : new Color(.58f, .63f, .59f));
            foreach (var road in NeonPhase5AIntegration.PilotNetwork.Roads) DrawRoadLine(road.Centerline, Mathf.Max(road.Width, ordinaryWidth), viewport, mapCenter, span, large, world);
            foreach (var road in NeonPhase5A3ResidentialRoads.Network.Roads) DrawRoadLine(road.Centerline, Mathf.Max(road.Width, ordinaryWidth), viewport, mapCenter, span, large, world);
            foreach (var site in NeonDestinations.All)
            {
                float half = site.EntryHalfWidth;
                DrawWorldRect(Rect.MinMaxRect(site.Origin.x - half, site.Origin.z, site.Origin.x + half,
                    site.Origin.z + site.EntryEnd), viewport, mapCenter, span, large, world);
            }
            GL.Color(overview ? new Color(.40f, .49f, .51f) : new Color(.72f, .70f, .61f));
            foreach (var road in NeonPhase5A2RegionalRoads.Roads)
                if (!NeonEastLink.IsConnector(road.Id)) DrawRoadLine(road.Centerline, Mathf.Max(NeonPhase5A2RegionalRoads.Width, ordinaryWidth), viewport, mapCenter, span, large, world);
            DrawRoadLine(NeonPhase5A3MountainRoad.Centerline, Mathf.Max(NeonPhase5A3MountainRoad.Width, ordinaryWidth), viewport, mapCenter, span, large, world);
            float metresPerPixel = span / viewport.width;
            float corridorWidth = Mathf.Max(NeonOpenWorldRoads.RoadWidth, overview ? 2.8f * metresPerPixel : 0f);
            GL.Color(EastLinkMapColor);
            foreach (var leg in NeonEastLink.Straights)
            {
                corridorDrawLine[0] = leg.Point(leg.Start);
                corridorDrawLine[1] = leg.Point(leg.End);
                DrawRoadLine(corridorDrawLine, corridorWidth, viewport, mapCenter, span, large, world);
            }
            foreach (var road in NeonPhase5A2RegionalRoads.Roads)
                if (NeonEastLink.IsConnector(road.Id)) DrawRoadLine(road.Centerline, corridorWidth, viewport, mapCenter, span, large, world);
            DrawRoadLine(NeonRingCircuit.AccessLine, Mathf.Max(10f, overview ? 2f * metresPerPixel : 0f), viewport, mapCenter, span, large, world);
            DrawRoadLine(NeonSuzukaCircuit.AccessLine, Mathf.Max(10f, overview ? 2f * metresPerPixel : 0f), viewport, mapCenter, span, large, world);
            GL.Color(CircuitMapColor);
            DrawRoadLine(NeonRingCircuit.Centerline, Mathf.Max(13f, large ? 2.6f * metresPerPixel : 0f), viewport, mapCenter, span, large, world);
            DrawRoadLine(NeonSuzukaCircuit.Centerline, Mathf.Max(13f, large ? 2.6f * metresPerPixel : 0f), viewport, mapCenter, span, large, world);
            GL.Color(HighwayMapColor);
            DrawHighway(viewport, mapCenter, span, large, world);
            }
            if (hasCartography && overview)
            {
                // At world scale individual roofs fall below an overview texel.
                // Draw footprints from the same deterministic city generator.
                float minSize = span / viewport.width * 1.1f;
                GL.Color(new Color(.44f, .49f, .49f));
                foreach (var site in citySites)
                {
                    float w = Mathf.Max(site.width, minSize), h = Mathf.Max(site.depth, minSize);
                    DrawWorldRect(new Rect(site.center.x - w * .5f, site.center.y - h * .5f, w, h), viewport, mapCenter, span, large, world);
                }
            }
            if (hasCartography) DrawCartographicRoads(viewport, mapCenter, span, large, world);
            if (HasWaypoint && routeAvailable)
            {
                GL.Color(MapStyle.routeColor);
                if (planned) DrawPlanRoute(viewport, mapCenter, span, large, world);
                else DrawRoute(viewport, mapCenter, span, large);
            }
            GL.End(); GL.PopMatrix();
        }
        DrawPoliceZones(viewport, mapCenter, span, large);
        if (large && PlanReady) DrawPlanLabels(viewport, mapCenter, span);
        else if (overview) DrawOverviewLabels(viewport, mapCenter, span);
        if (large)
        {
            DrawUnifiedMarkers(viewport);
            DrawNightHeatMarkers(viewport);
        }
        else
        {
            DrawMiniPlaces(viewport, mapCenter, span);
        }
        DrawPoliceIcons(viewport, mapCenter, span, large);
        if (!large) GUI.DrawTexture(viewport, miniFrame);
        DrawVehicle(viewport, mapCenter, span, large);
    }

    private Vector2 Project(Vector2 world, Rect viewport, Vector2 mapCenter, float span, bool large)
    {
        if (large) return WorldToScreen(world, viewport, mapCenter, span);
        Vector2 d = world - mapCenter;
        float s = miniSin, c = miniCos;
        float scale = viewport.width / span;
        return viewport.center + new Vector2((d.x * c - d.y * s) * scale, -(d.x * s + d.y * c) * scale);
    }

    private void DrawWorldRect(Rect rect, Rect viewport, Vector2 centerWorld, float span, bool large, Rect bounds)
    {
        float x0 = Mathf.Max(rect.xMin, bounds.xMin), x1 = Mathf.Min(rect.xMax, bounds.xMax);
        float y0 = Mathf.Max(rect.yMin, bounds.yMin), y1 = Mathf.Min(rect.yMax, bounds.yMax);
        if (x1 <= x0 || y1 <= y0) return;
        Vector2 a = new Vector2(x0, y0), b = new Vector2(x0, y1), c = new Vector2(x1, y1), d = new Vector2(x1, y0);
        DrawSurfaceTriangle(a, b, c, viewport, centerWorld, span, large);
        DrawSurfaceTriangle(a, c, d, viewport, centerWorld, span, large);
    }

    // Clip in screen space against a rectangle or a 32-sided circular mask.
    // This keeps roads and future route geometry inside the actual map frame.
    private void DrawSurfaceTriangle(Vector2 a, Vector2 b, Vector2 c, Rect viewport, Vector2 centerWorld, float span, bool large, bool textured = false)
    {
        screenClipA[0] = Project(a, viewport, centerWorld, span, large);
        screenClipA[1] = Project(b, viewport, centerWorld, span, large);
        screenClipA[2] = Project(c, viewport, centerWorld, span, large);
        float minX = Mathf.Min(screenClipA[0].x, Mathf.Min(screenClipA[1].x, screenClipA[2].x));
        float maxX = Mathf.Max(screenClipA[0].x, Mathf.Max(screenClipA[1].x, screenClipA[2].x));
        float minY = Mathf.Min(screenClipA[0].y, Mathf.Min(screenClipA[1].y, screenClipA[2].y));
        float maxY = Mathf.Max(screenClipA[0].y, Mathf.Max(screenClipA[1].y, screenClipA[2].y));
        if (maxX < viewport.xMin || minX > viewport.xMax || maxY < viewport.yMin || minY > viewport.yMax) return;
        Vector2 center = viewport.center;
        float radiusSquared = miniClipRadius * miniClipRadius;
        bool fullyInside = large
            ? minX >= viewport.xMin && maxX <= viewport.xMax && minY >= viewport.yMin && maxY <= viewport.yMax
            : (screenClipA[0] - center).sqrMagnitude <= radiusSquared &&
              (screenClipA[1] - center).sqrMagnitude <= radiusSquared &&
              (screenClipA[2] - center).sqrMagnitude <= radiusSquared;
        int count = 3, sides = fullyInside ? 0 : large ? 4 : MiniClipSides;
        Vector2[] src = screenClipA, dst = screenClipB;
        for (int side = 0; side < sides && count > 0; side++)
        {
            Vector2 normal;
            float limit;
            if (large)
            {
                switch (side)
                {
                    case 0: normal = Vector2.right; limit = viewport.xMax; break;
                    case 1: normal = Vector2.left; limit = -viewport.xMin; break;
                    case 2: normal = Vector2.up; limit = viewport.yMax; break;
                    default: normal = Vector2.down; limit = -viewport.yMin; break;
                }
            }
            else
            {
                normal = MiniClipNormals[side];
                limit = Vector2.Dot(center, normal) + miniClipRadius;
            }
            int n = 0; Vector2 previous = src[count - 1]; float pv = limit - Vector2.Dot(previous, normal);
            for (int i = 0; i < count; i++)
            {
                Vector2 current = src[i]; float cv = limit - Vector2.Dot(current, normal);
                if ((cv >= 0f) != (pv >= 0f)) dst[n++] = Vector2.Lerp(previous, current, pv / (pv - cv));
                if (cv >= 0f) dst[n++] = current;
                previous = current; pv = cv;
            }
            count = n; var swap = src; src = dst; dst = swap;
        }
        for (int i = 1; i + 1 < count; i++)
        { MapVertex(src[0], viewport, centerWorld, span, large, textured); MapVertex(src[i], viewport, centerWorld, span, large, textured); MapVertex(src[i + 1], viewport, centerWorld, span, large, textured); }
    }

    private void MapVertex(Vector2 p, Rect viewport, Vector2 centerWorld, float span, bool large, bool textured)
    {
        if (textured)
        {
            float scale = span / viewport.width;
            Vector2 d = (p - viewport.center) * scale;
            Vector2 world;
            if (large) world = centerWorld + new Vector2(d.x, -d.y);
            else
            {
                float s = miniSin, c = miniCos;
                world = centerWorld + new Vector2(c * d.x - s * d.y, -s * d.x - c * d.y);
            }
            GL.TexCoord2((world.x - cartographyUvBounds.xMin) / cartographyUvBounds.width, (world.y - cartographyUvBounds.yMin) / cartographyUvBounds.height);
        }
        GL.Vertex3(p.x, p.y, 0f);
    }

    private static Vector2[] BuildMiniClipNormals()
    {
        var normals = new Vector2[MiniClipSides];
        for (int i = 0; i < normals.Length; i++)
        {
            float angle = (i + .5f) * Mathf.PI * 2f / normals.Length;
            normals[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        return normals;
    }

    private void DrawRoadLine(IReadOnlyList<Vector3> points, float width, Rect viewport, Vector2 centerWorld, float span, bool large, Rect bounds)
    {
        for (int i = 1; i < points.Count; i++)
        {
            Vector2 a = Position(points[i - 1]), b = Position(points[i]);
            if (Mathf.Max(a.x, b.x) + width < bounds.xMin || Mathf.Min(a.x, b.x) - width > bounds.xMax ||
                Mathf.Max(a.y, b.y) + width < bounds.yMin || Mathf.Min(a.y, b.y) - width > bounds.yMax) continue;
            Vector2 direction = b - a;
            if (direction.sqrMagnitude < .001f) continue;
            direction.Normalize(); Vector2 n = new Vector2(-direction.y, direction.x) * width * .5f;
            DrawSurfaceTriangle(a + n, b + n, b - n, viewport, centerWorld, span, large);
            DrawSurfaceTriangle(a + n, b - n, a - n, viewport, centerWorld, span, large);
        }
    }

    private void DrawRoute(Rect viewport, Vector2 centerWorld, float span, bool large)
    {
        var route = gps.Points;
        float halfWidth = span / viewport.width * .5f * (large ? MapStyle.routeOverviewPixels : MapStyle.routeMinimapPixels);
        Rect visibleWorld = MapVisibleWorldBounds(viewport, centerWorld, span, large);
        var ranges=RouteRanges();
        for(int block=0;block<ranges.BlockCount;block++)
        {
        if(!RouteBlockCullBypass&&!ranges.Visible(block,halfWidth,visibleWorld))continue;
        for (int i = Mathf.Max(1,ranges.First(block)); i < ranges.End(block); i++)
        {
            Vector2 a = route[i - 1], b = route[i];
            // An enclosing stroke box also retains crossings with both ends outside.
            if (!NeonMapDrawSpatialIndex.StrokeOverlaps(a, b, halfWidth, visibleWorld)) continue;
            Vector2 direction = b - a;
            if (direction.sqrMagnitude < .001f) continue;
            if (mapDrawDiagnosticActive) LastMinimapRouteSegmentCandidates++;
            direction.Normalize(); Vector2 n = new Vector2(-direction.y, direction.x) * halfWidth;
            DrawSurfaceTriangle(a + n, b + n, b - n, viewport, centerWorld, span, large);
            DrawSurfaceTriangle(a + n, b - n, a - n, viewport, centerWorld, span, large);
        }
        }
        // Overlapping round joins keep curves continuous instead of leaving
        // wedge-shaped holes between adjacent segment strips.
        for(int block=0;block<ranges.BlockCount;block++)
        {
        if(!RouteBlockCullBypass&&!ranges.Visible(block,halfWidth,visibleWorld))continue;
        for (int i = ranges.First(block); i < ranges.End(block); i++)
        {
            Vector2 p = route[i];
            if (!NeonMapDrawSpatialIndex.JoinOverlaps(p, halfWidth, visibleWorld)) continue;
            if (mapDrawDiagnosticActive) LastMinimapRouteJoinCandidates++;
            for (int side = 0; side < 8; side++)
            {
                DrawSurfaceTriangle(p, p + routeJoinDirections[side] * halfWidth,
                    p + routeJoinDirections[side+1] * halfWidth, viewport, centerWorld, span, large);
            }
        }
        }
    }

    private void DrawHighway(Rect viewport, Vector2 centerWorld, float span, bool large, Rect bounds)
    {
        if (bounds.yMax < 2120f || bounds.yMin > 2880f) return;
        foreach (var road in geometry.AdditionalRoads)
        {
            if (road.Layer != NeonPhase5A3RoadGraph.Layer.Motorway) continue;
            bool main = !road.Id.Contains(":ramp:");
            float minimum = large && span > 5200f ? (main ? 2.4f : 1f) * span / viewport.width : 0f;
            DrawRoadLine(road.Centerline, Mathf.Max(road.Width, minimum), viewport, centerWorld, span, large, bounds);
        }
    }

    private void DrawOverviewLabels(Rect viewport, Vector2 mapCenter, float span)
    {
        Caption(new Vector2(-320, 450), "INNENSTADT", NeonGarageMenuTheme.Ink);
        Color highwayLabel = new Color(.64f, .82f, 1f);
        Caption(new Vector2(-3300, 2720), "A7", highwayLabel);
        Caption(new Vector2(-2000, 2720), NeonEastLink.WestExit, highwayLabel);
        Caption(new Vector2(1000, 2720), NeonEastLink.CityExit, highwayLabel);
        Caption(new Vector2(4000, 2720), NeonEastLink.RaceExit, highwayLabel);
        Caption(new Vector2(4000, -850), NeonEastLink.LinkName, EastLinkMapColor);
        if (visibleCategories[(int)NeonMapCategory.Race])
            Caption(Position(NeonRidgeEntrance.Center) + new Vector2(320, 260), "Neon Ridge", CircuitMapColor);

        void Caption(Vector2 world, string caption, Color color)
        {
            Vector2 screen = Project(world, viewport, mapCenter, span, true);
            float width = Mathf.Ceil(overviewLabel.CalcSize(new GUIContent(caption)).x) + 22f;
            Rect rect = new Rect(screen.x - width * .5f, screen.y - 11f, width, 22f);
            if (!viewport.Contains(rect.min) || !viewport.Contains(rect.max)) return;
            NeonGarageMenuTheme.Fill(rect, new Color(.025f, .056f, .072f, .94f));
            Color previous = overviewLabel.normal.textColor;
            overviewLabel.normal.textColor = color;
            GUI.Label(rect, caption, overviewLabel);
            overviewLabel.normal.textColor = previous;
        }
    }


    private void EnsureMiniTextures()
    {
        if (miniDisc != null) return;
        const int size = 128;
        miniDisc = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
        miniFrame = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
        var disc = new Color32[size * size]; var frame = new Color32[size * size];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float r = new Vector2(x + .5f - size * .5f, y + .5f - size * .5f).magnitude / (size * .5f);
            byte alpha = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01((1f - r) * 64f));
            disc[y * size + x] = new Color32(13, 24, 29, alpha);
            float ring = Mathf.Clamp01((1f - r) * 64f) * Mathf.Clamp01((r - .925f) * 64f);
            frame[y * size + x] = new Color32(54, 226, 218, (byte)Mathf.RoundToInt(235f * ring));
        }
        miniDisc.SetPixels32(disc); miniDisc.Apply(false, true); miniFrame.SetPixels32(frame); miniFrame.Apply(false, true);
    }

    private void DrawClippedTriangle(Vector2 a, Vector2 b, Vector2 c, Rect bounds, Rect viewport, Vector2 mapCenter, float span)
    {
        if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < bounds.xMin || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > bounds.xMax ||
            Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < bounds.yMin || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > bounds.yMax) return;
        clipA[0] = a; clipA[1] = b; clipA[2] = c;
        int count = 3; Vector2[] src = clipA, dst = clipB;
        for (int side = 0; side < 4 && count > 0; side++)
        {
            int n = 0; Vector2 previous = src[count - 1]; float pv = ClipDistance(previous, bounds, side);
            for (int i = 0; i < count; i++)
            {
                Vector2 current = src[i]; float cv = ClipDistance(current, bounds, side);
                bool inside = cv >= 0f, previousInside = pv >= 0f;
                if (inside != previousInside) dst[n++] = Vector2.Lerp(previous, current, pv / (pv - cv));
                if (inside) dst[n++] = current;
                previous = current; pv = cv;
            }
            count = n; var swap = src; src = dst; dst = swap;
        }
        for (int i = 1; i + 1 < count; i++)
        { Vertex(src[0], viewport, mapCenter, span); Vertex(src[i], viewport, mapCenter, span); Vertex(src[i + 1], viewport, mapCenter, span); }
    }

    private static float ClipDistance(Vector2 p, Rect bounds, int side)
    {
        switch (side) { case 0: return p.x - bounds.xMin; case 1: return bounds.xMax - p.x; case 2: return p.y - bounds.yMin; default: return bounds.yMax - p.y; }
    }
    private static void Vertex(Vector2 world, Rect viewport, Vector2 mapCenter, float span)
    {
        Vector2 p = WorldToScreen(world, viewport, mapCenter, span); GL.Vertex3(p.x, p.y, 0f);
    }
    private static Vector2 WorldToScreen(Vector2 world, Rect viewport, Vector2 mapCenter, float span)
    {
        float scale = viewport.width / span;
        return new Vector2(viewport.center.x + (world.x - mapCenter.x) * scale, viewport.center.y - (world.y - mapCenter.y) * scale);
    }
    private static Vector2 ScreenToWorld(Vector2 screen, Rect viewport, Vector2 mapCenter, float span)
    {
        float scale = span / viewport.width;
        return mapCenter + new Vector2((screen.x - viewport.center.x) * scale, -(screen.y - viewport.center.y) * scale);
    }
    private static Vector2 Position(Vector3 p) => new Vector2(p.x, p.z);
    private float DistanceToTarget() => Vector2.Distance(Position(car.transform.position), Waypoint);

    private const float CircuitMarkerSize = 39f;
    private const string SuzukaMarkerName = "SUZUKA CIRCUIT";
    private static Rect MarkerInset(Rect viewport) => new Rect(viewport.x + 12f, viewport.y + 12f, viewport.width - 24f, viewport.height - 24f);

    private Rect CircuitCaption(Rect viewport, Vector2 marker, string name)
    {
        float width = Mathf.Min(ringLabel.CalcSize(new GUIContent(name)).x + 4f, viewport.width - 12f);
        float offset = CircuitMarkerSize * .5f + 5f;
        float x = marker.x + offset;
        if (x + width > viewport.xMax - 6f) x = marker.x - offset - width;
        return new Rect(Mathf.Clamp(x, viewport.xMin + 6f, viewport.xMax - width - 6f),
            Mathf.Clamp(marker.y - 17f, viewport.yMin + 6f, viewport.yMax - 40f), width, 34f);
    }

    // Minimap uses the same icon cache; its circular clipping and heading stay intact.
    private void DrawMarker(Rect viewport, Vector2 mapCenter, float span, Vector2 point, string text, bool clamp)
    {
        Vector2 p = Project(point, viewport, mapCenter, span, false);
        Vector2 d = p - viewport.center;
        if (d.magnitude > viewport.width * .40f)
        {
            if (!clamp) return;
            p = viewport.center + d * (viewport.width * .40f / Mathf.Max(.001f, d.magnitude));
        }
        GUI.DrawTexture(new Rect(p.x - 12.5f, p.y - 12.5f, 25, 25), icons.Get(text));
    }

    private void DrawVehicle(Rect viewport, Vector2 mapCenter, float span, bool large)
    {
        Vector2 p = Project(Position(car.transform.position), viewport, mapCenter, span, large);
        if (!viewport.Contains(p)) return;
        float size = large ? MapStyle.playerSize * MapScale : 30;
        if (large) DrawIcon(p, size * 2.1f, "HALO", new Color(MapStyle.playerColor.r, MapStyle.playerColor.g, MapStyle.playerColor.b, .42f));
        Vector3 heading = car.transform.forward;
        // On the rotating minimap the arrow shows the residual between the true
        // heading and the smoothed map rotation, so it never points off-road.
        float angle = large ? Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg
            : Mathf.DeltaAngle(miniHeading, Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg);
        Matrix4x4 old = GUI.matrix;
        GUIUtility.RotateAroundPivot(angle, p);
        GUI.DrawTexture(new Rect(p.x - size * .5f, p.y - size * .5f, size, size), icons.Get("PLAYER"));
        GUI.matrix = old;
    }

    private void OnDisable() { RestoreMapSceneRendering(); if (traveling) { StopAllCoroutines(); BeginInterruptedRecovery(); } else CloseMap(); }
    private void OnDestroy() { DisposeMapLook(); DisposeCartography(); DisposePoliceOverlay(); RestoreMapSceneRendering(); if (traveling) BeginInterruptedRecovery(); else CloseMap(); icons.Destroy(); if (material != null) Destroy(material); if (miniDisc != null) Destroy(miniDisc); if (miniFrame != null) Destroy(miniFrame); }
}

// This separate owner can restore the origin even if the map component is
// disabled during a transition. It never releases the car over missing chunks.
internal sealed class NeonFastTravelRecovery : MonoBehaviour
{
    private string notice = "Schnellreise unterbrochen – Rückkehr wird geladen …";
    private NeonFastTravelFailureMenu recoveryMenu;
    private NeonWorldMap map;
    private GameObject anchor;
    private float resumeTimeScale, deadline;
    private bool recoveryTimedOut, abortRequested;
    internal void Begin(NeonWorldMap map, NeonWorldStreamer streamer, Rigidbody body, GameObject anchor,
        Vector3 origin, Quaternion rotation, RigidbodyConstraints constraints, float resumeTimeScale)
    {
        this.map = map; this.anchor = anchor; this.resumeTimeScale = resumeTimeScale;
        StartCoroutine(Restore(map, streamer, body, anchor, origin, rotation, constraints));
    }
    private IEnumerator Restore(NeonWorldMap map, NeonWorldStreamer streamer, Rigidbody body, GameObject anchor,
        Vector3 origin, Quaternion rotation, RigidbodyConstraints constraints)
    {
        Time.timeScale = 0f;
        if (body != null) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.isKinematic = true; }
        if (anchor == null) anchor = new GameObject("Fast travel recovery anchor");
        this.anchor = anchor;
        anchor.transform.position = origin;
        if (streamer != null) streamer.player = anchor.transform;
        deadline = Time.realtimeSinceStartup + 60f;
        while (body != null && !NeonWorldMap.NeighborhoodReady(streamer, origin))
        {
            if (Time.realtimeSinceStartup >= deadline)
            { notice = "Rückkehr wartet auf Welt-Streaming."; recoveryTimedOut = true; }
            yield return null;
        }
        if (body != null)
        {
            yield return null;
            body.position = origin; body.rotation = rotation; body.transform.SetPositionAndRotation(origin, rotation);
            Physics.SyncTransforms(); body.isKinematic = false; body.constraints = constraints;
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.WakeUp();
            var car = body.GetComponent<PrototypeCarController>();
            if (car != null && car.wheels != null) foreach (var wheel in car.wheels)
                if (wheel != null && wheel.collider != null) { wheel.collider.motorTorque = 0f; wheel.collider.brakeTorque = 0f; }
            if (streamer != null) streamer.player = body.transform;
            if (map != null) map.CompleteInterruptedRecovery();
            else NeonWorldMap.EndRecoveryWithoutMap();
        }
        else NeonWorldMap.EndRecoveryWithoutMap();
        Destroy(anchor); Destroy(gameObject);
    }
    private void Update()
    {
        if (!abortRequested) return;
        StopAllCoroutines();
        NeonWorldMap.AbortToMainMenu(map, anchor, resumeTimeScale);
    }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        GUI.color = Color.black; GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white; GUI.Label(new Rect(24f, Screen.height - 55f, Screen.width - 48f, 30f), notice);
        if (recoveryTimedOut && (recoveryMenu ??= new NeonFastTravelFailureMenu()).Draw()) abortRequested = true;
    }
}

// Both normal and interrupted recovery use the same explicit, two-step exit.
internal sealed class NeonFastTravelFailureMenu
{
    private bool confirming;
    internal void Request() { confirming = true; }
    internal void Cancel() { confirming = false; }
    internal bool Confirm() { if (!confirming) return false; confirming = false; return true; }
    internal bool Draw()
    {
        float width = Mathf.Min(520f, Screen.width - 32f), x = (Screen.width - width) * .5f;
        float y = Mathf.Max(16f, Screen.height * .5f - 55f);
        if (!confirming)
        {
            GUI.Label(new Rect(x, y, width, 42f), "Die Welt konnte bisher nicht geladen werden. Du kannst weiter warten.");
            if (GUI.Button(new Rect(x, y + 45f, width, 38f), "Ohne Speichern zum Hauptmenü")) Request();
        }
        else
        {
            GUI.Label(new Rect(x, y, width, 42f), "Ungespeicherter Fortschritt geht verloren. Wirklich zum Hauptmenü?");
            if (GUI.Button(new Rect(x, y + 45f, width * .48f, 38f), "Weiter warten")) Cancel();
            if (GUI.Button(new Rect(x + width * .52f, y + 45f, width * .48f, 38f), "Ohne Speichern verlassen")) return Confirm();
        }
        return false;
    }
}
