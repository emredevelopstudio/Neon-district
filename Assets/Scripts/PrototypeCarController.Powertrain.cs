using System;
using UnityEngine;

// Optional component tuning. No persistence or workshop ownership here; without
// an explicit request the existing R4 legacy configuration remains authoritative.
public sealed partial class PrototypeCarController
{
    private readonly System.Collections.Generic.Dictionary<WheelCollider, float> authoredWheelDamping =
        new System.Collections.Generic.Dictionary<WheelCollider, float>();
    private PowertrainSetup? appliedPowertrainSetup, requestedPowertrainSetup;
    private PowertrainMetrics appliedPowertrainMetrics;
    private bool powertrainChangePending, powertrainRequestAfterRestore, skipPowertrainRequestOnce;

    private PowertrainMetrics ComponentPowertrain => appliedPowertrainMetrics != null &&
        string.Equals(appliedPowertrainMetrics.VehicleId, ActiveVehicleId, StringComparison.Ordinal)
        ? appliedPowertrainMetrics : null;

    public bool PowertrainChangePending => powertrainChangePending;
    public PowertrainSetup? AppliedPowertrainSetup => ComponentPowertrain != null ? appliedPowertrainSetup : null;
    public PowertrainSetup? RequestedPowertrainSetup => requestedPowertrainSetup;
    public PowertrainMetrics AppliedPowertrain => ComponentPowertrain ?? NeonPowertrainModel.Legacy(
        ActivePhysicsProfile == NeonVehicleCalibration.ForVehicle("bmw") ? "bmw" : ActiveVehicleId,
        LegacyEngineTuningStage, EffectiveElectronicSpeedLimitKmh);
    // Electronic cutoff, not a prediction or a measurement of attainable Vmax.
    public float EffectiveElectronicSpeedLimitKmh => ComponentPowertrain != null
        ? ComponentPowertrain.ElectronicLimitKmh : tuning != null ? tuning.LegacyMaxSpeedKmh : BaseTopSpeedKmh;

    public PowertrainMetrics PreviewPowertrain(PowertrainSetup setup)
    {
        if (!NeonPowertrainModel.TryResolve(setup, out var result))
            throw new ArgumentException("Invalid vehicle, component level (0..4), or legacy baseline (0..3).", nameof(setup));
        return result;
    }

    public float PreviewEngineTorqueNm(PowertrainSetup setup, float rpm) =>
        PreviewPowertrain(setup).TorqueNmAtRpm(rpm);

    // Call once on the saved legacy parts BEFORE editing. The returned value is
    // installation metadata for the existing per-car save, not a new save store.
    public PowertrainSetup MigrateLegacyPowertrain(PowertrainSetup savedSetup, int legacyEngineUpgradeLevel) =>
        NeonPowertrainModel.MigrateLegacy(savedSetup, legacyEngineUpgradeLevel);

    // Validation and a value-copy only. No torque, gearing or WheelCollider
    // change is made until the next eligible fixed boundary.
    public bool RequestPowertrainSetup(PowertrainSetup setup)
    {
        if (!string.Equals(setup.VehicleId, ActiveVehicleId, StringComparison.Ordinal) ||
            !NeonPowertrainModel.TryResolve(setup, out _)) return false;
        requestedPowertrainSetup = setup;
        powertrainChangePending = !SamePowertrain(AppliedPowertrainSetup, requestedPowertrainSetup);
        if (queuedDrivetrainRestore.HasValue) powertrainRequestAfterRestore = true;
        return true;
    }

    // Used by cancellation/migration to return to the old budget, not to add it
    // underneath the component budget. Still subject to the parked-chassis gate.
    public void ClearPowertrainSetup()
    {
        requestedPowertrainSetup = null;
        powertrainChangePending = ComponentPowertrain != null;
        if (queuedDrivetrainRestore.HasValue) powertrainRequestAfterRestore = true;
    }

    private static bool SamePowertrain(PowertrainSetup? a, PowertrainSetup? b) =>
        a.HasValue == b.HasValue && (!a.HasValue || a.Value.Equals(b.Value));

