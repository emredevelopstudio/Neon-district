using System.Collections.Generic;
using UnityEngine;

// Electronic assists act on measured WheelCollider slip and yaw. Their
// switches never select a different tyre compound or mechanical steering model.
[RequireComponent(typeof(PrototypeCarController), typeof(Rigidbody))]
public sealed class VehicleAssistSystem : MonoBehaviour
{
    // Preserve the former numeric Off value; legacy value 1 is unsupported and
    // is normalized to Normal by SetMode, never interpreted as assists off.
    public enum DriveMode { Normal = 0, Off = 2 }
    public DriveMode Mode => !EspEnabled && !TcsEnabled ? DriveMode.Off : DriveMode.Normal;
    public bool EspEnabled { get; private set; } = true;
    public bool TcsEnabled { get; private set; } = true;
    public bool EspActive { get; private set; }
    public bool TcsActive { get; private set; }
    // 0 = no intervention, 1 = strongest intervention. Useful for telemetry.
    public float EspIntervention { get; private set; }
    public float TcsIntervention { get; private set; }
    // ESP requests individual wheel braking, never a separate Rigidbody torque.
    public float ElectronicYawTorqueNm => 0f;

    public float GetWheelTcsFactor(WheelCollider wheel)
    {
        return TcsEnabled && wheel != null && appliedTcsFactors.TryGetValue(wheel, out float factor) ? factor : 1f;
    }

    // Requested electronic brake torque before the controller's separate ABS.
    public float GetEspBrakeTorqueNm(WheelCollider wheel)
    {
        return EspEnabled && EspActive && wheel != null && wheel == espBrakeWheel ? espBrake : 0f;
    }

    private readonly Dictionary<WheelCollider, WheelFrictionCurve> originalGrip = new Dictionary<WheelCollider, WheelFrictionCurve>();
    private readonly Dictionary<WheelCollider, WheelFrictionCurve> originalForwardGrip = new Dictionary<WheelCollider, WheelFrictionCurve>();
    private readonly Dictionary<WheelCollider, float> tractionFactors = new Dictionary<WheelCollider, float>();
    private readonly Dictionary<WheelCollider, float> appliedTcsFactors = new Dictionary<WheelCollider, float>();
    private readonly Dictionary<WheelCollider, float> surfaceGripState = new Dictionary<WheelCollider, float>();
    private readonly Dictionary<WheelCollider, float> slidingLateralState = new Dictionary<WheelCollider, float>();
    private PrototypeCarController car;
    private VehicleTuning tuning;
    private VillaVehicleSelection selection;
    private float yawCorrection;
    private float espBrake;
    private WheelCollider espBrakeWheel;
    private bool handbrake;
    private float throttle;

    private void Awake()
    {
        car = GetComponent<PrototypeCarController>();
        tuning = GetComponent<VehicleTuning>();
        selection = GetComponent<VillaVehicleSelection>();
        RememberWheels();
    }

    public void SetMode(DriveMode mode)
    {
        // No historical preferences key stores this runtime assist mode. Keep a
        // safe importer/API boundary for callers holding a legacy numeric value.
        bool enabled = mode != DriveMode.Off;
        SetAssists(enabled, enabled);
    }

    public void SetAssists(bool espEnabled, bool tcsEnabled)
    {
        SetEspEnabled(espEnabled);
        SetTcsEnabled(tcsEnabled);
    }

    public void SetEspEnabled(bool enabled)
    {
        if (EspEnabled == enabled) return;
        EspEnabled = enabled;
        ResetEspState();
    }

    public void SetTcsEnabled(bool enabled)
    {
        if (TcsEnabled == enabled) return;
        TcsEnabled = enabled;
        ResetTcsState();
    }

    public void CycleMode()
    {
        // V toggles the electronic aids together; individual HUD switches can
        // select either mixed state without introducing another physics mode.
        bool enabled = !EspEnabled && !TcsEnabled;
        SetAssists(enabled, enabled);
    }

    private void ResetEspState()
    {
        EspActive = false;
        EspIntervention = 0f;
        yawCorrection = 0f;
        espBrake = 0f;
        espBrakeWheel = null;
    }

    // Called when a drivetrain configuration is adopted at a safe physics step.
    // Retain ESP settings and state; no prior axle cut may enter the new layout.
    public void ResetTractionState()
    {
        ResetTcsState();
    }

