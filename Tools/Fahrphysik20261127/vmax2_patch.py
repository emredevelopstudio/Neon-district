"""Second pass to factory acceleration (2026-11-28): EU kerb weights incl.
driver where the game car was off, launch grip.
usage: python vmax2_patch.py <project root>"""
import sys, os
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
c = Patch(sys.argv[1] + "/Assets/Scripts/NeonVehicleCalibration.cs")
# C63 S Coupe: EU kerb weight incl. driver 1800 kg (DIN 1725); was 1875.
c.rep("            290f, 1875f, 3.06f, 4.800f, 7000f, 700f, 375f,", "            290f, 1800f, 3.06f, 4.800f, 7000f, 700f, 375f,")
# Aventador SVJ: dry 1525 kg, EU incl. fluids and driver about 1700 (was 1620,
# 0-200 8.0 s against the factory 8.6 s).
c.rep("            350f, 1620f, 3.273f, 2.93f, 8750f, 720f, 566f,", "            350f, 1700f, 3.273f, 2.93f, 8750f, 720f, 566f,")
# Chiron: 1995 kg is the dry weight; EU kerb incl. driver about 2070 kg
# (0-100/0-200 were 5 % quicker than the factory 2.4/6.1 s).
c.rep("            420f, 1995f, 2.65f, 3.1f, 7100f, 1600f, 1103f,", "            420f, 2070f, 2.65f, 3.1f, 7100f, 1600f, 1103f,")
# GT3 RS: Cup tyres; launch was traction-limited at 1.25 (0-100 3.4 s, factory
# 3.2). 1.47 reached 3.27 s but stopped from 100 km/h in 25.4 m (real car about
# 30 m), so a middle value.
c.rep("            296f, 1450f, 4.27f, 3.42f, 9000f, 465f, 386f, 6300f, 6300f, 8500f, 8500f, .1f, 1.25f,",
      "            296f, 1450f, 4.27f, 3.42f, 9000f, 465f, 386f, 6300f, 6300f, 8500f, 8500f, .1f, 1.33f,")
# GT-R Nismo: a final drive 3.91 (model wheels 0.37 m, real about 0.35 m) only
# gained 0.07 s on 0-100 and made 6th gear hit the limiter at 307 km/h; kept 3.70.
# Launch grip: the later upshift (shift_patch) made these quicker than their
# factory 0-100 (E46 4.78/5.2 s, F82 4.04/4.3 s, Supra 4.51/4.9 s).
c.rep("            250f, 1549f, 3.62f, 3.75f, 8000f, 365f, 343f * .73549875f, 4900f, 4900f, 7900f, 7900f, .10f, 1.42f,",
      "            250f, 1549f, 3.62f, 3.75f, 8000f, 365f, 343f * .73549875f, 4900f, 4900f, 7900f, 7900f, .10f, 1.32f,")
c.rep("            280f, 1572f, 3.462f, 3.727f, 7600f, 550f, 317f, 1850f, 5500f, 5500f, 7300f, 0f, 1.47f, true,",
      "            280f, 1572f, 3.462f, 3.727f, 7600f, 550f, 317f, 1850f, 5500f, 5500f, 7300f, 0f, 1.40f, true,")
c.rep("            250f, 1570f, 3.133f, 3.28f, 8000f, 441f, 239f, 3600f, 5000f, 5600f, 6800f, .1f, 1.47f, true,",
      "            250f, 1570f, 3.133f, 3.28f, 8000f, 441f, 239f, 3600f, 5000f, 5600f, 6800f, .1f, 1.32f, true,")
c.save()
print("vmax2 ok")