    private void ApplyPendingPowertrain()
    {
        if (skipPowertrainRequestOnce) { skipPowertrainRequestOnce = false; return; }
        if (!powertrainChangePending || body == null) return;
        if (!body.isKinematic && (body.linearVelocity.sqrMagnitude > 1f || body.angularVelocity.sqrMagnitude > .25f)) return;
        PowertrainMetrics next = null;
        if (requestedPowertrainSetup.HasValue &&
            (!string.Equals(requestedPowertrainSetup.Value.VehicleId, ActiveVehicleId, StringComparison.Ordinal) ||
             !NeonPowertrainModel.TryResolve(requestedPowertrainSetup.Value, out next)))
        {
            // A stale per-car request cannot silently configure the new car.
            requestedPowertrainSetup = AppliedPowertrainSetup;
            powertrainChangePending = false;
            return;
        }
        appliedPowertrainSetup = requestedPowertrainSetup;
        appliedPowertrainMetrics = next;
        powertrainChangePending = false;
        smoothedDriveTorque.Clear();
        hasFilteredDrivenWheelRpm = false;
        launchClutchArmed = true;
        CurrentEngineTorqueNm = 0f;
        ignitionLimiter = default;
        // Grip, driving aids, body velocity and RWD/AWD are independent of power.
    }

    // Value state is captured with the drivetrain. The limiter only decides
    // combustion cuts; it never changes velocity, gears, grip or coupled RPM.
    internal struct IgnitionLimiterState
    {
        internal bool RevActive, SpeedActive, Cutting;
        internal float Envelope;
        internal int CompletedCycles;
        internal float LastCycleDropRpm;
        private float cyclePeakRpm, cycleTroughRpm;
        private bool revCut, speedCut;
        private float cutRemaining, recoveryRemaining;

        internal void Step(float rpm, float redline, float speedKmh, float speedLimitKmh, bool demand, float dt, bool timedCrankCut = false)
        {
            if (!demand) { this = default; return; }
            cutRemaining = Math.Max(0f, cutRemaining - dt);
            recoveryRemaining = Math.Max(0f, recoveryRemaining - dt);
            // Free revving and a held manual gear use ECU cut/recovery dwell.
            // In automatic mode, real RPM hysteresis ends the cut: a
            // one-step wheel-solver spike must not become a 45 ms power outage.
            if (revCut)
            {
                cycleTroughRpm = Math.Min(cycleTroughRpm, rpm);
                if (cutRemaining <= 0f && rpm <= redline - (timedCrankCut ? 400f : 180f))
                {
                    revCut = false; recoveryRemaining = timedCrankCut ? .065f : 0f;
                    LastCycleDropRpm = cyclePeakRpm - cycleTroughRpm; CompletedCycles++;
                }
            }
            else if (rpm >= redline || (recoveryRemaining <= 0f && rpm >= redline * .995f))
            {
                revCut = true; cutRemaining = timedCrankCut ? .045f : 0f;
                cyclePeakRpm = cycleTroughRpm = rpm;
            }
            // Mechanical over-rev overrides the minimum recovery time.
            RevActive = revCut || (RevActive && rpm >= redline - 450f);
            // Reach the requested road speed first. Full cuts are intentionally
            // load-dependent; a fixed high duty cycle would prevent reaching 400.
            if (speedLimitKmh <= 0f || speedKmh < 0f) speedCut = SpeedActive = false;
            else
            {
                speedCut = speedCut ? speedKmh > speedLimitKmh + .12f : speedKmh >= speedLimitKmh + .30f;
                SpeedActive = speedCut || (SpeedActive && speedKmh >= speedLimitKmh - .5f);
            }
            Cutting = revCut || speedCut;
            Envelope = Cutting ? 1f : Math.Max(0f, Envelope - dt / .045f);
        }
    }

    internal static float IntegrateFreeCrankRpm(float rpm, float inertiaKgM2, float combustionNm, float lossNm, float dt)
    {
        // J*d(omega)/dt = Tcombustion - Tloss, with omega in rad/s.
        return Math.Max(0f, rpm + (combustionNm - lossNm) / inertiaKgM2 * (60f / (2f * (float)Math.PI)) * dt);
    }

