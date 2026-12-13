using UnityEngine;
using UnityEngine.SceneManagement;

// The physical villa and garage share the streamed world's coordinates.
[DisallowMultipleComponent]
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody), typeof(GarageFirstPerson))]
public sealed partial class VillaGarageTransition : MonoBehaviour
{
    public bool InVilla { get; private set; }
    public Collider InteriorFloor => ActiveInteriorFloor;
    private NeonVillaGarageEntrySequence entrySequence;
    private readonly Collider[] entryHits = new Collider[128];
    private readonly Collider[] exitHits = new Collider[128];
    public bool IsEntrySequencePlaying => entrySequence != null && entrySequence.Playing;
    public bool IsDirectDrivePending { get; private set; }
    private readonly Collider[] directDoorHits = new Collider[128];
    private NeonExteriorGarageDoor directDoor;
    private VehicleNitro directNitro;
    private GarageWorkshopInteractions directWorkshop;
    private bool directDoorOwned, directControlsHeld, directCompleting;
    private bool directCarEnabled, directWalkerEnabled, directNitroEnabled, directWorkshopEnabled;
    private float directDriveStarted;
    private int directDoorOpenFrame = -1;
    private VillaInteriorEnvironment interior;
    private GarageFirstPerson walker;
    private PrototypeCarController car;
    private Rigidbody body;
    private GarageVehicleCollection collection;
    private NeonWorldStreamer streamer;
    private Transform oldStreamTarget;
    private GameObject streamingAnchor;
    private Collider exteriorFloor;
    private RigidbodyConstraints exteriorConstraints;
    private bool garageConstraintsApplied;
    private float nextTransition;
    private Vector3 previousEntryPosition;
    private bool hasPreviousEntryPosition;
    private string notice;
    private float noticeUntil;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null && car.GetComponent<VillaGarageTransition>() == null)
            car.gameObject.AddComponent<VillaGarageTransition>();
    }

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        body = GetComponent<Rigidbody>();
        walker = GetComponent<GarageFirstPerson>();
        var floor = GameObject.Find("Garage floor");
        exteriorFloor = floor != null ? floor.GetComponent<Collider>() : null;
    }

    private void Start()
    {
        collection = FindFirstObjectByType<GarageVehicleCollection>();
        streamer = FindFirstObjectByType<NeonWorldStreamer>();
    }

    private void Update()
    {
        if (InVilla && streamer != null && walker != null)
        {
            Transform target = walker.IsOnFoot ? walker.PlayerTransform : transform;
            if (target != null && streamer.player != target) streamer.player = target;
        }
        if (IsDirectDrivePending) { AdvanceDirectDrive(); return; }
        if (Time.time < nextTransition || car == null || walker == null || walker.IsOnFoot || IsEntrySequencePlaying) return;
        // Approaching the open entrance in the correct direction starts the
        // short presentation; direct EnterVilla calls still use the old API.
        if (!InVilla) TryStartEntrySequence();
        else if (InVilla && Time.timeScale > 0f && Input.GetKeyDown(KeyCode.Tab))
        {
            if (!TryStartSeatedDeparture(out string reason)) Say(reason);
        }
    }

    // Sample before every physics step: Update alone can miss the entire
    // entrance when several fixed steps run between rendered frames.
    private void FixedUpdate()
    {
        if (body == null) return;
        if (!InVilla && !IsDirectDrivePending && !IsEntrySequencePlaying)
            TryStartEntrySequence();
        previousEntryPosition = body.position;
        hasPreviousEntryPosition = !InVilla && !IsEntrySequencePlaying;
    }

    private static bool SegmentIntersectsEntry(Vector3 from, Vector3 to)
    {
        from=NeonExactPoiLayout.HomeSource(from);to=NeonExactPoiLayout.HomeSource(to);
        float first = 0f, last = 1f;
        Vector3 delta = to - from;
        return ClipEntryAxis(from.x, delta.x, -11.5f, -5.2f, ref first, ref last) &&
               ClipEntryAxis(from.y, delta.y, -1f, 4f, ref first, ref last) &&
               ClipEntryAxis(from.z, delta.z, -.5f, 4.5f, ref first, ref last);
    }

    private static bool ClipEntryAxis(float value, float step, float min, float max, ref float first, ref float last)
    {
        if (Mathf.Abs(step) < .00001f) return value >= min && value <= max;
        float a = (min - value) / step, b = (max - value) / step;
        if (a > b) { float swap = a; a = b; b = swap; }
        first = Mathf.Max(first, a); last = Mathf.Min(last, b);
        return first <= last;
    }

    // Exposed for Playmode validation; it performs the same checks as Update.
    public bool TryStartEntrySequence()
    {
        if (!isActiveAndEnabled || Time.timeScale <= 0f || NeonPauseMenu.IsPaused || NeonCustomerDeliveryController.LoanRunning ||
            (NeonVillaPresence.Active == null && !NeonVillaGarageStorage.IsOwned(NeonVillaGarageStorage.PrimaryHomeId)) ||
            InVilla || IsEntrySequencePlaying || Time.time < nextTransition ||
            car == null || !car.isActiveAndEnabled || body == null || walker == null ||
            !walker.isActiveAndEnabled || walker.IsOnFoot || walker.VehicleMenuOpen) return false;
        Vector3 p = body.position;
        Vector3 heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        float incomingSpeed = Vector3.Dot(body.linearVelocity, Vector3.left);
        if (heading.sqrMagnitude < .01f || Vector3.Dot(heading.normalized, Vector3.left) < .7f || incomingSpeed < -.25f)
            return false;
        // Include the next physics step and the last actual step, so a fast
        // vehicle cannot jump over the trigger. A stationary, correctly aimed
        // car in the entrance is eligible too.
        bool inRange = SegmentIntersectsEntry(p, p + body.linearVelocity * Time.fixedDeltaTime);
        if (!inRange && incomingSpeed > 0f && hasPreviousEntryPosition)
        {
            float maxStep = Mathf.Max(5f, body.linearVelocity.magnitude * Time.fixedDeltaTime * 2f + 2f);
            if ((p - previousEntryPosition).sqrMagnitude <= maxStep * maxStep)
                inRange = SegmentIntersectsEntry(previousEntryPosition, p);
        }
        if (!inRange) return false;
        var tuning = GetComponent<VehicleTuning>();
        if (tuning != null && tuning.ShopOpen) return false;
        var map = FindFirstObjectByType<NeonWorldMap>();
        if (map != null && map.IsOpen) return false;
        Vector3 end = NeonExactPoiLayout.Home(new Vector3(-16.8f, p.y, Mathf.Clamp(NeonExactPoiLayout.HomeSource(p).z, 0f, 4f)));
        var door = FindFirstObjectByType<NeonExteriorGarageDoor>();
        if (!IsEntryPathClear(p, end, door)) return false;
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        Camera camera = follow != null ? follow.GetComponent<Camera>() : Camera.main;
        if (camera == null) return EnterVilla();
        if (entrySequence == null) entrySequence = GetComponent<NeonVillaGarageEntrySequence>();
        if (entrySequence == null) entrySequence = gameObject.AddComponent<NeonVillaGarageEntrySequence>();
        return entrySequence.Begin(this, car, body, walker, follow, camera, end, door);
    }

    // Conservative volume between the front and back of the car. Test all
    // colliders, including newly arrived actors, while ignoring this vehicle.
    internal bool IsEntryPathClear(Vector3 from, Vector3 to, NeonExteriorGarageDoor ignoreDoor = null)
    {
        float middle = (from.x + to.x) * .5f;
        float halfX = Mathf.Abs(from.x - to.x) * .5f + 2.3f;
        float middleZ = (from.z + to.z) * .5f;
        float halfZ = Mathf.Abs(from.z - to.z) * .5f + 1.1f;
        var center = new Vector3(middle, from.y + .7f, middleZ);
        int count = Physics.OverlapBoxNonAlloc(center, new Vector3(halfX, 1.0f, halfZ), entryHits,
            Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == entryHits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            var item = entryHits[i];
            if (item == null || item.attachedRigidbody == body || item.transform == transform || item.transform.IsChildOf(transform)) continue;
            if (ignoreDoor != null && (item.transform == ignoreDoor.transform || item.transform.IsChildOf(ignoreDoor.transform))) continue;
            return false;
        }
        return true;
    }

    // Validate a preview target before switching the active chassis or writing
    // its saved selection. The same checks run again immediately before entry.
    public bool CanPrepareDirectDrive(string vehicleId, out string reason)
    {
        return CheckDirectDriveSafety(vehicleId, true, out reason);
    }

    private bool CheckDirectDriveSafety(string vehicleId, bool allowVehicleMenu, out string reason, bool fromTablet = false)
    {
        reason = null;
        if (!isActiveAndEnabled || Time.timeScale <= 0f || NeonPauseMenu.IsPaused ||
            IsDirectDrivePending || IsEntrySequencePlaying || !InVilla ||
            car == null || body == null || walker == null || !walker.isActiveAndEnabled ||
            !walker.IsOnFoot || (!allowVehicleMenu && walker.VehicleMenuOpen))
        { reason = "Direktausfahrt ist gerade nicht verfügbar"; return false; }
        var tuning = GetComponent<VehicleTuning>();
        var map = FindFirstObjectByType<NeonWorldMap>();
        if ((tuning != null && tuning.ShopOpen) || (map != null && map.IsOpen))
        { reason = "Zuerst das geöffnete Menü schließen"; return false; }
        var selection = GetComponent<VillaVehicleSelection>();
        if (selection == null || !selection.isActiveAndEnabled || !selection.IsInside ||
            (fromTablet ? !selection.CanSelectFromTablet(vehicleId) : !selection.IsVehicleReachable(vehicleId)))
        { reason = fromTablet ? "Fahrzeug nicht verfügbar oder nicht im Besitz" : "Zum ausgewählten Fahrzeug gehen"; return false; }
        var workshop = GetComponent<GarageWorkshopInteractions>();
        if (workshop != null && (workshop.LiftRaised || workshop.LiftMoving))
        { reason = "Zuerst die Hebebühne vollständig absenken"; return false; }
        // Do not create a closed barrier on top of a person or object.
        var existingDoor = FindFirstObjectByType<NeonExteriorGarageDoor>();
        Physics.SyncTransforms();
        if (!(InFontanelles ? FontanellesExitClear() : InMeditation ? MeditationDoorwayClear() && MeditationExitClear() : IsDirectDoorwayClear(existingDoor) && IsExitAreaClear()))
        { reason = "Ausfahrt ist belegt · Bereich freimachen"; return false; }
        return true;
    }

    // The wall tablet is a remote selection point. The normal departure
    // safety checks still run before changing the vehicle or seating the player.
    public bool TryStartTabletDeparture(NeonVillaTablet tablet, string vehicleId, out string reason)
    {
        reason = null;
        if (tablet == null || tablet.gameObject != gameObject ||
            !tablet.IsConfirming(vehicleId) || !tablet.NearTablet())
        { reason = "Fahrzeug am Tablet bestätigen"; return false; }
        if (!CheckDirectDriveSafety(vehicleId, true, out reason, true)) return false;
        var selection = GetComponent<VillaVehicleSelection>();
        var online = tablet.Online ? NeonVillaPresence.Active : null;
        if (!(online == null ? selection.TrySelectFromTablet(vehicleId) :
            NeonVillaPresence.CanSelectVehicle(vehicleId) && selection.TrySelectOnlineVehicle(vehicleId)))
        { reason = "Fahrzeug konnte nicht ausgewählt werden"; return false; }
        if (!walker.TryEnterVehicleFromTablet(tablet, vehicleId))
        { reason = "Einsteigen nicht möglich · bitte erneut versuchen"; return false; }
        tablet.Close();
        directWorkshop = GetComponent<GarageWorkshopInteractions>();
        if (!BeginDeparture(FindFirstObjectByType<NeonExteriorGarageDoor>(), out reason)) return false;
        return true;
    }

    // The selection menu is already closed. Keep the currently selected
    // chassis and enter it once; J is not involved in this path.
    public bool TryStartDirectDrive(out string reason)
    {
        var selection = GetComponent<VillaVehicleSelection>();
        if (!CheckDirectDriveSafety(selection != null ? selection.ActiveVehicleId : null, false, out reason)) return false;
        var existingDoor = FindFirstObjectByType<NeonExteriorGarageDoor>();
        directWorkshop = GetComponent<GarageWorkshopInteractions>();
        if (!walker.TryEnterNearbyVehicle(false) || walker.IsOnFoot)
        { reason = "Einsteigen nicht möglich · Fahrzeugbereich prüfen"; return false; }

        return BeginDeparture(existingDoor, out reason);
    }

    // The same departure sequence is available after choosing Einsteigen.
    // TAB is shown on screen; no second, hidden garage-exit key is needed.
    public bool TryStartSeatedDeparture(out string reason)
    {
        reason = null;
        if (!isActiveAndEnabled || Time.timeScale <= 0f || NeonPauseMenu.IsPaused ||
            IsDirectDrivePending || IsEntrySequencePlaying || !InVilla || car == null ||
            body == null || walker == null || !walker.isActiveAndEnabled || walker.IsOnFoot || walker.VehicleMenuOpen)
        { reason = "Ausfahrt ist gerade nicht verfügbar"; return false; }
        var tuning = GetComponent<VehicleTuning>();
        var map = FindFirstObjectByType<NeonWorldMap>();
        if ((tuning != null && tuning.ShopOpen) || (map != null && map.IsOpen))
        { reason = "Zuerst das geöffnete Menü schließen"; return false; }
        if (Mathf.Abs(car.ThrottleInput) > .05f || NeonInputBindings.Get(NeonInputBindings.Action.DriveForward) ||
            NeonInputBindings.Get(NeonInputBindings.Action.DriveReverse))
        { reason = "Zum Ausfahren zuerst Gas und Rückwärtsgang loslassen"; return false; }
        directWorkshop = GetComponent<GarageWorkshopInteractions>();
        if (directWorkshop != null && (directWorkshop.LiftRaised || directWorkshop.LiftMoving))
        { reason = "Zuerst die Hebebühne vollständig absenken"; return false; }
        var existingDoor = FindFirstObjectByType<NeonExteriorGarageDoor>();
        Physics.SyncTransforms();
        if (!(InFontanelles ? FontanellesExitClear() : InMeditation ? MeditationDoorwayClear() && MeditationExitClear() : IsDirectDoorwayClear(existingDoor) && IsExitAreaClear()))
        { reason = "Ausfahrt ist belegt · Bereich freimachen"; return false; }
        return BeginDeparture(existingDoor, out reason);
    }

    private bool BeginDeparture(NeonExteriorGarageDoor existingDoor, out string reason)
    {
        reason = null;
        // Close the active car's movable doors before the departure transition.
        if (directWorkshop != null && directWorkshop.DoorsOpen) directWorkshop.CloseDoors();
        directNitro = GetComponent<VehicleNitro>();
        directCarEnabled = car.enabled;
        directWalkerEnabled = walker.enabled;
        directNitroEnabled = directNitro != null && directNitro.enabled;
        directWorkshopEnabled = directWorkshop != null && directWorkshop.enabled;
        directControlsHeld = true;
        car.ClearDriverInput();
        if (directWalkerEnabled) walker.enabled = false; // Already seated.
        if (directNitroEnabled) directNitro.enabled = false;
        if (directWorkshopEnabled) directWorkshop.enabled = false;
        if (directCarEnabled) car.enabled = false;
        try
        {
            if (InFontanelles)
            {
                if (fontanelles == null) throw new System.InvalidOperationException("Garagentor nicht verfügbar");
                directDoorOwned = false; directDoor = null; IsDirectDrivePending = true;
                directDriveStarted = Time.time; directDoorOpenFrame = -1;
                fontanelles.RequestGateOpen(); return true;
            }
            if (InMeditation)
            {
                if (meditation == null) throw new System.InvalidOperationException("Garagentor nicht verfügbar");
                directDoorOwned = false; directDoor = null; IsDirectDrivePending = true;
                directDriveStarted = Time.time; directDoorOpenFrame = -1;
                meditation.RequestGateOpen(); Say("Direktausfahrt · Garagentor öffnet"); return true;
            }
            directDoorOwned = existingDoor == null;
            directDoor = existingDoor != null ? existingDoor : NeonExteriorGarageDoor.EnsureCreated();
            if (directDoor == null) throw new System.InvalidOperationException("Garagentor nicht verfügbar");
            IsDirectDrivePending = true;
            directDriveStarted = Time.time;
            directDoorOpenFrame = -1;
            directDoor.RequestOpen();
            Say("Direktausfahrt · Garagentor öffnet");
            return true;
        }
        catch (System.Exception error)
        {
            Debug.LogException(error);
            reason = "Direktausfahrt konnte nicht gestartet werden";
            EndDirectDrive(reason);
            return false;
        }
    }

    private bool IsDirectDoorwayClear(NeonExteriorGarageDoor ignoreDoor)
    {
        int count = Physics.OverlapBoxNonAlloc(NeonExactPoiLayout.Home(new Vector3(-12f, 1.55f, 2f)),
            new Vector3(2.3f, 1.25f, 3.65f), directDoorHits, Quaternion.identity,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == directDoorHits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            var item = directDoorHits[i];
            if (item == null || item.attachedRigidbody == body || item.transform == transform || item.transform.IsChildOf(transform)) continue;
            if (ignoreDoor != null && (item.transform == ignoreDoor.transform || item.transform.IsChildOf(ignoreDoor.transform))) continue;
            return false;
        }
        return true;
    }

    private void AdvanceDirectDrive()
    {
        if (InFontanelles) { AdvanceFontanellesDeparture(); return; }
        if (InMeditation) { AdvanceMeditationDeparture(); return; }
        if (Time.timeScale <= 0f || NeonPauseMenu.IsPaused) return;
        if (!InVilla || walker == null || walker.IsOnFoot || car == null || body == null || directDoor == null)
        { EndDirectDrive("Direktausfahrt unterbrochen"); return; }
        if (directWorkshop != null && (directWorkshop.LiftRaised || directWorkshop.LiftMoving))
        { EndDirectDrive("Zuerst die Hebebühne vollständig absenken"); return; }
        Physics.SyncTransforms();
        if (!IsDirectDoorwayClear(directDoor) || !IsExitAreaClear())
        { EndDirectDrive("Ausfahrt ist belegt · Bereich freimachen"); return; }
        if (Time.time - directDriveStarted > 10f)
        { EndDirectDrive("Garagentor öffnet nicht · bitte erneut versuchen"); return; }
        if (!directDoor.IsFullyOpen) { directDoorOpenFrame = -1; return; }
        // Keep the fully-open state for at least one rendered frame. The next
        // update rechecks the lift, doorway and exit before moving the car.
        if (directDoorOpenFrame < 0) { directDoorOpenFrame = Time.frameCount; return; }
        if (Time.frameCount <= directDoorOpenFrame) return;
        directCompleting = true;
        bool departed = LeaveVilla();
        directCompleting = false;
        if (!departed) { EndDirectDrive("Ausfahrt nicht möglich · Bereich prüfen"); return; }
        // Direct drive must be ready to move even if the car was parked with its engine off.
        car.EngineRunning = true;
        EndDirectDrive(null);
    }

    private void EndDirectDrive(string message)
    {
        IsDirectDrivePending = false;
        directCompleting = false;
        directDoorOpenFrame = -1;
        if (directDoorOwned && directDoor != null)
        {
            directDoor.gameObject.SetActive(false); // Remove its barrier immediately.
            Destroy(directDoor.gameObject);
        }
        directDoor = null;
        directDoorOwned = false;
        if (directControlsHeld)
        {
            directControlsHeld = false;
            if (car != null) { car.ClearDriverInput(); car.enabled = directCarEnabled; }
            if (walker != null) walker.enabled = directWalkerEnabled;
            if (directNitro != null) directNitro.enabled = directNitroEnabled;
            if (directWorkshop != null) directWorkshop.enabled = directWorkshopEnabled;
            Input.ResetInputAxes();
        }
        if (!string.IsNullOrEmpty(message)) Say(message);
    }

    private bool IsExitAreaClear()
    {
        int count = Physics.OverlapBoxNonAlloc(NeonExactPoiLayout.Home(new Vector3(-8.3f, 1.55f, 2f)),
            new Vector3(2.55f, 1.20f, 1.55f), exitHits, Quaternion.identity,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == exitHits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            var item = exitHits[i];
            if (item == null || item.attachedRigidbody == body || item.transform == transform || item.transform.IsChildOf(transform)) continue;
            return false;
        }
        return true;
    }

    internal void EntryInterrupted()
    {
        nextTransition = Time.time + 3f;
        Say("Einfahrt unterbrochen · Bereich freihalten");
    }

    public bool EnterVilla() => EnterVilla(startInHouse: false);

    internal bool EnterVillaForHouseStart() => EnterVilla(startInHouse: true);

    private bool EnterVilla(bool startInHouse)
    {
        if (InVilla || walker == null || walker.IsOnFoot || body == null) return false;
        if (NeonVillaPresence.Active == null && !NeonVillaGarageStorage.IsOwned(NeonVillaGarageStorage.PrimaryHomeId)) return false;
        interior = VillaInteriorEnvironment.EnsureCreated();
        if (interior == null || interior.GarageFloor == null) { Say("Haus konnte nicht geladen werden"); return false; }
        if (collection == null) collection = FindFirstObjectByType<GarageVehicleCollection>();
        if (collection != null) collection.EnterInterior();
        var selection = GetComponent<VillaVehicleSelection>();
        if (selection == null || !selection.TryGetActiveParkingPose(out Vector3 parkingPosition, out Quaternion parkingRotation))
        {
            if (collection != null) collection.LeaveInterior();
            Say("Kein Stellplatz für das ausgewählte Fahrzeug verfügbar");
            nextTransition = Time.time + 3f;
            return false;
        }
        Vector3 previousPosition = body.position;
        bool previousEngineRunning=car.EngineRunning;
        Quaternion previousRotation = body.rotation;
        if (streamer == null) streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer != null)
        {
            oldStreamTarget = streamer.player;
            streamingAnchor = new GameObject("Villa exterior streaming anchor");
            streamingAnchor.transform.position = previousPosition;
            streamer.player = streamingAnchor.transform;
        }
        InVilla = true;
        walker.SetGarageFloor(interior.GarageFloor);
        MoveCar(VillaInteriorEnvironment.GarageEntry, VillaInteriorEnvironment.WorldRotation);
        LockCarInGarage();
        Physics.SyncTransforms();
        bool started = startInHouse
            ? walker.StartInsideVilla(VillaInteriorEnvironment.HouseSpawn, VillaInteriorEnvironment.WorldRotation * Quaternion.Euler(0f, 180f, 0f))
            : walker.TryStartInGarage();
        if (!started)
        {
            if (collection != null) collection.LeaveInterior();
            InVilla = false;
            walker.SetGarageFloor(exteriorFloor);
            RestoreCarConstraints();
            MoveCar(previousPosition, previousRotation);
            car.EngineRunning=previousEngineRunning;
            RestoreStreaming();
            Say("Kein freier Platz zum Aussteigen");
            nextTransition = Time.time + 3f;
            return false;
        }
        if (streamer != null && walker.PlayerTransform != null) streamer.player = walker.PlayerTransform;
        // Exit from the unobstructed centre aisle first, then park the active
        // chassis in the same assigned bay used by the showroom selection.
        MoveCar(parkingPosition, parkingRotation);
        nextTransition = Time.time + 3f;
        Say(startInHouse ? "Willkommen zu Hause · Fahrzeugwahl am FAHRZEUGE-Tablet im Wohnzimmer"
                         : "Garage · Zu einem Fahrzeug gehen und TAB drücken");
        selection.CommitGarageArrival();NeonSaveSystem.SaveGarageArrival();
        return true;
    }

    public bool LeaveVilla()
    {
        if (IsDirectDrivePending && !directCompleting) { Say("Direktausfahrt wird vorbereitet"); return false; }
        if (!InVilla || walker == null || walker.IsOnFoot || body == null) return false;
        if (InFontanelles) return LeaveFontanelles();
        var workshop = GetComponent<GarageWorkshopInteractions>();
        if (workshop != null && (workshop.LiftRaised || workshop.LiftMoving)) { Say("Zum Ausfahren zuerst die Hebebühne absenken"); return false; }
        if (!(InMeditation ? MeditationExitClear() : IsExitAreaClear())) { Say("Ausfahrt ist belegt · Bereich freimachen"); return false; }
        bool leavingMeditation = InMeditation;
        Vector3 exitPosition = leavingMeditation ? meditation.ExitPosition : NeonExactPoiLayout.Home(new Vector3(-8.3f, 0.8f, 2f));
        var online = NeonVillaPresence.Active;
        if (leavingMeditation && online != null && !TryGetOnlineDepartureSpace(online, out exitPosition))
        { Say("Ausfahrt belegt · warte auf einen freien Platz"); return false; }
        if (collection != null) collection.LeaveInterior();
        InVilla = false; InMeditation = false;
        walker.SetGarageFloor(exteriorFloor);
        RestoreCarConstraints();
        MoveCar(exitPosition, leavingMeditation ? meditation.ExitRotation : Quaternion.Euler(0f, 90f, 0f));
        RestoreStreaming();
        nextTransition = Time.time + .25f; // Direction guard prevents immediate re-entry.
        Say("Villa verlassen");
        NeonSaveSystem.RequestAutosave();
        return true;
    }

    [System.Serializable]
    public sealed class SavedInteriorState
    {
        public int poiLayoutRevision;
        public string homeId;
        public Vector3 carPosition;
        public float carYaw;
        public bool onFoot;
        public Vector3 playerPosition;
        public float playerYaw;
        public bool hasPassageDoorState, passageDoorOpen;
        public float passageDoorAngle;
        public bool hasPropertyGateState, propertyGateOpen;
    }

    public bool TryCaptureInteriorState(out SavedInteriorState state)
    {
        state = null;
        if (!InVilla || body == null || walker == null || (walker.IsOnFoot &&
            (ActiveInteriorRoot == null || !walker.CanSaveVillaFootPose(ActiveInteriorRoot)))) return false;
        state = new SavedInteriorState { poiLayoutRevision=NeonExactPoiLayout.ActiveRevision, homeId = InFontanelles ? NeonFontanellesHouse.PropertyId : InMeditation ? NeonMeditationVilla.PropertyId : null,
            carPosition = body.position, carYaw = body.rotation.eulerAngles.y, onFoot = walker.IsOnFoot };
        if (state.onFoot) { state.playerPosition = walker.PlayerTransform.position; state.playerYaw = walker.PlayerTransform.eulerAngles.y; }
        if (InFontanelles) { state.hasPropertyGateState = true; state.propertyGateOpen = fontanelles.GateRequestedOpen; }
        var door = InFontanelles ? null : InMeditation ? meditation.GetComponentInChildren<NeonVillaDoor>() : interior != null ? interior.GetComponent<NeonVillaDoor>() : null;
        if (door != null) { state.hasPassageDoorState = true; state.passageDoorOpen = door.IsOpen; state.passageDoorAngle = door.SavedTargetAngle; }
        return IsValidInteriorState(state);
    }

    internal bool TryCaptureHouseCheckpoint(out SavedInteriorState state)
    {
        state = null;
        var selection = GetComponent<VillaVehicleSelection>();
        if (!InVilla || ActiveInteriorRoot == null || selection == null ||
            !selection.TryGetActiveParkingPose(out Vector3 position, out Quaternion rotation)) return false;
        state = new SavedInteriorState
        {
            poiLayoutRevision=NeonExactPoiLayout.ActiveRevision,
            homeId = InFontanelles ? NeonFontanellesHouse.PropertyId : InMeditation ? NeonMeditationVilla.PropertyId : null,
            carPosition = position,
            carYaw = rotation.eulerAngles.y,
            onFoot = true,
            playerPosition = InFontanelles ? fontanelles.HouseSpawn : InMeditation ? meditation.HouseSpawn : VillaInteriorEnvironment.HouseSpawn,
            playerYaw = InFontanelles ? fontanelles.HouseFacing.eulerAngles.y : InMeditation ? NeonMeditationVilla.Rotation.eulerAngles.y : VillaInteriorEnvironment.WorldRotation.eulerAngles.y
        };
        return IsValidInteriorState(state);
    }

    public static bool IsValidInteriorState(SavedInteriorState state)
    {
        state=NeonExactPoiLayout.MigrateInterior(state);
        if (state == null || !ValidAngle(state.carYaw) || (state.hasPassageDoorState && (!ValidAngle(state.passageDoorAngle) ||
            (state.passageDoorOpen ? Mathf.Abs(Mathf.Abs(state.passageDoorAngle) - 90f) > .01f : Mathf.Abs(state.passageDoorAngle) > .01f)))) return false;
        if (state.homeId == NeonFontanellesHouse.PropertyId)
            return NeonFontanellesHouse.Contains(state.carPosition) && (!state.onFoot || (NeonFontanellesHouse.Contains(state.playerPosition) && ValidAngle(state.playerYaw)));
        if (state.homeId == NeonMeditationVilla.PropertyId)
        {
            // New saves leave the car outside; older saves may still contain a garage pose.
            Vector3 exterior = NeonMeditationVilla.Point(new Vector3(0f,.8f,-21f));
            Vector3 pos = state.carPosition;
            if (float.IsNaN(pos.x) || float.IsInfinity(pos.x) || float.IsNaN(pos.y) || float.IsInfinity(pos.y) ||
                float.IsNaN(pos.z) || float.IsInfinity(pos.z)) return false;
            if ((!NeonMeditationVilla.Contains(state.carPosition) && Vector3.Distance(state.carPosition,exterior)>2f) ||
                (state.onFoot && (!NeonMeditationVilla.Contains(state.playerPosition) || !ValidAngle(state.playerYaw)))) return false;
            return true;
        }
        if (!string.IsNullOrEmpty(state.homeId) || !ValidPosition(state.carPosition)) return false;
        if (state.hasPassageDoorState && (!ValidAngle(state.passageDoorAngle) ||
            (state.passageDoorOpen ? Mathf.Abs(Mathf.Abs(state.passageDoorAngle) - 90f) > .01f : Mathf.Abs(state.passageDoorAngle) > .01f))) return false;
        return !state.onFoot || (ValidPosition(state.playerPosition) && ValidAngle(state.playerYaw));
    }
    private static bool ValidAngle(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && Mathf.Abs(value) <= 360f;
    private static bool ValidPosition(Vector3 p) =>
        !float.IsNaN(p.x) && !float.IsInfinity(p.x) && !float.IsNaN(p.y) && !float.IsInfinity(p.y) &&
        !float.IsNaN(p.z) && !float.IsInfinity(p.z) && Mathf.Abs(p.x-(p.y>=900f?0:NeonExactPoiLayout.HomeOffset.x)) <= 100f && Mathf.Abs(p.z-NeonExactPoiLayout.HomeOffset.z) <= 100f &&
        ((p.y >= VillaInteriorEnvironment.Level - 2f && p.y <= VillaInteriorEnvironment.Level + 30f) ||
         (p.y >= 998f && p.y <= 1030f)); // v3 saves from the former elevated villa remain readable

    // Called only after EnterVilla created the interior and parked the active
    // owned vehicle. Fail closed if the saved place is no longer safe.
    public bool TryRestoreInteriorState(SavedInteriorState state)
    {
        state=NeonExactPoiLayout.MigrateInterior(state);
        if (!IsValidInteriorState(state) || !InVilla || ActiveInteriorRoot == null || ActiveInteriorFloor == null ||
            walker == null || !walker.IsOnFoot || body == null ||
            InMeditation != (state.homeId == NeonMeditationVilla.PropertyId) ||
            InFontanelles != (state.homeId == NeonFontanellesHouse.PropertyId)) return false;
        if (InFontanelles) return RestoreFontanellesState(state);
        // Existing v3 saves can contain the former villa at y=1000. Its exact
        // coordinates no longer describe this connected building: retain the
        // already-safe house spawn and current assigned vehicle bay instead.
        if (!InMeditation && state.carPosition.y >= 900f)
        {
            if (!state.onFoot)
                walker.TryRestoreSeatedInGarage();
            else
                walker.TryRestoreVillaFootPose(VillaInteriorEnvironment.HouseSpawn, VillaInteriorEnvironment.WorldRotation, ActiveInteriorRoot);
            return true;
        }
        if (state.hasPassageDoorState)
        {
            var door = InMeditation ? meditation.GetComponentInChildren<NeonVillaDoor>() : interior.GetComponent<NeonVillaDoor>();
            if (door == null || !door.RestoreSavedPose(state.passageDoorOpen, state.passageDoorAngle))
                Debug.LogWarning("SAVE RESTORE: passage door kept in its safe current position; home=" + state.homeId);
        }
        if (InMeditation)
        {
            Vector3 meditationFoot=NeonVillaCompletionFinish.ResolveMeditationFoot(NeonMeditationVilla.ResolveRemovedGalleryPose(state.playerPosition),state.hasPassageDoorState);
            // The central roster owns the bay. Old outside-car snapshots also
            // migrate to this supported slot instead of hiding the arrival car.
            var selection = GetComponent<VillaVehicleSelection>();
            if (selection != null && selection.TryGetActiveParkingPose(out Vector3 bay, out Quaternion bayRotation))
            {
                MoveCar(bay, bayRotation);
                if (state.onFoot)
                    return walker.TryRestoreVillaFootPose(meditationFoot,Quaternion.Euler(0f,state.playerYaw,0f),ActiveInteriorRoot) ||
                           walker.TryRestoreVillaFootPose(meditation.HouseSpawn,NeonMeditationVilla.Rotation,ActiveInteriorRoot);
                return walker.TryRestoreSeatedInGarage();
            }
            return false;
        }
        Collider activeFloor = ActiveInteriorFloor;
        Bounds floor = activeFloor.bounds;
        Vector3 target = state.carPosition;
        if (target.x < floor.min.x + 1f || target.x > floor.max.x - 1f || target.z < floor.min.z + 1f || target.z > floor.max.z - 1f ||
            Mathf.Abs(target.y - (floor.max.y + .76f)) > 1.5f) return false;
        Quaternion rotation = Quaternion.Euler(0f, state.carYaw, 0f);
        Physics.SyncTransforms();
        foreach (Collider hit in Physics.OverlapBox(target + Vector3.up * .55f, new Vector3(1.05f, .7f, 2.1f), rotation,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit == null || hit == activeFloor || hit.attachedRigidbody == body || hit.transform.IsChildOf(transform)) continue;
            if (walker.PlayerTransform != null && hit.transform.IsChildOf(walker.PlayerTransform)) continue;
            return false;
        }
        MoveCar(target, rotation);
        if (state.onFoot)
        {
            Quaternion footRotation=Quaternion.Euler(0f,state.playerYaw,0f);
            Vector3 savedFoot=InMeditation ? NeonMeditationVilla.ResolveRemovedGalleryPose(state.playerPosition) : VillaInteriorEnvironment.ResolvePreviousLobbyFootPosition(state.playerPosition);
            if(walker.TryRestoreVillaFootPose(savedFoot,footRotation,ActiveInteriorRoot))return true;
            if(InMeditation)return false;
            // A tread from the previous staircase may no longer support the
            // saved pose. Keep the already-created safe house spawn instead.
            return VillaInteriorEnvironment.IsStairConnectorPosition(state.playerPosition) &&
                   walker.TryRestoreVillaFootPose(VillaInteriorEnvironment.HouseSpawn,footRotation,interior.transform);
        }
        foreach (Vector3 offset in new[] { new Vector3(-2f, 0f, 0f), new Vector3(2f, 0f, 0f), new Vector3(0f, 0f, -3f) })
        {
            Vector3 candidate = body.transform.TransformPoint(offset); candidate.y = floor.max.y + .06f;
            if (walker.TryRestoreVillaFootPose(candidate, rotation, ActiveInteriorRoot) && walker.TryEnterNearbyVehicle()) return true;
        }
        return false;
    }

    private void LockCarInGarage()
    {
        if(car!=null)car.StopEngineForParking();
        if (garageConstraintsApplied || body == null) return;
        exteriorConstraints = body.constraints;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.constraints = RigidbodyConstraints.FreezeAll;
        garageConstraintsApplied = true;
    }

    private void RestoreCarConstraints()
    {
        if (!garageConstraintsApplied || body == null) return;
        body.constraints = exteriorConstraints;
        garageConstraintsApplied = false;
    }

    private void MoveCar(Vector3 position, Quaternion rotation)
    {
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = position;
        body.rotation = rotation;
        body.transform.SetPositionAndRotation(position, rotation);
        Physics.SyncTransforms();
        body.WakeUp();
        Input.ResetInputAxes();
    }

    private void RestoreStreaming()
    {
        if (streamer != null && oldStreamTarget != null) streamer.player = oldStreamTarget;
        if (streamingAnchor != null) Destroy(streamingAnchor);
        streamingAnchor = null;
    }

    private void Say(string text) { notice = text; noticeUntil = Time.time + 5f; }
    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (NeonLeaderboardTablet.OpenTablet != null) return;
        var shop = GetComponent<VehicleTuning>();
        if (shop != null && shop.ShopOpen) return;
        if (Time.time < noticeUntil)
            GUI.Box(new Rect((Screen.width - 570f) * .5f, 70f, 570f, 32f), notice);
        if (IsEntrySequencePlaying || IsDirectDrivePending) return;
        if (InVilla && walker != null && !walker.IsOnFoot)
            GUI.Box(new Rect((Screen.width - 460f) * .5f, 24f, 460f, 30f), "TAB: Garage verlassen  ·  " + NeonInputBindings.Label(NeonInputBindings.Action.DriveForward) + ": Motor im Stand hochdrehen");
        if (!InVilla && body != null && NeonVillaGarageStorage.IsOwned(NeonVillaGarageStorage.PrimaryHomeId) && NeonExactPoiLayout.HomeSource(body.position).x > -30f && NeonExactPoiLayout.HomeSource(body.position).x < 5f && Mathf.Abs(NeonExactPoiLayout.HomeSource(body.position).z - 2f) < 10f)
            GUI.Box(new Rect((Screen.width - 360f) * .5f, 24f, 360f, 30f), "Langsam in die Villa-Garage fahren");
    }

    private void OnDisable()
    {
        // Pause and map suspend this behaviour after setting timeScale to zero.
        // The sequence remains frozen and resumes with the same state.
        if (Time.timeScale > 0f && !NeonPauseMenu.IsPaused)
        {
            if (entrySequence != null) entrySequence.Cancel();
            if (IsDirectDrivePending) EndDirectDrive("Direktausfahrt unterbrochen");
        }
    }

    private void OnDestroy()
    {
        if (IsDirectDrivePending || directControlsHeld) EndDirectDrive(null);
        if (entrySequence != null) entrySequence.Cancel();
        RestoreCarConstraints();
        RestoreStreaming();
    }
}
