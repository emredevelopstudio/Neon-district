using System;
using System.Collections.Generic;
using UnityEngine;

// C or the on-screen button cycles through the available driving views.
public sealed class PrototypeFollowCamera : MonoBehaviour
{
    public Transform target;
    public Vector3 offset = new Vector3(0f, 2.2f, -8.8f);
    public float lookHeight = 0.35f;
    public float lookAhead = 10f;
    public float positionSmoothTime = 0.18f;
    public float rotationSpeed = 7f;
    // Read the same road speed as the dashboard. A wider view and a lower chase
    // camera expose nearby road detail while the world stays fixed in metres.
    public float speedFieldOfViewIncrease = 10f;
    public float speedFieldOfViewStartKmh = 15f;
    public float speedFieldOfViewFullKmh = 320f;
    public float speedFieldOfViewSmooth = 3.5f;
    [Header("Speed feedback")]
    [Range(0f, 1f)] public float speedEffectStrength = 1f;
    public float highSpeedCameraLowering = 0.95f;
    public float highSpeedCameraApproach = 1.10f;
    public float nitroFieldOfViewIncrease = 4f;
    public float accelerationCameraTravel = 0.22f;
    public float nitroCameraTravel = 0.12f;
    public float highSpeedShake = 0.025f;
    public float feedbackSmooth = 5f;
    // Road feel on top of the base speed lens: a further gentle widening between 80 and
    // 220 km/h and a faint tremor on asphalt. Both follow the menu's "Geschwindigkeits-
    // effekte" strength like the speed blur (0 % switches them off).
    internal static bool Dynamics = true;
    internal static float DynamicsFieldOfView = 5f, DynamicsStartKmh = 80f, DynamicsFullKmh = 220f;
    internal static float DynamicsShake = .011f, DynamicsShakeStartKmh = 130f, DynamicsShakeFullKmh = 250f;
    private float asphalt = 1f, asphaltTarget = 1f, nextAsphaltCheck;

    // A shared lens keeps the cockpit zoom consistent between vehicle models.
    public const float CockpitFieldOfView = 65f;
    private static readonly Vector3 OriginalDriverEye = new Vector3(-0.36f, 0.38f, -0.05f);
    private Vector3 driverEye = OriginalDriverEye;
    private float cockpitPitch;
    // Retained separately so older visual checks can select the chase view.
    private bool firstPerson = false;
    private enum OutsideView { Hood, Near, Far }
    private OutsideView outsideView = OutsideView.Near;
    private Vector3 hoodPosition = new Vector3(0f, 0.55f, 1.05f);
    private float lookYaw;
    private float lookPitch;
    private float orbitYaw;
    private float orbitPitch;
    private bool mouseLookCaptured;
    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;
    public bool IsFirstPerson => firstPerson;
    public Vector3 DriverEyeLocal => driverEye;
    public bool ForceChaseView { get; private set; }

    // Optional presentation view in the villa. The driving and walking cameras
    // keep their existing behaviour when this mode is off.
    private bool showroomActive;
    private float showroomYaw = 135f, showroomPitch = 10f, showroomZoom = 1f;
    private Vector3 showroomPan;
    private Vector3 showroomVelocity;
    private Bounds showroomLocalBounds = new Bounds(new Vector3(0f, 0f, 0f), new Vector3(2f, 1.5f, 4.6f));
    private Transform showroomVisual;
    private float nextShowroomBoundsRefresh;
    public bool ShowroomActive => showroomActive;
    public Bounds ShowroomBounds => showroomLocalBounds;

    // yaw 0 is the rear, 180 the front and 135 a front three-quarter view.
    public void SetShowroomView(float yawDegrees, float pitchDegrees, float zoomFactor = 1f)
    {
        // The parking bays flank a central aisle. Choose the inward-facing
        // three-quarter side so the preset does not put the camera outside a wall.
        float yaw = Mathf.Repeat(yawDegrees, 360f);
        if (target != null && Mathf.Abs(yaw - 135f) < .01f && target.position.x < 0f) yaw = 225f;
        showroomYaw = yaw;
        // Looking down a long bounding box from directly in front/behind
        // forces excessive empty framing around imaginary high bumper corners.
        // A nearly level presentation keeps the whole car larger in view.
        bool endView = Mathf.Abs(Mathf.DeltaAngle(yawDegrees, 0f)) < .1f || Mathf.Abs(Mathf.DeltaAngle(yawDegrees, 180f)) < .1f;
        showroomPitch = endView ? Mathf.Clamp(pitchDegrees, -2f, 2f) : Mathf.Clamp(pitchDegrees, -5f, 50f);
        showroomZoom = Mathf.Clamp(zoomFactor, .6f, 2.5f);
        showroomPan = Vector3.zero;
    }

