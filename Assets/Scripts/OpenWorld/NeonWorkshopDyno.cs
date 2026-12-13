using System;
using System.Collections.Generic;

/// <summary>
/// A stationary, simulated inertia/brake dynamometer. It never touches a car,
/// Rigidbody or WheelCollider. Motor torque and driveline efficiency come from
/// the same immutable PowertrainMetrics used by the driving controller.
///
/// One common wheel speed couples each driven tyre to two drums by v = w*r.
/// Wheel, drum and crank inertias are reflected to that shaft. A slipping clutch
/// below idle keeps the engine running while the drums take up speed. Above idle
/// engine RPM follows wheel RPM times the selected total ratio. The braking load,
/// drum inertia, bearing drag and wheel inertia below are explicit game-rig
/// calibration, not measured hardware specifications. No road-physics settings
/// or user tuning are modified by this class.
/// </summary>
public sealed class NeonWorkshopDyno
{
    public enum RunState { Idle, Running, Coasting, Complete, Aborted }
    public readonly struct Sample
    {
        public readonly float Seconds, Rpm, TorqueNm, PowerKw, PowerPS, WheelPowerKw;
        public Sample(float seconds, float rpm, float torqueNm, float powerKw, float wheelPowerKw)
        {
            Seconds = seconds; Rpm = rpm; TorqueNm = torqueNm; PowerKw = powerKw;
            PowerPS = powerKw * 1.35962f; WheelPowerKw = wheelPowerKw;
        }
    }

    public const int SampleCapacity = 512;
    public const float IdleRpm = 850f;
    const double FixedStepSeconds = .01;
    const double RpmPerRadian = 60.0 / (2.0 * Math.PI);
    const double SampleIntervalSeconds = .05;
    readonly List<Sample> samples = new List<Sample>(SampleCapacity);
    readonly List<Sample> previousSamples = new List<Sample>(SampleCapacity);
    readonly System.Collections.ObjectModel.ReadOnlyCollection<Sample> readOnlySamples, readOnlyPrevious;

    // Presentation-rig calibration: two 4.5 kg m² drums per driven tyre,
    // 1.8 kg m² per wheel. The engine's existing per-car inertia is reused.
    public float RollerRadiusM { get; set; } = .18f;
    public float RollerInertiaKgM2 { get; set; } = 4.5f;
    public float WheelInertiaKgM2 { get; set; } = 1.8f;
    public int DrivenWheelCount { get; set; } = 2;
    // Brake load is a fixed fraction of the existing peak wheel torque; it is
    // a rig setting, not inferred or added engine power. Coastdown adds braking.
    public float LoadFraction { get; set; } = .15f;

    public RunState State { get; private set; }
    public bool IsActive => State == RunState.Running || State == RunState.Coasting;
    public bool AbortPending { get; private set; }
    public bool LimiterActive { get; private set; }
    public float LimiterCutFraction => LimiterActive ? 1f : 0f;
    public float EffectiveThrottle { get; private set; }
    public float EngineRpm { get; private set; } = IdleRpm;
    public float WheelRpm { get; private set; }
    public float RollerRpm { get; private set; }
    public float SurfaceSpeedMps { get; private set; }
    public float EngineTorqueNm { get; private set; }
    public float EnginePowerKw { get; private set; }
    public float EnginePowerPS => EnginePowerKw * 1.35962f;
    // At the driven wheels after the metrics' driveline efficiency and clutch
    // slip. It is intentionally distinct from crankshaft (engine) power.
    public float WheelPowerKw { get; private set; }
    public float AbsorbedPowerKw { get; private set; }
    public float BrakeTorqueAtWheelsNm { get; private set; }
    public float EffectiveInertiaKgM2 { get; private set; }
    public float PeakPowerPS { get; private set; }
    public float PeakTorqueNm { get; private set; }
    public float PeakPowerRpm { get; private set; }
    public float PeakTorqueRpm { get; private set; }
    public float ElapsedSeconds => (float)elapsed;
    public IReadOnlyList<Sample> Samples => readOnlySamples;
    public IReadOnlyList<Sample> PreviousSamples => readOnlyPrevious;
    public float PreviousPeakPowerPS { get; private set; }
    public float PreviousPeakTorqueNm { get; private set; }
    public float TotalRatio => (float)activeRatio;
    public string VehicleId => activeMetrics != null ? activeMetrics.VehicleId : null;

    double wheelOmega, accumulator, elapsed, sampleTimer, activeRatio, engineInertiaKgM2;
    PowertrainMetrics activeMetrics;

    public NeonWorkshopDyno()
    {
        readOnlySamples = samples.AsReadOnly(); readOnlyPrevious = previousSamples.AsReadOnly();
    }

    /// <summary>A running/coasting rig must settle before a new run can start.</summary>
    public void StartRun()
    {
        if (IsActive) return;
        if (samples.Count > 0)
        {
            previousSamples.Clear(); previousSamples.AddRange(samples);
            PreviousPeakPowerPS = PeakPowerPS; PreviousPeakTorqueNm = PeakTorqueNm;
        }
        ClearCurrent(); State = RunState.Running;
    }

