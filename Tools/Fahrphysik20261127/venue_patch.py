"""Road/track driving setup: wires PrototypeCarController.Venue.cs into the
controller and makes the race sessions restore the player's selected mode.
usage: python venue_patch.py <project root>"""
import sys, os, shutil
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
root = sys.argv[1]
S = root + "/Assets/Scripts/"

shutil.copyfile(os.path.join(here, "neu", "PrototypeCarController.Venue.cs"), S + "PrototypeCarController.Venue.cs")

c = Patch(S + "PrototypeCarController.cs")
c.rep("    public HandlingMode CurrentHandlingMode { get; private set; } = HandlingMode.Sport;\n",
      "    // Mode in effect: the selected one, or the track setup on a race circuit\n"
      "    // (PrototypeCarController.Venue.cs).\n"
      "    public HandlingMode CurrentHandlingMode => VenueHandlingMode(SelectedHandlingMode);\n")
c.rep("        CurrentHandlingMode = mode;\n", "        SelectedHandlingMode = mode;\n")
c.rep("        PhysicsStepIndex++;\n        if (wheels == null) return;\n",
      "        PhysicsStepIndex++;\n        if (wheels == null) return;\n        UpdateDrivingVenue();\n")
c.save()

for path, old in (("NeonRing/NeonRingSession.cs", "savedHandling = car.CurrentHandlingMode;"),
                  ("NeonRidge/NeonRidgeSession.cs", "returnHandling = car.CurrentHandlingMode;"),
                  ("Suzuka/NeonSuzukaLapTimer.cs", "originalHandling = car.CurrentHandlingMode;")):
    p = Patch(S + path)
    p.rep(old, old.replace("CurrentHandlingMode", "SelectedHandlingMode"))
    p.save()
print("venue ok")
