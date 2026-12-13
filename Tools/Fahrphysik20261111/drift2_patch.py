import sys
from patchlib import Patch
root = sys.argv[1]
d = Patch(root + "/Assets/Scripts/PrototypeCarController.DriftRecovery.cs")
d.rep("    internal float HighSpeedSlideWeight => DriftAidsReleased ? DevelopedSlideWeight : 0f;",
      "    // With the aids off, lateral tyre load costs drive grip at every speed\n"
      "    // (friction circle). Gating this on an already developed slide meant\n"
      "    // throttle alone could not start one above 95-135 km/h.\n"
      "    internal float HighSpeedSlideWeight => DriftAidsReleased ? 1f : 0f;")
d.save()
r = Patch(root + "/Assets/Scripts/NeonRwdSlipCalibration.cs")
r.rep("        // The slide calibration fades out between 95 and 135 km/h, which ended\n"
      "        // every drift at speed. With stability control switched off it now\n"
      "        // stays available above that range for a developed slide.\n",
      "        // The slide calibration fades out between 95 and 135 km/h, which ended\n"
      "        // every drift at speed. With stability control switched off it stays\n"
      "        // available above that range; with ESP on the fade is unchanged.\n")
r.save()
print("drift2 ok")
