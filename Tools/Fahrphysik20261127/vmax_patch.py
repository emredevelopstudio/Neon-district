"""Top speed / acceleration to factory figures (2026-11-28).
usage: python vmax_patch.py <project root>"""
import sys, os
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
c = Patch(sys.argv[1] + "/Assets/Scripts/NeonVehicleCalibration.cs")

# Road load: the game's native wheel damping costs 50-60 kW above 300 km/h,
# which real cars do not have on top of their drag. These cars stopped short
# of their factory top speed (Turbo S 315/330, GT2 RS 326/340, M4 G82 280/290)
# while revving well below their power peak in top gear.
c.rep("            case \"bmw_m4_g82\": return .79f;", "            case \"bmw_m4_g82\": return .70f; // was .79 (reached 280 of 290 km/h)")
c.rep("            case \"porsche_911_turbo_s\": return .69f;", "            case \"porsche_911_turbo_s\": return .60f; // was .69 (315 of 330 km/h)")
c.rep("            case \"porsche_911_gt2_rs\": return .76f;", "            case \"porsche_911_gt2_rs\": return .66f; // was .76 (326 of 340 km/h)")

# Chiron: reached the rev limiter in 7th at 403 km/h; factory 420 km/h.
c.rep("            420f, 1995f, 2.8f, 3.1f, 7100f, 1600f, 1103f,", "            420f, 1995f, 2.65f, 3.1f, 7100f, 1600f, 1103f,")

# C63 S Coupe: 290 km/h with the AMG Driver's Package (was 270, no factory figure).
c.rep("            270f, 1875f, 3.06f, 4.800f, 7000f, 700f, 375f,", "            290f, 1875f, 3.06f, 4.800f, 7000f, 700f, 375f,")

# R34 GT-R: 280 PS is the Japanese gentleman's-agreement figure; the engine
# made about 330 PS, which the measured 0-160 km/h times (12.3 s) need.
c.rep("            250f, 1560f, 3.545f, 3.28f, 8000f, 392f, 206f,", "            250f, 1560f, 3.545f, 3.28f, 8000f, 392f, 243f,")
c.rep("tunedTorqueNm: new[] {392f,480f,570f,680f}, tunedPowerKw: new[] {206f,275f,350f,430f},",
      "tunedTorqueNm: new[] {392f,480f,570f,680f}, tunedPowerKw: new[] {243f,290f,350f,430f},")
c.save()
print("vmax ok")

# Supra (2JZ-GTE): power held near peak to about 6800 rpm (was falling from
# 6200); with the 8000-rpm limiter it shifts at ~7600 and lost too much above
# 100 km/h (0-200 18.0 s against about 16.5 s measured on the real car).
c = Patch(sys.argv[1] + "/Assets/Scripts/NeonVehicleCalibration.cs")
c.rep("            250f, 1570f, 3.133f, 3.28f, 8000f, 441f, 239f, 3600f, 5000f, 5600f, 6200f,",
      "            250f, 1570f, 3.133f, 3.28f, 8000f, 441f, 239f, 3600f, 5000f, 5600f, 6800f,")
c.save()
print("supra ok")

# Aventador SVJ: 342 of 350 km/h (top gear well below the limiter).
c = Patch(sys.argv[1] + "/Assets/Scripts/NeonVehicleCalibration.cs")
c.rep("            case \"lamborghini_svj\": return .79f;", "            case \"lamborghini_svj\": return .74f; // was .79 (342 of 350 km/h)")
c.save()
print("svj ok")