    private void ResetTcsState()
    {
        foreach (WheelCollider wheel in new List<WheelCollider>(tractionFactors.Keys))
            tractionFactors[wheel] = 1f;
        appliedTcsFactors.Clear();
        TcsActive = false;
        TcsIntervention = 0f;
    }

    private void RememberWheels()
    {
        if (car == null || car.wheels == null) return;
        foreach (PrototypeCarController.Wheel wheel in car.wheels)
        {
            if (wheel == null || wheel.collider == null || originalGrip.ContainsKey(wheel.collider)) continue;
            originalGrip.Add(wheel.collider, wheel.collider.sidewaysFriction);
            originalForwardGrip.Add(wheel.collider, wheel.collider.forwardFriction);
            tractionFactors.Add(wheel.collider, 1f);
        }
    }

    private void ApplyGrip()
    {
        RememberWheels();
        if (tuning == null) tuning = GetComponent<VehicleTuning>();
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (car == null || car.wheels == null) return;
        float handlingBias = car.WorkshopHandlingBias;
        float handlingGrip = car.CurrentHandlingParameters.sideGrip;
        float tireSideGrip = car.WorkshopTireSideGrip;
        float tireLongitudinalGrip=car.WorkshopTireLongitudinalGrip;
        // The F82 slide support; with ESP off every rear-driven car has it.
        bool m4=car.DriftAssistCar;
        float scrubWeight=m4?car.M4DriftScrubWeight:1f;
        foreach (PrototypeCarController.Wheel wheel in car.wheels)
        {
            if (wheel == null || wheel.collider == null || !originalGrip.TryGetValue(wheel.collider, out WheelFrictionCurve friction)) continue;
            // Performance tyres increase grip. Electronic aid switches never
            // change the tyres themselves.
            float tyreGrip = car.RegularTyreGripMultiplier;
            float surfaceGrip = surfaceGripState.TryGetValue(wheel.collider, out float previousSurface) ? previousSurface : 1f;
            float slidingLateral = slidingLateralState.TryGetValue(wheel.collider, out float previousSliding) ? previousSliding : 1f;
            float rearSideLoad = 0f;
            if (wheel.collider.GetGroundHit(out WheelHit hit))
            {
                var contactSurface = NeonTyreSurface.Sample(hit.collider);
                float targetSurface = NeonTyreSurface.DryGrip(contactSurface.kind) *
                    NeonWeatherSystem.GripMultiplier(Mathf.Max(contactSurface.wetness,
                        NeonWeatherSystem.ContactWetness(hit.collider, hit.point)));
                // Keep the last surface while airborne. Recover grip progressively
                // when returning from grass to asphalt, without altering tyre tuning.
                float responseSeconds = targetSurface > surfaceGrip ? .20f : .06f;
                surfaceGrip = Mathf.Lerp(surfaceGrip, targetSurface, 1f - Mathf.Exp(-Time.fixedDeltaTime / responseSeconds));
                surfaceGripState[wheel.collider] = surfaceGrip;
                // Combined loading starts before longitudinal peak slip. Use
                // measured slip as a bounded, empirical lateral-curve calibration;
                // it is not a measurement of tyre force or a second force solver.
                // The native WheelCollider remains responsible for contact forces.
                var profile = car.ActivePhysicsProfile;
                rearSideLoad = NeonRwdSlipCalibration.RearSideLoad(car, wheel, hit);
                float relativeSlip = Mathf.Abs(hit.forwardSlip) / Mathf.Max(.01f, profile.longitudinalPeakSlip);
                relativeSlip *= NeonRwdSlipCalibration.LateralSlipScale(rearSideLoad);
                float targetLateral = Mathf.Clamp(1f / Mathf.Sqrt(1f + relativeSlip * relativeSlip),
                    NeonRwdSlipCalibration.LateralFloor(car.DriftProfile.longitudinalSlideLateralFloor, rearSideLoad), 1f);
                // A rear tyre that still travels sideways should not regain its
                // full lateral capacity as soon as the driver briefly lifts.
                if (car.CurrentHandlingMode == PrototypeCarController.HandlingMode.Arcade)
                    targetLateral = Mathf.Min(targetLateral, Mathf.Lerp(1f, car.DriftProfile.arcadeRearSlideGrip,
                        Mathf.InverseLerp(.08f, .8f, rearSideLoad)*(m4 ? scrubWeight : car.DevelopedSlideWeight)));
                else if(m4 &&
                    car.CurrentHandlingMode==PrototypeCarController.HandlingMode.Simulation)
                    targetLateral=Mathf.Min(targetLateral,Mathf.Lerp(1f,.74f,Mathf.InverseLerp(.08f,.8f,rearSideLoad)*scrubWeight));
                float recoveryFloor=!wheel.steering && !car.HandbrakeInput ? car.DriftRearLateralFloor : 0f;
                targetLateral = Mathf.Max(targetLateral,recoveryFloor);
                if (float.IsNaN(hit.forwardSlip) || float.IsInfinity(hit.forwardSlip)) targetLateral = slidingLateral;
                float relaxation = targetLateral < slidingLateral ? .06f : .12f;
                if(m4 && !wheel.steering &&
                    rearSideLoad>.35f && scrubWeight>.05f && targetLateral>slidingLateral)relaxation=.22f;
                // Restore the Arcade rear tyre's available lateral force before
                // a large slide rotates beyond the countersteering range.
                // Native tyre/contact forces still determine vehicle yaw.
                if(car.CurrentHandlingMode==PrototypeCarController.HandlingMode.Arcade && recoveryFloor>slidingLateral)
                    relaxation=.035f;
                else if(m4 && recoveryFloor>slidingLateral)
                    relaxation=.06f;
                slidingLateral = Mathf.Lerp(slidingLateral, targetLateral,
                    1f - Mathf.Exp(-Time.fixedDeltaTime / relaxation));
                slidingLateralState[wheel.collider] = slidingLateral;
            }
            float vehicleGrip = wheel.steering ? car.CurrentVehicleProfile.frontGrip : car.CurrentVehicleProfile.rearGrip;
            friction.stiffness *= tyreGrip * surfaceGrip * handlingGrip * vehicleGrip * slidingLateral * tireSideGrip;
            // Drift gives the rear axle less lateral bite. Grip adds cornering
            // reserve at both axles, with a little more at the rear.
            friction.stiffness *= car.SetupSideGrip(wheel.steering);
            // Keep the measured R3 axle balance for every electronic aid state.
            // This is a mechanical calibration, not an ESP/TCS intervention.
            if (wheel.steering)
            {
                var balance=car.ActivePhysicsProfile;
                // Retain the proven low-speed drift balance. Blend the racing
                // front-curve calibration only at road/racing speed; it must
                // not turn a 65--70 km/h catch into a front-axle snap reaction.
                float speedBlend=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(110f,160f,car.SpeedKmh));
                friction.stiffness *= Mathf.Lerp(balance.lowSpeedFrontSideGripScale,balance.normalFrontSideGripScale,speedBlend);
            }
            // Sideways curve of this vehicle's tyre class. Cornering force now
            // builds at road-tyre slip angles, not at the 11.5 degrees of the
            // WheelCollider default that the scene wheels were authored with.
            var lateralResponse=car.ActivePhysicsProfile;
            friction.extremumSlip=lateralResponse.lateralPeakSlip;
            friction.asymptoteSlip=Mathf.Max(friction.extremumSlip+.05f,lateralResponse.lateralSlideSlip);
            if(lateralResponse.highSpeedSidePeakSlipScale<1f || lateralResponse.highSpeedSideSlideSlipScale<1f)
            {
                // Build lateral force earlier on fast road/track inputs without
                // raising the peak force or changing the low-speed drift curve.
                float responseBlend=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(110f,180f,car.SpeedKmh));
                friction.extremumSlip*=Mathf.Lerp(1f,lateralResponse.highSpeedSidePeakSlipScale,responseBlend);
                friction.asymptoteSlip=Mathf.Max(friction.extremumSlip+.01f,
                    friction.asymptoteSlip*Mathf.Lerp(1f,lateralResponse.highSpeedSideSlideSlipScale,responseBlend));
            }
            // Workshop build: tyre curve shape (PrototypeCarController.Setup.cs).
            friction.extremumSlip *= car.SetupPeakSlipScale(wheel.steering);
            friction.asymptoteSlip = Mathf.Max(friction.extremumSlip + .05f,
                friction.asymptoteSlip * car.SetupSlideSlipScale(wheel.steering));
            friction.asymptoteValue *= car.SetupSlideValue(wheel.steering) / .75f;
            wheel.collider.sidewaysFriction = friction;
            if (originalForwardGrip.TryGetValue(wheel.collider, out WheelFrictionCurve forward))
            {
                // Tyre upgrades affect braking and traction as well as cornering.
                // Start from the authored curve every step, so the factors never
                // accumulate when previewing or cancelling a workshop upgrade.
                forward.stiffness *= tyreGrip * surfaceGrip * vehicleGrip * tireLongitudinalGrip;
                forward.stiffness *= car.DriveGripScale(wheel);
                var driveProfile=car.DriftProfile;
                float forwardFloor=m4?Mathf.Lerp(driveProfile.rwdCombinedForwardGripFloor,driveProfile.rwdSlidingForwardGripFloor,scrubWeight)
                    :driveProfile.rwdCombinedForwardGripFloor;
                forward.stiffness *= NeonRwdSlipCalibration.ForwardGrip(rearSideLoad, forwardFloor);
                // Measured game tyre calibration: retain authored force values,
                // but reach the longitudinal peak before extreme wheel overspeed.
                forward.extremumSlip = car.ActivePhysicsProfile.longitudinalPeakSlip;
                forward.asymptoteSlip = car.ActivePhysicsProfile.longitudinalSlideSlip;
                wheel.collider.forwardFriction = forward;
            }
        }
    }

    internal float DryForwardPeakCoefficient(PrototypeCarController.Wheel wheel)
    {
        if (!originalForwardGrip.TryGetValue(wheel.collider, out WheelFrictionCurve curve))
            curve = wheel.collider.forwardFriction;
        float axleGrip = wheel.steering ? car.CurrentVehicleProfile.frontGrip : car.CurrentVehicleProfile.rearGrip;
        return curve.extremumValue * curve.stiffness * axleGrip * car.ActivePhysicsProfile.longitudinalGripScale;
    }

    // Share authored overrides and the world surface classification with VFX.
    // Unknown surfaces retain the original grip; no colour-based inference.
    public static float SurfaceGrip(Collider surface)
    {
        return NeonTyreSurface.DryGrip(NeonTyreSurface.Sample(surface).kind);
    }

    public void BeginStep(Rigidbody body, float forwardSpeedKmh, float gas, float steeringAngle, bool braking, bool handbraking)
    {
        RememberWheels();
        // Also supports newly assigned wheels, such as the procedural fallback.
        ApplyGrip();
        throttle = gas;
        handbrake = handbraking;
        ResetEspState();
        TcsActive = false;
        TcsIntervention = 0f;
        appliedTcsFactors.Clear();
        if (body == null || !EspEnabled) return;

        // Forward speed alone vanishes when the car slides sideways. Keep
        // ESP available at real planar speed while retaining signed forward
        // speed for the kinematic yaw reference below.
        float speedKmh = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * 3.6f;
        if (speedKmh < 10f) return;
        bool grounded = false;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) { grounded = true; break; }
        if (!grounded) return;

        // Compare actual yaw with the speed and front-wheel angle. Intervene
        // only when yaw exceeds the requested turn (including countersteer),
        // so ordinary steering and natural understeer are not forced around.
        float yaw = Vector3.Dot(body.angularVelocity, transform.up);
        float desiredYaw = Mathf.Clamp((forwardSpeedKmh / 3.6f) * Mathf.Tan(steeringAngle * Mathf.Deg2Rad) / Mathf.Max(0.5f, car.Wheelbase), -1.3f, 1.3f);
        // Cap only the ESP reference, never the driver's steering or rotation.
        // Reference from the grip the tyres currently have (compound, mode,
        // surface, downforce) instead of a fixed 1.1 g for every car.
        float feasibleYaw = car.LateralGripG * Physics.gravity.magnitude / Mathf.Max(5f, speedKmh / 3.6f);
        desiredYaw = Mathf.Clamp(desiredYaw, -feasibleYaw, feasibleYaw);
        float allowedError = Mathf.Lerp(.28f, .13f, Mathf.InverseLerp(40f, 100f, speedKmh));
        allowedError *= car.CurrentHandlingParameters.yawTolerance;
        float requestedMagnitude = Mathf.Sign(yaw) == Mathf.Sign(desiredYaw) ? Mathf.Abs(desiredYaw) : 0f;
        float excessYaw = Mathf.Max(0f, Mathf.Abs(yaw) - requestedMagnitude - allowedError);
        // A slide can also grow while yaw stays inside its tolerance. Catch
        // body slip beyond the tyre's peak angle; countersteer phases, where
        // the chassis already rotates back, are left to the driver.
        Vector3 slideVelocity = transform.InverseTransformDirection(body.linearVelocity);
        float slideDeg = Mathf.Atan2(slideVelocity.x, Mathf.Max(1f, Mathf.Abs(slideVelocity.z))) * Mathf.Rad2Deg;
        float slideLimitDeg = Mathf.Max(1f, 1.2f + .6f * (car.CurrentHandlingParameters.yawTolerance - .75f)) *
            Mathf.Atan(car.ActivePhysicsProfile.lateralPeakSlip) * Mathf.Rad2Deg;
        float excessSlide = yaw * slideDeg < 0f || Mathf.Abs(yaw) < .05f
            ? Mathf.Max(0f, Mathf.Abs(slideDeg) - slideLimitDeg) : 0f;
        if (excessYaw <= 0f && excessSlide <= 0f) return;
        float strength = car.CurrentHandlingParameters.yawStrength;
        EspIntervention = Mathf.Clamp01(excessYaw * strength * 1.5f + excessSlide * strength * .12f);
        yawCorrection = excessYaw > 0f ? Mathf.Sign(yaw) * Mathf.Min(excessYaw * strength * 2f, 1.4f) : -Mathf.Sign(slideDeg);
        espBrake = 1500f * EspIntervention;
        if (EspIntervention <= 0.01f) return;

        // Select one grounded wheel whose candidate longitudinal
        // braking force creates the strongest torque opposite to measured yaw.
        // Ground-speed sign is evaluated per contact, avoiding axle-wide
        // direction flips while the vehicle is moving partly sideways.
        float bestOpposingArm = -.001f;
        // Every car: the wheel with the largest usable opposing brake moment
        // on either axle (first tuned on the F82).
        bool f82=true;
        for(int axle=0;axle<(f82?2:1);axle++)
        {
            foreach (var wheel in car.wheels)
            {
                if (wheel == null || wheel.steering!=(axle==0) || wheel.collider == null ||
                    !wheel.collider.GetGroundHit(out WheelHit hit)) continue;
                float contactSpeed = Vector3.Dot(body.GetPointVelocity(hit.point), hit.forwardDir);
                if (Mathf.Abs(contactSpeed) <= .5f) continue;
                Vector3 brakingDirection = -Mathf.Sign(contactSpeed) * hit.forwardDir;
                float yawArmM = Vector3.Dot(Vector3.Cross(hit.point - body.worldCenterOfMass, brakingDirection), transform.up);
                float opposingArm = yawArmM * Mathf.Sign(yawCorrection);
                if(f82){
                    if(!(hit.force>0f) || float.IsInfinity(hit.force))continue;
                    var curve=wheel.collider.forwardFriction;
                    float normalLoad=Mathf.Min(hit.force,Mathf.Max(1f,wheel.collider.sprungMass)*Physics.gravity.magnitude*3f);
                    float sideUse=Mathf.Clamp01(Mathf.Abs(hit.sidewaysSlip)/Mathf.Max(.05f,wheel.collider.sidewaysFriction.extremumSlip));
                    float reserve=Mathf.Sqrt(Mathf.Max(.04f,1f-sideUse*sideUse));
                    float usableForce=Mathf.Min(espBrake/Mathf.Max(.05f,wheel.collider.radius),
                        normalLoad*Mathf.Max(0f,curve.extremumValue*curve.stiffness)*reserve);
                    opposingArm*=usableForce;
                }
                if (opposingArm >= bestOpposingArm) continue;
                bestOpposingArm = opposingArm;
                espBrakeWheel = wheel.collider;
            }
            // Select the largest usable opposing brake moment across
            // both axles on the F82; a tiny front arm must not mask the rear.
            if(!f82 && espBrakeWheel!=null)break;
        }
        EspActive = espBrakeWheel != null;
        if (!EspActive) EspIntervention = 0f;
    }

    public void AdjustWheel(PrototypeCarController.Wheel wheel, ref float motor, ref float brake)
    {
        if (wheel == null || wheel.collider == null) return;
        WheelCollider collider = wheel.collider;
        appliedTcsFactors[collider] = 1f;
        if (TcsEnabled && wheel.driven && Mathf.Abs(motor) > 0.01f && Mathf.Abs(throttle) > 0.01f && !handbrake)
        {
            // Every car: corner traction control as first tuned on the F82.
            // Simulation's wider slip target is a straight-line launch value;
            // with lateral load it put the rear tyres past their peak and the
            // car spun under full throttle although TCS and ESP were on.
            bool f82=true;
            float targetFactor = 1f, launchCapFactor = 1f;
            float normalSlipError = 0f, minimumFactor = .12f;
            bool hasGroundContact = false;
            if (collider.GetGroundHit(out WheelHit hit))
            {
                // Follow the configured tyre peak, rather than a separate fixed slip
                // target which can keep tuned tyres well below their useful range.
                float peakSlip = Mathf.Max(.05f, collider.forwardFriction.extremumSlip);
                float limit = peakSlip * Mathf.Lerp(.95f, .85f, Mathf.InverseLerp(40f, 60f, car.SpeedKmh));
                // Experimental game calibration: progressively request
                // less longitudinal slip as this tyre nears its sideways
                // grip peak. This is not a full friction-ellipse model;
                // actual forces remain solely with the WheelCollider.
                float sidewaysSlip = hit.sidewaysSlip;
                float sidewaysPeak = collider.sidewaysFriction.extremumSlip;
                float cornerWeight=0f,cornerPeakProtection=0f;
                if (!float.IsNaN(sidewaysSlip) && !float.IsInfinity(sidewaysSlip) &&
                    !float.IsNaN(sidewaysPeak) && !float.IsInfinity(sidewaysPeak))
                {
                    sidewaysPeak = Mathf.Max(.05f, sidewaysPeak);
                    float sideUse = Mathf.InverseLerp(.6f * sidewaysPeak, sidewaysPeak, Mathf.Abs(sidewaysSlip));
                    float curveWeight = Mathf.SmoothStep(0f, 1f, sideUse);
                    float speedWeight = Mathf.InverseLerp(10f, 30f, car.SpeedKmh);
                    cornerWeight=curveWeight*speedWeight;
                    // Protect the peak before sideways saturation, while
                    // preserving the existing straight launch calibration.
                    cornerPeakProtection=Mathf.SmoothStep(0f,1f,
                        Mathf.InverseLerp(.05f,.25f,Mathf.Abs(sidewaysSlip)/sidewaysPeak))*speedWeight;
                    // 2026-11-27: .65 (was .35). A driven tyre at its lateral
                    // limit now keeps about a third of the peak slip as target.
                    // With .35 the rear axle lost roughly a quarter of its
                    // side force under full throttle at full lock; the cars
                    // slid to 15-30 degrees with TCS and ESP on (40-100 km/h).
                    limit *= 1f - .65f * curveWeight * speedWeight;
                }
                float response = 2f;
                float minimum = .12f;
                var handling = car.CurrentHandlingParameters;
                // In a corner, the Simulation multiplier must not defeat the
                // tyre peak protection. Keep its straight launch calibration.
                limit *= f82?Mathf.Lerp(handling.slipLimit,
                    Mathf.Min(.8f,handling.slipLimit),cornerPeakProtection):handling.slipLimit;
                response *= handling.tractionResponse;
                minimum = Mathf.Max(minimum, handling.minimumTraction);
                if(f82){
                    response=Mathf.Lerp(response,Mathf.Max(response,2.4f),cornerWeight);
                    // A nearly saturated lateral contact may require less
                    // than the ordinary launch floor. Keep straight launches.
                    minimum=Mathf.Lerp(minimum,.04f,cornerWeight);
                }
                hasGroundContact = true; minimumFactor = minimum;
                float measuredSlip = Mathf.Abs(hit.forwardSlip);
                float lowSpeedCap = 1f;
                if (car.ActivePhysicsProfile.lowSpeedTractionCompensation)
                    measuredSlip = StabilizeLaunchSlip(collider, hit, motor, measuredSlip, out lowSpeedCap);
                normalSlipError = (limit - measuredSlip) * (.4f / peakSlip);
                targetFactor = Mathf.Clamp(1f - Mathf.Max(0f, -normalSlipError) * response, minimum, 1f);
                launchCapFactor = Mathf.Min(launchCapFactor, lowSpeedCap);

                // Feed forward a bounded measured contact-load estimate in
                // the existing Normal TCS. Sprung mass bounds solver spikes;
                // the 1.12 allowance is an empirical game calibration.
                // Keep the real WheelCollider, TCS feedback, tyre/surface grip,
                // reverse direction and nitro path; fade it out as speed rises.
                // Keep some protection through the early acceleration phase;
                // fade it out smoothly instead of switching it off at 30 km/h.
                float launchBlend = 1f - Mathf.InverseLerp(5f, 50f, car.SpeedKmh);
                float mass = collider.sprungMass;
                float normalGravity = Mathf.Max(0f, -Vector3.Dot(Physics.gravity, hit.normal));
                WheelFrictionCurve forward = collider.forwardFriction;
                float grip = Mathf.Max(0f, forward.extremumValue * forward.stiffness);
                if (launchBlend > 0f && !car.BrakeInput &&
                    mass > 1f && !float.IsNaN(mass) && !float.IsInfinity(mass) &&
                    !float.IsNaN(grip) && !float.IsInfinity(grip) && normalGravity > .01f)
                {
                    float staticLoad=mass*normalGravity;
                    float contactLoad=hit.force;
                    if(float.IsNaN(contactLoad)||float.IsInfinity(contactLoad))contactLoad=staticLoad;
                    // Admit real acceleration load transfer without turning
                    // transient bump loads into a large feed-forward torque step.
                    contactLoad=Mathf.Clamp(contactLoad,.65f*staticLoad,1.5f*staticLoad);
                    float estimatedTorque = contactLoad * Mathf.Max(.05f, collider.radius) * grip * 1.12f;
                    float tractionFraction = Mathf.Clamp01(estimatedTorque / Mathf.Abs(motor));
                    launchCapFactor = Mathf.Min(launchCapFactor, Mathf.Lerp(1f, tractionFraction, launchBlend));
                    targetFactor = Mathf.Min(targetFactor, launchCapFactor);
                }
            }
            else targetFactor = 0.4f;
            float previous = tractionFactors.TryGetValue(collider, out float stored) ? stored : 1f;
            if (hasGroundContact)
            {
                // Unlike a purely proportional cut, continue reducing torque
                // when driven-wheel slip remains above target. Recover smoothly
                // once grip returns; no artificial vehicle velocity is applied.
                float error = Mathf.Clamp(normalSlipError, -.7f, .25f);
                // Restore torque more promptly only while measured slip is
                // comfortably below the limit; near the limit retain the
                // existing gentle recovery to avoid surging or renewed spin.
                float recoveryGain = Mathf.Lerp(4f, 8f, Mathf.InverseLerp(.04f, .12f, error));
                float integrated = Mathf.Clamp(previous + error * (error < 0f ? 3.5f : recoveryGain) * Time.fixedDeltaTime, minimumFactor, 1f);
                targetFactor = Mathf.Min(targetFactor, integrated);
            }
            // Cut promptly when a driven tyre exceeds its slip target; restore
            // torque progressively once contact has recovered. This avoids
            // the extra nitro torque feeding wheelspin before TCS can react.
            // Retain the existing Normal cut and recovery. TCS OFF bypasses
            // all slip-dependent electronic motor torque reduction.
            float factor = Mathf.MoveTowards(previous, targetFactor,
                (targetFactor < previous ? 12f : 2.5f) * Time.fixedDeltaTime);
            // The estimate must constrain actual first-step wheel torque,
            // not only a target reached several physics steps later. Recovery
            // remains smoothed by the existing controller on subsequent steps.
            factor = Mathf.Min(factor, launchCapFactor);
            tractionFactors[collider] = factor;
            appliedTcsFactors[collider] = factor;
            motor *= factor;
            TcsIntervention = Mathf.Max(TcsIntervention, 1f - factor);
            TcsActive |= factor < 0.98f;
        }
        else if (tractionFactors.ContainsKey(collider) &&
            (!TcsEnabled || !wheel.driven || Mathf.Abs(throttle) <= .01f || handbrake || car.BrakeInput || !car.EngineRunning || car.GearLabel == "N"))
            tractionFactors[collider] = 1f;
        // Hold the correction while torque is momentarily interrupted by a
        // shift under throttle; otherwise full torque would return every gear.

        // Stability control also takes drive torque away while it intervenes.
        // One braked wheel cannot hold a slide that the engine keeps feeding.
        if (EspEnabled && EspActive && wheel.driven && motor * throttle > 0f)
            motor *= 1f - EspIntervention;
        brake += GetEspBrakeTorqueNm(collider);
    }

    private float StabilizeLaunchSlip(WheelCollider collider, WheelHit hit, float motor,
        float measuredSlip, out float torqueCap)
    {
        torqueCap = 1f;
        if (collider.attachedRigidbody == null) return measuredSlip;

        // Blend the wheel/contact speed measurement into WheelHit as the car rolls.
        float blend = 1f - Mathf.InverseLerp(3f, 10f, car.SpeedKmh);
        if (blend <= 0f) return measuredSlip;

        float groundMps = Vector3.Dot(collider.attachedRigidbody.GetPointVelocity(hit.point), hit.forwardDir);
        float wheelMps = collider.rpm * (2f * Mathf.PI / 60f) * collider.radius;
        if (float.IsNaN(groundMps) || float.IsInfinity(groundMps) ||
            float.IsNaN(wheelMps) || float.IsInfinity(wheelMps))
            return measuredSlip;

        float difference = Mathf.Max(0f, Mathf.Sign(motor) * (wheelMps - groundMps));
        // Launch tolerance (2026-11-23, was 1.5 m/s and .75..2 m/s): near standstill
        // a small absolute overspeed is not a large slip. The old values cut up to
        // half the torque in the first 0.2 s and every car crept off at ~0.3 g.
        float stableSlip = difference / Mathf.Max(4f, Mathf.Abs(groundMps));
        float overspeed = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.5f, 3f, difference));
        torqueCap = Mathf.Lerp(1f, 1f - .88f * overspeed, blend);
        return Mathf.Lerp(measuredSlip, stableSlip, blend);
    }

    // Electronic axle matching remains separate from the mechanical differential.
    // Each driven axle is limited independently after individual wheel TCS cuts;
    // AWD front/rear torque budgets must never be matched to one another.
    public void LimitDrivenAxleTorque()
    {
        if (!TcsEnabled || car == null || car.wheels == null ||
            Mathf.Abs(throttle) <= .01f || handbrake || car.HandbrakeInput ||
            car.BrakeInput || !car.EngineRunning || car.GearLabel == "N") return;
        LimitAxleTorque(true);
        LimitAxleTorque(false);
    }

    private void LimitAxleTorque(bool steeringAxle)
    {
        WheelCollider first = null, second = null;
        int drivenCount = 0;
        foreach (var wheel in car.wheels)
        {
            if (wheel == null || !wheel.driven || wheel.steering != steeringAxle) continue;
            if (wheel.collider == null) return;
            drivenCount++;
            if (drivenCount == 1) first = wheel.collider;
            else if (drivenCount == 2) second = wheel.collider;
            else return;
        }
        if (drivenCount != 2 || first == second) return;
        float firstTorque = first.motorTorque, secondTorque = second.motorTorque;
        if (float.IsNaN(firstTorque) || float.IsInfinity(firstTorque) ||
            float.IsNaN(secondTorque) || float.IsInfinity(secondTorque)) return;
        // Never match an opposing torque: that may be engine braking or a
        // direction transition. Zero on one wheel is a valid limit for both.
        if (firstTorque * throttle < 0f || secondTorque * throttle < 0f) return;
        float firstMagnitude = Mathf.Abs(firstTorque), secondMagnitude = Mathf.Abs(secondTorque);
        float maximum = Mathf.Max(firstMagnitude, secondMagnitude);
        if (maximum <= .01f || Mathf.Abs(firstMagnitude - secondMagnitude) <= .0001f) return;
        float axleMagnitude = Mathf.Min(firstMagnitude, secondMagnitude);
        WheelCollider clippedWheel = firstMagnitude > secondMagnitude ? first : second;
        clippedWheel.motorTorque = Mathf.Sign(throttle) * axleMagnitude;
        // Combine the extra axle cut with that wheel's own TCS factor once;
        // report the maximum intervention, not the sum of wheel percentages.
        float factor = GetWheelTcsFactor(clippedWheel);
        float combinedFactor = factor * (axleMagnitude / maximum);
        appliedTcsFactors[clippedWheel] = combinedFactor;
        TcsIntervention = Mathf.Max(TcsIntervention, 1f - combinedFactor);
        TcsActive |= combinedFactor < .98f;
    }

    private void OnDisable()
    {
        ResetEspState();
        ResetTcsState();
        foreach (var saved in originalGrip)
            if (saved.Key != null) saved.Key.sidewaysFriction = saved.Value;
        foreach (var saved in originalForwardGrip)
            if (saved.Key != null) saved.Key.forwardFriction = saved.Value;
    }
}
