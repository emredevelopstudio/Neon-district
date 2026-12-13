using UnityEngine;

// A small, deliberately self-contained controller for the first drivable prototype.
// WheelColliders and (optionally) the corresponding visual wheel transforms are
// supplied by the scene builder. Forward is the car's local +Z direction.
[RequireComponent(typeof(Rigidbody))]
public sealed partial class PrototypeCarController : MonoBehaviour
{
    // One controller is shared by every car. The selected profile changes its
    // steering response and the existing assists, not the underlying physics.
    public enum HandlingMode { Arcade, Sport, Simulation, Drag }
    public enum DrivetrainMode { Rwd = 0, Awd = 1 }

    // Shared, adjustable game calibrations; all modes use the same physics.
    public struct HandlingParameters
    {
        public float steeringSensitivity, steeringRate, sideGrip, yawTolerance, yawStrength, slipLimit, tractionResponse, minimumTraction;
        public HandlingParameters(float sensitivity, float rate, float grip, float tolerance, float strength, float limit, float response, float minimum)
        { steeringSensitivity = sensitivity; steeringRate = rate; sideGrip = grip; yawTolerance = tolerance; yawStrength = strength; slipLimit = limit; tractionResponse = response; minimumTraction = minimum; }
    }
    private static readonly HandlingParameters[] HandlingPresets = {
        new HandlingParameters(.00016f, 1.05f, 1.08f, .75f, 1.2f, .8f, 1.2f, .12f),
        new HandlingParameters(.00012f, 1f, 1f, 1f, 1f, 1f, 1f, .12f),
        new HandlingParameters(.000095f, 1.1f, .97f, 1.5f, .5f, 1.6f, .5f, .12f),
        // Drag: calmer high-speed steering and the existing stability/traction
        // systems; no extra propulsion or direct speed changes.
        new HandlingParameters(.00020f, .85f, 1f, .85f, 1.1f, .8f, 1.15f, .12f)
    };
    // Mode in effect: the selected one, or the track setup on a race circuit
    // (PrototypeCarController.Venue.cs).
    public HandlingMode CurrentHandlingMode => VenueHandlingMode(SelectedHandlingMode);
    internal float WorkshopHandlingBias => workshopProfile != null ? workshopProfile.InstalledHandlingBias : 0f;
    internal float WorkshopTireSideGrip => workshopProfile != null ? workshopProfile.CatalogTireSideGrip() : 1f;
    internal float WorkshopTireLongitudinalGrip => workshopProfile != null ? workshopProfile.CatalogTireLongitudinalGrip() : 1f;
    public HandlingParameters CurrentHandlingParameters
    {
        get
        {
            HandlingParameters handling = HandlingPresets[(int)CurrentHandlingMode];
            float bias = WorkshopHandlingBias;
            handling.yawTolerance *= 1f - .28f * bias;
            handling.yawStrength *= 1f + .35f * bias;
            handling.slipLimit *= 1f - .24f * bias;
            handling.tractionResponse *= 1f + .25f * bias;
            return handling;
        }
    }

    public void SetHandlingMode(HandlingMode mode)
    {
        if ((int)mode < (int)HandlingMode.Arcade || (int)mode > (int)HandlingMode.Drag) return;
        SelectedHandlingMode = mode;
    }
    [System.Serializable]
    public sealed class Wheel
    {
        public WheelCollider collider;
        public Transform visual;
        public bool steering;
        public bool driven = true;
        // Same-tick command telemetry. These are WheelCollider commands, not
        // a measured tyre contact force or a dynamometer crankshaft reading.
        public float DriveFraction { get; internal set; }
        public float MotorBeforeAssistsNm { get; internal set; }
        public float TcsCutNm { get; internal set; }
        public float NitroTcsCutNm { get; internal set; }
        public float DifferentialTransferNm { get; internal set; }
        public float EspBrakeRequestedNm { get; internal set; }
        public float BrakeBeforeAbsNm { get; internal set; }
        public float AbsPressure { get; internal set; } = 1f;
    }

    public Wheel[] wheels;
    public float motorTorque = 1100f;
    public float brakeTorque = 2200f;
    public float maximumSteeringAngle = 29f;
    [Range(0.4f, 0.8f)] public float frontBrakeBias = 0.59f;
    public bool absEnabled = true;
    [Range(0f, 0.5f)] public float engineBraking = 0.10f;
    public float maximumSpeedKmh = 140f;
    public Vector3 centerOfMass = new Vector3(0f, -0.35f, 0f);
    public bool showTouchControls = true;

    // Normalised engine speed -> relative torque. The drivetrain and the
    // selected vehicle's redline determine the RPM used by this curve.
    public AnimationCurve engineTorqueCurve = new AnimationCurve(
        new Keyframe(0f, 0.72f), new Keyframe(0.35f, 0.9f),
        new Keyframe(0.65f, 1f), new Keyframe(1f, 0.8f));

    private Rigidbody body;
    private float throttle;
    private float steering;
    private float currentSteeringAngle;
    private float countersteerBlend;
    private float previousSteeringCommand, steeringReversalSign, steeringReturnRate;
    private bool steeringFromGamepad;
    private const float ArcadeReversalMultiplier = 4f;
    private const float ArcadeFastSteeringSeconds = .022f;
    private float adaptiveBrakeFrontFraction = -1f;
    private const float CorneringBrakeReserve = .60f;
    private float driveInput, coastDelay;
    private float previousAcceleratorDemand, kickdownTimeRemaining;
    private float hillHoldTimeRemaining;
    private bool braking;
    private bool gt3LaunchStaging;
    private float brakePedalScale = 1f;
    private bool handbraking;
    private GUIStyle touchStyle;
    private VehicleAssistSystem assist;
    private VehicleTuning tuning;
    private NeonTuningProfile workshopProfile;
    private VehicleNitro nitro;
    private VehicleDamageController vehicleDamage;
    private bool ignitionOn = true;
    private GarageWorkshopInteractions garageLift;
    private VillaGarageTransition villa;
    private float wheelbase = 2.56f;
    private float frontTrack = 1.78f;
    // Smooth the requested drive torque before TCS; braking and driver aids
    // can still remove wheel torque immediately.
    private readonly System.Collections.Generic.Dictionary<WheelCollider, float> smoothedDriveTorque =
        new System.Collections.Generic.Dictionary<WheelCollider, float>();
    private const float DriveTorqueRateNmPerSecond = 25000f;
    private readonly System.Collections.Generic.Dictionary<WheelCollider, float> absPressure =
        new System.Collections.Generic.Dictionary<WheelCollider, float>();

    public DrivetrainMode CurrentDrivetrain { get; private set; } = DrivetrainMode.Rwd;
    public DrivetrainMode RequestedDrivetrain { get; private set; } = DrivetrainMode.Rwd;
    public bool DrivetrainChangePending { get; private set; }
    private DrivetrainState? queuedDrivetrainRestore;
    private DrivetrainMode? requestAfterDrivetrainRestore;
    public float FrontDriveFraction => CurrentDrivetrain == DrivetrainMode.Awd ? ActivePhysicsProfile.awdFrontFraction * SetupFrontDriveScale : 0f;
    public float DrivetrainEfficiency => ComponentPowertrain != null ? ComponentPowertrain.DrivetrainEfficiency : .86f;
    public float ActiveGearRatio => manualTransmission && displayGear == 0 && !displayReverse ? 0f :
        displayReverse ? StockReverseGearRatio() : GearRatio(Mathf.Max(1, displayGear));
    public float ActiveFinalDriveRatio => FinalDrive(DrivenWheelRadius());
    public float ShiftTimeRemaining => shiftTimeRemaining;
    public float GearShiftDurationSeconds => ComponentPowertrain?.ShiftDurationSeconds ?? NeonVehicleCalibration.StockShiftSeconds(ActiveVehicleId);
    public float DifferentialDissipatedPowerW { get; private set; }
    public long PhysicsStepIndex { get; private set; }

    public static DrivetrainMode StockDrivetrainForVehicle(string id) => NeonVehicleCalibration.ForVehicle(id).stockDrivetrain;

    // The existing workshop owns persistence and preview/cancel. This request
    // only queues the physical configuration; no WheelCollider is edited here.
    public bool RequestDrivetrain(DrivetrainMode mode)
    {
        if (mode != DrivetrainMode.Rwd && mode != DrivetrainMode.Awd) return false;
        if (wheels == null) return false;
        int front = 0, rear = 0;
        foreach (var wheel in wheels)
            if (wheel != null && wheel.collider != null) { if (wheel.steering) front++; else rear++; }
        if (rear != 2 || (mode == DrivetrainMode.Awd && front != 2)) return false;
        RequestedDrivetrain = mode;
        DrivetrainChangePending = mode != CurrentDrivetrain;
        // An explicit request made after a restore must survive that queued
        // transaction and retain the normal parked-chassis safety gate.
        if (queuedDrivetrainRestore.HasValue) requestAfterDrivetrainRestore = mode;
        return true;
    }

    private void ApplyPendingDrivetrain()
    {
        if (body == null || wheels == null) return;
        if (queuedDrivetrainRestore.HasValue)
        {
            // A race return restores its captured road-car state, including
            // intentional return velocity. Adopt it atomically at this boundary;
            // the workshop's separate stop gate must not strand the race driveline.
            DrivetrainState state = queuedDrivetrainRestore.Value;
            queuedDrivetrainRestore = null;
            ApplyDrivetrainConfiguration(state.appliedDrive);
            RestorePowertrainSnapshot(state);
            RestoreDrivetrainDynamics(state);
            RequestedDrivetrain = state.requestedDrive;
            DrivetrainChangePending = state.pendingDrive;
            if (requestAfterDrivetrainRestore.HasValue)
            {
                RequestedDrivetrain = requestAfterDrivetrainRestore.Value;
                DrivetrainChangePending = RequestedDrivetrain != CurrentDrivetrain;
                requestAfterDrivetrainRestore = null;
            }
            // Do not clear the restored filter/torque cache by applying a second
            // pending configuration in the same boundary. It remains stop-gated.
            return;
        }
        if (!DrivetrainChangePending) return;
        // Workshop changes wait for a parked or kinematic chassis.
        if (!body.isKinematic && (body.linearVelocity.sqrMagnitude > 1f || body.angularVelocity.sqrMagnitude > .25f)) return;
        ApplyDrivetrainConfiguration(RequestedDrivetrain);
        DrivetrainChangePending = false;
    }

    private void ApplyDrivetrainConfiguration(DrivetrainMode mode)
    {
        CurrentDrivetrain = mode;
        smoothedDriveTorque.Clear();
        hasFilteredDrivenWheelRpm = false;
        foreach (var wheel in wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            wheel.driven = !wheel.steering || CurrentDrivetrain == DrivetrainMode.Awd;
            wheel.collider.motorTorque = 0f;
            wheel.DifferentialTransferNm = wheel.TcsCutNm = wheel.MotorBeforeAssistsNm = 0f;
        }
        if (assist != null) assist.ResetTractionState();
    }

    private float DriveShare(Wheel target)
    {
        if (target == null || target.collider == null || !target.driven) return 0f;
        float axleShare = target.steering ? FrontDriveFraction : 1f - FrontDriveFraction;
        int count = 0;
        foreach (var wheel in wheels)
            if (wheel != null && wheel.collider != null && wheel.driven && wheel.steering == target.steering) count++;
        return count == 0 ? 0f : axleShare / count;
    }

    private void ApplyMechanicalDifferential(bool front)
    {
        Wheel first = null, second = null;
        foreach (var wheel in wheels)
        {
            if (wheel == null || wheel.collider == null || !wheel.driven || wheel.steering != front) continue;
            if (first == null) first = wheel;
            else if (second == null) second = wheel;
            else return;
        }
        if (first == null || second == null || first.collider == second.collider) return;
        var a = first.collider; var b = second.collider;
        float deltaOmega = (a.rpm - b.rpm) * (2f * Mathf.PI / 60f);
        if (float.IsNaN(deltaOmega) || float.IsInfinity(deltaOmega) || Mathf.Abs(deltaOmega) < .0001f) return;
        var calibration = ActivePhysicsProfile;
        float axleTorque = a.motorTorque + b.motorTorque;
        float locking = Mathf.Abs(driveInput) > .01f && !braking ? calibration.differentialPowerLock : calibration.differentialCoastLock;
        float kitLock = workshopProfile != null ? workshopProfile.DifferentialKitLock() : 0f;
        locking = Mathf.Clamp01(locking + kitLock + (front ? 0f : SetupRearDiffLock(Mathf.Abs(driveInput) > .01f && !braking)));
        float preload = front ? calibration.frontDifferentialPreloadNm : calibration.rearDifferentialPreloadNm;
        preload = Mathf.Max(0f, preload + 120f * kitLock);
        float capacity = preload + Mathf.Abs(axleTorque) * locking;
        // Dissipative clutch/viscous approximation in wheel Nm. A disc-inertia
        // step bound prevents this approximation reversing wheel-speed error.
        // No torque is added to the axle sum and no Rigidbody yaw is forced.
        float inertiaA = Mathf.Max(.01f, .5f * a.mass * a.radius * a.radius);
        float inertiaB = Mathf.Max(.01f, .5f * b.mass * b.radius * b.radius);
        float stepBound = .4f * Mathf.Abs(deltaOmega) / ((1f / inertiaA + 1f / inertiaB) * Mathf.Max(.001f, Time.fixedDeltaTime));
        float transfer = Mathf.Clamp(deltaOmega * calibration.differentialDampingNms,
            -Mathf.Min(capacity, stepBound), Mathf.Min(capacity, stepBound));
        a.motorTorque -= transfer; b.motorTorque += transfer;
        first.DifferentialTransferNm -= transfer; second.DifferentialTransferNm += transfer;
        DifferentialDissipatedPowerW += transfer * deltaOmega;
    }

