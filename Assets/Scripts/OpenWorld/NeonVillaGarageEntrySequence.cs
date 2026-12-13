using UnityEngine;

// A brief exterior shot using the real existing chassis and camera. The
// separate villa interior remains owned by VillaGarageTransition.
[DisallowMultipleComponent]
public sealed class NeonVillaGarageEntrySequence : MonoBehaviour
{
    private enum Phase { Idle, WaitingForDoor, Driving, FadeIn }
    private float DriveDuration => route?.Duration ?? 2.5f;
    private const float FadeDuration = .45f;
    private Phase phase;
    private VillaGarageTransition transition;
    private PrototypeCarController car;
    private Rigidbody body;
    private GarageFirstPerson walker;
    private PrototypeFollowCamera follow;
    private NeonExteriorGarageDoor entryDoor;
    private Camera view;
    private VehicleNitro nitro;
    private PrototypeDrivingHUD hud;
    private GarageWorkshopInteractions workshop;
    private bool carEnabled, walkerEnabled, followEnabled, nitroEnabled, hudEnabled, workshopEnabled;
    private bool originalKinematic, controlsHeld;
    private RigidbodyConstraints originalConstraints;
    private Vector3 originalPosition, originalVelocity, originalAngularVelocity, destination;
    private Quaternion originalRotation;
    private Vector3 originalCameraPosition, shotStartPosition;
    private Quaternion originalCameraRotation;
    private float originalFov, originalNearClip, elapsed;
    public bool Playing => phase != Phase.Idle;

    // Optional property route. Without one, every value below keeps the
    // original Sa Cala behaviour (rotation, shot, door and EnterVilla).
    internal sealed class Route
    {
        public Quaternion EndRotation = Quaternion.Euler(0f, -90f, 0f);
        public Vector3 ShotOffset = new Vector3(6.2f, 2.65f, -5.2f);
        public Vector3 ShotDrift = new Vector3(-2f, .12f, .65f);
        public System.Func<bool> DoorOpen;                  // null: nothing to wait for
        public System.Action RequestDoor;
        public System.Func<Vector3, Vector3, bool, bool> PathClear; // from, to, ignore door
        public System.Func<bool> Complete;
        public float Duration = 2.5f;
        public System.Func<float,Pose> ParkingPose;
        public System.Func<Pose,bool> ParkingClear;
        public System.Func<float,Vector3> ParkingCamera;
    }
    private Route route;
    private Quaternion endRotation = Quaternion.Euler(0f, -90f, 0f);
    private Vector3 shotDrift = new Vector3(-2f, .12f, .65f);

    internal bool BeginRoute(VillaGarageTransition owner, PrototypeCarController currentCar, Rigidbody currentBody,
                             GarageFirstPerson currentWalker, PrototypeFollowCamera currentFollow, Camera currentView,
                             Vector3 end, Route property)
    {
        if (property == null || property.PathClear == null || property.Complete == null) return false;
        return Begin(owner, currentCar, currentBody, currentWalker, currentFollow, currentView, end, (NeonExteriorGarageDoor)null, property);
    }

    public bool Begin(VillaGarageTransition owner, PrototypeCarController currentCar, Rigidbody currentBody,
                      GarageFirstPerson currentWalker, PrototypeFollowCamera currentFollow, Camera currentView,
                      Vector3 end, NeonExteriorGarageDoor door = null)
        => Begin(owner, currentCar, currentBody, currentWalker, currentFollow, currentView, end, door, null);

