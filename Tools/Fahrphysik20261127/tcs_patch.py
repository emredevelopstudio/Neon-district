"""Traction control in corners (apply after assist_patch.py).
usage: python tcs_patch.py <project root>"""
import sys, os
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
root = sys.argv[1]
a = Patch(root + "/Assets/Scripts/VehicleAssistSystem.cs")
a.rep("                    limit *= 1f - .35f * curveWeight * speedWeight;\n",
      "                    // 2026-11-27: .65 (was .35). A driven tyre at its lateral\n"
      "                    // limit now keeps about a third of the peak slip as target.\n"
      "                    // With .35 the rear axle lost roughly a quarter of its\n"
      "                    // side force under full throttle at full lock; the cars\n"
      "                    // slid to 15-30 degrees with TCS and ESP on (40-100 km/h).\n"
      "                    limit *= 1f - .65f * curveWeight * speedWeight;\n")
a.rep("                    Mathf.Min(1f,handling.slipLimit),cornerPeakProtection):handling.slipLimit;",
      "                    Mathf.Min(.8f,handling.slipLimit),cornerPeakProtection):handling.slipLimit;")
a.save()
print("tcs ok")
