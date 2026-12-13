"""LAB COPIES ONLY: switchable variants for throttle-only drift initiation.
usage: python drift4_lab.py <lab root>"""
import sys, os, shutil
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
root = sys.argv[1]
S = root + "/Assets/Scripts/"
shutil.copyfile(os.path.join(here, "..", "Fahrphysik20261111", "NeonLabOverrides.cs"), S + "NeonLabOverrides.cs")

a = Patch(S + "VehicleAssistSystem.cs")
a.rep("                forward.stiffness *= car.ActivePhysicsProfile.longitudinalGripScale;\n",
      "                forward.stiffness *= car.DriveGripScale(wheel);\n")
a.save()

d = Patch(S + "PrototypeCarController.DriftRecovery.cs")
d.rep("    internal float HighSpeedSlideWeight =>",
      "    private long driveGripStep = -1; private float driveGripUse;\n"
      "    internal float DriveGripScale(Wheel wheel)\n"
      "    {\n"
      "        float scale = ActivePhysicsProfile.longitudinalGripScale;\n"
      "        float baseScale = NeonLabOverrides.Get(\"driveBase\", 0f);\n"
      "        if (baseScale <= 0f || baseScale >= scale || !DriftAidsReleased || wheel.steering || !wheel.driven ||\n"
      "            CurrentDrivetrain != DrivetrainMode.Rwd || braking || handbraking || body == null) return scale;\n"
      "        if (driveGripStep != PhysicsStepIndex)\n"
      "        {\n"
      "            driveGripStep = PhysicsStepIndex;\n"
      "            float planar = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * 3.6f;\n"
      "            float use = Mathf.InverseLerp(NeonLabOverrides.Get(\"useFrom\", .35f), NeonLabOverrides.Get(\"useTo\", .75f), LateralGripUse(planar)) *\n"
      "                Mathf.InverseLerp(25f, 45f, planar);\n"
      "            driveGripUse = Mathf.MoveTowards(driveGripUse, use, Time.fixedDeltaTime / .15f);\n"
      "        }\n"
      "        return Mathf.Lerp(scale, baseScale, driveGripUse);\n"
      "    }\n\n"
      "    internal float HighSpeedSlideWeight =>")
d.save()

c = Patch(S + "PrototypeCarController.cs")
c.rep("                    float kickdownFraction = CurrentHandlingMode == HandlingMode.Arcade ? .80f : .74f;\n",
      "                    float kickdownFraction = CurrentHandlingMode == HandlingMode.Arcade ? .80f : .74f;\n"
      "                    if (DriftAidsReleased) kickdownFraction = NeonLabOverrides.Get(\"kick\", kickdownFraction);\n")
c.save()

r = Patch(S + "NeonRwdSlipCalibration.cs")
r.rep("        return speedWeight * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, peak, angle));",
      "        float rampRel = NeonLabOverrides.Get(\"rampRel\", 0f);\n"
      "        float from = rampRel > 0f && car.HighSpeedSlideWeight > 0f\n"
      "            ? Mathf.Min(4f, rampRel * Mathf.Atan(car.ActivePhysicsProfile.lateralPeakSlip) * Mathf.Rad2Deg) : 4f;\n"
      "        return speedWeight * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, peak, angle));")
r.save()

h = Patch(root + "/Assets/Editor/OpenWorld/NeonSteerBrakeLab.cs")
h.rep("        public float holdSeconds, peakRearSlip,", "        public string gear = \"\"; public float initLonG, initRearSlip;\n        public float holdSeconds, peakRearSlip,")
h.rep("            if (r.initiatedAtS < 0f && a > 10f) r.initiatedAtS = st;\n",
      "            if (r.initiatedAtS < 0f && a > 10f) r.initiatedAtS = st;\n"
      "            if (st < initEnd && r.initiatedAtS < 0f) { r.initLonG = Mathf.Max(r.initLonG, Smooth(samples, s.t - .03f, x => x.lonG)); r.initRearSlip = Mathf.Max(r.initRearSlip, s.rSlipRatio); }\n"
      "            if (r.gear.Length == 0 && st > .9f) r.gear = car.GearLabel + \"@\" + Mathf.RoundToInt(car.EngineRpm);\n")
h.save()
print("drift4 lab ok")