    private NeonAutomaticDirectionGate automaticDirectionGate;
    private const float IdleRpm = 850f;
    private VillaVehicleSelection vehicleSelection;
    internal NeonVehicleCalibration ActivePhysicsProfile => NeonVehicleCalibration.ForVehicle(ActiveVehicleId);
    private float[] ActiveRatios => ActivePhysicsProfile.forwardRatios;
    private string ActiveVehicleId
    {
        get
        {
            if (vehicleSelection == null) vehicleSelection = GetComponent<VillaVehicleSelection>();
            return vehicleSelection == null ? "bmw" : vehicleSelection.ActiveVehicleId;
        }
    }
    public float BaseTopSpeedKmh => BaseTopSpeedForVehicle(ActiveVehicleId);
    public static float BaseTopSpeedForVehicle(string id) => NeonVehicleCalibration.ForVehicle(id).topSpeedKmh;
    public int GearCount => tuning != null ? tuning.GearCount : ActiveRatios.Length;

    // Starting values are measured approximately from the imported models
    // after their existing 4.58 m normalization; they are not factory specs.
    // Springs, grip, torque shape and balance are game calibrations.
    public struct VehiclePhysicsProfile
    {
        public float wheelbase, frontTrack, rearTrack, wheelRadius, axleCenterZ, centerZ;
        public float frontSpring, rearSpring, frontGrip, rearGrip, brakeBias, lowRpmTorque, highRpmTorque;
        public VehiclePhysicsProfile(float wb, float ft, float rt, float radius, float axleZ, float cz, float fs, float rs, float fg, float rg, float bias, float low, float high)
        { wheelbase=wb; frontTrack=ft; rearTrack=rt; wheelRadius=radius; axleCenterZ=axleZ; centerZ=cz; frontSpring=fs; rearSpring=rs; frontGrip=fg; rearGrip=rg; brakeBias=bias; lowRpmTorque=low; highRpmTorque=high; }
    }
    public static VehiclePhysicsProfile ProfileForVehicle(string id) => NeonVehicleCalibration.ForVehicle(id).geometry;
    public VehiclePhysicsProfile CurrentVehicleProfile => ProfileForVehicle(ActiveVehicleId);

    // Reposition only the existing wheel colliders. Called before connecting
    // imported wheel visuals so their pivots are matched to the new chassis.
    public void ApplyVehicleProfileGeometry(string id)
    {
        if (wheels == null || wheels.Length != 4) return;
        var profile = ProfileForVehicle(id);
        foreach (Wheel wheel in wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            Vector3 p = transform.InverseTransformPoint(wheel.collider.transform.position);
            p.x = Mathf.Sign(p.x) * (wheel.steering ? profile.frontTrack : profile.rearTrack) * .5f;
            p.z = profile.axleCenterZ + (wheel.steering ? 1f : -1f) * profile.wheelbase * .5f;
            wheel.collider.transform.position = transform.TransformPoint(p);
            wheel.collider.radius = profile.wheelRadius;
            // Game-calibrated vertical offset in metres from the resting wheel base.
            // Unity applies tyre and suspension forces here; no body pose is forced.
            wheel.collider.forceAppPointDistance = NeonVehicleCalibration.ForVehicle(id).forceApplicationHeightM;
        }
        if (body == null) body = GetComponent<Rigidbody>();
        if (body != null) body.centerOfMass = centerOfMass + Vector3.forward * (profile.axleCenterZ + profile.centerZ);
        frontBrakeBias = profile.brakeBias;
        CalculateSteeringGeometry();
    }

    // The existing garage owns Rigidbody.mass. These stock mass factors refer
    // to its 1350 kg scene baseline; weight upgrades still apply in the garage.
    // C63 S 1875 kg is a documented curb-mass approximation, not an EU claim.
    public float VehicleMassScale => ActivePhysicsProfile.massKg / 1350f;

    // Crankshaft torque in Nm, before TCS, nitro, gearbox losses or tuning.
    // Published peak/plateau anchors are used where known; linear interpolation
    // to them and the low-/post-peak tails are gameplay approximations.
    private float StockEngineTorqueNm(float rpm) => EngineCurveTorqueNm(rpm, ActivePhysicsProfile.peakTorqueNm, ActivePhysicsProfile.peakPowerKw);
    private float RegularEngineTorqueNm(float rpm) => ComponentPowertrain != null
        ? ComponentPowertrain.TorqueNmAtRpm(rpm)
        : EngineCurveTorqueNm(rpm, RegularPeakTorqueNm, RegularPeakPowerKw);

    // Both existing upgrade menus consume one bounded engine-stage budget.
    // Equal level 0..3 in all engine categories maps exactly to that stage;
    // individual parts interpolate between the same per-vehicle Nm/kW anchors.
    public float EngineTuningStage => ComponentPowertrain != null
        ? ComponentPowertrain.EffectiveEngineStage : LegacyEngineTuningStage;
    private float LegacyEngineTuningStage
    {
        get
        {
            if (tuning == null) tuning = GetComponent<VehicleTuning>();
            if (workshopProfile == null) workshopProfile = GetComponent<NeonTuningProfile>();
            float stage = .35f * (tuning != null ? tuning.EngineLevel : 0);
            if (workshopProfile != null)
                stage += .12f * workshopProfile.GetLevel(16) + .08f * workshopProfile.GetLevel(17)
                    + .05f * workshopProfile.GetLevel(18) + .03f * workshopProfile.GetLevel(24);
            return Mathf.Clamp(stage / .63f, 0f, 3f);
        }
    }
    public float RegularPeakTorqueNm => ComponentPowertrain != null
        ? ComponentPowertrain.PeakTorqueNm : ActivePhysicsProfile.TorqueAtStage(LegacyEngineTuningStage);
    public float RegularPeakPowerKw => ComponentPowertrain != null
        ? ComponentPowertrain.PeakPowerKw : ActivePhysicsProfile.PowerAtStage(LegacyEngineTuningStage);
    // Actual compound multiplier consumed by the shared wheel physics. Keeping
    // the combined legacy/workshop budget finite avoids double-budget peak grip.
    public float RegularTyreGripMultiplier => Mathf.Clamp(tuning != null ? tuning.TireGripMultiplier : 1f,
        1f, ActivePhysicsProfile.maxRegularTyreGripMultiplier);
    // Requested combustion torque before gearbox/losses/TCS; engine braking
    // appears separately as negative wheel torque. Nitro is an additive budget.
    public float CurrentEngineTorqueNm { get; private set; }
    public float CurrentEnginePowerKw => CurrentEngineTorqueNm * EngineRpm * (2f * Mathf.PI / 60f) / 1000f;
    public bool CanApplyNitro => !displayReverse && (!manualTransmission || displayGear > 0);
    private float SignedDriveDemand => manualTransmission
        ? (displayGear == 0 ? 0f : (displayReverse ? -1f : 1f) * Mathf.Clamp01(throttle)) : throttle;

    private float EngineCurveTorqueNm(float rpm, float peakNm, float peakKw) =>
        NeonPowertrainModel.LegacyCurveTorqueNm(ActivePhysicsProfile, rpm, peakNm, peakKw);

    // Peak power of the same simulated crank torque curve used for driving.
    // This deliberately excludes nitro and is not a dyno measurement.
    public float SimulatedPeakPowerPS(bool stock)
    {
        if (!stock && ComponentPowertrain != null) return ComponentPowertrain.PeakPowerPS;
        float peakWatts = 0f;
        for (int i = 1; i <= 200; i++)
        {
            float rpm = MaxEngineRpm * i / 200f;
            peakWatts = Mathf.Max(peakWatts, (stock ? StockEngineTorqueNm(rpm) : RegularEngineTorqueNm(rpm)) * rpm * (2f * Mathf.PI / 60f));
        }
        return peakWatts / 735.49875f;
    }

    // Mechanical stock final drives. C63's 3.06 is an approximation from a
    // documented 2017 C63 S Coupe; this model's 2019 axle is unconfirmed.
    // Speed-limit upgrades and nitro do not alter these mechanical ratios.
    private float FinalDrive(float radius)
    {
        // Raising the electronic speed limit does not change a mechanical axle.
        return ComponentPowertrain != null ? ComponentPowertrain.FinalDriveRatio : ActivePhysicsProfile.finalDrive;
    }

    // Stock reverse ratios for the assumed variants. Final-drive tuning is
    // already applied separately by FinalDrive for both RPM and wheel torque.
    private float StockReverseGearRatio() => ActivePhysicsProfile.reverseRatio;

    private float DrivenWheelRadius()
    {
        float sum=0f; int count=0;
        if (wheels != null) foreach (var wheel in wheels)
            if (wheel != null && wheel.collider != null && wheel.driven)
            { sum += Mathf.Max(.05f, wheel.collider.radius); count++; }
        return count > 0 ? sum / count : Mathf.Max(.05f, CurrentVehicleProfile.wheelRadius);
    }

    // Resample each vehicle's original profile geometrically, keeping first and
    // top gear intact while distributing the intermediate ratios smoothly.
    private float GearRatio(int gear)
    {
        if (ComponentPowertrain != null)
            return ComponentPowertrain.ForwardRatioFor(Mathf.Clamp(gear, 1, GearCount), GearCount);
        float[] ratios = ActiveRatios;
        float position = (Mathf.Clamp(gear, 1, GearCount) - 1f) * (ratios.Length - 1) / (GearCount - 1f);
        int lower = Mathf.FloorToInt(position);
        int upper = Mathf.Min(lower + 1, ratios.Length - 1);
        return Mathf.Exp(Mathf.Lerp(Mathf.Log(ratios[lower]), Mathf.Log(ratios[upper]), position - lower));
    }

    private float GearLimitKmh(int gear)
    {
        float radius = DrivenWheelRadius();
        return MaxEngineRpm * (2f * Mathf.PI * radius) * 3.6f /
            (60f * GearRatio(gear) * FinalDrive(radius));
    }
    private int displayGear = 1;
    private bool manualTransmission;
    private bool displayReverse;
    private float engineRpm = IdleRpm;
    private float engineRpmVelocity;
    private float engineTime;
    private float shiftTimeRemaining;
    private float filteredDrivenWheelRpm;
    private bool hasFilteredDrivenWheelRpm;
    // Short standstill launch phase; not a full clutch-torque simulation.
    private bool launchClutchArmed = true;

    // Ground-plane speed excludes suspension bounce and falling velocity.
    public float SpeedKmh => body == null ? 0f : Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * 3.6f;
    public float EngineRpm => EngineRunning ? engineRpm : 0f;
    // Ein Blechschaden mindert die Leistung nicht. Erst ein Totalschaden sperrt
    // den Antrieb, einschließlich Rückwärtsgang und Nitro, bis zur Reparatur.
    public bool EngineRunning
    {
        get => ignitionOn && !(vehicleDamage && vehicleDamage.isDestroyed);
        set => ignitionOn = value;
    }
    public float MaxEngineRpm => ComponentPowertrain != null ? ComponentPowertrain.RedlineRpm : ActivePhysicsProfile.redlineRpm;
    public bool IsRevLimiterActive => ignitionLimiter.RevActive;
    public bool IsSpeedLimiterActive => ignitionLimiter.SpeedActive;
    public bool IsLimiterActive => IsRevLimiterActive || IsSpeedLimiterActive;
    public bool IsIgnitionCutActive => ignitionLimiter.Cutting;
    // Actual ignition interruption plus a short audible decay, not inferred RPM.
    public float LimiterCutAmount => ignitionLimiter.Envelope;
    // Real crank samples at cut entry/recovery, retained across rendering frames.
    public int RevLimiterCycleCount => ignitionLimiter.CompletedCycles;
    public float LastRevLimiterDropRpm => ignitionLimiter.LastCycleDropRpm;
    private IgnitionLimiterState ignitionLimiter;
    public string GearLabel => displayReverse ? "R" : displayGear == 0 ? "N" : displayGear.ToString();
    public bool ManualTransmission => manualTransmission;
    public float SteeringAngle => currentSteeringAngle;
    public float AeroDownforceN { get; private set; }
    private PorscheGt3RsAero gt3RsAero;
    internal void SetGt3RsAero(PorscheGt3RsAero actuator) => gt3RsAero = actuator;
    public float RequestedSteeringAngle { get; private set; }
    public float Wheelbase => wheelbase;
    public float ThrottleInput => throttle;
    // Opposite pedal input brakes the selected automatic direction until the
    // chassis stops. A wide slide or rollback must not select another gear or
    // turn held forward gas into a brake request. Manual gears stay mechanical.
    private bool DirectionChangeRequested
    {
        get
        {
            if (manualTransmission || body == null) return false;
            float demand = SignedDriveDemand;
            float roadSpeed = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * 3.6f;
            return Mathf.Abs(demand) > .01f && roadSpeed > 2f && (demand < 0f) != displayReverse;
        }
    }
    public bool BrakeInput => braking || DirectionChangeRequested;
    public float BrakeDemand01 => braking ? Mathf.Clamp01(brakePedalScale) : DirectionChangeRequested ? Mathf.Clamp01(Mathf.Abs(throttle)) : 0f;
    public bool Gt3LaunchStaging => gt3LaunchStaging;
    public bool HandbrakeInput => handbraking;
    // The workshop holds the wheels with an automatic brake, but this is not
    // a driver pressing the brake pedal and must not illuminate brake lamps.
    public bool DriverBrakeLightInput =>
        (garageLift == null || !garageLift.LiftRaised) &&
        (tuning == null || !tuning.ShopOpen) &&
        (BrakeInput || HandbrakeInput);