    private void IntegrateFreeEngine(float throttleDemand, float step)
    {
        // Resolve switching within the step. A low render/physics rate must not
        // step over the entire hysteresis band on an unloaded tuned engine.
        int steps = Math.Max(1, (int)Math.Ceiling(step / .001f));
        float dt = step / steps, before = engineRpm;
        var calibration = ActivePhysicsProfile;
        float inertia = calibration.engineInertiaKgM2;
        for (int i = 0; i < steps; i++)
        {
            ignitionLimiter.Step(engineRpm, MaxEngineRpm, 0f, 0f, throttleDemand > .01f, dt, true);
            float losses = 14f + .012f * engineRpm;
            // Idle control compensates losses only near idle. The neutral ECU
            // budget limits unloaded acceleration without altering road power.
            float idleControl = Math.Max(-80f, Math.Min(80f, (IdleRpm - engineRpm) * .6f));
            float combustion = ignitionLimiter.Cutting ? 0f : Math.Min(calibration.neutralTorqueBudgetNm,
                RegularEngineTorqueNm(engineRpm) * throttleDemand) +
                (engineRpm < IdleRpm + 80f ? Math.Max(0f, losses + idleControl) : 0f);
            engineRpm = IntegrateFreeCrankRpm(engineRpm, inertia, combustion, losses, dt);
        }
        engineRpmVelocity = (engineRpm - before) / step;
    }

    private void OnDisable()
    {
        // A disabled chassis must not leave independent audio stuck in a cut.
        ignitionLimiter = default;
        // Native collider properties survive a disabled/reloaded controller.
        // Restore before a fresh managed cache could capture tuned values.
        foreach (var pair in authoredWheelDamping)
            if (pair.Key != null) pair.Key.wheelDampingRate = pair.Value;
    }

    private void ApplyPowertrainWheelLosses()
    {
        float multiplier = ComponentPowertrain != null ? ComponentPowertrain.WheelDampingRateMultiplier : .20f;
        foreach (var wheel in wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            var collider = wheel.collider;
            if (!authoredWheelDamping.TryGetValue(collider, out float original))
            {
                original = collider.wheelDampingRate;
                authoredWheelDamping.Add(collider, original);
            }
            // Always derive from the authored value: no accumulating multiplier.
            // Keeping positive native damping is separate from tyre friction and
            // the existing 150 N body rolling resistance. Cancellation, selection
            // and a restored race snapshot pick their loss factor next fixed step.
            collider.wheelDampingRate = multiplier == 1f ? original : Mathf.Max(.001f, original * multiplier);
        }
    }

    internal float OriginalWheelDamping(WheelCollider wheel) =>
        authoredWheelDamping.TryGetValue(wheel, out float original) ? original : wheel.wheelDampingRate;

    private void ResetPowertrainForVehicleSelection()
    {
        appliedPowertrainSetup = requestedPowertrainSetup = null;
        appliedPowertrainMetrics = null;
        powertrainChangePending = powertrainRequestAfterRestore = skipPowertrainRequestOnce = false;
    }

    private void RestorePowertrainSnapshot(DrivetrainState state)
    {
        bool keepLaterRequest = powertrainRequestAfterRestore;
        PowertrainSetup? laterRequest = requestedPowertrainSetup;
        appliedPowertrainSetup = null;
        appliedPowertrainMetrics = null;
        if (state.appliedPowertrain.HasValue &&
            string.Equals(state.appliedPowertrain.Value.VehicleId, ActiveVehicleId, StringComparison.Ordinal) &&
            NeonPowertrainModel.TryResolve(state.appliedPowertrain.Value, out var restored))
        {
            appliedPowertrainSetup = state.appliedPowertrain;
            appliedPowertrainMetrics = restored;
        }
        requestedPowertrainSetup = keepLaterRequest ? laterRequest : state.requestedPowertrain;
        if (requestedPowertrainSetup.HasValue &&
            (!string.Equals(requestedPowertrainSetup.Value.VehicleId, ActiveVehicleId, StringComparison.Ordinal) ||
             !NeonPowertrainModel.TryResolve(requestedPowertrainSetup.Value, out _)))
            requestedPowertrainSetup = appliedPowertrainSetup;
        powertrainChangePending = keepLaterRequest
            ? !SamePowertrain(appliedPowertrainSetup, requestedPowertrainSetup)
            : state.pendingPowertrain && !SamePowertrain(appliedPowertrainSetup, requestedPowertrainSetup);
        powertrainRequestAfterRestore = false;
        // The enclosing R4 snapshot restores dynamics/cache immediately after
        // this method. Do not erase them with a second parked request this step.
        skipPowertrainRequestOnce = true;
    }
}
