using UnityEngine;

public sealed partial class PrototypeCarController
{
    public float DrivelineOverspeedLossW { get; private set; }

    // The engine-to-wheel path supplies torque, rather than constraining shaft
    // speeds. Without a return load a spinning wheel could accelerate far past
    // redline even while ignition pulses were cutting the engine. Model that
    // return load as dissipative shaft drag; never assign wheel rpm/body speed.
    private void ApplyShaftOverspeedDrag()
    {
        DrivelineOverspeedLossW = 0f;
        if (!EngineRunning || (manualTransmission && displayGear == 0) || shiftTimeRemaining > 0f) return;
        float ratio = (displayReverse ? StockReverseGearRatio() : GearRatio(Mathf.Max(1,displayGear))) * ActiveFinalDriveRatio;
        if (!(ratio > .01f)) return;
        float ceiling = MaxEngineRpm / ratio;
        foreach (var wheel in wheels)
        {
            if (wheel == null || !wheel.driven || wheel.collider == null) continue;
            var collider = wheel.collider;
            float rpm = collider.rpm;
            float excess = Mathf.Max(0f,Mathf.Abs(rpm)-ceiling);
            if (!(excess > 0f) || float.IsInfinity(excess)) continue;
            float inertia = Mathf.Max(.01f,.5f*collider.mass*collider.radius*collider.radius);
            float drag = Mathf.Min(inertia*excess*(2f*Mathf.PI/60f)/.045f,
                ActivePhysicsProfile.peakTorqueNm*ratio*DrivetrainEfficiency*wheel.DriveFraction);
            // The F82 ignition limiter already gates combustion from coupled
            // crank RPM. A second per-wheel hard cut incorrectly cuts the
            // faster differential output even while that gate is open. Retain
            // the dissipative return load, rather than hiding another cut here.
            float motor = collider.motorTorque;
            // An unloaded wheel is not included in coupled crank sensing.
            // Keep its independent overspeed protection when airborne.
            if (motor*rpm > 0f && (!DriftAssistCar || !collider.GetGroundHit(out _))) motor=0f;
            collider.motorTorque = motor-Mathf.Sign(rpm)*drag;
            DrivelineOverspeedLossW += drag*Mathf.Abs(rpm)*(2f*Mathf.PI/60f);
        }
    }
}
