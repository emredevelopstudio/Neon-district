"""Stability and traction control: the corner logic tuned on the BMW M4 F82
now serves every car.
usage: python assist_patch.py <project root>"""
import sys, os
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
root = sys.argv[1]
a = Patch(root + "/Assets/Scripts/VehicleAssistSystem.cs")

# ESP: pick the wheel with the largest usable opposing brake moment on either
# axle (was front axle only for every car except the F82 and the Supra).
a.rep("        bool f82=selection!=null && NeonVehicleCalibration.UsesF82Handling(selection.ActiveVehicleId);\n        for(int axle=0;",
      "        // Every car: the wheel with the largest usable opposing brake moment\n"
      "        // on either axle (first tuned on the F82).\n"
      "        bool f82=true;\n        for(int axle=0;")
# TCS: in a corner the slip target stays at the tyre peak in every mode, the
# cut reacts quickly and may go below the launch floor.
a.rep("            bool f82=selection!=null && NeonVehicleCalibration.UsesF82Handling(selection.ActiveVehicleId);\n            float targetFactor",
      "            // Every car: corner traction control as first tuned on the F82.\n"
      "            // Simulation's wider slip target is a straight-line launch value;\n"
      "            // with lateral load it put the rear tyres past their peak and the\n"
      "            // car spun under full throttle although TCS and ESP were on.\n"
      "            bool f82=true;\n            float targetFactor")
a.save()
print("assist ok")