    private bool Begin(VillaGarageTransition owner, PrototypeCarController currentCar, Rigidbody currentBody,
                       GarageFirstPerson currentWalker, PrototypeFollowCamera currentFollow, Camera currentView,
                       Vector3 end, NeonExteriorGarageDoor door, Route property)
    {
        if (Playing || owner == null || currentCar == null || currentBody == null || currentWalker == null || currentView == null)
            return false;
        transition = owner; car = currentCar; body = currentBody; walker = currentWalker;
        follow = currentFollow; view = currentView; destination = end; entryDoor = door; route = property;
        endRotation = route != null ? route.EndRotation : Quaternion.Euler(0f, -90f, 0f);
        shotDrift = route != null ? route.ShotDrift : new Vector3(-2f, .12f, .65f);
        nitro = GetComponent<VehicleNitro>();
        hud = GetComponent<PrototypeDrivingHUD>();
        workshop = GetComponent<GarageWorkshopInteractions>();
        carEnabled = car.enabled; walkerEnabled = walker.enabled;
        followEnabled = follow != null && follow.enabled;
        nitroEnabled = nitro != null && nitro.enabled;
        hudEnabled = hud != null && hud.enabled;
        workshopEnabled = workshop != null && workshop.enabled;
        originalKinematic = body.isKinematic;
        originalConstraints = body.constraints;
        originalPosition = body.position; originalRotation = body.rotation;
        originalVelocity = body.linearVelocity; originalAngularVelocity = body.angularVelocity;
        originalCameraPosition = view.transform.position; originalCameraRotation = view.transform.rotation;
        originalFov = view.fieldOfView; originalNearClip = view.nearClipPlane;
        controlsHeld = true;
        car.ClearDriverInput();
        if (followEnabled) follow.enabled = false;
        if (walkerEnabled) walker.enabled = false; // Walker is seated at this point.
        if (nitroEnabled) nitro.enabled = false;
        if (hudEnabled) hud.enabled = false;
        if (workshopEnabled) workshop.enabled = false;
        if (carEnabled) car.enabled = false;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        // Blend from the player's current view into a moving exterior shot;
        // do not abruptly snap the camera when the trigger is crossed.
        shotStartPosition = originalPosition + (route != null ? route.ShotOffset : new Vector3(6.2f, 2.65f, -5.2f));
        elapsed = 0f;
        if (route != null && route.DoorOpen != null && !route.DoorOpen())
        {
            if (route.RequestDoor != null) route.RequestDoor();
            phase = Phase.WaitingForDoor;
        }
        else if (route == null && entryDoor != null && !entryDoor.IsFullyOpen)
        {
            entryDoor.RequestOpen();
            phase = Phase.WaitingForDoor;
        }
        else phase = Phase.Driving;
        return true;
    }

    private bool PathClear(Vector3 from, Vector3 to, bool ignoreDoor) => route != null
        ? route.PathClear(from, to, ignoreDoor)
        : transition.IsEntryPathClear(from, to, ignoreDoor ? entryDoor : null);

    private void FixedUpdate()
    {
        if (phase == Phase.Idle || Time.timeScale <= 0f || NeonPauseMenu.IsPaused) return;
        if (phase == Phase.FadeIn)
        {
            elapsed += Time.fixedDeltaTime;
            if (elapsed >= FadeDuration) phase = Phase.Idle;
            return;
        }
        if (transition == null || !transition.isActiveAndEnabled || body == null || view == null)
        { Cancel(); return; }
        if (phase == Phase.WaitingForDoor)
        {
            elapsed += Time.fixedDeltaTime;
            bool doorMissing = route != null ? route.DoorOpen == null : entryDoor == null;
            if (doorMissing || elapsed > 10f || !PathClear(body.position, destination, true))
            { RestoreControls(false); phase = Phase.Idle; transition.EntryInterrupted(); return; }
            if (!(route != null ? route.DoorOpen() : entryDoor.IsFullyOpen)) return;
            elapsed = 0f;
            phase = Phase.Driving;
        }
        elapsed += Time.fixedDeltaTime;
        float seconds=Mathf.Min(elapsed, DriveDuration);
        float t = Mathf.SmoothStep(0f, 1f, seconds / DriveDuration);
        Pose next = route?.ParkingPose != null ? route.ParkingPose(seconds) :
            new Pose(Vector3.Lerp(originalPosition, destination, t), Quaternion.Slerp(originalRotation, endRotation, t));
        if (!(route?.ParkingClear != null ? route.ParkingClear(next) : PathClear(body.position, destination, false)))
        {
            // An obstacle appeared. Stop where we are, restore control and
            // require the path to be clear before a fresh attempt.
            RestoreControls(false);
            phase = Phase.Idle;
            transition.EntryInterrupted();
            return;
        }
        body.position = next.position;
        body.rotation = next.rotation;
        Physics.SyncTransforms();
        if (elapsed < DriveDuration) return;
        // At this point the image is black. Restore the original camera and
        // component states before EnterVilla: the walking controller records
        // them when it takes over the view in the garage.
        RestoreControls(false);
        phase = Phase.FadeIn;
        elapsed = 0f;
        if (!(route != null ? route.Complete() : transition.EnterVilla())) transition.EntryInterrupted();
    }