    /// <summary>Both stop and abort release drive torque and brake to zero.</summary>
    public void StopRun(bool abort)
    {
        if (!IsActive) return;
        AbortPending |= abort;
        State = RunState.Coasting; EffectiveThrottle = 0f;
        EngineTorqueNm = EnginePowerKw = WheelPowerKw = 0f;
        if (wheelOmega <= .1) CompleteCoast();
    }

    /// <summary>Use on scene destruction or after restoring the driving state.</summary>
    public void Reset(bool clearPrevious = false)
    {
        ClearCurrent(); State = RunState.Idle;
        if (clearPrevious)
        {
            previousSamples.Clear(); PreviousPeakPowerPS = PreviousPeakTorqueNm = 0f;
        }
    }

    void ClearCurrent()
    {
        wheelOmega = accumulator = elapsed = sampleTimer = activeRatio = engineInertiaKgM2 = 0.0;
        activeMetrics = null; samples.Clear(); AbortPending = LimiterActive = false;
        EngineRpm = IdleRpm; WheelRpm = RollerRpm = SurfaceSpeedMps = 0f;
        EffectiveThrottle = EngineTorqueNm = EnginePowerKw = WheelPowerKw = AbsorbedPowerKw = 0f;
        BrakeTorqueAtWheelsNm = EffectiveInertiaKgM2 = 0f;
        PeakPowerPS = PeakTorqueNm = PeakPowerRpm = PeakTorqueRpm = 0f;
    }

    /// <summary>
    /// totalRatio is forward gear times final drive, wheelRadius in metres,
    /// redline in RPM. Finite, positive settings are required. dt is capped at
    /// 0.25s to avoid a stall catching up with an unbounded physics loop.
    /// Changing the immutable motor metrics during a run aborts that run safely;
    /// its captured metrics remain authoritative through coastdown.
    /// </summary>
    public void Step(float dt, float throttle, PowertrainMetrics metrics, float totalRatio, float wheelRadius, float redline)
    {
        if (!Finite(dt) || dt < 0f) throw new ArgumentOutOfRangeException(nameof(dt));
        if (!Finite(throttle)) throw new ArgumentOutOfRangeException(nameof(throttle));
        if (metrics == null) throw new ArgumentNullException(nameof(metrics));
        if (!Finite(totalRatio) || totalRatio < .1f || totalRatio > 50f) throw new ArgumentOutOfRangeException(nameof(totalRatio));
        if (!Finite(wheelRadius) || wheelRadius < .1f || wheelRadius > 1f) throw new ArgumentOutOfRangeException(nameof(wheelRadius));
        if (!Finite(redline) || redline < 1500f || redline > 20000f) throw new ArgumentOutOfRangeException(nameof(redline));
        ValidateRig();
        if (!IsActive || dt == 0f) return;
        if (activeMetrics == null) { activeMetrics = metrics; activeRatio = totalRatio; engineInertiaKgM2 = NeonVehicleCalibration.ForVehicle(metrics.VehicleId).engineInertiaKgM2; }
        else if (!ReferenceEquals(activeMetrics, metrics)) StopRun(true);
        if (!IsActive) return;
        accumulator += Math.Min(dt, .25f);
        while (accumulator + 1e-9 >= FixedStepSeconds)
        {
            Integrate(FixedStepSeconds, Clamp01(throttle), totalRatio, wheelRadius, Math.Min(redline, activeMetrics.RedlineRpm));
            accumulator -= FixedStepSeconds;
            if (!IsActive) { accumulator = 0; break; }
        }
    }

