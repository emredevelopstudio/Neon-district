using UnityEngine;
using UnityEngine.SceneManagement;

// First-person walking beside the active car. Installed only in the open-world
// scene, leaving the driving prototypes and their existing controls untouched.
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody))]
public sealed class GarageFirstPerson : MonoBehaviour
{
    public bool IsOnFoot { get; private set; }
    public PrototypeCarController Car { get; private set; }
    public Transform PlayerTransform => walker != null ? walker.transform : null;
    public bool VehicleMenuOpen { get; private set; }

    private Rigidbody body;
    private VehicleTuning tuning;
    private PrototypeDrivingHUD hud;
    private VehicleNitro nitro;
    private PrototypeFollowCamera follow;
    private Camera view;
    private Collider garage;
    private GameObject walker;
    private CharacterController character;
    private Transform previousCameraParent;
    private bool hudWasEnabled, nitroWasEnabled, followWasEnabled;
    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;
    private float pitch, verticalVelocity, blockedUntil;
    private Vector2 walkingVelocity;
    private const float VillaGalleryFieldOfView = 78f;
    private const float WalkSpeed = 3.2f;
    private const float RunSpeed = 5.6f;
    private bool galleryFieldOfViewActive;
    private float previousFieldOfView;
    private bool looking;
    private bool lookingBeforeVehicleMenu;
    private int vehicleMenuClosedFrame = -1;
    private GUIStyle hintStyle;
    private GUIStyle reticleHintStyle;
    private readonly RaycastHit[] lookHits = new RaycastHit[128];
    private NeonCharacterPresence avatar;
    private NeonDestinationDialog destinationDialog;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().name != "NeonDistrictOpenWorld") return;
        PrototypeCarController car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null && car.GetComponent<GarageFirstPerson>() == null)
            car.gameObject.AddComponent<GarageFirstPerson>();
    }

    private void Awake()
    {
        Car = GetComponent<PrototypeCarController>();
        body = GetComponent<Rigidbody>();
        tuning = GetComponent<VehicleTuning>();
        hud = GetComponent<PrototypeDrivingHUD>();
        nitro = GetComponent<VehicleNitro>();
        follow = FindFirstObjectByType<PrototypeFollowCamera>();
        view = follow != null ? follow.GetComponent<Camera>() : null;
        GameObject floor = GameObject.Find("Garage floor");
        garage = floor != null ? floor.GetComponent<Collider>() : null;
    }

    // Defer this dependency until RequireComponent creation has finished.
    // Adding it in Awake recursively created a second garage transition.
    private void Start()
    {
        if (GetComponent<NeonVillaPedestrianAccess>() == null) gameObject.AddComponent<NeonVillaPedestrianAccess>();
        destinationDialog = gameObject.AddComponent<NeonDestinationDialog>();
        if (gameObject.scene.name == "NeonDistrictOpenWorld" && !NeonDestinations.DealerBaseline)
            NeonUsedCarLot.Install(transform);
    }

    private bool CarInGarage()
    {
        var transition = GetComponent<VillaGarageTransition>();
        if (transition != null && !transition.InVilla) return false;
        if (garage == null) return false;
        Bounds b = garage.bounds;
        Vector3 p = transform.position;
        return p.x >= b.min.x - 1.5f && p.x <= b.max.x + 1.5f &&
               p.z >= b.min.z - 1.5f && p.z <= b.max.z + 1.5f;
    }

    private void Update()
    {
        if (NeonProloguePickup.Showing) return;
        UpdateVillaGalleryFieldOfView();
        if (NeonPauseMenu.IsPaused || NeonWorldLoading.IsLoading) return;
        if (view == null || garage == null || Car == null) return;
        bool shopOpen = tuning != null && tuning.ShopOpen;
        if (!IsOnFoot)
        {
            if (!shopOpen && Car.SpeedKmh < 3f && InteractPressed() && !LiftRaised())
            {
                if (CarInGarage() || CarAtWorkshop() || CarNearVilla()) ExitCar();
                else TryExitAtDestination();
            }
            return;
        }

        if (shopOpen)
        {
            SetLooking(false);
            walkingVelocity = Vector2.zero;
            avatar?.PlayerMovement(Vector3.zero, false, pitch);
            return;
        }
        if (VehicleMenuOpen)
        {
            walkingVelocity = Vector2.zero;
            avatar?.PlayerMovement(Vector3.zero, false, pitch);
            return;
        }
        // The UI may have already consumed Escape earlier in this same frame.
        if (Time.frameCount != vehicleMenuClosedFrame && Input.GetKeyDown(KeyCode.Escape)) SetLooking(false);
        if (!looking && Input.GetMouseButtonDown(0)) SetLooking(true);
        // E at the workbench belongs to the shop even if the parked car is
        // within reach. F remains available to enter the car in that case.
        bool benchInteraction = CarAtWorkshop() && walker != null &&
            NeonTuningWorkshop.IsAtWorkBench(walker.transform.position) && Input.GetKeyDown(NeonInputBindings.Key(NeonInputBindings.Action.Interact));
        var access = GetComponent<NeonVillaPedestrianAccess>();
        bool doorInteraction = access != null && access.IsDoorInteractionAvailable;
        if (!benchInteraction && !doorInteraction && InteractPressed())
        {
            if (destinationDialog != null && destinationDialog.TryOpenSeller(view)) return;
            if (destinationDialog != null && destinationDialog.TryOpenExhibit(view)) return;
            var selection = GetComponent<VillaVehicleSelection>();
            if (selection != null && selection.enabled && selection.IsInside)
            {
                // Inside the private garage, choosing a car opens its actions.
                var vehicleUI = GetComponent<GarageVehicleUI>();
                if (vehicleUI != null && vehicleUI.enabled && TryOpenVisibleVehicle()) return;
            }
            else if (TryEnterNearbyVehicle()) return;
        }
        if (!looking)
        {
            walkingVelocity = Vector2.zero;
            avatar?.PlayerMovement(Vector3.zero, false, pitch);
            return;
        }

        float yaw = Input.GetAxis("Mouse X") * 2.2f * NeonGameSettings.LookSensitivity;
        pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * 2.2f * NeonGameSettings.LookSensitivity, -80f, 80f);
        walker.transform.Rotate(0f, yaw, 0f);
        view.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        float horizontal = (NeonInputBindings.Get(NeonInputBindings.Action.SteerRight) ? 1f : 0f) - (NeonInputBindings.Get(NeonInputBindings.Action.SteerLeft) ? 1f : 0f);
        float forward = (NeonInputBindings.Get(NeonInputBindings.Action.DriveForward) ? 1f : 0f) - (NeonInputBindings.Get(NeonInputBindings.Action.DriveReverse) ? 1f : 0f);
        MoveOnFoot(horizontal, forward, Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
    }

    internal void MoveOnFoot(float horizontal, float forward, bool running)
    {
        float dt = Time.deltaTime;
        var wanted = Vector2.ClampMagnitude(new Vector2(horizontal, forward), 1f) * (running ? RunSpeed : WalkSpeed);
        bool braking = wanted.sqrMagnitude < walkingVelocity.sqrMagnitude || Vector2.Dot(wanted, walkingVelocity) < 0f;
        walkingVelocity = Vector2.MoveTowards(walkingVelocity, wanted, (braking ? 19f : 14f) * dt);
        Vector3 planar = walker.transform.right * walkingVelocity.x + walker.transform.forward * walkingVelocity.y;
        if (character.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += Physics.gravity.y * dt;
        Vector3 before = walker.transform.position;
        character.Move((planar + Vector3.up * verticalVelocity) * dt);
        Vector3 movement = Vector3.ProjectOnPlane(walker.transform.position - before, Vector3.up);
        avatar?.PlayerMovement(dt > 0 ? walker.transform.InverseTransformDirection(movement) / dt : Vector3.zero, running, pitch);
    }

    // Use a wider view only while the player actually walks on the private
    // gallery floor. Restore the original camera value before returning to the
    // house, outside world, or vehicle; the shared driving camera is untouched.
    private void UpdateVillaGalleryFieldOfView()
    {
        bool inGallery = false;
        if (IsOnFoot && view != null && walker != null && garage != null)
        {
            var selection = GetComponent<VillaVehicleSelection>();
            if (selection != null && selection.isActiveAndEnabled && selection.IsInside)
            {
                Bounds floor = garage.bounds;
                Vector3 p = walker.transform.position;
                inGallery = p.x >= floor.min.x && p.x <= floor.max.x &&
                    p.z >= floor.min.z && p.z <= floor.max.z &&
                    p.y >= floor.max.y - 1f && p.y <= floor.max.y + 2f;
            }
        }
        if (!inGallery && IsOnFoot && walker != null && !NeonDestinations.DealerBaseline)
        {
            Vector3 p=walker.transform.position;
            foreach(var site in NeonDestinations.All)
                if(site.Use==NeonDestinations.Purpose.Dealer && Mathf.Abs(p.x-site.Origin.x)<21 &&
                    p.z>=site.Origin.z+54 && p.z<=site.Origin.z+90 && p.y>=0 && p.y<10)
                {inGallery=true;break;}
        }
        if (inGallery && !galleryFieldOfViewActive)
        {
            previousFieldOfView = view.fieldOfView;
            view.fieldOfView = VillaGalleryFieldOfView;
            galleryFieldOfViewActive = true;
        }
        else if (!inGallery) RestoreVillaGalleryFieldOfView();
    }

    private void RestoreVillaGalleryFieldOfView()
    {
        if (!galleryFieldOfViewActive) return;
        if (view != null) view.fieldOfView = previousFieldOfView;
        galleryFieldOfViewActive = false;
    }

    private static bool InteractPressed() => !NeonSceneAwakens.FinaleUsesInteract &&
        !NeonPrologueData.Pending && !NeonCustomerDeliveryController.LoanRunning && NeonInputBindings.GetDown(NeonInputBindings.Action.Interact);

    // Shared entry path for the vehicle menu and for vehicles outside the
    // private garage. Selection and walking use the same chassis.
    public bool TryEnterNearbyVehicle(bool selectNearest = true)
    {
        if (NeonPrologueData.Pending || !IsOnFoot || LiftRaised() || (tuning != null && tuning.ShopOpen)) return false;
        var selection = GetComponent<VillaVehicleSelection>();
        if (selectNearest && selection != null && selection.enabled) selection.TrySelectNearest();
        if (!NearCar()) return false;
        EnterCar();
        return true;
    }

    // The explicitly confirmed wall-tablet action may hand control directly
    // to the selected garage chassis without walking to its display bay.
    internal bool TryEnterVehicleFromTablet(NeonVillaTablet tablet, string id)
    {
        var selected=GetComponent<VillaVehicleSelection>();
        if(!IsOnFoot || !VehicleMenuOpen || tablet==null || !tablet.IsConfirming(id) || !tablet.NearTablet() ||
           selected==null || selected.ActiveVehicleId!=id || LiftRaised() || (tuning!=null && tuning.ShopOpen))return false;
        EnterCar();return !IsOnFoot;
    }

    // Raycasts use the camera view and stop at the first non-player collider.
    // An overflow is treated as blocked rather than interacting through a wall.
    private bool FirstLookHit(Vector3 direction, float distance, out RaycastHit closest)
    {
        closest = default;
        if (view == null || walker == null || direction.sqrMagnitude < .0001f) return false;
        int count = Physics.RaycastNonAlloc(view.transform.position, direction.normalized, lookHits, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == lookHits.Length) return false;
        float best = float.PositiveInfinity;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            Collider hit = lookHits[i].collider;
            if (hit == null || hit.transform == walker.transform || hit.transform.IsChildOf(walker.transform)) continue;
            if (lookHits[i].distance >= best) continue;
            best = lookHits[i].distance;
            closest = lookHits[i];
            found = true;
        }
        return found;
    }

    public bool TryGetAimedVehicle(out string id)
    {
        id = null;
        var selection = GetComponent<VillaVehicleSelection>();
        var map = FindFirstObjectByType<NeonWorldMap>();
        return IsOnFoot && !VehicleMenuOpen && !NeonPauseMenu.IsPaused &&
            (map == null || !map.IsOpen) && (tuning == null || !tuning.ShopOpen) &&
            selection != null && selection.isActiveAndEnabled && selection.IsInside && view != null &&
            FirstLookHit(view.transform.forward, 3f, out RaycastHit hit) &&
            selection.TryGetVehicleForCollider(hit.collider, out id);
    }

    public bool IsAimingAtFrontDoor()
    {
        var access = GetComponent<NeonVillaPedestrianAccess>();
        if (!IsOnFoot || VehicleMenuOpen || access == null || !access.IsDoorInteractionAvailable || view == null ||
            !FirstLookHit(view.transform.forward, 4f, out RaycastHit hit)) return false;
        return hit.collider.name == "Villa front door" || hit.collider.name == "Villa front interior door";
    }

    // TAB uses the camera centre exclusively: a nearby vehicle outside the
    // crosshair must never become the selected vehicle by accident.
    public bool TryOpenAimedVehicle()
    {
        var ui = GetComponent<GarageVehicleUI>();
        return ui != null && ui.isActiveAndEnabled && TryGetAimedVehicle(out string aimed) &&
            ui.TryOpenTarget(aimed);
    }

    // Retain the existing nearby-car shortcut for the older interaction key;
    // TAB itself uses TryOpenAimedVehicle and never falls back to another car.
    public bool TryOpenVisibleVehicle()
    {
        var selection = GetComponent<VillaVehicleSelection>();
        var ui = GetComponent<GarageVehicleUI>();
        if (!IsOnFoot || VehicleMenuOpen || view == null || selection == null || !selection.isActiveAndEnabled || ui == null || !ui.isActiveAndEnabled) return false;
        if (TryGetAimedVehicle(out string aimed)) return ui.TryOpenTarget(aimed);
        if (!selection.TryGetNearbyVehicle(out string nearby) || !selection.TryGetReachableVehiclePoint(nearby, out Vector3 point)) return false;
        Vector3 direction = point - view.transform.position;
        if (!FirstLookHit(direction, direction.magnitude + .05f, out RaycastHit hit) ||
            !selection.TryGetVehicleForCollider(hit.collider, out string visible) || visible != nearby) return false;
        return ui.TryOpenTarget(nearby);
    }

    private bool LiftRaised()
    {
        GarageWorkshopInteractions workshop = FindFirstObjectByType<GarageWorkshopInteractions>();
        return workshop != null && workshop.LiftRaised;
    }

    private bool NearCar()
    {
        if (walker == null) return false;
        Vector3 delta = walker.transform.position - transform.position;
        if (Mathf.Abs(delta.y) > 2f) return false;
        delta.y = 0f;
        return delta.sqrMagnitude < 3.2f * 3.2f;
    }

    private bool CarAtWorkshop()
    {
        var transition = GetComponent<VillaGarageTransition>();
        return (transition == null || !transition.InVilla) && NeonTuningWorkshop.IsAtEntrance(transform.position);
    }

    private bool CarNearVilla()
    {
        var transition = GetComponent<VillaGarageTransition>();
        Vector3 world = transform.position;
        Vector3 p = NeonExactPoiLayout.HomeSource(world);
        return (transition == null || !transition.InVilla) && (NeonFontanellesHouse.Contains(world) || (p.y > -1f && p.y < 5f &&
               p.x > -31f && p.x < 7f && p.z > -10f && p.z < 21f));
    }

    private static bool CanWalkAt(Vector3 position) =>
        NeonDestinations.CanWalkAt(position) || NeonUsedCarMarket.Lot?.Contains(position) == true;

    internal bool TryExitAtDestination(bool restoringPrologue = false)
    {
        if (IsOnFoot || view == null || Car.SpeedKmh >= 3f || NeonWorldLoading.IsLoading && !restoringPrologue ||
            NeonWorldMap.TransitionActive || !(CanWalkAt(transform.position) || NeonFontanellesLookout.OnAccess(transform.position))) return false;
        ExitCar();
        return IsOnFoot;
    }

    private bool TryExitPosition(out Vector3 position)
    {
        Vector3[] offsets = { new Vector3(-1.9f, 0f, 0f), new Vector3(1.9f, 0f, 0f),
                              new Vector3(-2.3f, 0f, 0f), new Vector3(2.3f, 0f, 0f),
                              new Vector3(0f, 0f, -3.1f), new Vector3(0f, 0f, 3.1f) };
        bool workshop = CarAtWorkshop();
        bool outsideVilla = !workshop && CarNearVilla() && !CarInGarage();
        bool terrace = NeonFontanellesLookout.OnAccess(transform.position);
        bool destination = !workshop && !outsideVilla && !CarInGarage() && (terrace || CanWalkAt(transform.position));
        Bounds bounds = garage.bounds;
        foreach (Vector3 offset in offsets)
        {
            Vector3 candidate = transform.TransformPoint(offset);
            if (workshop || outsideVilla || destination)
            {
                if (destination && !(terrace ? NeonFontanellesLookout.OnAccess(candidate) : CanWalkAt(candidate))) continue;
                if (!Physics.Raycast(candidate + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 4f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    hit.collider == null || (workshop && hit.collider.name != "Workshop floor") ||
                    hit.collider.attachedRigidbody != null || hit.normal.y < .85f) continue;
                candidate.y = hit.point.y + .06f;
            }
            else
            {
                candidate.y = bounds.max.y + 0.06f;
                if (candidate.x < bounds.min.x || candidate.x > bounds.max.x ||
                    candidate.z < bounds.min.z || candidate.z > bounds.max.z) continue;
            }
            if (Physics.CheckCapsule(candidate + Vector3.up * 0.31f, candidate + Vector3.up * 1.49f,
                                     0.28f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            position = candidate;
            return true;
        }
        position = Vector3.zero;
        return false;
    }
    public void SetGarageFloor(Collider floor) { garage = floor; }

    // Transfer only the existing walking controller; never move the vehicle.
    public bool TryTransferFoot(Vector3 position, Quaternion rotation)
    {
        if (!IsOnFoot || walker == null || character == null || VehicleMenuOpen ||
            Physics.CheckCapsule(position + Vector3.up * .31f, position + Vector3.up * 1.49f,
                .28f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        character.enabled = false;
        walker.transform.SetPositionAndRotation(position, rotation);
        character.enabled = true;
        verticalVelocity = 0f;
        Physics.SyncTransforms();
        return true;
    }

    private static bool HasVillaFootSupport(Vector3 position, Transform interiorRoot)
    {
        return interiorRoot != null && Physics.Raycast(position + Vector3.up, Vector3.down, out RaycastHit hit, 1.8f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider != null &&
            hit.collider.transform.IsChildOf(interiorRoot) && hit.normal.y >= .85f && Mathf.Abs(position.y - hit.point.y) <= .5f;
    }

    public bool CanSaveVillaFootPose(Transform interiorRoot)
    {
        return IsOnFoot && walker != null && character != null && !VehicleMenuOpen &&
            HasVillaFootSupport(walker.transform.position, interiorRoot);
    }

    // Restore only to supported, unobstructed space in the current interior.
    public bool TryRestoreVillaFootPose(Vector3 position, Quaternion rotation, Transform interiorRoot)
    {
        if (!IsOnFoot || walker == null || character == null || VehicleMenuOpen || !HasVillaFootSupport(position, interiorRoot)) return false;
        character.enabled = false;
        bool blocked = Physics.CheckCapsule(position + Vector3.up * .31f, position + Vector3.up * 1.49f,
            .28f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (!blocked) { walker.transform.SetPositionAndRotation(position, rotation); verticalVelocity = 0f; }
        character.enabled = true; Physics.SyncTransforms();
        return !blocked;
    }

    // Recreate a seated garage state after creating the walking controller.
    internal bool TryRestoreSeatedInGarage()
    {
        if (!IsOnFoot || !TryExitPosition(out Vector3 stand)) return false;
        if (!TryTransferFoot(stand,Quaternion.Euler(0f,transform.eulerAngles.y,0f))) return false;
        return TryEnterNearbyVehicle(false);
    }

    internal bool TryStartInGarage()
    {
        if (IsOnFoot || garage == null || view == null) return false;
        ExitCar();
        return IsOnFoot && character != null;
    }

    internal bool StartBesideFirstCar()
    {
        if (IsOnFoot || garage == null || view == null || !NeonFontanellesLookout.OnAccess(transform.position)) return false;
        ExitCar();
        if (!IsOnFoot) return false;
        var look = transform.position + transform.forward * .45f - walker.transform.position;
        walker.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(look, Vector3.up));
        pitch=13f;
        view.transform.localRotation=Quaternion.Euler(pitch,0,0);
        return true;
    }

    // The menu and online lobby may explicitly start in the living area.
    public bool StartInsideVilla(Vector3 housePosition, Quaternion rotation)
    {
        if (!TryStartInGarage()) return false;
        character.enabled = false;
        walker.transform.SetPositionAndRotation(housePosition, rotation);
        character.enabled = true;
        verticalVelocity = 0f;
        return true;
    }

    private void ExitCar()
    {
        if (!TryExitPosition(out Vector3 position))
        {
            blockedUntil = Time.time + 3f;
            return;
        }
        walker = new GameObject("Garage first-person player");
        walker.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
        character = walker.AddComponent<CharacterController>();
        character.height = 1.8f;
        character.radius = 0.3f;
        character.center = new Vector3(0f, 0.9f, 0f);
        character.stepOffset = 0.25f;
        CreateBody();
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        if (Car.wheels != null)
            foreach (PrototypeCarController.Wheel wheel in Car.wheels)
                if (wheel != null && wheel.collider != null)
                { wheel.collider.motorTorque = 0f; wheel.collider.brakeTorque = Car.brakeTorque; }
        Car.enabled = false;
        hudWasEnabled = hud != null && hud.enabled;
        nitroWasEnabled = nitro != null && nitro.enabled;
        followWasEnabled = follow != null && follow.enabled;
        if (hud != null) hud.enabled = false;
        if (nitro != null) nitro.enabled = false;
        if (follow != null) follow.enabled = false;
        previousCameraParent = view.transform.parent;
        view.transform.SetParent(walker.transform, false);
        view.transform.localPosition = new Vector3(0f, 1.65f, 0.12f);
        view.transform.localRotation = Quaternion.identity;
        pitch = 0f;
        verticalVelocity = 0f;
        walkingVelocity = Vector2.zero;
        previousCursorLock = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
        IsOnFoot = true;
        SetLooking(true);
    }

    private void EnterCar()
    {
        GetComponent<GarageWorkshopInteractions>()?.CloseDoors();
        RestoreVillaGalleryFieldOfView();
        VehicleMenuOpen = false;
        IsOnFoot = false;
        view.transform.SetParent(previousCameraParent, true);
        if (follow != null) follow.enabled = followWasEnabled;
        if (hud != null) hud.enabled = hudWasEnabled;
        if (nitro != null) nitro.enabled = nitroWasEnabled;
        Car.enabled = true;
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
        Destroy(walker);
        walker = null;
        character = null;
        avatar = null;
    }

    internal void SeatForPrologue() { if (IsOnFoot) EnterCar(); }

    private void CreateBody()
    {
        avatar = NeonCharacterPresence.Create(NeonCharacterRegistry.Load("player"), walker.transform);
        avatar?.ConfigureFirstPerson();
    }

    internal NeonCharacterPresence WalkingAvatar => avatar;
    internal void ShowBodyForOutsideCamera(bool visible) => avatar?.SetFullBody(visible);
    internal void RenderBodyInMirror(bool reflecting) => avatar?.RenderFullReflection(reflecting);

    private void SetLooking(bool value)
    {
        looking = value;
        Cursor.lockState = value ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !value;
    }

    // Pause walking and release the pointer while interacting with the car UI.
    public void SetVehicleMenuOpen(bool value)
    {
        if (VehicleMenuOpen == value) return;
        if (value && !IsOnFoot) return;
        VehicleMenuOpen = value;
        if (value)
        {
            lookingBeforeVehicleMenu = looking;
            SetLooking(false);
            avatar?.PlayerMovement(Vector3.zero, false, pitch);
        }
        else if (IsOnFoot)
        {
            vehicleMenuClosedFrame = Time.frameCount;
            SetLooking(lookingBeforeVehicleMenu);
        }
    }

    private void OnDisable()
    {
        if (IsOnFoot && view != null) EnterCar();
        else RestoreVillaGalleryFieldOfView();
    }

    private void DrawWalkingReticle()
    {
        var map = FindFirstObjectByType<NeonWorldMap>();
        var access = GetComponent<NeonVillaPedestrianAccess>();
        if ((map != null && map.IsOpen) || (access != null && access.IsCrossing)) return;
        float scale = Mathf.Clamp(Screen.height / 720f, .8f, 1.5f);
        float cx = Screen.width * .5f, cy = Screen.height * .5f;
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, .6f);
        GUI.DrawTexture(new Rect(cx - 2.5f * scale, cy - 2.5f * scale, 5f * scale, 5f * scale), Texture2D.whiteTexture);
        GUI.color = new Color(1f, 1f, 1f, .9f);
        GUI.DrawTexture(new Rect(cx - 1f * scale, cy - 1f * scale, 2f * scale, 2f * scale), Texture2D.whiteTexture);
        GUI.color = previous;
        string text = null;
        bool aimedVehicle = TryGetAimedVehicle(out string aimedId);
        if (aimedVehicle) text = "TAB – Fahrzeug auswählen · " + NeonVehiclePerformance.Saved(aimedId).Label;
        else if (IsAimingAtFrontDoor()) text = NeonInputBindings.Label(NeonInputBindings.Action.Interact) + (access.DoorFullyOpen ? "  Haustür schließen" : "  Haustür öffnen");
        else if (NeonDealerSeller.Nearby(view, PlayerTransform) is NeonDealerSeller seller)
            text = NeonInputBindings.Label(NeonInputBindings.Action.Interact) + "  " + seller.Site.Seller + " ansprechen";
        else if (NeonDealerExhibit.Nearby(view, PlayerTransform) is NeonDealerExhibit exhibit)
            text = "TAB / " + NeonInputBindings.Label(NeonInputBindings.Action.Interact) + "  " + VillaVehicleSelection.DisplayName(exhibit.Model) + " ansehen";
        if (text == null) return;
        if (reticleHintStyle == null) reticleHintStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        reticleHintStyle.fontSize = Mathf.RoundToInt(13f * scale);
        reticleHintStyle.normal.textColor = Color.white;
        if (aimedVehicle)
        {
            float width = Mathf.Min(320f * scale, reticleHintStyle.CalcSize(new GUIContent(text)).x + 18f * scale);
            GUI.color = new Color(0f, 0f, 0f, .68f);
            GUI.DrawTexture(new Rect(cx - width * .5f, cy + 14f * scale, width, 25f * scale), Texture2D.whiteTexture);
            GUI.color = previous;
        }
        GUI.Label(new Rect(cx - 160f * scale, cy + 14f * scale, 320f * scale, 25f * scale), text, reticleHintStyle);
    }

    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (!IsOnFoot && NeonFirstDrive.ShowingOpening && Time.time >= blockedUntil) return;
        if (NeonPauseMenu.IsPaused) return;
        if (view == null || garage == null || VehicleMenuOpen || (tuning != null && tuning.ShopOpen)) return;
        if (IsOnFoot && walker != null && NeonUsedCarLot.Active != null && NeonUsedCarLot.InsideHall(walker.transform.position))
        {
            if (Event.current.type != EventType.Repaint || NeonWorldLoading.IsLoading ||
                NeonProloguePickup.Showing || NeonCustomerDeliveryController.LoanRunning) return;
            DrawWalkingReticle();
            return;
        }
        if (NeonPrologueData.Pending || NeonCustomerDeliveryController.LoanRunning || NeonSceneAwakens.FinaleInteractionVisible) return;
        if (IsOnFoot) DrawWalkingReticle();
        bool atBench = IsOnFoot && CarAtWorkshop() && walker != null && NeonTuningWorkshop.IsAtWorkBench(walker.transform.position);
        string interact = NeonInputBindings.Label(NeonInputBindings.Action.Interact);
        var selection = GetComponent<VillaVehicleSelection>();
        bool garageMenu = selection != null && selection.enabled && selection.IsInside;
        string hint = IsOnFoot ? (atBench && NearCar() ? interact + "  Tuning · zum Einsteigen vom Tisch weggehen" : NearCar() && !garageMenu ? interact + "  Einsteigen" : null) :
            (CarInGarage() || CarAtWorkshop() || CarNearVilla() || CanWalkAt(transform.position)) &&
            Car.SpeedKmh < 3f ? interact + "  Aussteigen" : null;
        if (!IsOnFoot && Time.time < blockedUntil) hint = "Kein Platz zum Aussteigen – Auto umparken";
        if (IsOnFoot && !VehicleMenuOpen && NeonPropertyBroker.CanSpeak(view, PlayerTransform))
            hint = interact + "  Mit Lea über Immobilien sprechen";
        if (IsOnFoot && NeonDealerExhibit.Nearby(view, PlayerTransform)?.UsedOffer != null)
            hint = "Tab  Gebrauchtwagen ansehen";
        if (hint == null) return;
        if (LiftRaised()) hint = "Hebebühne mit " + NeonInputBindings.Label(NeonInputBindings.Action.Lift) + " absenken, bevor du " + (IsOnFoot ? "einsteigst" : "aussteigst");
        if (IsOnFoot && !looking) hint += "  ·  Klicken zum Umsehen";
        if (hintStyle == null)
            hintStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        float scale = Mathf.Clamp(Screen.height / 720f, 0.8f, 1.5f);
        hintStyle.fontSize = Mathf.RoundToInt(13f * scale);
        float width = Mathf.Min(Screen.width-24f,hintStyle.CalcSize(new GUIContent(hint)).x+28f*scale);
        GUI.Box(new Rect((Screen.width - width) * 0.5f, Screen.height - 96f * scale, width, 34f * scale), hint, hintStyle);
    }
}



