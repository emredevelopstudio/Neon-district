using UnityEngine;

public sealed partial class PrototypeCarController
{
    private float previousDriftSlipDeg, driftSlipGrowthDegS;
    private bool hasDriftSlipSample;
    private float driftAutomaticHoldSeconds;
    // 0..1: a developed slide the driver keeps alive with the throttle.
    private float driftSlideLatch;

    // Drift support belongs to a driver who has switched stability control
    // off: every rear-driven car then gets what used to be F82-only, at any
    // speed. With ESP on nothing changes, so stability control never works
    // against a slide that the tyre calibration is prolonging.
    private bool DriftAidsReleased => assist != null && !assist.EspEnabled;
    // The grip build has no slide support; the anti-spin floor below stays.
    internal bool DriftAssistCar => DriftRecoveryWeight > 0f && GripSetup < .5f &&
        (NeonVehicleCalibration.UsesF82Handling(ActiveVehicleId) || DriftAidsReleased);
    // With the aids off, lateral tyre load costs drive grip at every speed
    // (friction circle). Gating this on an already developed slide meant
    // throttle alone could not start one above 95-135 km/h.
    // Slide tyre values in use: the F82 reference set whenever the drift
    // support is active, otherwise the car's own calibration.
    internal NeonVehicleCalibration DriftProfile => DriftAssistCar
        ? NeonVehicleCalibration.DriftReference : ActivePhysicsProfile;

    // Longitudinal grip of a wheel. The per-car scale above 1.25 is a launch
    // calibration fitted to straight 0-100 runs (2026-11-23). It also kept the
    // rear tyres from ever spinning in a corner: throttle alone started a slide
    // in only 11 of 27 runs at 100-180 km/h. With stability control off that
    // share now fades out on the driven rear tyres as they take lateral load
    // (20 of 27). Straight-line launches and every aid-on state are unchanged.
    private const float CorneringDriveGripScale = 1.25f;
    private long driveGripStep;
    private float driveGripUse;
    internal float DriveGripScale(Wheel wheel)
    {
        float scale = ActivePhysicsProfile.longitudinalGripScale;
        // Drift build: the whole launch share fades (1.0); grip build: none.
        float corneringScale = Mathf.Lerp(CorneringDriveGripScale, 1f, DriftSetup);
        if (scale <= corneringScale || GripSetup > 0f || wheel.steering || !wheel.driven) return scale;
        if (driveGripStep != PhysicsStepIndex)
        {
            driveGripStep = PhysicsStepIndex;
            float use = 0f;
            // Only where the drift support exists (rear-driven, Arcade or
            // Simulation); the Standard mode has no slide recovery to catch it.
            if (DriftAidsReleased && DriftRecoveryWeight > 0f && !braking && !handbraking && body != null)
            {
                float planar = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * 3.6f;
                use = Mathf.InverseLerp(.35f, .75f, LateralGripUse(planar)) * Mathf.InverseLerp(25f, 45f, planar);
            }
            driveGripUse = Mathf.MoveTowards(driveGripUse, use, Time.fixedDeltaTime / .15f);
        }
        return Mathf.Lerp(scale, corneringScale, driveGripUse);
    }

    internal float HighSpeedSlideWeight => DriftAidsReleased ? 1f : 0f;

