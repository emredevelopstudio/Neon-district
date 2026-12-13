"""Automatic upshift point per engine (2026-11-28).
usage: python shift_patch.py <project root>"""
import sys, os
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
c = Patch(sys.argv[1] + "/Assets/Scripts/PrototypeCarController.cs")
c.rep("                float shiftRpmFraction = .95f;",
      "                // Full-throttle upshift close to the limiter where the engine\n"
      "                // still makes its peak power there (high-revving naturally\n"
      "                // aspirated engines: GT3 RS, LaFerrari, SVJ, M3), at 95 % where\n"
      "                // power falls away early (turbo V8s). A fixed 95 % cost the\n"
      "                // high-revving cars up to 2 % on 0-200 km/h (2026-11-28).\n"
      "                float shiftRpmFraction = Mathf.Lerp(.95f, .985f, Mathf.InverseLerp(.85f, .95f,\n"
      "                    ActivePhysicsProfile.powerUntilRpm / Mathf.Max(1000f, MaxEngineRpm)));")
c.save()
print("shift ok")
