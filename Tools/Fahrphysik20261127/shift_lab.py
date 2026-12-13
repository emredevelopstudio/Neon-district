"""LAB COPIES ONLY: switchable automatic upshift points and a time series for
the vmax test (-lab-vmax-series). usage: python shift_lab.py <lab root>"""
import sys, os, shutil
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
root = sys.argv[1]
S = root + "/Assets/Scripts/"
shutil.copyfile(os.path.join(here, "..", "Fahrphysik20261111", "NeonLabOverrides.cs"), S + "NeonLabOverrides.cs")
c = Patch(S + "PrototypeCarController.cs")
c.rep("            float shiftFraction = Mathf.Lerp(0.76f, .97f, Mathf.Clamp01(throttle));",
      "            float shiftFraction = Mathf.Lerp(0.76f, NeonLabOverrides.Get(\"shiftRoad\", .97f), Mathf.Clamp01(throttle));")
c.rep("                float shiftRpmFraction = .95f;", "                float shiftRpmFraction = NeonLabOverrides.Get(\"shiftRpm\", .95f);")
c.rep("                if(driftAutomaticHoldSeconds>0f)shiftFraction=.97f;",
      "                if(driftAutomaticHoldSeconds>0f)shiftFraction=NeonLabOverrides.Get(\"shiftRoad\", .97f);")
c.save()
h = Patch(root + "/Assets/Editor/OpenWorld/NeonSteerBrakeLab.cs")
h.rep("            if (car.IsRevLimiterActive) r.limiterHit = true;\n",
      "            if (car.IsRevLimiterActive) r.limiterHit = true;\n"
      "            if (Arg(\"-lab-vmax-series\", \"\") == \"1\" && t < 20f) Write(\"vmax\", 0f, Measure());\n")
h.save()
print("shift lab ok")