    private void LateUpdate()
    {
        if (phase != Phase.Driving || Time.timeScale <= 0f || NeonPauseMenu.IsPaused || view == null || body == null) return;
        float progress = Mathf.Clamp01(elapsed / DriveDuration);
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / .4f));
        Vector3 shotPosition = route?.ParkingCamera != null ? route.ParkingCamera(elapsed) : shotStartPosition + shotDrift * progress;
        Vector3 cameraPosition = Vector3.Lerp(originalCameraPosition, shotPosition, blend);
        Vector3 lookDirection = body.position + Vector3.up * .8f - cameraPosition;
        view.transform.position = cameraPosition;
        if (lookDirection.sqrMagnitude > .001f)
            view.transform.rotation = Quaternion.Slerp(originalCameraRotation, Quaternion.LookRotation(lookDirection), blend);
        view.fieldOfView = Mathf.Lerp(originalFov, 48f, blend);
    }

    public void Cancel()
    {
        if (!Playing && !controlsHeld) return;
        if (controlsHeld)
        {
            // On a non-pause interruption, roll back only if the path remains
            // free; otherwise stay put and stop, rather than moving into an actor.
            bool canRollback = route?.ParkingPose == null && transition != null && body != null && PathClear(body.position, originalPosition, false);
            if (canRollback && body != null)
            {
                body.position = originalPosition;
                body.rotation = originalRotation;
                Physics.SyncTransforms();
            }
            RestoreControls(canRollback);
            if (transition != null) transition.EntryInterrupted();
        }
        phase = Phase.Idle;
    }

    private void RestoreControls(bool restoreVelocity)
    {
        if (!controlsHeld) return;
        controlsHeld = false;
        if (body != null)
        {
            body.isKinematic = originalKinematic;
            body.constraints = originalConstraints;
            if (!originalKinematic)
            {
                body.linearVelocity = restoreVelocity ? originalVelocity : Vector3.zero;
                body.angularVelocity = restoreVelocity ? originalAngularVelocity : Vector3.zero;
                body.WakeUp();
            }
        }
        if (view != null)
        {
            view.transform.SetPositionAndRotation(originalCameraPosition, originalCameraRotation);
            view.fieldOfView = originalFov;
            view.nearClipPlane = originalNearClip;
        }
        if (follow != null) follow.enabled = followEnabled;
        if (car != null) { car.ClearDriverInput(); car.enabled = carEnabled; }
        if (walker != null) walker.enabled = walkerEnabled;
        if (nitro != null) nitro.enabled = nitroEnabled;
        if (hud != null) hud.enabled = hudEnabled;
        if (workshop != null) workshop.enabled = workshopEnabled;
        Input.ResetInputAxes();
    }

    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (!Playing || Time.timeScale <= 0f || NeonPauseMenu.IsPaused) return;
        float alpha = phase == Phase.Driving
            ? Mathf.InverseLerp(DriveDuration - FadeDuration, DriveDuration, elapsed)
            : 1f - Mathf.Clamp01(elapsed / FadeDuration);
        if (alpha <= 0f) return;
        Color previous = GUI.color;
        int depth = GUI.depth;
        GUI.depth = -1000;
        GUI.color = new Color(0f, 0f, 0f, alpha);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previous;
        GUI.depth = depth;
    }

    private void OnDisable() { Cancel(); }
    private void OnDestroy() { Cancel(); }
}