    private void Awake()
    {
        vehicleDamage = GetComponent<VehicleDamageController>();
        if (GetComponent<NeonVehicleOdometer>() == null) gameObject.AddComponent<NeonVehicleOdometer>();
        if (GetComponent<NeonVehicleHorn>() == null) gameObject.AddComponent<NeonVehicleHorn>();
        if (GetComponent<NeonVehicleLightingSystem>() == null) gameObject.AddComponent<NeonVehicleLightingSystem>();
        body = GetComponent<Rigidbody>();
        body.centerOfMass = centerOfMass;
        tuning = GetComponent<VehicleTuning>();
        if (tuning == null) tuning = gameObject.AddComponent<VehicleTuning>();
        workshopProfile = GetComponent<NeonTuningProfile>();
        nitro = GetComponent<VehicleNitro>();
        if (nitro == null) nitro = gameObject.AddComponent<VehicleNitro>();
        assist = GetComponent<VehicleAssistSystem>();
        if (assist == null) assist = gameObject.AddComponent<VehicleAssistSystem>();
        CurrentDrivetrain = RequestedDrivetrain = StockDrivetrainForVehicle(ActiveVehicleId);
        if (wheels != null) foreach (var wheel in wheels)
            if (wheel != null && wheel.collider != null) wheel.driven = !wheel.steering || CurrentDrivetrain == DrivetrainMode.Awd;
        CalculateSteeringGeometry();
        ApplyVehicleProfileGeometry(ActiveVehicleId);
        // Extra wheel-solver steps reduce tyre and suspension jitter, especially
        // when the car is travelling slowly or the physics frame rate drops.
        ConfigureWheelSolver();
        NeonVehicleContactStability.Attach(body);
        // Only the imported BMW has these named wheel meshes. The procedural
        // fallback keeps using the visual pivots configured by the scene.
        if (transform.Find("Imported BMW (visual)") != null)
        {
            if (GetComponent<BmwWheelVisuals>() == null) gameObject.AddComponent<BmwWheelVisuals>();
            if (GetComponent<BmwDashboardNeedles>() == null) gameObject.AddComponent<BmwDashboardNeedles>();
            if (GetComponent<BmwSteeringWheelVisuals>() == null) gameObject.AddComponent<BmwSteeringWheelVisuals>();
        }
    }

    private float configuredSolverStep;
    private void ConfigureWheelSolver()
    {
        if (wheels == null || Mathf.Abs(configuredSolverStep - Time.fixedDeltaTime) < .0000001f) return;
        // Preserve the 10-ms reference's solver resolution, rather than making
        // tyre integration 3.33 times coarser at a 33-ms outer frame.
        int low = Mathf.Clamp(Mathf.CeilToInt(Time.fixedDeltaTime * 1200f), 1, 64);
        int high = Mathf.Clamp(Mathf.CeilToInt(Time.fixedDeltaTime * 600f), 1, 64);
        foreach (var wheel in wheels)
            if (wheel != null && wheel.collider != null) wheel.collider.ConfigureVehicleSubsteps(5f, low, high);
        configuredSolverStep = Time.fixedDeltaTime;
    }

    private void Update()
    {
        gt3LaunchStaging = false;
        if (garageLift == null) garageLift = GetComponent<GarageWorkshopInteractions>();
        if (garageLift != null && garageLift.LiftRaised)
        {
            throttle = steering = driveInput = 0f;
            braking = true;
            brakePedalScale = 1f;
            handbraking = false;
            return;
        }
        // The garage menu is operated with the same keyboard; do not drive
        // while buying parts and keep the car braked at the workshop.
        if (tuning != null && tuning.ShopOpen)
        {
            throttle = steering = 0f;
            braking = true;
            brakePedalScale = 1f;
            handbraking = false;
            return;
        }
        // Read the driving keys directly, so the car does not depend on axis
        // mappings or which on-screen GUI button currently has keyboard focus.
        float horizontal = (NeonInputBindings.Get(NeonInputBindings.Action.SteerRight) ? 1f : 0f) -
                           (NeonInputBindings.Get(NeonInputBindings.Action.SteerLeft) ? 1f : 0f);
        bool forwardHeld = NeonInputBindings.Get(NeonInputBindings.Action.DriveForward);
        bool reverseHeld = NeonInputBindings.Get(NeonInputBindings.Action.DriveReverse);
        float vertical = (forwardHeld ? 1f : 0f) - (reverseHeld ? 1f : 0f);
        // S brakes while driving forward. Space operates the rear handbrake (B also works).
        bool brake = false;
        bool handbrake = NeonInputBindings.Get(NeonInputBindings.Action.Handbrake);
        ProcessShiftInput(NeonInputBindings.GetDown(NeonInputBindings.Action.Transmission),
            NeonInputBindings.GetDown(NeonInputBindings.Action.ShiftUp),
            NeonInputBindings.GetDown(NeonInputBindings.Action.ShiftDown));

        if (showTouchControls && Input.touchSupported)
        {
            foreach (Touch touch in Input.touches)
            {
                if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                    continue;

                // Unity touch coordinates start at the bottom; GUI coordinates start at the top.
                Vector2 point = new Vector2(touch.position.x, Screen.height - touch.position.y);
                if (TouchRect(0).Contains(point)) horizontal -= 1f;
                if (TouchRect(1).Contains(point)) horizontal += 1f;
                if (TouchRect(2).Contains(point)) vertical += 1f;
                if (TouchRect(3).Contains(point)) vertical -= 1f;
                if (TouchRect(4).Contains(point)) brake = true;
                if (TouchRect(5).Contains(point)) handbrake = true;
            }
        }

        // Digital inputs take priority per axis. On a gamepad the trigger
        // opposing the selected direction takes priority when both are held.
        NeonGamepad.DriveInput pad = NeonGamepad.Read();
        if(Mathf.Abs(horizontal)>.01f)steeringFromGamepad=false;
        else if(Mathf.Abs(pad.steering)>.01f)steeringFromGamepad=true;
        if (Mathf.Abs(horizontal) <= .01f) horizontal = pad.steering;
        bool padPedals = !forwardHeld && !reverseHeld && Mathf.Abs(vertical) <= .01f && !brake;
        if (padPedals)
        {
            bool brakeInReverse = !manualTransmission && displayReverse && pad.accelerator > .01f;
            vertical = pad.brake > .01f && !brakeInReverse ? -pad.brake : pad.accelerator;
        }
        // The GT3 RS PDK can build revs against the service brake for a
        // standing launch. Releasing S while holding W releases the brake;
        // the ordinary clutch, tyre and traction systems still provide force.
        if (ActiveVehicleId == GarageVehicleCollection.Gt3RsId && !manualTransmission && EngineRunning &&
            forwardHeld && reverseHeld && SpeedKmh < 2f)
        {
            gt3LaunchStaging = true;
            throttle = 1f; steering = Mathf.Clamp(horizontal, -1f, 1f);
            braking = true; brakePedalScale = 1f; handbraking = false;
            return;
        }
        // Manual: W is the gas pedal in both directions; S is the service brake.
        // Arcade and Simulation require a fresh press to change direction after braking.
        throttle = manualTransmission ? Mathf.Clamp01(vertical) : Mathf.Clamp(vertical, -1f, 1f);
        bool holdAtStop = CurrentHandlingMode == HandlingMode.Arcade || CurrentHandlingMode == HandlingMode.Simulation;
        throttle = automaticDirectionGate.Filter(throttle, !manualTransmission,
            holdAtStop, displayReverse, SpeedKmh, out bool directionHold);
        steering = Mathf.Clamp(horizontal, -1f, 1f);
        // Keep the manual brake key independent of W-S cancellation: holding
        // W must never suppress an S service-brake request.
        braking = brake || directionHold || (manualTransmission && (reverseHeld || vertical < -.01f));
        brakePedalScale = padPedals && braking ? Mathf.Clamp01(Mathf.Abs(vertical)) : 1f;
        handbraking = handbrake || pad.handbrake;
    }

    private void ProcessShiftInput(bool toggleMode, bool shiftUp, bool shiftDown)
    {
        if (toggleMode)
        {
            manualTransmission = !manualTransmission;
            if (!manualTransmission && displayGear == 0) displayGear = 1;
        }
        if (!shiftUp && !shiftDown) return;
        manualTransmission = true;
        if (shiftUp == shiftDown) return;
        int previousGear = displayGear;
        bool previousReverse = displayReverse;
        if (shiftUp)
        {
            if (displayReverse) { displayReverse = false; displayGear = 0; }
            else displayGear = Mathf.Min(displayGear + 1, GearCount);
        }
        else if (!displayReverse)
        {
            if (displayGear > 0) displayGear--;
            else if (SpeedKmh <= 2f) { displayReverse = true; displayGear = 1; }
        }
        // Every distinct button edge is accepted, even during the previous
        // torque interruption. Fast 1 -> N -> R inputs must not disappear.
        if (displayGear != previousGear || displayReverse != previousReverse)
            shiftTimeRemaining = GearShiftDurationSeconds;
    }

    // Clear cached driver commands before an overlay suspends or resumes
    // physics. Vehicle velocity, gear, engine and other gameplay state remain intact.
    public void ClearDriverInput()
    {
        throttle = steering = driveInput = 0f;
        coastDelay = 0f;
        previousAcceleratorDemand = kickdownTimeRemaining = 0f;
        hillHoldTimeRemaining = 0f;
        countersteerBlend = 0f;
        steeringFromGamepad=false;
        hasDriftSlipSample=false;driftSlipGrowthDegS=0f;driftAutomaticHoldSeconds=0f;
        previousSteeringCommand = steeringReversalSign = steeringReturnRate = 0f;
        RequestedSteeringAngle = 0f;
        braking = handbraking = false;
        brakePedalScale = 1f;
        smoothedDriveTorque.Clear();
        absPressure.Clear();
        adaptiveBrakeFrontFraction=-1f;
        CurrentEngineTorqueNm = 0f;
        RequestedSteeringAngle = 0f;
        if (wheels == null) return;
        foreach (Wheel wheel in wheels)
            if (wheel != null && wheel.collider != null) wheel.collider.motorTorque = 0f;
    }

    // A garage arrival suspends the driving controller. Release its cached
    // input/RPM first so engine audio cannot retain the last road throttle.
    public void StopEngineForParking()
    {
        ClearDriverInput();EngineRunning=false;
        engineRpm=IdleRpm;engineRpmVelocity=0f;
        filteredDrivenWheelRpm=0f;hasFilteredDrivenWheelRpm=false;
        ignitionLimiter=default;
    }