    public void SetShowroomActive(bool active)
    {
        if (active && (target == null || viewCamera == null)) return;
        if (showroomActive == active) return;
        ReleaseMouseLook();
        showroomActive = active;
        showroomVelocity = Vector3.zero;
        showroomPan = Vector3.zero;
        showroomVisual = null;
        nextShowroomBoundsRefresh = 0f;
        if (active)
        {
            SetShowroomView(135f, 10f, 1f);
            SetObstructionsVisible(true);
        }
        else
        {
            if (viewCamera != null) { viewCamera.fieldOfView = originalFieldOfView; viewCamera.nearClipPlane = originalNearClip; }
            SetObstructionsVisible(!firstPerson);
            velocity = Vector3.zero;
        }
    }

    // Positions are in the shared vehicle chassis, after the imported model
    // has been aligned and scaled. Unsupported cars skip the cockpit.
    public void SetVehicleCockpit(string vehicleId)
    {
        ReleaseMouseLook();
        cockpitPitch = 0f;
        switch (vehicleId)
        {
            case "bmw":
                // The supplied E92 GTS has its own seat and dashboard; retain
                // the original eye position only for the legacy-model fallback.
                bool gts = target != null && target.Find("Selected car - bmw") != null;
                driverEye = gts ? new Vector3(-.36f, .29f, -.12f) : OriginalDriverEye;
                if (gts) cockpitPitch = 3f;
                SetForceChaseView(false); break;
            case "bmw_m4_f82":
                // Bring the driver's seat closer to the F82 steering wheel;
                // this same eye point is also used in the workshop cockpit view.
                driverEye = new Vector3(-0.36f, 0.25f, -0.127f);
                cockpitPitch = 3f;
                SetForceChaseView(false);
                break;
            case "bmw_m4_g82": driverEye = new Vector3(-0.36f, 0.34f, -0.169f); SetForceChaseView(false); break;
            case "bugatti_chiron": driverEye = new Vector3(-.39f, .29f, .128f); SetForceChaseView(false); break;
            case "porsche_911_turbo_s": driverEye = new Vector3(-.36f, .16f, -.253f); SetForceChaseView(false); break;
            case "bmw_m8_f92": driverEye = new Vector3(-.36f, .35f, -.23f); cockpitPitch = 3f; SetForceChaseView(false); break;
            // Raise the F90 driver's eye slightly so the complete instrument
            // cluster is visible through the wheel while the windshield stays clear.
            case "bmw_m5_f90": driverEye = new Vector3(-.36f, .37f, -.115f); cockpitPitch = 3f; SetForceChaseView(false); break;
            case "audi_r8_v10_gt": driverEye = new Vector3(-.36f, .24f, -.18f); cockpitPitch = 3f; SetForceChaseView(false); break;
            // R34 Z-Tune: right-hand drive, aligned with the original wheel and instruments.
            case "nissan_skyline_rb26": driverEye = new Vector3(.35f, .35f, -.22f); cockpitPitch = 3f; SetForceChaseView(false); break;
            case "nissan_gtr_r35_nismo": driverEye = new Vector3(-.36f, .34f, -.38f); cockpitPitch = 3f; SetForceChaseView(false); break;
            case "toyota_supra_a80": driverEye = new Vector3(-.36f, .34f, -.38f); cockpitPitch = 3f; SetForceChaseView(false); break;
            case "porsche_911_gt2_rs": driverEye = new Vector3(-.34f, .35f, -.27f); cockpitPitch = 3f; SetForceChaseView(false); break;
            case "lamborghini_svj":
                // Match the other cockpits' eye-to-wheel distance while keeping
                // the driver below the roof edge and instruments in view.
                driverEye = new Vector3(-0.40f, 0.25f, -0.066f);
                cockpitPitch = 3f;
                SetForceChaseView(false);
                break;
            case "ferrari_laferrari": driverEye = new Vector3(-.34f,.15f,-.14f); cockpitPitch=3f; SetForceChaseView(false); break;
            case "porsche_911_gt3_rs_992": driverEye = new Vector3(-.34f,.36f,-.26f); cockpitPitch=3f; SetForceChaseView(false); break;
            case "c63_coupe": driverEye = new Vector3(-0.33f, 0.34f, -0.06f); SetForceChaseView(false); break;
            // X290 left-hand drive: 0.56 m from the measured AMG steering-wheel centre,
            // matching the eye-to-wheel framing of the C63 and the other cockpits.
            case MercedesAmgGt63Visuals.Id: driverEye = new Vector3(-.405f, .36f, -.085f); cockpitPitch = 3f; SetForceChaseView(false); break;
            default: driverEye = OriginalDriverEye; SetForceChaseView(true); break;
        }
        velocity = Vector3.zero;
        lookYaw = lookPitch = orbitYaw = orbitPitch = 0f;
    }

