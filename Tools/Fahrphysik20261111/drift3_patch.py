import sys
from patchlib import Patch
root = sys.argv[1]

# The BMW M4 F82 carries the project's tuned drift tyre set. With the aids off
# every rear-driven car uses it; mass, power, geometry, tyre class and the
# normal grip balance stay the car's own. With ESP on nothing changes.
c = Patch(root + "/Assets/Scripts/NeonVehicleCalibration.cs")
c.rep("    internal static NeonVehicleCalibration ForVehicle(string id) =>",
      "    // Drift reference: the F82's slide tyre values (rear lateral floor and\n"
      "    // slide grip, forward-grip floors, combined-slip angles).\n"
      "    internal static NeonVehicleCalibration DriftReference => ForVehicle(\"bmw_m4_f82\");\n\n"
      "    internal static NeonVehicleCalibration ForVehicle(string id) =>")
c.save()

d = Patch(root + "/Assets/Scripts/PrototypeCarController.DriftRecovery.cs")
d.rep("    internal float HighSpeedSlideWeight =>",
      "    // Slide tyre values in use: the F82 reference set whenever the drift\n"
      "    // support is active, otherwise the car's own calibration.\n"
      "    internal NeonVehicleCalibration DriftProfile => DriftAssistCar\n"
      "        ? NeonVehicleCalibration.DriftReference : ActivePhysicsProfile;\n\n"
      "    internal float HighSpeedSlideWeight =>")
d.save()

r = Patch(root + "/Assets/Scripts/NeonRwdSlipCalibration.cs")
r.rep("        var profile=car.ActivePhysicsProfile;\n        float peak=", "        var profile=car.DriftProfile;\n        float peak=")
r.save()

a = Patch(root + "/Assets/Scripts/VehicleAssistSystem.cs")
a.rep("NeonRwdSlipCalibration.LateralFloor(profile.longitudinalSlideLateralFloor, rearSideLoad), 1f);",
      "NeonRwdSlipCalibration.LateralFloor(car.DriftProfile.longitudinalSlideLateralFloor, rearSideLoad), 1f);")
a.rep("targetLateral = Mathf.Min(targetLateral, Mathf.Lerp(1f, profile.arcadeRearSlideGrip,",
      "targetLateral = Mathf.Min(targetLateral, Mathf.Lerp(1f, car.DriftProfile.arcadeRearSlideGrip,")
a.rep("                var driveProfile=car.ActivePhysicsProfile;\n                float forwardFloor=",
      "                var driveProfile=car.DriftProfile;\n                float forwardFloor=")
a.save()
print("drift3 ok")