    // The track borrows this chassis; restore the road-car drivetrain rather
    // than keeping the last race gear or changing the driving calibration.
    public struct DrivetrainState
    {
        internal int gear;
        internal DrivetrainMode appliedDrive, requestedDrive;
        internal bool pendingDrive;
        internal PowertrainSetup? appliedPowertrain, requestedPowertrain;
        internal bool pendingPowertrain;
        internal bool manual, reverse, engineRunning, wheelRpmInitialized, launchClutchArmed;
        internal IgnitionLimiterState ignitionLimiter;
        internal float rpm, rpmVelocity, engineClock, shiftRemaining, filteredWheelRpm;
        internal System.Collections.Generic.Dictionary<WheelCollider, float> smoothedDriveTorque;
    }
    // Captures the currently applied wheel layout and current dynamics. A race
    // return commits its queued configuration at the next physics boundary;
    // capture after that boundary for a complete post-return snapshot, since
    // the legacy immediate motor-state API may already have restored its RPM.
    public DrivetrainState CaptureDrivetrainState() => new DrivetrainState {
        gear = displayGear, manual = manualTransmission, reverse = displayReverse,
        appliedDrive = CurrentDrivetrain, requestedDrive = RequestedDrivetrain, pendingDrive = DrivetrainChangePending,
        appliedPowertrain = AppliedPowertrainSetup, requestedPowertrain = requestedPowertrainSetup,
        pendingPowertrain = PowertrainChangePending,
        engineRunning = EngineRunning, ignitionLimiter = ignitionLimiter, rpm = engineRpm,
        rpmVelocity = engineRpmVelocity, engineClock = engineTime, shiftRemaining = shiftTimeRemaining,
        filteredWheelRpm = filteredDrivenWheelRpm, wheelRpmInitialized = hasFilteredDrivenWheelRpm,
        launchClutchArmed = launchClutchArmed,
        smoothedDriveTorque = new System.Collections.Generic.Dictionary<WheelCollider, float>(smoothedDriveTorque)
    };
    public void RestoreDrivetrainState(DrivetrainState state)
    {
        state.appliedDrive = state.appliedDrive == DrivetrainMode.Awd ? DrivetrainMode.Awd : DrivetrainMode.Rwd;
        state.requestedDrive = state.requestedDrive == DrivetrainMode.Awd ? DrivetrainMode.Awd : DrivetrainMode.Rwd;
        // Freeze the queued cache independently of the caller's snapshot object.
        if (state.smoothedDriveTorque != null)
            state.smoothedDriveTorque = new System.Collections.Generic.Dictionary<WheelCollider, float>(state.smoothedDriveTorque);
        queuedDrivetrainRestore = state;
        requestAfterDrivetrainRestore = null;
        powertrainRequestAfterRestore = false;
        // Preserve the old immediate motor/gear-state API. Wheel configuration
        // itself is restored together with these dynamics at the next boundary.
        RestoreDrivetrainDynamics(state);
    }

    private void RestoreDrivetrainDynamics(DrivetrainState state)
    {
        displayGear = state.gear; manualTransmission = state.manual; displayReverse = state.reverse;
        EngineRunning = state.engineRunning; ignitionLimiter = state.ignitionLimiter; engineRpm = state.rpm;
        engineRpmVelocity = state.rpmVelocity; engineTime = state.engineClock; shiftTimeRemaining = state.shiftRemaining;
        filteredDrivenWheelRpm = state.filteredWheelRpm; hasFilteredDrivenWheelRpm = state.wheelRpmInitialized;
        launchClutchArmed = state.launchClutchArmed;
        ClearDriverInput();
        if (state.smoothedDriveTorque != null)
            foreach (var item in state.smoothedDriveTorque)
                if (item.Key != null) smoothedDriveTorque[item.Key] = item.Value;
    }