    void Integrate(double dt, float throttle, float requestedRatio, float wheelRadius, float redline)
    {
        elapsed += dt;
        // Gradual ratio matching prevents a gear input from introducing an RPM
        // discontinuity. A fixed test gear produces exactly constant coupling.
        double ratioStep = 2.0 * dt;
        activeRatio += Math.Max(-ratioStep, Math.Min(ratioStep, requestedRatio - activeRatio));
        double coupledRpm = wheelOmega * activeRatio * RpmPerRadian;
        double rpm = Math.Max(IdleRpm, coupledRpm);
        if (rpm >= redline) LimiterActive = true;
        else if (rpm <= redline - 120.0) LimiterActive = false;
        bool driving = State == RunState.Running;
        double demand = driving && !LimiterActive ? throttle : 0.0;
        double crankTorque = activeMetrics.TorqueNmAtRpm((float)Math.Min(rpm, redline)) * demand;
        double efficiency = activeMetrics.DrivetrainEfficiency;
        double wheelDriveTorque = crankTorque * activeRatio * efficiency;
        // Clutch is slipping below idle; its crank inertia is only reflected
        // once wheel speed catches engine idle. Drive torque remains bounded by
        // the actual motor curve in either state.
        double crankInertia = coupledRpm >= IdleRpm ? engineInertiaKgM2 * activeRatio * activeRatio : 0.0;
        double rollerReflection = wheelRadius / RollerRadiusM;
        double inertia = DrivenWheelCount * WheelInertiaKgM2 + DrivenWheelCount * 2.0 * RollerInertiaKgM2 * rollerReflection * rollerReflection + crankInertia;
        EffectiveInertiaKgM2 = (float)inertia;
        double rigBrake = activeMetrics.PeakTorqueNm * activeRatio * efficiency * LoadFraction;
        double bearingDrag = 8.0 + wheelOmega * .3;
        // Engine pumping/friction loss only loads the coupled shaft on overrun.
        // During an active sweep the source curve is already net crank torque.
        double overrun = demand <= .001 ? (12.0 + .012 * rpm) * activeRatio : 0.0;
        double stoppingBrake = driving ? 0.0 : 100.0 + wheelOmega * 5.0;
        double resistingTorque = rigBrake + bearingDrag + overrun + stoppingBrake;
        BrakeTorqueAtWheelsNm = (float)resistingTorque;
        double alpha = (wheelDriveTorque - resistingTorque) / inertia;
        wheelOmega = Math.Max(0.0, wheelOmega + alpha * dt);
        double limitOmega = redline / (activeRatio * RpmPerRadian);
        if (wheelOmega >= limitOmega) { wheelOmega = limitOmega; LimiterActive = true; }
        coupledRpm = wheelOmega * activeRatio * RpmPerRadian;
        EngineRpm = (float)Math.Max(IdleRpm, coupledRpm);
        WheelRpm = (float)(wheelOmega * RpmPerRadian);
        SurfaceSpeedMps = (float)(wheelOmega * wheelRadius);
        RollerRpm = SurfaceSpeedMps / RollerRadiusM * (float)RpmPerRadian;
        EffectiveThrottle = driving && !LimiterActive ? throttle : 0f;
        EngineTorqueNm = activeMetrics.TorqueNmAtRpm(EngineRpm) * EffectiveThrottle;
        // The requested display convention (9549 and 1.35962) is applied once,
        // consistently to current values and every sampled curve point.
        EnginePowerKw = EngineTorqueNm * EngineRpm / 9549f;
        WheelPowerKw = (float)(EngineTorqueNm * activeRatio * efficiency * wheelOmega / 1000.0);
        AbsorbedPowerKw = (float)(resistingTorque * wheelOmega / 1000.0);
        // Peaks follow every simulation step. Curve sampling is intentionally
        // slower and must never leave MAX below the currently displayed value.
        if (driving && EffectiveThrottle > .02f)
        {
            if (EnginePowerPS > PeakPowerPS) { PeakPowerPS = EnginePowerPS; PeakPowerRpm = EngineRpm; }
            if (EngineTorqueNm > PeakTorqueNm) { PeakTorqueNm = EngineTorqueNm; PeakTorqueRpm = EngineRpm; }
        }
        if (driving && throttle > .02f && !LimiterActive && EngineRpm > IdleRpm + 50f)
        {
            sampleTimer += dt;
            if (sampleTimer + 1e-9 >= SampleIntervalSeconds)
            {
                sampleTimer -= SampleIntervalSeconds;
                RecordSample();
            }
        }
        if (!driving && wheelOmega < .1) CompleteCoast();
    }

    void RecordSample()
    {
        if (samples.Count == SampleCapacity)
        {
            // Decimate the oldest curve deterministically; retain the latest
            // point and peak fields independently. Storage never grows beyond512.
            int keep = 0;
            for (int i = 0; i < samples.Count; i += 2) samples[keep++] = samples[i];
            samples.RemoveRange(keep, samples.Count - keep);
        }
        var point = new Sample((float)elapsed, EngineRpm, EngineTorqueNm, EnginePowerKw, WheelPowerKw);
        samples.Add(point);
    }

    void CompleteCoast()
    {
        wheelOmega = 0.0; WheelRpm = RollerRpm = SurfaceSpeedMps = 0f;
        EngineRpm = IdleRpm; EffectiveThrottle = EngineTorqueNm = EnginePowerKw = WheelPowerKw = AbsorbedPowerKw = 0f;
        BrakeTorqueAtWheelsNm = 0f; LimiterActive = false;
        State = AbortPending ? RunState.Aborted : RunState.Complete;
    }

    void ValidateRig()
    {
        if (!Finite(RollerRadiusM) || RollerRadiusM < .05f || RollerRadiusM > 1f) throw new InvalidOperationException("Invalid dyno roller radius.");
        if (!Finite(RollerInertiaKgM2) || RollerInertiaKgM2 < .1f || RollerInertiaKgM2 > 1000f) throw new InvalidOperationException("Invalid dyno roller inertia.");
        if (!Finite(WheelInertiaKgM2) || WheelInertiaKgM2 < .1f || WheelInertiaKgM2 > 100f) throw new InvalidOperationException("Invalid dyno wheel inertia.");
        if (DrivenWheelCount != 2 && DrivenWheelCount != 4) throw new InvalidOperationException("Dyno supports two or four driven wheels.");
        if (!Finite(LoadFraction) || LoadFraction < 0f || LoadFraction > .8f) throw new InvalidOperationException("Invalid dyno brake load.");
    }
    static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    static float Clamp01(float value) => Math.Max(0f, Math.Min(1f, value));
}