    private void UpdateDriftRecovery(float slipAngle, float speed)
    {
        float absoluteSlip=Mathf.Abs(slipAngle);
        bool eligible=DriftAssistCar && speed>25f;
        if(!eligible){hasDriftSlipSample=false;driftSlipGrowthDegS=0f;driftAutomaticHoldSeconds=0f;driftSlideLatch=0f;return;}
        // Once the slide is developed it stays one down to a shallow angle
        // while the driver holds the throttle. Without this the slide tyre
        // calibration dropped out each time the angle dipped below its
        // threshold and the drift could not be picked up again at speed.
        float tyrePeak=Mathf.Atan(ActivePhysicsProfile.lateralPeakSlip)*Mathf.Rad2Deg;
        float developed=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1.2f*tyrePeak,2.1f*tyrePeak,absoluteSlip));
        bool powered=Mathf.Abs(throttle)>.01f && !braking && !handbraking;
        float keep=powered?Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.45f*tyrePeak,.9f*tyrePeak,absoluteSlip)):0f;
        driftSlideLatch=DriftAidsReleased?Mathf.Max(developed,Mathf.Min(driftSlideLatch,keep)):0f;
        float growth=hasDriftSlipSample ? (absoluteSlip-previousDriftSlipDeg)/Time.fixedDeltaTime : 0f;
        driftSlipGrowthDegS=Mathf.Lerp(driftSlipGrowthDegS,Mathf.Clamp(growth,-180f,180f),
            1f-Mathf.Exp(-Time.fixedDeltaTime/.05f));
        previousDriftSlipDeg=absoluteSlip;hasDriftSlipSample=true;
        // Hold the actual gear through a slide and its short recovery. A brief
        // lift or keyboard throttle pulse must not repeatedly kick down and
        // interrupt rear-wheel drive. Keep upshifts available when road speed
        // supports the next gear; suppress kickdowns through the slide.
        if(absoluteSlip>9f || handbraking)driftAutomaticHoldSeconds=.65f;
        else driftAutomaticHoldSeconds=Mathf.Max(0f,driftAutomaticHoldSeconds-Time.fixedDeltaTime);
    }

    private float DriftSteeringTarget(float requested, float speed, float beta, bool released)
    {
        if(!DriftAssistCar || body==null || handbraking)return requested;
        // No upper speed limit once the aids are off: the bounded countersteer
        // keeps a keyboard or stick drift from snapping back at speed.
        float support=Mathf.InverseLerp(28f,45f,speed)*(DriftAidsReleased?1f:1f-Mathf.InverseLerp(115f,150f,speed));
        if(support<=0f)return requested;
        Vector3 local=transform.InverseTransformDirection(body.linearVelocity);
        if(local.z<=1f)return requested;
        bool arcade=CurrentHandlingMode==HandlingMode.Arcade;
        float yaw=Vector3.Dot(body.angularVelocity,transform.up);
        float travel=Mathf.Atan2(local.x+yaw*wheelbase*.5f,local.z)*Mathf.Rad2Deg;
        if(released)
        {
            // A released steering wheel has caster self-alignment; centering
            // instantly on the body axis during a slide loads the front tyres
            // across their travel and starts another yaw surge. Approximate
            // that passive rack response, with less support in Simulation.
            float caster=support*Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(5f,16f,Mathf.Abs(beta)));
            // Digital steering alternates press/release to dose the rack.
            // Leave more return travel during those gaps; otherwise passive
            // alignment itself adds more countersteer than the driver wanted.
            float alignment=arcade?(steeringFromGamepad?.90f:.60f):(steeringFromGamepad?.65f:.55f);
            return Mathf.Clamp(travel*alignment*caster,-SteeringLockDeg,SteeringLockDeg);
        }
        if(requested*beta<=0f)return requested;
        float recoveringYaw=Mathf.Sign(beta)*yaw;
        float recovering=support*Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.05f,.8f,recoveringYaw))*
            Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(2f,22f,-driftSlipGrowthDegS))*
            Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(4f,9f,Mathf.Abs(beta)));
        // Keep full authority while the slide grows. Once the body rotates
        // back towards travel, bound excess countersteer using current front
        // contact travel, so a late held key/stick does not start a tankslapper.
        float limit=Mathf.Max(2f,Mathf.Abs(travel)-Mathf.Clamp(recoveringYaw*(arcade?6f:4f),0f,9f));
        return Mathf.Sign(requested)*Mathf.Lerp(Mathf.Abs(requested),Mathf.Min(Mathf.Abs(requested),limit),recovering*(arcade?1f:.85f));
    }

    // Available through driving and assist choices, including the neutral
    // workshop setup. Keep normal steering into the bend at its authored lock.
    internal float DriftRecoveryWeight => CurrentDrivetrain == DrivetrainMode.Rwd &&
        (CurrentHandlingMode == HandlingMode.Arcade || CurrentHandlingMode == HandlingMode.Simulation)
        ? 1f : 0f;

    internal float M4DriftScrubWeight
    {
        get
        {
            if(!DriftAssistCar || body==null)return 0f;
            Vector3 local=transform.InverseTransformDirection(body.linearVelocity);
            if(local.z<=1f)return 0f;
            float beta=Mathf.Atan2(Mathf.Abs(local.x),local.z)*Mathf.Rad2Deg;
            // Normal racing slip must retain the ordinary combined-slip tyre
            // curve. The lingering scrub cap only belongs to a developed slide.
            return Mathf.Max(driftSlideLatch,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(8f,14f,beta)));
        }
    }

    // Body slip beyond the tyre's peak angle: a developed slide, not ordinary
    // limit cornering. Gives every car the gate the F82 scrub weight uses, so
    // the Arcade rear-slide grip no longer drops in a normal hard corner.
    internal float DevelopedSlideWeight
    {
        get
        {
            if (body == null) return 0f;
            Vector3 local = transform.InverseTransformDirection(body.linearVelocity);
            if (local.z <= 1f) return 0f;
            float beta = Mathf.Atan2(Mathf.Abs(local.x), local.z) * Mathf.Rad2Deg;
            float peak = Mathf.Atan(ActivePhysicsProfile.lateralPeakSlip) * Mathf.Rad2Deg;
            return Mathf.Max(driftSlideLatch, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.2f * peak, 2.1f * peak, beta)));
        }
    }

    internal float DriftRearLateralFloor
    {
        get
        {
            if (body == null || DriftRecoveryWeight <= 0f) return 0f;
            Vector3 local = transform.InverseTransformDirection(body.linearVelocity);
            if (local.z <= 0f) return 0f;
            float beta = Mathf.Atan2(Mathf.Abs(local.x), Mathf.Max(1f, local.z)) * Mathf.Rad2Deg;
            // Progressive rear tyre support beyond the intended drift angle,
            // before the body outruns the countersteering range. Native tyre
            // forces still determine yaw; this neither rotates nor slows the body.
            bool arcade=CurrentHandlingMode==HandlingMode.Arcade;
            // Restore support before the slide outruns available countersteer.
            // Simulation retains a later, lower plateau than Arcade.
            bool m4=DriftAssistCar;
            // Anticipate only increasing slip, so the rear contact force has
            // time to build before a delayed countersteer. Stable drifts keep
            // the angle-dependent tyre budget; no chassis force or yaw clamp.
            float lead=m4 ? Mathf.Clamp(Mathf.Max(0f,driftSlipGrowthDegS)*(arcade?.40f:.32f),0f,24f) : 0f;
            float onset=m4?(arcade?14f:18f):(arcade?10f:18f);
            float end=m4?(arcade?34f:38f):(arcade?24f:38f);
            // Drift build with the aids off: the anti-spin support starts
            // later, so the 52-degree lock can hold 40-50 degree drifts.
            float deepDrift=DriftAidsReleased?DriftSetup:0f;
            onset+=16f*deepDrift; end+=20f*deepDrift;
            float recovery = Mathf.SmoothStep(0f, 1f,Mathf.InverseLerp(onset,end,beta+lead));
            float speed = Mathf.InverseLerp(25f, 45f, SpeedKmh);
            return DriftRecoveryWeight * speed * recovery *
                (arcade ? .98f : m4?.92f:.82f);
        }
    }
}