    // A showroom selection represents another parked vehicle, not a gearshift.
    public void ResetDrivetrainForVehicleSelection()
    {
        // A new parked vehicle owns its own saved workshop configuration. Do
        // not let an earlier race snapshot or request overwrite it next step.
        queuedDrivetrainRestore = null;
        requestAfterDrivetrainRestore = null;
        ResetPowertrainForVehicleSelection();
        RequestedDrivetrain = CurrentDrivetrain;
        DrivetrainChangePending = false;
        displayReverse = false;
        displayGear = 1;
        shiftTimeRemaining = 0f;
        filteredDrivenWheelRpm = 0f; hasFilteredDrivenWheelRpm = false;
        launchClutchArmed = true;
        ignitionLimiter = default;
        ClearDriverInput();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused) Input.ResetInputAxes();
        // Never retain a brake or throttle from the previously focused window.
        throttle = 0f;
        steering = 0f;
        braking = false;
        brakePedalScale = 1f;
        handbraking = false;
    }

    private void SteeringLimits(float inputDirection, out float mechanicalInputLimit, out float commandLimit)
    {
        float speed = SpeedKmh;
        float velocityMps = speed / 3.6f;
        float beta = 0f;
        if (body != null)
        {
            Vector3 local = transform.InverseTransformDirection(body.linearVelocity);
            beta = Mathf.Atan2(local.x, Mathf.Max(.1f, Mathf.Abs(local.z))) * Mathf.Rad2Deg;
        }
        bool counter = CurrentHandlingMode != HandlingMode.Arcade && speed > 18f && inputDirection * beta > 0f;
        float rwdCounter = NeonRwdSlipCalibration.Countersteer(this, inputDirection, beta, speed);
        float blend = counter ? countersteerBlend : Mathf.Min(rwdCounter, countersteerBlend);
        float lockDeg = SteeringLockDeg;
        float counterLock = lockDeg + 16f * DriftRecoveryWeight * rwdCounter;
        mechanicalInputLimit = lockDeg / (1f + CurrentHandlingParameters.steeringSensitivity * speed * speed);
        mechanicalInputLimit *= Mathf.Lerp(1f, 1.65f, blend);
        commandLimit = lockDeg;
        if (velocityMps > .01f)
        {
            // Downforce raises what the tyres can carry; the envelope follows it.
            float lateralG = ActivePhysicsProfile.steeringLateralReferenceG * AeroGripFactor(speed);
            float turnLimit = Mathf.Atan2(Physics.gravity.magnitude * lateralG * wheelbase, velocityMps * velocityMps) * Mathf.Rad2Deg;
            // Shared tyre-angle reserve and countersteer for all assist states.
            float reserve = CurrentHandlingMode == HandlingMode.Arcade
                ? ActivePhysicsProfile.arcadeSteeringSlipReserveDeg : ActivePhysicsProfile.steeringSlipReserveDeg;
            // The reserve is front slip angle on top of the kinematic angle. It
            // was sized for a tyre peaking at 0.2 slip; with the vehicle's own
            // tyre curve the same degrees would push the fronts far past their
            // peak and the car into a four-wheel slide at full input.
            reserve *= Mathf.Clamp(ActivePhysicsProfile.lateralPeakSlip / .2f, .5f, 1f);
            turnLimit += reserve * Mathf.InverseLerp(20f, 80f, speed);
            // Limit turning into a corner, but allow requested countersteer to
            // align the front tyres with the actual travel vector. Merely
            // multiplying a tiny high-speed angle cannot recover a 17-degree slide.
            float counterLimit = Mathf.Abs(beta) + turnLimit;
            commandLimit = Mathf.Lerp(turnLimit, counterLimit, blend);
            mechanicalInputLimit = Mathf.Max(mechanicalInputLimit, counterLimit * blend);
        }
        mechanicalInputLimit = Mathf.Min(counterLock, mechanicalInputLimit);
        commandLimit = Mathf.Min(counterLock, commandLimit);
        // At motorway speeds the old quadratic input scale could fall well
        // below the tyre-angle envelope, leaving much of that safe range
        // unreachable even at full stick/key input. Use the existing envelope.
        mechanicalInputLimit = Mathf.Lerp(mechanicalInputLimit, commandLimit,
            Mathf.InverseLerp(120f,220f,speed));
        // Map the entire input range into the available angle. Previously a
        // second clamp flattened the upper ~89% of the range at 200km/h.
        mechanicalInputLimit = Mathf.Min(mechanicalInputLimit, commandLimit);
        if (CurrentHandlingMode == HandlingMode.Arcade && speed > 145f)
            mechanicalInputLimit *= ArcadeSteeringLimitScale(speed, inputDirection, beta);
    }

    private float ArcadeSteeringLimitScale(float speed, float inputDirection, float beta)
    {
        float lockScale = Mathf.Lerp(1f, ActivePhysicsProfile.arcadeHighSpeedSteeringScale, Mathf.InverseLerp(145f, 240f, speed));
        if (body == null || Mathf.Abs(inputDirection) <= .01f) return lockScale;
        // Restore the original angle budget as the driver countersteers towards
        // the travel direction while the chassis still yaws the other way.
        float direction = Mathf.Sign(inputDirection);
        float opposingYaw = -direction * Vector3.Dot(body.angularVelocity, transform.up);
        float aligningSlip = direction * beta;
        float counterReserve = Mathf.InverseLerp(.01f, .11f, opposingYaw) * Mathf.InverseLerp(.1f, .8f, aligningSlip);
        return Mathf.Lerp(lockScale, 1f, counterReserve);
    }

    // Same angle-to-input mapping used by the controller; scripted test drivers
    // still submit steering input and never set wheel angles or Rigidbody motion.
    public float SteeringInputForAngle(float angleDeg)
    {
        if (Mathf.Abs(angleDeg) < .0001f) return 0f;
        SteeringLimits(Mathf.Sign(angleDeg), out float inputLimit, out float commandLimit);
        return Mathf.Clamp(Mathf.Clamp(angleDeg, -commandLimit, commandLimit) / Mathf.Max(.01f, inputLimit), -1f, 1f);
    }

    private void FixedUpdate()
    {
        CurrentEngineTorqueNm = 0f;
        AeroDownforceN = 0f;
        RequestedSteeringAngle = 0f;
        DifferentialDissipatedPowerW = 0f;
        PhysicsStepIndex++;
        if (wheels == null) return;
        UpdateDrivingVenue();
        ApplyPendingDrivetrain();
        ApplyPendingPowertrain();
        ApplyPowertrainWheelLosses();
        foreach (var wheel in wheels)
        {
            if (wheel == null) continue;
            wheel.DriveFraction = DriveShare(wheel);
            wheel.MotorBeforeAssistsNm = wheel.TcsCutNm = wheel.NitroTcsCutNm = wheel.DifferentialTransferNm = 0f;
            wheel.EspBrakeRequestedNm = wheel.BrakeBeforeAbsNm = 0f; wheel.AbsPressure = 1f;
        }
        ConfigureWheelSolver();
        if (villa == null) villa = GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla && (garageLift == null || !garageLift.LiftRaised))
        {
            // The garage holds the car in place, but the throttle still revs
            // the disconnected engine for the instruments and engine audio.
            driveInput = 0f;
            UpdateDashboardDrivetrain(0f, false);
            foreach (Wheel wheel in wheels)
                if (wheel != null && wheel.collider != null)
                { wheel.collider.motorTorque = 0f; wheel.collider.brakeTorque = brakeTorque; }
            return;
        }
        if (garageLift != null && garageLift.LiftRaised)
        {
            ignitionLimiter = default;
            driveInput = 0f;
            foreach (Wheel wheel in wheels)
                if (wheel != null && wheel.collider != null)
                { wheel.collider.motorTorque = 0f; wheel.collider.brakeTorque = brakeTorque; }
            return;
        }
        float forwardSpeed = Vector3.Dot(body.linearVelocity, transform.forward) * 3.6f;
        float speed = Mathf.Abs(forwardSpeed);
        // Compare the pedal with the selected direction, not the velocity's
        // projection onto a rotating chassis during a slide.
        float signedDemand = SignedDriveDemand;
        bool changingDirection = DirectionChangeRequested;
        float planarSpeed = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * 3.6f;
        HandlingParameters handling = CurrentHandlingParameters;
        bool arcade = CurrentHandlingMode == HandlingMode.Arcade;
        bool simulation = CurrentHandlingMode == HandlingMode.Simulation;
        // Keep parking-speed key taps measured and build up response at road speed.
        float arcadeResponse = arcade ? Mathf.InverseLerp(15f, 45f, planarSpeed) : 0f;
        if (arcade) handling.steeringRate = Mathf.Lerp(1f, handling.steeringRate, arcadeResponse);
        Vector3 localVelocity = transform.InverseTransformDirection(body.linearVelocity);
        float slipAngle = Mathf.Atan2(localVelocity.x, Mathf.Max(.1f, Mathf.Abs(localVelocity.z))) * Mathf.Rad2Deg;
        UpdateDriftRecovery(slipAngle,planarSpeed);
        float gripUse = LateralGripUse(planarSpeed);
        float tyrePeakDeg = Mathf.Atan(ActivePhysicsProfile.lateralPeakSlip) * Mathf.Rad2Deg;
        bool countersteering = !arcade && planarSpeed > 18f && Mathf.Abs(steering) > .01f && steering * slipAngle > 0f;
        float requestedCounter = countersteering ? Mathf.InverseLerp(5f, 22f, Mathf.Abs(slipAngle)) : 0f;
        float rwdCounter = NeonRwdSlipCalibration.Countersteer(this, steering, slipAngle, planarSpeed);
        requestedCounter = Mathf.Max(requestedCounter, rwdCounter);
        countersteerBlend = Mathf.MoveTowards(countersteerBlend, requestedCounter, (rwdCounter > 0f ? 7f : 3f) * Time.fixedDeltaTime);
        SteeringLimits(steering, out float steeringLimit, out float stabilityLimit);
        float targetAngle = Mathf.Clamp(steering * steeringLimit, -stabilityLimit, stabilityLimit);
        // A digital tap moves partway into lock. Arcade builds lock sooner at
        // low speed, with the same angle budget and high-speed actuator.
        float lockSeconds = SetupSteeringLockSecondsScale * Mathf.Lerp(arcade ? .105f : .12f, ActivePhysicsProfile.digitalSteeringLockSeconds,
            Mathf.InverseLerp(30f, 180f, planarSpeed));
        float effectiveLock = Mathf.Max(.1f, Mathf.Min(steeringLimit, stabilityLimit));
        bool released = Mathf.Abs(steering) < .01f;
        targetAngle=DriftSteeringTarget(targetAngle,planarSpeed,slipAngle,released);
        if (released && Mathf.Abs(previousSteeringCommand) >= .01f)
            steeringReturnRate = Mathf.Abs(currentSteeringAngle) / .14f;
        // A brief gap between A and D can leave the rack pointing the old way.
        bool reversingRack = (arcade || simulation) && steering * currentSteeringAngle < -.02f;
        if (reversingRack || steering * previousSteeringCommand < 0f)
            steeringReversalSign = Mathf.Sign(steering);
        if (released || steering * steeringReversalSign <= 0f || Mathf.Abs(currentSteeringAngle - targetAngle) < .001f)
            steeringReversalSign = 0f;
        float steeringRate = (released ? Mathf.Max(effectiveLock / .14f, steeringReturnRate) : effectiveLock / lockSeconds)
            * handling.steeringRate;
        if (steeringReversalSign != 0f)
        {
            float reversalRate = arcade ? Mathf.Lerp(2f, ArcadeReversalMultiplier, arcadeResponse) : 2f;
            if (simulation) reversalRate = Mathf.Lerp(2f, 2.85f, Mathf.InverseLerp(70f, 180f, planarSpeed));
            steeringRate *= reversalRate;
        }
        if (countersteering) steeringRate = Mathf.Max(steeringRate, 105f * handling.steeringRate * countersteerBlend);
        if (rwdCounter > 0f) steeringRate = Mathf.Max(steeringRate, 145f * rwdCounter);
        if(released && Mathf.Abs(targetAngle)>.1f)steeringRate=Mathf.Max(steeringRate,110f);
        previousSteeringCommand = steering;
        RequestedSteeringAngle = targetAngle;
        float nextSteeringAngle = Mathf.MoveTowards(currentSteeringAngle, targetAngle, steeringRate * Time.fixedDeltaTime);
        if (arcade && planarSpeed > 145f)
        {
            // The same high-speed response applies to press, reversal and release.
            float fastAngle = Mathf.Lerp(currentSteeringAngle, targetAngle,
                1f - Mathf.Exp(-Time.fixedDeltaTime / ArcadeFastSteeringSeconds));
            nextSteeringAngle = Mathf.Lerp(nextSteeringAngle, fastAngle, Mathf.InverseLerp(145f, 240f, planarSpeed));
        }
        else if (simulation && planarSpeed > 85f)
        {
            // Respond to small high-speed corrections without waiting for the
            // full-lock travel time. Retain the same tyre-angle limits.
            float response = 1f - Mathf.Exp(-Time.fixedDeltaTime / .045f);
            nextSteeringAngle = Mathf.Lerp(nextSteeringAngle,
                Mathf.Lerp(currentSteeringAngle, targetAngle, response),
                Mathf.InverseLerp(85f, 145f, planarSpeed));
        }
        currentSteeringAngle = nextSteeringAngle;
        bool inShop = tuning != null && tuning.ShopOpen;
        displayGear = Mathf.Clamp(displayGear, manualTransmission ? 0 : 1, GearCount);
        UpdateDashboardDrivetrain(forwardSpeed, changingDirection);
        // The manual neutral disconnects the engine. Both forward and reverse
        // use mechanical ratios; the existing reverse control remains intact.
        bool neutral = manualTransmission && displayGear == 0 && !displayReverse;
        float brakeDemand = inShop ? 1f : braking ? brakePedalScale : changingDirection ? Mathf.Abs(signedDemand) : 0f;
        float serviceBrake = brakeTorque * brakeDemand;
        // Workshop service torque already reflects this model's factory mass,
        // tyre radius and brake capacity. Do not scale heavier cars twice.
        bool roadAbs = absEnabled && serviceBrake > 0f && !handbraking && !inShop &&
            (CurrentHandlingMode == HandlingMode.Sport || CurrentHandlingMode == HandlingMode.Simulation);
        float highSpeedBrake = roadAbs ? Mathf.InverseLerp(120f, 210f, planarSpeed) : 0f;
        int brakeKit = workshopProfile != null ? workshopProfile.CatalogStage(NeonWorkshopCatalog.Brakes) : 0;
        float brakeBias = Mathf.Clamp(frontBrakeBias + .04f * highSpeedBrake + .012f * brakeKit * WorkshopHandlingBias, .4f, .8f);
        bool loadAwareBraking=absEnabled && serviceBrake>0f && !handbraking && !inShop && ActivePhysicsProfile.loadAwareCombinedBraking;
        // Every car follows the measured axle loads with its brake balance.
        // A fixed split left front tyre capacity unused in a hard stop.
        if(absEnabled && serviceBrake>0f && !handbraking && !inShop)brakeBias=LoadAwareFrontBrakeBias(brakeBias,planarSpeed);
        else adaptiveBrakeFrontFraction=-1f;
        float lateralBrakeScale = roadAbs ? CorneringBrakeSlipScale(planarSpeed, gripUse) : 1f;
        float brakeHeadroom = 1f + .18f * highSpeedBrake * Mathf.InverseLerp(.75f, .97f, lateralBrakeScale)
            * Mathf.InverseLerp(.8f, 1f, brakeDemand);
        bool rearBrakeStability = roadAbs && simulation &&
            (ActiveVehicleId == "bmw_m4_g82" || ActiveVehicleId == "audi_r8_v10_gt");
        float rearBrakeSpeedWeight = rearBrakeStability ? Mathf.InverseLerp(10f, 32f, planarSpeed) : 0f;
        // Lateral demand from the grip actually in use and from body slip
        // relative to the tyre's peak angle, not from fixed degree thresholds.
        float rearBrakeBodyDemand = Mathf.Max(Mathf.InverseLerp(.6f, 1f, gripUse),
            Mathf.InverseLerp(.6f * tyrePeakDeg, 1.2f * tyrePeakDeg, Mathf.Abs(slipAngle)));
        float combinedBrakeSpeed = serviceBrake > 0f && !handbraking && !inShop && (arcade || simulation)
            ? Mathf.InverseLerp(25f, 75f, planarSpeed) : 0f;
        if (arcade) combinedBrakeSpeed *= ActivePhysicsProfile.arcadeCombinedBrakeScale;
        float frontBrakeSteerDemand = Mathf.InverseLerp(.6f, 1f, gripUse);
        driveInput = braking || changingDirection || inShop || !EngineRunning ? 0f : signedDemand;
        // Lifting removes propulsion now. Give the driveline time to unload
        // before applying overrun torque, especially during throttle modulation.
        coastDelay = Mathf.Abs(driveInput) > .01f ? .2f * Mathf.Abs(driveInput) :
            Mathf.Max(0f, coastDelay - Time.fixedDeltaTime);
        if (Mathf.Abs(throttle) > 0.01f || braking || handbraking || Mathf.Abs(steering) > 0.01f) body.WakeUp();
        float limiterTorque = IsIgnitionCutActive ? 0f : 1f;
        if (assist != null) assist.BeginStep(body, forwardSpeed, signedDemand, currentSteeringAngle, braking, handbraking);
        if (workshopProfile == null) workshopProfile = GetComponent<NeonTuningProfile>();
        int groundedWheels = 0, validWheels = 0;
        Vector3 groundNormalSum = Vector3.zero;
        float commonFinalDrive = ActiveFinalDriveRatio;
        float regularEngineNm = RegularEngineTorqueNm(engineRpm);
        float nitroEngineNm = nitro != null && driveInput > 0f && CanApplyNitro
            ? StockEngineTorqueNm(engineRpm) * Mathf.Clamp(nitro.TorqueMultiplier - 1f, 0f,
                ActivePhysicsProfile.nitroExtraTorqueNm / ActivePhysicsProfile.peakTorqueNm) : 0f;
        float clutchFactor = neutral ? 0f : Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(.1f, .9f, 1f - Mathf.Clamp01(shiftTimeRemaining / GearShiftDurationSeconds)));
        CurrentEngineTorqueNm = Mathf.Abs(driveInput) * (regularEngineNm + nitroEngineNm) * clutchFactor * limiterTorque;
        foreach (Wheel wheel in wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            validWheels++;
            wheel.collider.steerAngle = wheel.steering ? AckermannAngle(wheel.collider, currentSteeringAngle) : 0f;
            float availableBoost = 1f;
            if (nitroEngineNm > 0f && wheel.driven && assist != null && assist.TcsEnabled &&
                wheel.collider.GetGroundHit(out WheelHit boostHit))
                availableBoost = 1f - Mathf.InverseLerp(.15f, .55f, Mathf.Abs(boostHit.forwardSlip));
            float finalDrive = commonFinalDrive;
            float ratio = displayReverse ? StockReverseGearRatio() : GearRatio(Mathf.Max(1, displayGear));
            // Existing workshop and VehicleTuning factors are kept separate;
            // neither an upgrade nor nitro is applied twice.
            float engineNm = regularEngineNm + nitroEngineNm * availableBoost;
            float wheelTorque = engineNm * ratio * finalDrive * DrivetrainEfficiency * wheel.DriveFraction;
            wheel.NitroTcsCutNm = Mathf.Abs(driveInput) * nitroEngineNm * (1f - availableBoost)
                * ratio * finalDrive * DrivetrainEfficiency * wheel.DriveFraction * clutchFactor * limiterTorque;
            float shiftProgress = 1f - Mathf.Clamp01(shiftTimeRemaining / GearShiftDurationSeconds);
            float shiftFactor = neutral ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.1f, .9f, shiftProgress));
            float motor = wheel.driven ? driveInput * wheelTorque * (handbraking ? 0.35f : 1f) : 0f;
            // The existing torque actuator eases into engine braking after
            // the driveline has unloaded.
            bool engineBrakingActive = wheel.driven && !neutral && shiftTimeRemaining <= 0f && EngineRunning &&
                Mathf.Abs(driveInput) < .01f && coastDelay <= 0f && !braking && !handbraking && speed > 4f;
            if (engineBrakingActive) motor = -Mathf.Sign(forwardSpeed) * StockEngineTorqueNm(engineRpm)
                * ratio * finalDrive * DrivetrainEfficiency * wheel.DriveFraction * engineBraking;
            if (wheel.driven)
            {
                // TCS remains authoritative after this smoothing. A released
                // throttle cuts propulsion, and service braking/neutral cut immediately.
                bool cutImmediately = neutral || braking || changingDirection || inShop || !EngineRunning ||
                    (Mathf.Abs(throttle) < .01f && !engineBrakingActive);
                float previous = smoothedDriveTorque.TryGetValue(wheel.collider, out float stored) ? stored : 0f;
                if (cutImmediately) motor = 0f;
                else if (!handbraking)
                {
                    if (motor * previous < 0f) previous = 0f;
                    // Same total slew budget for RWD and AWD; four driven
                    // wheels must not double the engine's torque response.
                    float rate = (engineBrakingActive ? 3000f : DriveTorqueRateNmPerSecond) * (2f * wheel.DriveFraction);
                    motor = Mathf.MoveTowards(previous, motor, rate * Time.fixedDeltaTime);
                }
                smoothedDriveTorque[wheel.collider] = motor;
            }
            // Apply clutch interruption after smoothing, so shifts can cut
            // torque immediately even when the requested power is tuned up.
            motor *= shiftFactor;
            // Interrupt propulsion immediately after torque smoothing, just
            // as for a clutch cut; do not remove engine braking.
            if (!engineBrakingActive) motor *= limiterTorque;
            // RPM and forward-speed cuts share the actual ignition gate above.
            // A separate smooth governor must not conceal that interruption.
            wheel.collider.motorTorque = motor;
        }
        foreach (Wheel wheel in wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            float motor = wheel.collider.motorTorque;
            wheel.MotorBeforeAssistsNm = motor;
            float loadShare=loadAwareBraking?BrakeWheelLoadShare(wheel,planarSpeed):1f;
            float brake = serviceBrake * (wheel.steering ? brakeBias / 0.59f : (1f - brakeBias) / 0.59f) * loadShare;
            if (assist != null) assist.AdjustWheel(wheel, ref motor, ref brake);
            wheel.EspBrakeRequestedNm = assist != null ? assist.GetEspBrakeTorqueNm(wheel.collider) : 0f;
            wheel.BrakeBeforeAbsNm = brake;
            // ABS also governs an ESP brake request. The rear handbrake is
            // intentionally separate so it can still initiate a slide.
            if (absEnabled && brake > 0f && planarSpeed > 8f &&
                wheel.collider.GetGroundHit(out WheelHit brakeHit))
            {
                // A pressure state avoids the old full/zero/full algebraic loop.
                // Integrate per second, including ESP requests; the rear handbrake
                // remains separate below. WheelCollider still computes tyre forces.
                float peak = Mathf.Max(.05f, wheel.collider.forwardFriction.extremumSlip);
                // Keep hydraulic capacity above tyre demand so ABS OFF can
                // lock wheels. Normal ABS regulates below the native peak,
                // rather than relying on undersized service-brake hardware.
                float targetSlip = .68f;
                if(serviceBrake>0f && !handbraking)
                {
                    // Use more of the longitudinal curve on straight stops;
                    // keep the established lower target while turning/sliding.
                    float turning=Mathf.Max(Mathf.InverseLerp(.12f,.8f,Mathf.Abs(currentSteeringAngle)),
                        Mathf.InverseLerp(.3f,2f,Mathf.Abs(slipAngle)));
                    targetSlip=Mathf.Lerp(arcade ? .90f : .80f,.68f,turning);
                }
                if (arcade && serviceBrake > 0f && !handbraking)
                    targetSlip *= CorneringBrakeSlipScale(planarSpeed, gripUse);
                // Keep rear lateral authority during a correction. The
                // front axle can use more of its normal load for stopping.
                if (roadAbs)
                    targetSlip *= Mathf.Lerp(1f, lateralBrakeScale, wheel.steering ? .70f : 1f);
                float pressureLimit = brakeHeadroom;
                if (combinedBrakeSpeed > 0f)
                {
                    // A tyre carrying lateral load needs brake-pressure reserve
                    // before the car reaches the slip angle of a full slide.
                    float sidePeak = Mathf.Max(.05f, wheel.collider.sidewaysFriction.extremumSlip);
                    float sideUse = Mathf.InverseLerp(.38f, .95f, Mathf.Abs(brakeHit.sidewaysSlip) / sidePeak);
                    float corneringUse = wheel.steering ? Mathf.Max(sideUse, .8f * frontBrakeSteerDemand)
                        : Mathf.Max(.8f * sideUse, rearBrakeBodyDemand);
                    float lateralUse = corneringUse * combinedBrakeSpeed;
                    targetSlip = Mathf.Min(targetSlip, Mathf.Lerp(.9f, .54f, lateralUse));
                    pressureLimit = Mathf.Lerp(brakeHeadroom, wheel.steering ? .82f : .65f, lateralUse);
                }
                if (rearBrakeStability && !wheel.steering)
                {
                    // Preserve rear cornering force while braking through the
                    // lower speeds where the high-speed reserve has faded.
                    float sidePeak = Mathf.Max(.05f, wheel.collider.sidewaysFriction.extremumSlip);
                    float sideUse = Mathf.InverseLerp(.55f, .95f, Mathf.Abs(brakeHit.sidewaysSlip) / sidePeak);
                    float lateralUse = Mathf.Max(rearBrakeBodyDemand, .65f * sideUse) * rearBrakeSpeedWeight;
                    targetSlip = Mathf.Min(targetSlip, Mathf.Lerp(.9f, .48f, lateralUse));
                    pressureLimit = Mathf.Min(pressureLimit, Mathf.Lerp(brakeHeadroom, .42f, lateralUse));
                }
                float error = Mathf.Clamp(targetSlip - Mathf.Abs(brakeHit.forwardSlip) / peak, -2f, .5f);
                float pressure = absPressure.TryGetValue(wheel.collider, out float storedPressure) ? storedPressure : 1f;
                float gain = Mathf.Lerp(2f, 8f, Mathf.InverseLerp(8f, 80f, planarSpeed));
                // Pressure above the base request is earned by low slip,
                // never applied as a step when the pedal is first pressed.
                float damping = Mathf.Max(.25f * highSpeedBrake, 1f - lateralBrakeScale);
                gain *= Mathf.Lerp(1f, error < 0f ? 1.30f : .43f, damping);
                pressure = Mathf.Clamp(pressure + error * gain * Time.fixedDeltaTime,
                    ActivePhysicsProfile.absMinimumFactor, pressureLimit);
                absPressure[wheel.collider] = pressure;
                wheel.BrakeBeforeAbsNm = brake * brakeHeadroom;
                wheel.AbsPressure = pressure / brakeHeadroom;
                brake *= pressure;
                if (serviceBrake > 0f && !handbraking && !inShop && ActivePhysicsProfile.loadAwareCombinedBraking)
                {
                    float beforeReserve=brake;
                    brake = CombinedBrakeTorqueLimit(wheel, brakeHit, brake, slipAngle);
                    if(beforeReserve>0f)wheel.AbsPressure*=brake/beforeReserve;
                }
            }
            else absPressure.Remove(wheel.collider);
            if (handbraking && !wheel.steering) brake = Mathf.Max(brake, workshopProfile != null ? workshopProfile.HandbrakeTorque() : 3000f);
            wheel.collider.motorTorque = motor;
            wheel.collider.brakeTorque = brake;
            if (wheel.collider.GetGroundHit(out WheelHit groundHit))
            {
                groundedWheels++;
                groundNormalSum += groundHit.normal;
            }
        }
        // Couple the existing individual TCS cuts only after both rear wheel
        // motor requests have been set; never add drive or touch brake torque.
        if (assist != null) assist.LimitDrivenAxleTorque();
        foreach (Wheel wheel in wheels)
            if (wheel != null && wheel.collider != null)
                wheel.TcsCutNm = wheel.MotorBeforeAssistsNm - wheel.collider.motorTorque;
        // Preserve both reactions of the dissipative mechanical coupling.
        // Cutting just its negative reaction with TCS could create power.
        ApplyMechanicalDifferential(false);
        if (CurrentDrivetrain == DrivetrainMode.Awd) ApplyMechanicalDifferential(true);
        ApplyShaftOverspeedDrag();
        ApplyHillStartHold(groundNormalSum, groundedWheels, planarSpeed);
        // Profile-specific passive bars control body roll through suspension forces.
        var suspensionProfile = ActivePhysicsProfile;
        if (suspensionProfile.frontAntiRollNPerM > 0f || suspensionProfile.rearAntiRollNPerM > 0f)
        {
            float barScale = workshopProfile != null ? workshopProfile.AntiRollMultiplier : 1f;
            barScale *= SetupAntiRollScale;
            ApplyAntiRoll(suspensionProfile.frontAntiRollNPerM * barScale, suspensionProfile.rearAntiRollNPerM * barScale);
        }
        if (groundedWheels >= 2 && suspensionProfile.aeroDownforceAt200KmhN > 0f)
        {
            // Quadratic aero load at the two axles. It adds suspension/tyre
            // load, never a yaw command or a correction to vehicle velocity.
            float speedRatio = planarSpeed / 200f;
            float wingLoad = gt3RsAero != null && gt3RsAero.isActiveAndEnabled ? gt3RsAero.DownforceMultiplier : 1f;
            AeroDownforceN = suspensionProfile.aeroDownforceAt200KmhN * speedRatio * speedRatio * wingLoad;
            Vector3 down = -transform.up;
            var chassis = CurrentVehicleProfile;
            Vector3 front = transform.TransformPoint(new Vector3(0f, 0f, chassis.axleCenterZ + wheelbase * .5f));
            Vector3 rear = transform.TransformPoint(new Vector3(0f, 0f, chassis.axleCenterZ - wheelbase * .5f));
            body.AddForceAtPosition(down * (AeroDownforceN * suspensionProfile.aeroFrontFraction), front, ForceMode.Force);
            body.AddForceAtPosition(down * (AeroDownforceN * (1f-suspensionProfile.aeroFrontFraction)), rear, ForceMode.Force);
        }
        // Nitro also supplies an arcade kick at the centre of mass: the wheel
        // torque alone is often absorbed by traction control, particularly on
        // tuned cars. Require stable ground contact and ease off in a slide.
        if (nitro != null && nitro.IsBoosting && groundedWheels >= 3 && driveInput > 0f &&
            forwardSpeed >= -1f && CanApplyNitro && EngineRunning && !braking && !handbraking &&
            !changingDirection && !inShop && groundNormalSum.sqrMagnitude > .01f)
        {
            Vector3 boostDirection = Vector3.ProjectOnPlane(transform.forward, groundNormalSum.normalized).normalized;
            Vector3 planarVelocity = Vector3.ProjectOnPlane(body.linearVelocity, groundNormalSum.normalized);
            float alignment = planarVelocity.sqrMagnitude > 4f ?
                Mathf.InverseLerp(.25f, .85f, Vector3.Dot(planarVelocity.normalized, boostDirection)) : 1f;
            float boostLimit = EffectiveElectronicSpeedLimitKmh;
            float speedFactor = boostLimit > 0f ?
                1f - Mathf.InverseLerp(boostLimit - 10f, boostLimit, planarSpeed) : 1f;
            body.AddForce(boostDirection * (nitro.AccelerationBonus * Mathf.Clamp01(throttle) * alignment * speedFactor), ForceMode.Acceleration);
        }
        // Air resistance acts in flight too. Rolling resistance only opposes
        // longitudinal travel and scales with the number of contacting wheels,
        // so it does not artificially damp a sideways slide.
        Vector3 groundVelocity = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
        float dragCoefficient = .5f * 1.225f * (ComponentPowertrain != null ? ComponentPowertrain.DragAreaM2 : NeonVehicleCalibration.DragAreaForVehicle(ActiveVehicleId));
        if (gt3RsAero != null && gt3RsAero.isActiveAndEnabled) dragCoefficient *= gt3RsAero.DragMultiplier;
        body.AddForce(-groundVelocity * (dragCoefficient * groundVelocity.magnitude), ForceMode.Force);
        Vector3 rollingDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        float rollingSpeed = Vector3.Dot(groundVelocity, rollingDirection);
        if (validWheels > 0 && groundedWheels > 0 && Mathf.Abs(rollingSpeed) > 0.001f)
        {
            float rollingForce = 150f * groundedWheels / validWheels;
            rollingForce = Mathf.Min(rollingForce, body.mass * Mathf.Abs(rollingSpeed) / Time.fixedDeltaTime);
            body.AddForce(-rollingDirection * Mathf.Sign(rollingSpeed) * rollingForce, ForceMode.Force);
        }
    }

    private void ApplyHillStartHold(Vector3 groundNormal, int groundedWheels, float speedKmh)
    {
        if ((CurrentHandlingMode != HandlingMode.Arcade && CurrentHandlingMode != HandlingMode.Simulation) ||
            groundedWheels < 3 || speedKmh > 2f || groundNormal.sqrMagnitude < .01f)
        {
            hillHoldTimeRemaining = 0f;
            return;
        }

        Vector3 slopeForward = Vector3.ProjectOnPlane(transform.forward, groundNormal.normalized).normalized;
        float gradeAcceleration = -Vector3.Dot(Physics.gravity, slopeForward);
        if (Mathf.Abs(gradeAcceleration) < .65f)
        {
            hillHoldTimeRemaining = 0f;
            return;
        }
        if (BrakeInput || handbraking)
        {
            hillHoldTimeRemaining = .35f;
            return;
        }
        if (hillHoldTimeRemaining <= 0f) return;
        hillHoldTimeRemaining -= Time.fixedDeltaTime;

        // Keep enough wheel brake to oppose rollback while uphill drive torque
        // builds. A downhill launch or sufficient drive torque releases it.
        float gradeForce = body.mass * Mathf.Abs(gradeAcceleration);
        float uphillSign = Mathf.Sign(gradeAcceleration);
        float uphillDriveForce = 0f;
        foreach (Wheel wheel in wheels)
            if (wheel?.collider != null && wheel.collider.isGrounded)
                uphillDriveForce += uphillSign * wheel.collider.motorTorque / Mathf.Max(.05f, wheel.collider.radius);
        if (driveInput * gradeAcceleration < -.01f || uphillDriveForce >= 1.15f * gradeForce)
        {
            hillHoldTimeRemaining = 0f;
            return;
        }

        float holdForcePerWheel = 1.15f * gradeForce / groundedWheels;
        foreach (Wheel wheel in wheels)
            if (wheel?.collider != null && wheel.collider.isGrounded)
                wheel.collider.brakeTorque = Mathf.Max(wheel.collider.brakeTorque, holdForcePerWheel * wheel.collider.radius);
    }

    private float ContactBrakeLoad(WheelCollider wheel)
    {
        if(!wheel.GetGroundHit(out var hit) || hit.force<=0f || float.IsNaN(hit.force) || float.IsInfinity(hit.force))return 0f;
        return Mathf.Min(hit.force,Mathf.Max(1f,wheel.sprungMass)*Physics.gravity.magnitude*3f);
    }

    private float LoadAwareFrontBrakeBias(float fallback,float speed)
    {
        float front=0f,rear=0f;
        foreach(var wheel in wheels){
            if(wheel==null || wheel.collider==null)continue;
            if(wheel.steering)front+=ContactBrakeLoad(wheel.collider);else rear+=ContactBrakeLoad(wheel.collider);
        }
        if(front+rear<100f)return fallback;
        // Follow braking load transfer before a lightly loaded rear tyre
        // locks. Hydraulic torque is redistributed, never added. The small
        // front reserve retains the factory's conservative brake balance.
        float target=Mathf.Clamp(front/(front+rear)+.005f,fallback,.88f);
        target=Mathf.Lerp(fallback,target,Mathf.InverseLerp(15f,55f,speed));
        if(adaptiveBrakeFrontFraction<0f)adaptiveBrakeFrontFraction=fallback;
        adaptiveBrakeFrontFraction=Mathf.Lerp(adaptiveBrakeFrontFraction,target,1f-Mathf.Exp(-Time.fixedDeltaTime/.055f));
        return adaptiveBrakeFrontFraction;
    }

    private float BrakeWheelLoadShare(Wheel target,float speed)
    {
        float axle=0f,load=0f;
        foreach(var wheel in wheels){
            if(wheel==null || wheel.collider==null || wheel.steering!=target.steering)continue;
            float contact=ContactBrakeLoad(wheel.collider);axle+=contact;
            if(wheel==target)load=contact;
        }
        if(axle<100f)return 1f;
        // Two wheels per axle. The two clamped shares still sum to one;
        // leave ABS and the contact-load reserve responsible for saturation.
        return Mathf.Lerp(1f,2f*Mathf.Clamp(load/axle,.15f,.85f),Mathf.InverseLerp(25f,75f,speed));
    }

    private float CombinedBrakeTorqueLimit(Wheel wheel, WheelHit hit, float request, float bodySlipDeg)
    {
        // ABS pressure feedback alone arrives after the unloaded rear tyre
        // starts sliding. Budget longitudinal torque against the measured
        // contact load and lateral slip before spending that tyre's reserve.
        // Straight-line stopping, ABS OFF and the handbrake retain their paths.
        var wc = wheel.collider;
        float sidePeak = Mathf.Max(.05f, wc.sidewaysFriction.extremumSlip);
        float sideUse = Mathf.InverseLerp(.12f, .95f, Mathf.Abs(hit.sidewaysSlip) / sidePeak);
        if (!wheel.steering)
            sideUse = Mathf.Max(sideUse, Mathf.InverseLerp(1.5f, 9f, Mathf.Abs(bodySlipDeg)));
        float blend = Mathf.InverseLerp(25f, 65f, SpeedKmh) * Mathf.InverseLerp(.05f, .30f, sideUse);
        if (blend <= 0f || hit.force <= 0f || float.IsNaN(hit.force) || float.IsInfinity(hit.force)) return request;
        var forward = wc.forwardFriction;
        float coefficient = Mathf.Max(0f, forward.extremumValue * forward.stiffness);
        float budget = Mathf.Sqrt(Mathf.Max(.04f, 1f - Mathf.Min(.98f, sideUse) * Mathf.Min(.98f, sideUse)));
        float load = Mathf.Min(hit.force, Mathf.Max(1f, wc.sprungMass) * Physics.gravity.magnitude * 3f);
        float capacity = load * wc.radius * coefficient * budget * .90f;
        return Mathf.Lerp(request, Mathf.Min(request, capacity), blend);
    }

    private static float RoadBrakeScale(float massKg, float wheelRadius, float speedKmh)
    {
        // A heavier car or larger wheel needs more hub torque for the same
        // deceleration. Leave contact grip and pressure modulation to ABS.
        float scale = Mathf.Clamp(massKg * wheelRadius / (1700f * .35f), 1f, 1.42f);
        return Mathf.Lerp(1f, scale, Mathf.InverseLerp(3f, 12f, speedKmh));
    }

    // Share of the ABS slip target left for braking while the car corners at
    // speed. It follows the lateral grip in use on a friction circle. The old
    // rule gave up 60 % as soon as the wheels were 1.25 degrees off centre,
    // even on a curve that used a fraction of the available grip.
    private static float CorneringBrakeSlipScale(float speed, float gripUse)
    {
        float use = Mathf.Clamp01(gripUse);
        float longitudinal = Mathf.Max(1f - CorneringBrakeReserve, Mathf.Sqrt(1f - use * use));
        return Mathf.Lerp(1f, longitudinal, Mathf.InverseLerp(80f, 175f, speed));
    }

    // Body downforce relative to weight; scales cornering references.
    private float AeroGripFactor(float speedKmh)
    {
        var profile = ActivePhysicsProfile;
        if (body == null || profile.aeroDownforceAt200KmhN <= 0f) return 1f;
        float ratio = speedKmh / 200f;
        float wing = gt3RsAero != null && gt3RsAero.isActiveAndEnabled ? gt3RsAero.DownforceMultiplier : 1f;
        return 1f + profile.aeroDownforceAt200KmhN * ratio * ratio * wing /
            Mathf.Max(1f, body.mass * Physics.gravity.magnitude);
    }

    // Lateral acceleration in g the four tyres can currently sustain. The
    // 1.1 relates the mean WheelCollider sideways friction to the measured
    // steady-state limit of these cars; a game calibration.
    internal float LateralGripG
    {
        get
        {
            float grip = 0f; int count = 0;
            if (wheels != null) foreach (var wheel in wheels)
            {
                if (wheel == null || wheel.collider == null) continue;
                var side = wheel.collider.sidewaysFriction;
                grip += side.extremumValue * side.stiffness; count++;
            }
            return (count > 0 ? Mathf.Max(.3f, grip / count) : 1f) * 1.1f * AeroGripFactor(SpeedKmh);
        }
    }

    // Fraction of that capacity in use, from yaw rate and road speed.
    private float LateralGripUse(float planarSpeedKmh)
    {
        if (body == null) return 0f;
        float yaw = Vector3.Dot(body.angularVelocity, transform.up);
        return Mathf.Abs(yaw * planarSpeedKmh / 3.6f) / (Physics.gravity.magnitude * LateralGripG);
    }

    // Passive axle bar: compression difference (m) times stiffness (N/m).
    // Use only paired grounded wheels; no force is applied to a hanging wheel.
    // This is a bounded game approximation, not factory suspension data.
    private void ApplyAntiRoll(float frontStiffness, float rearStiffness)
    {
        WheelCollider frontLeft = null, frontRight = null, rearLeft = null, rearRight = null;
        foreach (Wheel wheel in wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            float x = transform.InverseTransformPoint(wheel.collider.transform.position).x;
            if (Mathf.Abs(x) < .001f) continue;
            if (wheel.steering)
            {
                if (x < 0f) frontLeft = wheel.collider; else frontRight = wheel.collider;
            }
            else
            {
                if (x < 0f) rearLeft = wheel.collider; else rearRight = wheel.collider;
            }
        }
        ApplyAntiRollAxle(frontLeft, frontRight, frontStiffness);
        ApplyAntiRollAxle(rearLeft, rearRight, rearStiffness);
    }

    private void ApplyAntiRollAxle(WheelCollider left, WheelCollider right, float stiffnessNPerM)
    {
        if (stiffnessNPerM <= 0f || left == null || right == null ||
            !left.GetGroundHit(out _) || !right.GetGroundHit(out _)) return;
        left.GetWorldPose(out Vector3 leftPose, out _);
        right.GetWorldPose(out Vector3 rightPose, out _);
        Vector3 up = body.transform.up;
        // Compare pose heights relative to each collider centre directly.
        // The paired wheels share an axle reference. GetWorldPose can be below
        // collider.center, so never clamp individual offsets to positive values.
        float leftTravel = Mathf.Max(0f, left.suspensionDistance * left.transform.lossyScale.y);
        float rightTravel = Mathf.Max(0f, right.suspensionDistance * right.transform.lossyScale.y);
        float leftOffset = Vector3.Dot(leftPose - left.transform.TransformPoint(left.center), up);
        float rightOffset = Vector3.Dot(rightPose - right.transform.TransformPoint(right.center), up);
        float axleTravel = Mathf.Min(leftTravel, rightTravel);
        float compressionDifference = Mathf.Clamp(leftOffset - rightOffset, -axleTravel, axleTravel);
        float forceN = compressionDifference * stiffnessNPerM;
        // Bound the approximation by half the lighter wheel's static load.
        // This is not a measurement of the instantaneous tyre normal load.
        float gravityAlongUp = Mathf.Max(0f, -Vector3.Dot(Physics.gravity, up));
        float staticLimitN = .5f * Mathf.Min(left.sprungMass, right.sprungMass) * gravityAlongUp;
        if (!(staticLimitN > 0f) || float.IsNaN(forceN) || float.IsInfinity(forceN)) return;
        forceN = Mathf.Clamp(forceN, -staticLimitN, staticLimitN);
        body.AddForceAtPosition(up * forceN, leftPose, ForceMode.Force);
        body.AddForceAtPosition(-up * forceN, rightPose, ForceMode.Force);
    }

    private void CalculateSteeringGeometry()
    {
        if (wheels == null) return;
        float frontZ = 0f, rearZ = 0f, minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        int frontCount = 0, rearCount = 0;
        foreach (Wheel wheel in wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            Vector3 position = transform.InverseTransformPoint(wheel.collider.transform.position);
            if (wheel.steering)
            {
                frontZ += position.z; frontCount++;
                minX = Mathf.Min(minX, position.x); maxX = Mathf.Max(maxX, position.x);
            }
            else { rearZ += position.z; rearCount++; }
        }
        if (frontCount > 0 && rearCount > 0)
            wheelbase = Mathf.Max(0.5f, Mathf.Abs(frontZ / frontCount - rearZ / rearCount));
        if (frontCount > 1) frontTrack = Mathf.Max(0.5f, maxX - minX);
    }

    private float AckermannAngle(WheelCollider wheel, float centreAngle)
    {
        if (Mathf.Abs(centreAngle) < 0.01f) return 0f;
        float radius = wheelbase / Mathf.Tan(Mathf.Abs(centreAngle) * Mathf.Deg2Rad);
        float side = transform.InverseTransformPoint(wheel.transform.position).x;
        float wheelRadius = radius + (side * Mathf.Sign(centreAngle) > 0f ? -frontTrack * 0.5f : frontTrack * 0.5f);
        return Mathf.Sign(centreAngle) * Mathf.Atan2(wheelbase, Mathf.Max(0.2f, wheelRadius)) * Mathf.Rad2Deg;
    }

    private float LaunchRpmForMotion(float speedKmh, float radius, float reduction, float coupledRpm, out bool engaged)
    {
        float roadRpm = speedKmh / 3.6f * 60f / (2f * Mathf.PI * radius) * reduction;
        float rollingRpm = IdleRpm + .30f * roadRpm;
        // Simplified automatic launch clutch: a deliberate accelerator demand
        // allows crank/wheel speed difference before locking. The old purely
        // road-speed target held even full throttle near idle until the car
        // had already rolled, starving the first part of a launch of torque.
        // Gentle inputs and reverse retain the idle launch. This changes the
        // operating point on the real torque curve, never the declared power
        // or the tyre/TCS force budget; crank inertia still bounds RPM response.
        if (!displayReverse) {
            float demand=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.25f,1f,Mathf.Abs(throttle)));
            // Up to 6500 rpm (was 3000 until 2026-11-23): high-revving
            // naturally aspirated engines launch near their torque plateau,
            // like the 992 GT3 RS staging observed near 6500 rpm.
            float fullPedalRpm=Mathf.Clamp(ActivePhysicsProfile.peakFromRpm,1800f,6500f);
            rollingRpm=Mathf.Max(rollingRpm,Mathf.Lerp(IdleRpm,fullPedalRpm,demand));
        }
        engaged = roadRpm >= rollingRpm && coupledRpm >= rollingRpm;
        // Admit actual wheel speed as the launch clutch closes.
        float coupling = Mathf.InverseLerp(0f, IdleRpm, roadRpm);
        return Mathf.Max(rollingRpm, Mathf.Lerp(IdleRpm, coupledRpm, coupling));
    }

    private void UpdateDashboardDrivetrain(float forwardSpeedKmh, bool changingDirection)
    {
        float step = Time.fixedDeltaTime;
        engineTime += step;
        int previousGear = displayGear;
        displayGear = Mathf.Clamp(displayGear, manualTransmission ? 0 : 1, GearCount);
        float speed = Mathf.Abs(forwardSpeedKmh);
        float roadSpeed = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * 3.6f;
        bool kickdownDemand = !manualTransmission && !displayReverse && !changingDirection && !braking && EngineRunning &&
            driftAutomaticHoldSeconds<=0f && throttle >= .85f && (CurrentHandlingMode == HandlingMode.Arcade || CurrentHandlingMode == HandlingMode.Simulation);
        if (!kickdownDemand) kickdownTimeRemaining = 0f;
        else if (previousAcceleratorDemand < .85f) kickdownTimeRemaining = .30f;
        else kickdownTimeRemaining = Mathf.Max(0f, kickdownTimeRemaining - step);
        previousAcceleratorDemand = throttle;
        // Select D/R from the pedal only near a real planar stop. Keep the
        // selection through countersteering, sideways travel and rollback.
        if (!manualTransmission && roadSpeed <= 2f)
        {
            if (throttle < -0.01f) displayReverse = true;
            else if (throttle > 0.01f) displayReverse = false;
        }

        if (displayReverse) displayGear = 1;
        else if (!manualTransmission)
        {
            // Full throttle holds the gear almost to redline; gentle throttle
            // shifts earlier. Hysteresis prevents repeated shifts at one speed.
            float shiftFraction = Mathf.Lerp(0.76f, .97f, Mathf.Clamp01(throttle));
            if (shiftTimeRemaining <= 0f)
            {
                float gearLimit = GearLimitKmh(displayGear);
                // Wheel slip can raise engine RPM before road speed reaches
                // the geometric limit. Avoid sitting on the limiter forever,
                // but do not shift on wheelspin during a stationary launch.
                // Shift from the measured driveline, not the delayed dashboard
                // display; otherwise a real ignition cut can hide the upshift.
                float shiftRpm = hasFilteredDrivenWheelRpm
                    ? filteredDrivenWheelRpm * GearRatio(displayGear) * ActiveFinalDriveRatio : engineRpm;
                // Full-throttle upshift close to the limiter where the engine
                // still makes its peak power there (high-revving naturally
                // aspirated engines: GT3 RS, LaFerrari, SVJ, M3), at 95 % where
                // power falls away early (turbo V8s). A fixed 95 % cost the
                // high-revving cars up to 2 % on 0-200 km/h (2026-11-28).
                float shiftRpmFraction = Mathf.Lerp(.95f, .985f, Mathf.InverseLerp(.85f, .95f,
                    ActivePhysicsProfile.powerUntilRpm / Mathf.Max(1000f, MaxEngineRpm)));
                // With TCS off, a developed RWD slide can reach the limiter
                // below the normal road-speed gate. The next gear is already
                // usable there. Reserve first for ordinary launch shifting.
                bool driftShift=driftAutomaticHoldSeconds>0f && displayGear>=2 &&
                    assist!=null && !assist.TcsEnabled;
                // Extra crank torque makes the next gear usable earlier in a
                // developed slide. Preserve stock and straight launch gates.
                float driftRoadGate=Mathf.Clamp(.50f*Mathf.Sqrt(ActivePhysicsProfile.peakTorqueNm /
                    Mathf.Max(ActivePhysicsProfile.peakTorqueNm,RegularPeakTorqueNm)),.35f,.50f);
                float rpmShiftRoadFraction=driftShift?driftRoadGate:.65f;
                bool rpmShift = throttle > .4f && roadSpeed >= gearLimit * rpmShiftRoadFraction &&
                    // The rev limiter reads the unfiltered driveline; with fast
                    // wheelspin in first the filtered value lagged and cars sat
                    // .2-.4 s on the ignition cut before this upshift (2026-11-23).
                    (shiftRpm >= MaxEngineRpm * shiftRpmFraction || IsRevLimiterActive);
                if(driftAutomaticHoldSeconds>0f)shiftFraction=.97f;
                float speedLimit = EffectiveElectronicSpeedLimitKmh;
                bool limiterUpshift = ComponentPowertrain == null && speedLimit > 0f && displayGear == GearCount - 1 && throttle > .1f && roadSpeed >= speedLimit * .95f;
                if (displayGear < GearCount && (roadSpeed >= gearLimit * shiftFraction || rpmShift || limiterUpshift)) displayGear++;
                else if (kickdownTimeRemaining > 0f && displayGear > 2)
                {
                    // Select a lower gear on fresh full pedal demand. Leave RPM
                    // headroom and reserve first for the regular low-speed shift.
                    // A kickdown into first otherwise cuts drive twice in quick succession.
                    float kickdownFraction = CurrentHandlingMode == HandlingMode.Arcade ? .80f : .74f;
                    while (displayGear > 2 && roadSpeed < GearLimitKmh(displayGear - 1) * kickdownFraction)
                        displayGear--;
                    kickdownTimeRemaining = 0f;
                }
                else if (displayGear > 1 && driftAutomaticHoldSeconds<=0f && roadSpeed < GearLimitKmh(displayGear - 1) * .58f) displayGear--;
            }
        }
        if (displayGear != previousGear) shiftTimeRemaining = GearShiftDurationSeconds;
        shiftTimeRemaining = Mathf.Max(0f, shiftTimeRemaining - step);

        // Follow contacting driven wheels, including wheelspin, while filtering
        // short solver spikes. An airborne wheel alone cannot make the gearbox
        // or tachometer jump; road speed is the fallback with no contacts.
        float wheelRpm = 0f, radius = 0f, contactDriveWeight = 0f;
        if (wheels != null) foreach (Wheel wheel in wheels)
        {
            if (wheel == null || wheel.collider == null || !wheel.driven) continue;
            if (!wheel.collider.GetGroundHit(out _)) continue;
            float weight = DriveShare(wheel);
            wheelRpm += Mathf.Abs(wheel.collider.rpm) * weight;
            radius += Mathf.Max(.05f, wheel.collider.radius) * weight;
            contactDriveWeight += weight;
        }
        if (contactDriveWeight > 0f) { wheelRpm /= contactDriveWeight; radius /= contactDriveWeight; }
        else { radius = .35f; wheelRpm = speed / 3.6f / (2f * Mathf.PI * radius) * 60f; }
        if (!hasFilteredDrivenWheelRpm) { filteredDrivenWheelRpm = wheelRpm; hasFilteredDrivenWheelRpm = true; }
        else filteredDrivenWheelRpm = Mathf.Lerp(filteredDrivenWheelRpm, wheelRpm, 1f - Mathf.Exp(-step / .12f));
        float ratio = displayReverse ? StockReverseGearRatio() : GearRatio(Mathf.Max(1, displayGear));
        float finalDrive = FinalDrive(radius);
        float coupledRpm = filteredDrivenWheelRpm * ratio * finalDrive;
        // Use unclamped physical wheel coupling for the limiter even when
        // the displayed engine speed is smoothed and capped at redline.
        float instantaneousCoupledRpm = wheelRpm * ratio * finalDrive;
        float driveInput = changingDirection ? 0f : Mathf.Abs(throttle);
        bool driving = driveInput > .01f && !braking && !handbraking && EngineRunning && shiftTimeRemaining <= 0f;
        // Arm a short first/reverse launch phase only near standstill. Lifting
        // off while moving, braking, a direction change or shifting out of
        // first ends it; reapplying gas at road speed must not reopen it.
        if (roadSpeed < 1f) launchClutchArmed = true;
        else if (driveInput <= .01f || braking || changingDirection ||
            !EngineRunning || shiftTimeRemaining > 0f || (!displayReverse && displayGear != 1))
            launchClutchArmed = false;
        bool launchGear = displayReverse || displayGear == 1;
        // Keep the wheel filter for shift decisions. The loaded engine can
        // follow the wheel response earlier through its own crank inertia.
        float loadedRpm = driving ? Mathf.Lerp(coupledRpm, instantaneousCoupledRpm, .45f) : coupledRpm;
        float targetRpm = Mathf.Max(IdleRpm, loadedRpm);
        if (launchClutchArmed && launchGear && driving)
        {
            targetRpm = LaunchRpmForMotion(speed, radius, ratio * finalDrive, loadedRpm, out bool engaged);
            if (engaged) launchClutchArmed = false;
        }
        if (!EngineRunning)
        {
            engineRpm = Mathf.MoveTowards(engineRpm, 0f, 2200f * step);
            engineRpmVelocity = 0f;
            ignitionLimiter = default;
            return;
        }
        // Cut real propulsion, including reverse. Road/wheel inertia can still
        // mechanically over-rev the engine; never fake a coupled RPM dip.
        bool freeRevving = (manualTransmission && displayGear == 0) || (villa != null && villa.InVilla) ||
            (braking && roadSpeed < 2f && throttle > .4f);
        if (freeRevving)
        {
            IntegrateFreeEngine(changingDirection ? 0f : Mathf.Clamp01(Mathf.Abs(throttle)), step);
            // A road test observed the 992 GT3 RS staging near 6500 rpm.
            // This bounds the simplified PDK launch rather than raising the
            // engine's published torque or bypassing the wheel physics.
            if (gt3LaunchStaging && engineRpm > 6500f) { engineRpm = 6500f; engineRpmVelocity = 0f; }
            return;
        }
        bool connected = !launchClutchArmed;
        bool limiterDemand = Mathf.Abs(throttle) > .01f && !changingDirection && shiftTimeRemaining <= 0f;
        // At the real RPM limiter use the contacting wheels directly, followed
        // by one short instrument response. Keep the existing driveline filter
        // for automatic shifting; never animate an independent RPM offset.
        bool fastCoupledResponse = connected && shiftTimeRemaining <= 0f &&
            (IsRevLimiterActive || instantaneousCoupledRpm >= MaxEngineRpm - 500f);
        if (fastCoupledResponse) targetRpm = Mathf.Max(IdleRpm, instantaneousCoupledRpm);

        // Small combustion/idle-regulator pulses keep the running engine alive
        // without making the tachometer swing randomly at steady road speed.
        float idleWeight = 1f - Mathf.InverseLerp(900f, 1800f, targetRpm);
        float pulse = Mathf.Sin(engineTime * 7.7f) * (12f + 16f * idleWeight)
            + Mathf.Sin(engineTime * 3.1f + 0.7f) * (8f + 8f * idleWeight);
        targetRpm = Mathf.Clamp(targetRpm + pulse * idleWeight, IdleRpm - 55f, MaxEngineRpm);
        // Preserve a smoother engine-inertia response when lifting off in a
        // coupled gear; shifts, braking and free-revving retain their response.
        bool liftingOffInGear = Mathf.Abs(throttle) < .01f && !braking && !changingDirection &&
            !(manualTransmission && displayGear == 0) && shiftTimeRemaining <= 0f && roadSpeed > 12f;
        float riseTime = driving ? Mathf.Lerp(.065f, .10f,
            Mathf.InverseLerp(.24f, .45f, ActivePhysicsProfile.engineInertiaKgM2)) : .13f;
        float responseTime = fastCoupledResponse ? .025f :
            targetRpm > engineRpm ? riseTime : (liftingOffInGear ? .45f : .23f);
        engineRpm = Mathf.SmoothDamp(engineRpm, targetRpm, ref engineRpmVelocity,
            responseTime, 7500f, step);
        engineRpm = Mathf.Clamp(engineRpm, IdleRpm - 55f, MaxEngineRpm);
        // A held manual gear regulates the same crank-speed estimate used by
        // the torque curve and instruments. Raw one-step wheel solver peaks
        // must not become dozens of inaudible micro-cuts below indicated redline.
        // A held drift gear needs the same crank response as a manual gear.
        // Raw differential/wheel solver spikes otherwise cause repeated cuts
        // before the crank estimate reaches redline, interrupting rear drive.
        bool heldDriftGear=DriftAssistCar && driftAutomaticHoldSeconds>0f &&
            RegularPeakTorqueNm>ActivePhysicsProfile.peakTorqueNm*1.01f &&
            assist!=null && !assist.TcsEnabled && !displayReverse;
        bool timedCrankCut=manualTransmission || heldDriftGear;
        float sensedRpm = timedCrankCut ? engineRpm : connected ? instantaneousCoupledRpm : engineRpm;
        ignitionLimiter.Step(sensedRpm, MaxEngineRpm, forwardSpeedKmh,
            !displayReverse && !braking ? EffectiveElectronicSpeedLimitKmh : 0f,
            limiterDemand, step, timedCrankCut);
    }

    private void LateUpdate()
    {
        if (wheels == null) return;
        foreach (Wheel wheel in wheels)
        {
            if (wheel == null || wheel.collider == null || wheel.visual == null) continue;
            wheel.collider.GetWorldPose(out Vector3 position, out Quaternion rotation);
            wheel.visual.SetPositionAndRotation(position, rotation);
        }
    }

    private Rect TouchRect(int index)
    {
        float size = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) * 0.14f, 48f, 110f);
        float gap = size * 0.16f;
        float bottom = Screen.height - size - gap;
        switch (index)
        {
            case 0: return new Rect(gap, bottom, size, size);
            case 1: return new Rect(gap * 2f + size, bottom, size, size);
            case 2: return new Rect(Screen.width - size - gap, bottom - size - gap, size, size);
            case 3: return new Rect(Screen.width - size - gap, bottom, size, size);
            case 4: return new Rect(Screen.width - 2f * size - 2f * gap, bottom, size, size);
            default: return new Rect(Screen.width - 2f * size - 2f * gap, bottom - size - gap, size, size);
        }
    }

    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (!showTouchControls || !Input.touchSupported || (tuning != null && tuning.ShopOpen)) return;
        if (touchStyle == null)
        {
            touchStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.Clamp(Screen.height / 32, 16, 32) };
            touchStyle.normal.textColor = Color.white;
        }
        // ASCII escapes keep the arrows intact whatever encoding an editor saves.
        GUI.Box(TouchRect(0), "\u25C0", touchStyle);
        GUI.Box(TouchRect(1), "\u25B6", touchStyle);
        GUI.Box(TouchRect(2), "GAS", touchStyle);
        GUI.Box(TouchRect(3), "R", touchStyle);
        GUI.Box(TouchRect(4), "STOP", touchStyle);
        GUI.Box(TouchRect(5), "HB", touchStyle);
    }
}