    public void SetForceChaseView(bool force)
    {
        if (force) ReleaseMouseLook();
        ForceChaseView = force;
        if (force && firstPerson)
        {
            firstPerson = false;
            outsideView = OutsideView.Near;
            SetObstructionsVisible(true);
            SnapToChase();
        }
    }
    private Vector3 velocity;
    private Transform followedTarget;
    private Vector3 lastTargetPosition;
    private Camera viewCamera;
    private Transform speedTarget;
    private PrototypeCarController speedController;
    private Rigidbody speedBody;
    private VehicleNitro speedNitro;
    private Vector3 lastBodyVelocity;
    private float smoothedAcceleration;
    private float smoothedNitro;
    private float speedEffect;
    private float smoothedRoadSpeedEffect;
    private float speedFieldOfViewBonus;
    private float originalNearClip;
    private float originalFieldOfView;
    private GUIStyle viewButtonStyle;
    private GUIStyle hintStyle;
    private Texture2D viewButtonBackground;
    private readonly List<Renderer> cockpitObstructions = new List<Renderer>();
    private readonly List<bool> obstructionWasEnabled = new List<bool>();

    private void Awake()
    {
        viewCamera = GetComponent<Camera>();
        if (viewCamera != null)
        {
            originalNearClip = viewCamera.nearClipPlane;
            originalFieldOfView = viewCamera.fieldOfView;
        }

        if (target != null)
        {
            foreach (Renderer part in target.GetComponentsInChildren<Renderer>(true))
            {
                if (!part.name.StartsWith("e92_rollcage_gts_", StringComparison.OrdinalIgnoreCase) && !part.name.StartsWith("e92_sunvisor_", StringComparison.OrdinalIgnoreCase)) continue;
                cockpitObstructions.Add(part);
                obstructionWasEnabled.Add(part.enabled);
            }
        }
        SetObstructionsVisible(!firstPerson);
    }

    internal bool PreservePausedView { get; set; }
    private void OnEnable()
    {
        if (PreservePausedView) return;
        SetObstructionsVisible(!firstPerson);
        if (!firstPerson && outsideView != OutsideView.Hood) SnapToChase();
    }

