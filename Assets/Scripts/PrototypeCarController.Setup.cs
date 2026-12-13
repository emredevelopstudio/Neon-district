using UnityEngine;

// Workshop chassis builds (Werkstatt > Fahrwerk > Fahrstil, saved per car).
//   far left  "Drift-Setup": drift build - steering angle kit, drift tyres with
//             a flat rear slip curve, locked rear differential, rear-biased AWD
//             split, stability control that only catches a spin
//   middle    "Serie": factory chassis, unchanged
//   far right "Grip-Setup": grip/race build - stickier tyres with a crisper
//             response, stiffer anti-roll bars, a little locking under power,
//             no slide support from the drift calibration
// The steps in between apply half of a build. All values are game
// calibrations of the native WheelCollider tyre curve; no extra forces.
public sealed partial class PrototypeCarController
{
    // 0..1 share of each build.
    internal float DriftSetup => Mathf.Clamp01(-WorkshopHandlingBias);
    internal float GripSetup => Mathf.Clamp01(WorkshopHandlingBias);
    // The drift tyre curve works with stability control off (V). With ESP on
    // the drift build keeps factory tyre behaviour: the drift tyres let the
    // F82, R8 and LaFerrari slide past 30 degrees and spin on lift-off in
    // ordinary corners even with ESP and TCS on.
    private float DriftTyres => DriftAidsReleased ? DriftSetup : 0f;

    // Angle kit: 29 -> 52 degrees steering lock at full drift build.
    internal float SteeringLockDeg => maximumSteeringAngle * (1f + .8f * DriftSetup);

    // Lateral tyre force per axle (replaces the earlier handling-style factors
    // .82/1.04/1.08). Drift: the peak stays almost stock - with less rear peak
    // grip (tried .86) every car oversteered and spun in ordinary corners with
    // the aids on. The drift character comes from the lock, the locked
    // differential, the drive grip and the flat curve beyond the peak.
    internal float SetupSideGrip(bool front) => front
        ? 1f + .10f * GripSetup + .03f * DriftTyres
        : 1f + .12f * GripSetup - .03f * DriftTyres;

    // Share of the peak force a sliding tyre keeps (WheelCollider .75). Drift
    // tyres are flat beyond the peak, so a slide holds instead of snapping.
    internal float SetupSlideValue(bool front) => .75f + .05f * GripSetup + (front ? .10f : .13f) * DriftTyres;

    // Slip at the force peak: grip tyres respond earlier, drift tyres at the
    // rear break away more progressively.
    internal float SetupPeakSlipScale(bool front) => 1f - .08f * GripSetup + (front ? 0f : .10f * DriftTyres);
    internal float SetupSlideSlipScale(bool front) => 1f + (front ? .10f : .35f) * DriftTyres;

    // Quicker rack on the grip build.
    internal float SetupSteeringLockSecondsScale => 1f - .15f * GripSetup;

    internal float SetupAntiRollScale => 1f + .25f * GripSetup;

    // Extra rear differential locking (added to the car's own lock).
    internal float SetupRearDiffLock(bool power) => power ? .55f * DriftSetup + .08f * GripSetup : .30f * DriftSetup;

    // AWD front torque share: .30 -> .13 on the drift build.
    internal float SetupFrontDriveScale => 1f - .55f * DriftSetup;
}
