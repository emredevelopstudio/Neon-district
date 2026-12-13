"""Throttle-only drift entry: with stability control off, the launch share of
the drive grip fades out on the driven rear tyres under lateral load.
usage: python drift4_patch.py <project root>"""
import sys, os
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
root = sys.argv[1]
S = root + "/Assets/Scripts/"

a = Patch(S + "VehicleAssistSystem.cs")
a.rep("                forward.stiffness *= car.ActivePhysicsProfile.longitudinalGripScale;\n",
      "                forward.stiffness *= car.DriveGripScale(wheel);\n")
a.save()

d = Patch(S + "PrototypeCarController.DriftRecovery.cs")
d.rep("    internal float HighSpeedSlideWeight =>",
      "    // Longitudinal grip of a wheel. The per-car scale above 1.25 is a launch\n"
      "    // calibration fitted to straight 0-100 runs (2026-11-23). It also kept the\n"
      "    // rear tyres from ever spinning in a corner: throttle alone started a slide\n"
      "    // in only 11 of 27 runs at 100-180 km/h. With stability control off that\n"
      "    // share now fades out on the driven rear tyres as they take lateral load\n"
      "    // (20 of 27). Straight-line launches and every aid-on state are unchanged.\n"
      "    private const float CorneringDriveGripScale = 1.25f;\n"
      "    private long driveGripStep;\n"
      "    private float driveGripUse;\n"
      "    internal float DriveGripScale(Wheel wheel)\n"
      "    {\n"
      "        float scale = ActivePhysicsProfile.longitudinalGripScale;\n"
      "        if (scale <= CorneringDriveGripScale || wheel.steering || !wheel.driven) return scale;\n"
      "        if (driveGripStep != PhysicsStepIndex)\n"
      "        {\n"
      "            driveGripStep = PhysicsStepIndex;\n"
      "            float use = 0f;\n"
      "            // Only where the drift support exists (rear-driven, Arcade or\n"
      "            // Simulation); the Standard mode has no slide recovery to catch it.\n"
      "            if (DriftAidsReleased && DriftRecoveryWeight > 0f && !braking && !handbraking && body != null)\n"
      "            {\n"
      "                float planar = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * 3.6f;\n"
      "                use = Mathf.InverseLerp(.35f, .75f, LateralGripUse(planar)) * Mathf.InverseLerp(25f, 45f, planar);\n"
      "            }\n"
      "            driveGripUse = Mathf.MoveTowards(driveGripUse, use, Time.fixedDeltaTime / .15f);\n"
      "        }\n"
      "        return Mathf.Lerp(scale, CorneringDriveGripScale, driveGripUse);\n"
      "    }\n\n"
      "    internal float HighSpeedSlideWeight =>")
d.save()
print("drift4 ok")