    private void OnDisable()
    {
        if (PreservePausedView) return;
        SetShowroomActive(false);
        ReleaseMouseLook();
        SetObstructionsVisible(true);
        speedFieldOfViewBonus = 0f;
        smoothedRoadSpeedEffect = 0f;
        smoothedAcceleration = smoothedNitro = 0f;
        speedTarget = null;
        if (viewCamera != null) viewCamera.fieldOfView = originalFieldOfView;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) ReleaseMouseLook();
    }

    private void OnDestroy()
    {
        if (viewButtonBackground != null) Destroy(viewButtonBackground);
    }

    private void SetObstructionsVisible(bool visible)
    {
        for (int i = 0; i < cockpitObstructions.Count; i++)
            if (cockpitObstructions[i] != null)
                cockpitObstructions[i].enabled = visible && obstructionWasEnabled[i];
    }

    private void Update()
    {
        VehicleTuning tuning = target != null ? target.GetComponent<VehicleTuning>() : null;
        if ((tuning != null && tuning.ShopOpen) || !Application.isFocused)
        {
            if (tuning != null && tuning.ShopOpen) SetShowroomActive(false);
            ReleaseMouseLook();
            return;
        }
        var villa = target != null ? target.GetComponent<VillaGarageTransition>() : null;
        var walker = target != null ? target.GetComponent<GarageFirstPerson>() : null;
        bool showroomAvailable = villa != null && villa.InVilla && (walker == null || !walker.IsOnFoot);
        if (showroomActive && !showroomAvailable) SetShowroomActive(false);
        if (showroomAvailable && NeonInputBindings.GetDown(NeonInputBindings.Action.Showroom)) SetShowroomActive(!showroomActive);
        if (showroomActive)
        {
            if (NeonInputBindings.GetDown(NeonInputBindings.Action.Camera)) { SetShowroomActive(false); return; }
            if (NeonInputBindings.GetDown(NeonInputBindings.Action.ShowroomFront)) SetShowroomView(180f, 10f, 1f);
            if (NeonInputBindings.GetDown(NeonInputBindings.Action.ShowroomRear)) SetShowroomView(0f, 10f, 1f);
            if (NeonInputBindings.GetDown(NeonInputBindings.Action.ShowroomAngle)) SetShowroomView(135f, 10f, 1f);
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > .001f) showroomZoom = Mathf.Clamp(showroomZoom * Mathf.Exp(-scroll * 1.4f), .6f, 2.5f);
            if (Input.GetMouseButton(2))
            {
                Quaternion orbit = Quaternion.Euler(showroomPitch, showroomYaw, 0f);
                showroomPan -= (orbit * Vector3.right * Input.GetAxis("Mouse X") + orbit * Vector3.up * Input.GetAxis("Mouse Y")) * .025f * showroomZoom;
                Vector3 e = showroomLocalBounds.extents;
                showroomPan.x = Mathf.Clamp(showroomPan.x, -e.x, e.x);
                showroomPan.y = Mathf.Clamp(showroomPan.y, -e.y, e.y);
                showroomPan.z = Mathf.Clamp(showroomPan.z, -e.z, e.z);
            }
            if (Input.GetMouseButton(1))
            {
                if (!mouseLookCaptured)
                {
                    previousCursorLock = Cursor.lockState; previousCursorVisible = Cursor.visible;
                    mouseLookCaptured = true; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
                }
                showroomYaw = Mathf.Repeat(showroomYaw + Input.GetAxis("Mouse X") * 2.2f * NeonGameSettings.LookSensitivity, 360f);
                showroomPitch = Mathf.Clamp(showroomPitch + Input.GetAxis("Mouse Y") * 2.2f * NeonGameSettings.LookSensitivity, -5f, 50f);
            }
            else ReleaseMouseLook();
            return;
        }
        if (NeonInputBindings.GetDown(NeonInputBindings.Action.Camera)) ToggleView();
        // Lock only while looking, then restore the previous cursor state so
        // driving controls and the separate walking controller keep theirs.
        bool canLook = firstPerson || outsideView != OutsideView.Hood;
        if (canLook && Input.GetMouseButton(1))
        {
            if (!mouseLookCaptured)
            {
                previousCursorLock = Cursor.lockState;
                previousCursorVisible = Cursor.visible;
                mouseLookCaptured = true;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (firstPerson)
            {
                lookYaw = Mathf.Clamp(lookYaw + Input.GetAxis("Mouse X") * 2.2f * NeonGameSettings.LookSensitivity, -110f, 110f);
                lookPitch = Mathf.Clamp(lookPitch - Input.GetAxis("Mouse Y") * 2.2f * NeonGameSettings.LookSensitivity, -45f, 45f);
            }
            else
            {
                orbitYaw = Mathf.Repeat(orbitYaw + Input.GetAxis("Mouse X") * 2.2f * NeonGameSettings.LookSensitivity, 360f);
                orbitPitch = Mathf.Clamp(orbitPitch + Input.GetAxis("Mouse Y") * 2.2f * NeonGameSettings.LookSensitivity, -10f, 35f);
            }
        }
        else ReleaseMouseLook();
    }

    private void ReleaseMouseLook()
    {
        if (!mouseLookCaptured) return;
        mouseLookCaptured = false;
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
    }

    internal void RecenterAfterVehicleReset()
    {
        ReleaseMouseLook();
        lookYaw = lookPitch = orbitYaw = orbitPitch = 0f;
        PrepareAfterWorldLoad();
    }

    // Loading may suspend LateUpdate while the target is moved to a saved
    // location. Prepare its current view once, without cycling camera modes.
    public void PrepareAfterWorldLoad()
    {
        if (target == null) return;
        velocity = showroomVelocity = Vector3.zero;
        // Do not carry acceleration, nitro or smoothing history across a load.
        // Cache the current body velocity so the next physics step starts clean.
        speedTarget = null;
        CacheSpeedTarget();
        if (showroomActive) { UpdateShowroomCamera(true); return; }
        SetObstructionsVisible(!firstPerson);
        if (firstPerson || outsideView == OutsideView.Hood) { LateUpdate(); return; }
        UpdateSpeedFeedback();
        if (viewCamera != null) viewCamera.nearClipPlane = originalNearClip;
        SnapToChase();
    }

    private void LateUpdate()
    {
        if (target == null) return;
        if (showroomActive) { UpdateShowroomCamera(); return; }
        UpdateSpeedFeedback();
        Vector3 feedback = CameraFeedbackOffset();
        if (firstPerson)
        {
            transform.SetPositionAndRotation(target.TransformPoint(driverEye + feedback * 0.15f), target.rotation * Quaternion.Euler(cockpitPitch + lookPitch, lookYaw, 0f));
            if (viewCamera != null)
            {
                viewCamera.nearClipPlane = 0.05f;
            }
            return;
        }

        if (outsideView == OutsideView.Hood)
        {
            transform.SetPositionAndRotation(target.TransformPoint(hoodPosition + feedback * 0.25f), target.rotation);
            if (viewCamera != null) viewCamera.nearClipPlane = 0.05f;
            return;
        }

        if (viewCamera != null) viewCamera.nearClipPlane = originalNearClip;
        Vector3 forward = Vector3.ProjectOnPlane(target.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        Quaternion heading = Quaternion.LookRotation(forward.normalized, Vector3.up);
        Quaternion orbitHeading = heading * Quaternion.Euler(0f, orbitYaw, 0f);
        Vector3 desired = target.position + orbitHeading * (Quaternion.Euler(orbitPitch, 0f, 0f) * ChaseOffset() + feedback);
        // Follow translation immediately; smooth only changes to the relative
        // camera offset so speed cannot pull the camera away from the car.
        if (followedTarget == target) transform.position += target.position - lastTargetPosition;
        else { followedTarget = target; transform.position = desired; velocity = Vector3.zero; }
        lastTargetPosition = target.position;
        transform.position = Vector3.SmoothDamp(transform.position, desired, ref velocity, positionSmoothTime);
        Vector3 direction = target.position + Vector3.up * lookHeight + orbitHeading * Vector3.forward * lookAhead - transform.position;
        if (direction.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction, Vector3.up), 1f - Mathf.Exp(-rotationSpeed * Time.deltaTime));
    }

    private void UpdateShowroomCamera(bool instant = false)
    {
        if (viewCamera == null) return;
        RefreshShowroomBounds();
        viewCamera.fieldOfView = 38f;
        viewCamera.nearClipPlane = .03f;
        Quaternion orbit = Quaternion.Euler(showroomPitch, showroomYaw, 0f);
        Vector3 outward = orbit * Vector3.back;
        Vector3 right = orbit * Vector3.right;
        Vector3 up = orbit * Vector3.up;
        Vector3 extents = showroomLocalBounds.extents;
        float verticalTan = Mathf.Tan(viewCamera.fieldOfView * Mathf.Deg2Rad * .5f);
        float horizontalTan = verticalTan * Mathf.Max(.4f, viewCamera.aspect);
        float distance = .5f;
        // Keep the model's bounding corners inside the frame with a small
        // margin. The model fills more of the frame than the driving camera.
        for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 corner = new Vector3(extents.x * x, extents.y * y, extents.z * z);
                    float depth = Vector3.Dot(corner, outward);
                    float horizontal = Mathf.Abs(Vector3.Dot(corner, right)) / (horizontalTan * .93f);
                    float vertical = Mathf.Abs(Vector3.Dot(corner, up)) / (verticalTan * .95f);
                    distance = Mathf.Max(distance, depth + Mathf.Max(horizontal, vertical));
                }
        distance = Mathf.Max(.7f, distance * showroomZoom);
        Vector3 center = target.TransformPoint(showroomLocalBounds.center + showroomPan);
        Vector3 desired = center + target.rotation * outward * distance;
        Vector3 ray = desired - center;
        if (ray.sqrMagnitude > .01f)
        {
            float clearDistance = ray.magnitude;
            foreach (RaycastHit hit in Physics.RaycastAll(center, ray / clearDistance, clearDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null || hit.collider.transform.IsChildOf(target)) continue;
                clearDistance = Mathf.Min(clearDistance, Mathf.Max(.5f, hit.distance - .2f));
            }
            desired = center + ray.normalized * clearDistance;
        }
        transform.position = instant ? desired : Vector3.SmoothDamp(transform.position, desired, ref showroomVelocity, .24f);
        Vector3 direction = center - transform.position;
        if (direction.sqrMagnitude > .001f)
            transform.rotation = instant ? Quaternion.LookRotation(direction, Vector3.up) : Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction, Vector3.up), 1f - Mathf.Exp(-8f * Time.deltaTime));
    }

    private void RefreshShowroomBounds()
    {
        Transform visual = target.Find("Imported BMW (visual)");
        var selection = target.GetComponent<VillaVehicleSelection>();
        if (selection != null)
        {
            Transform selected = target.Find("Selected car - " + selection.ActiveVehicleId);
            if (selected != null && selected.gameObject.activeInHierarchy) visual = selected;
        }
        if (visual == showroomVisual && Time.unscaledTime < nextShowroomBoundsRefresh) return;
        showroomVisual = visual;
        nextShowroomBoundsRefresh = Time.unscaledTime + 1f;
        if (visual == null) return;
        bool found = false;
        Bounds local = default;
        foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            Bounds world = renderer.bounds;
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                    {
                        Vector3 p = target.InverseTransformPoint(world.center + Vector3.Scale(world.extents, new Vector3(x, y, z)));
                        if (!found) { local = new Bounds(p, Vector3.zero); found = true; } else local.Encapsulate(p);
                    }
        }
        if (found && local.size.sqrMagnitude > .01f) showroomLocalBounds = local;
    }

    private void CacheSpeedTarget()
    {
        if (speedTarget != target)
        {
            speedTarget = target;
            speedController = target.GetComponent<PrototypeCarController>();
            speedBody = target.GetComponent<Rigidbody>();
            speedNitro = target.GetComponent<VehicleNitro>();
            lastBodyVelocity = speedBody != null ? speedBody.linearVelocity : Vector3.zero;
            smoothedAcceleration = smoothedNitro = 0f;
            smoothedRoadSpeedEffect = speedFieldOfViewBonus = 0f;
        }
    }

    // Sample and smooth the velocity change at the physics timestep. Sampling
    // it per rendered frame would amplify each discrete physics step at high FPS.
    private void FixedUpdate()
    {
        if (target == null) return;
        CacheSpeedTarget();
        float dt = Time.fixedDeltaTime;
        Vector3 currentVelocity = speedBody != null ? speedBody.linearVelocity : Vector3.zero;
        float acceleration = dt > 0.0001f && speedBody != null && !speedBody.isKinematic
            ? Vector3.Dot((currentVelocity - lastBodyVelocity) / dt, target.forward) : 0f;
        lastBodyVelocity = currentVelocity;
        float response = 1f - Mathf.Exp(-Mathf.Max(0.01f, feedbackSmooth) * dt);
        smoothedAcceleration = Mathf.Lerp(smoothedAcceleration, Mathf.Clamp(acceleration / 8f, -1f, 1f), response);
    }

    private void UpdateSpeedFeedback()
    {
        if (viewCamera == null) return;
        CacheSpeedTarget();
        float response = 1f - Mathf.Exp(-Mathf.Max(0.01f, feedbackSmooth) * Time.deltaTime);
        smoothedNitro = Mathf.Lerp(smoothedNitro, speedNitro != null && speedNitro.IsBoosting ? 1f : 0f, response);
        float speed = speedController != null ? speedController.SpeedKmh : 0f;
        // Bring in road feedback early, then keep increasing it through motorway
        // speeds rather than reaching the full effect at only 220 km/h.
        speedEffect = Mathf.Pow(Mathf.InverseLerp(speedFieldOfViewStartKmh, speedFieldOfViewFullKmh, speed), 0.72f);
        float roadProximity = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(60f, speedFieldOfViewFullKmh, speed));
        smoothedRoadSpeedEffect = Mathf.Lerp(smoothedRoadSpeedEffect, roadProximity,
            1f - Mathf.Exp(-Mathf.Max(0.01f, speedFieldOfViewSmooth) * Time.deltaTime));
        // Cockpit views need less expansion so their dashboard remains readable.
        float baseFieldOfView = firstPerson ? CockpitFieldOfView : originalFieldOfView;
        float desiredBonus = (speedEffect * Mathf.Max(0f, speedFieldOfViewIncrease) + smoothedNitro * Mathf.Max(0f, nitroFieldOfViewIncrease))
            * Mathf.Clamp01(speedEffectStrength) * (firstPerson ? 0.7f : 1f);
        if (Dynamics)
            desiredBonus += Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(DynamicsStartKmh, DynamicsFullKmh, speed)) * Mathf.Max(0f, DynamicsFieldOfView)
                * Mathf.Clamp01(speedEffectStrength) * (firstPerson ? 0.5f : 1f);
        speedFieldOfViewBonus = Mathf.Lerp(speedFieldOfViewBonus, desiredBonus,
            1f - Mathf.Exp(-Mathf.Max(0.01f, speedFieldOfViewSmooth) * Time.deltaTime));
        viewCamera.fieldOfView = baseFieldOfView + speedFieldOfViewBonus;
    }

    private Vector3 CameraFeedbackOffset()
    {
        float strength = Mathf.Clamp01(speedEffectStrength);
        float travel = -smoothedAcceleration * Mathf.Max(0f, accelerationCameraTravel)
            - smoothedNitro * Mathf.Max(0f, nitroCameraTravel);
        float kmh = speedController != null ? speedController.SpeedKmh : 0f;
        float shake = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(150f, 250f, kmh)) * Mathf.Max(0f, highSpeedShake);
        if (Dynamics && kmh > DynamicsShakeStartKmh)
        {
            // The tremor belongs to the tarmac: off the road the suspension already moves the car.
            if (Time.unscaledTime >= nextAsphaltCheck)
            {
                nextAsphaltCheck = Time.unscaledTime + .25f; asphaltTarget = 1f;
                if (NeonMapRebuildMode.Enabled && target != null &&
                    NeonExactRoadLayout.Shared.TryNearest(new Vector2(target.position.x, target.position.z), out var road))
                    asphaltTarget = road.DistanceMetres <= road.Segment.HalfWidth + .5f ? 1f : 0f;
            }
            asphalt = Mathf.MoveTowards(asphalt, asphaltTarget, Time.deltaTime * 3f);
            shake += Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(DynamicsShakeStartKmh, DynamicsShakeFullKmh, kmh)) * Mathf.Max(0f, DynamicsShake) * asphalt;
        }
        float time = Time.time * 16f;
        return strength * new Vector3((Mathf.PerlinNoise(time, 0f) - 0.5f) * shake,
            (Mathf.PerlinNoise(0f, time) - 0.5f) * shake, travel);
    }

    private void ToggleView()
    {
        ReleaseMouseLook();
        if (firstPerson)
        {
            firstPerson = false;
            outsideView = OutsideView.Hood;
        }
        else if (outsideView == OutsideView.Hood) outsideView = OutsideView.Near;
        else if (outsideView == OutsideView.Near) outsideView = OutsideView.Far;
        else if (ForceChaseView) outsideView = OutsideView.Hood;
        else firstPerson = true;

        lookYaw = lookPitch = orbitYaw = orbitPitch = 0f;
        SetObstructionsVisible(!firstPerson);
        velocity = Vector3.zero;
        // Jump to the selected chase position instead of moving through the car.
        if (!firstPerson && outsideView != OutsideView.Hood) SnapToChase();
    }

    private Vector3 ChaseOffset()
    {
        float roadFeedback = smoothedRoadSpeedEffect * Mathf.Clamp01(speedEffectStrength);
        Vector3 roadOffset = new Vector3(0f, -Mathf.Max(0f, highSpeedCameraLowering), Mathf.Max(0f, highSpeedCameraApproach)) * roadFeedback;
        return (offset + roadOffset) * (outsideView == OutsideView.Near ? 0.65f : 1f);
    }

    private void SnapToChase()
    {
        if (target == null) return;
        velocity = Vector3.zero;
        Vector3 forward = Vector3.ProjectOnPlane(target.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        Quaternion heading = Quaternion.LookRotation(forward.normalized, Vector3.up);
        Quaternion orbitHeading = heading * Quaternion.Euler(0f, orbitYaw, 0f);
        transform.position = target.position + orbitHeading * Quaternion.Euler(orbitPitch, 0f, 0f) * ChaseOffset();
        followedTarget = target;
        lastTargetPosition = target.position;
        Vector3 direction = target.position + Vector3.up * lookHeight + orbitHeading * Vector3.forward * lookAhead - transform.position;
        if (direction.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
    }

    private void OnGUI()
    {
        if (NeonDroneMode.IsActive || NeonFirstDrive.ShowingOpening && !showroomActive) return;
        if (!showroomActive && !PrototypeDrivingHUD.ControlsOpen) return;
        VehicleTuning tuning = target != null ? target.GetComponent<VehicleTuning>() : null;
        if (tuning != null && tuning.ShopOpen) return;
        float scale = Mathf.Clamp(Screen.height / 720f, 0.8f, 1.5f);
        if (viewButtonStyle == null)
        {
            viewButtonBackground = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            viewButtonBackground.hideFlags = HideFlags.HideAndDontSave;
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float dx = Mathf.Max(7f - x, x - 24f, 0f);
                    float dy = Mathf.Max(7f - y, y - 24f, 0f);
                    float alpha = Mathf.Clamp01(7.5f - Mathf.Sqrt(dx * dx + dy * dy));
                    viewButtonBackground.SetPixel(x, y, new Color(0.06f, 0.08f, 0.11f, alpha * 0.92f));
                }
            viewButtonBackground.Apply(false, true);
            viewButtonStyle = new GUIStyle(GUI.skin.button) {
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(8, 8, 8, 8),
                fontStyle = FontStyle.Normal
            };
            viewButtonStyle.normal.background = viewButtonBackground;
            viewButtonStyle.hover.background = viewButtonBackground;
            viewButtonStyle.active.background = viewButtonBackground;
            viewButtonStyle.focused.background = viewButtonBackground;
            viewButtonStyle.normal.textColor = new Color(0.84f, 0.89f, 0.93f);
            viewButtonStyle.hover.textColor = Color.white;
            viewButtonStyle.active.textColor = Color.white;
            viewButtonStyle.focused.textColor = Color.white;
            hintStyle = new GUIStyle(GUI.skin.label);
            hintStyle.normal.textColor = Color.white;
        }
        viewButtonStyle.fontSize = Mathf.RoundToInt(12f * scale);
        var villa = target != null ? target.GetComponent<VillaGarageTransition>() : null;
        var walker = target != null ? target.GetComponent<GarageFirstPerson>() : null;
        bool inSeatedGarage = villa != null && villa.InVilla && (walker == null || !walker.IsOnFoot);
        if (showroomActive)
        {
            if (GUI.Button(new Rect(22f * scale, 62f * scale, 164f * scale, 32f * scale), "Showroom schließen  ·  " + NeonInputBindings.Label(NeonInputBindings.Action.Showroom), viewButtonStyle))
                SetShowroomActive(false);
            hintStyle.fontSize = Mathf.RoundToInt(12f * scale);
            GUI.Label(new Rect(198f * scale, 68f * scale, 650f * scale, 24f * scale),
                NeonInputBindings.Label(NeonInputBindings.Action.ShowroomFront) + " Front  ·  " + NeonInputBindings.Label(NeonInputBindings.Action.ShowroomRear) + " Heck  ·  " + NeonInputBindings.Label(NeonInputBindings.Action.ShowroomAngle) + " ¾  ·  Rechts drehen  ·  Mausrad Zoom  ·  Mitte verschieben", hintStyle);
            return;
        }
        string viewName = firstPerson ? "Cockpit" : outsideView == OutsideView.Hood ? "Motorhaube" : outsideView == OutsideView.Near ? "Außen nah" : "Außen weit";
        string label = viewName + "  ·  " + NeonInputBindings.Label(NeonInputBindings.Action.Camera);
        if (GUI.Button(new Rect(22f * scale, 62f * scale, 164f * scale, 32f * scale), label, viewButtonStyle))
            ToggleView();
        if (firstPerson || outsideView != OutsideView.Hood)
        {
            hintStyle.fontSize = Mathf.RoundToInt(12f * scale);
            string hint = inSeatedGarage ? "Umschauen: rechte Maustaste  ·  Showroom: " + NeonInputBindings.Label(NeonInputBindings.Action.Showroom) : "Umschauen: rechte Maustaste halten";
            GUI.Label(new Rect(198f * scale, 68f * scale, 360f * scale, 24f * scale), hint, hintStyle);
        }
        else if (inSeatedGarage)
        {
            hintStyle.fontSize = Mathf.RoundToInt(12f * scale);
            GUI.Label(new Rect(198f * scale, 68f * scale, 200f * scale, 24f * scale), "Showroom: O", hintStyle);
        }
    }
}
