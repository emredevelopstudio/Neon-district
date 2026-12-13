"""LAB COPIES ONLY: switchable variants for parameter sweeps (needs assist_patch).
usage: python lab_hooks.py <lab root>"""
import sys, os, shutil
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
root = sys.argv[1]
S = root + "/Assets/Scripts/"
shutil.copyfile(os.path.join(here, "..", "Fahrphysik20261111", "NeonLabOverrides.cs"), S + "NeonLabOverrides.cs")

a = Patch(S + "VehicleAssistSystem.cs")
a.rep("Mathf.Min(1f,handling.slipLimit),cornerPeakProtection):handling.slipLimit;",
      "Mathf.Min(NeonLabOverrides.Get(\"cornerLimit\",1f),handling.slipLimit),cornerPeakProtection):handling.slipLimit;")
a.rep("limit *= 1f - .35f * curveWeight * speedWeight;",
      "limit *= 1f - NeonLabOverrides.Get(\"curveCut\",.35f) * curveWeight * speedWeight;")
a.save()

c = Patch(S + "PrototypeCarController.cs")
c.rep("            HandlingParameters handling = HandlingPresets[(int)CurrentHandlingMode];\n",
      "            HandlingParameters handling = HandlingPresets[(int)CurrentHandlingMode];\n"
      "            if (CurrentHandlingMode == HandlingMode.Simulation)\n"
      "            {\n"
      "                handling.yawTolerance = NeonLabOverrides.Get(\"simTol\", handling.yawTolerance);\n"
      "                handling.yawStrength = NeonLabOverrides.Get(\"simStr\", handling.yawStrength);\n"
      "                handling.slipLimit = NeonLabOverrides.Get(\"simSlip\", handling.slipLimit);\n"
      "                handling.tractionResponse = NeonLabOverrides.Get(\"simResp\", handling.tractionResponse);\n"
      "            }\n")
c.save()

d = Patch(S + "PrototypeCarController.DriftRecovery.cs")
d.rep("        (NeonVehicleCalibration.UsesF82Handling(ActiveVehicleId) || DriftAidsReleased);",
      "        ((NeonLabOverrides.Get(\"f82esp\", 1f) > .5f && NeonVehicleCalibration.UsesF82Handling(ActiveVehicleId)) || DriftAidsReleased);")
d.save()
print("lab hooks ok")
