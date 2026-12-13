"""LAB HARNESS: -lab-setup <0..4> installs the workshop handling style
(0 Drift-Setup, 2 Serie, 4 Grip-Setup) at standstill before each test.
usage: python harness_setup_patch.py <project root>"""
import sys, os
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
h = Patch(sys.argv[1] + "/Assets/Editor/OpenWorld/NeonSteerBrakeLab.cs")
h.rep("        car.EngineRunning = true;\n        if (Arg(\"-lab-esp\", \"on\") == \"off\") assist.SetAssists(false, false);\n",
      "        car.EngineRunning = true;\n"
      "        string setupArg = Arg(\"-lab-setup\", \"\");\n"
      "        if (setupArg.Length > 0)\n"
      "        {\n"
      "            var profile = car.GetComponent<NeonTuningProfile>();\n"
      "            int style = int.Parse(setupArg, CultureInfo.InvariantCulture);\n"
      "            if (profile != null && profile.GetSavedLevel(NeonTuningProfile.HandlingStyleCategory) != style)\n"
      "            { profile.BeginPreview(); profile.SetPreviewLevel(NeonTuningProfile.HandlingStyleCategory, style); profile.Commit(); }\n"
      "            if (profile == null || Mathf.Abs(car.WorkshopHandlingBias - (style - 2) / 2f) > .001f)\n"
      "                report.notes.Add(currentId + \": setup \" + style + \" not installed\");\n"
      "        }\n"
      "        if (Arg(\"-lab-esp\", \"on\") == \"off\") assist.SetAssists(false, false);\n")
h.save()
print("harness setup ok")
