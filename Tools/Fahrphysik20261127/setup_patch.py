"""Workshop chassis builds Grip-Setup / Drift-Setup (Fahrwerk > Fahrstil).
usage: python setup_patch.py <project root>   (after drift4_patch.py)"""
import sys, os, shutil
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
root = sys.argv[1]
S = root + "/Assets/Scripts/"
shutil.copyfile(os.path.join(here, "neu", "PrototypeCarController.Setup.cs"), S + "PrototypeCarController.Setup.cs")

# --- tyres, ESP, TCS -------------------------------------------------------
a = Patch(S + "VehicleAssistSystem.cs")
a.rep("            friction.stiffness *= wheel.steering ? 1f + .04f * Mathf.Max(0f, handlingBias) :\n"
      "                handlingBias < 0f ? 1f + .18f * handlingBias : 1f + .08f * handlingBias;\n",
      "            friction.stiffness *= car.SetupSideGrip(wheel.steering);\n")
a.rep("            wheel.collider.sidewaysFriction = friction;\n",
      "            // Workshop build: tyre curve shape (PrototypeCarController.Setup.cs).\n"
      "            friction.extremumSlip *= car.SetupPeakSlipScale(wheel.steering);\n"
      "            friction.asymptoteSlip = Mathf.Max(friction.extremumSlip + .05f,\n"
      "                friction.asymptoteSlip * car.SetupSlideSlipScale(wheel.steering));\n"
      "            friction.asymptoteValue *= car.SetupSlideValue(wheel.steering) / .75f;\n"
      "            wheel.collider.sidewaysFriction = friction;\n")
# ESP and traction control stay stock on every build: a looser ESP or TCS made
# the drift build slide out of corners under throttle with the aids on.
a.save()

# --- steering lock, rack speed, differential, anti-roll, AWD split ---------
c = Patch(S + "PrototypeCarController.cs")
c.rep("    public float FrontDriveFraction => CurrentDrivetrain == DrivetrainMode.Awd ? ActivePhysicsProfile.awdFrontFraction : 0f;",
      "    public float FrontDriveFraction => CurrentDrivetrain == DrivetrainMode.Awd ? ActivePhysicsProfile.awdFrontFraction * SetupFrontDriveScale : 0f;")
c.rep("        locking = Mathf.Clamp01(locking + kitLock);\n",
      "        locking = Mathf.Clamp01(locking + kitLock + (front ? 0f : SetupRearDiffLock(Mathf.Abs(driveInput) > .01f && !braking)));\n")
c.rep("        float counterLock = maximumSteeringAngle + 16f * DriftRecoveryWeight * rwdCounter;\n"
      "        mechanicalInputLimit = maximumSteeringAngle / (1f + CurrentHandlingParameters.steeringSensitivity * speed * speed);\n",
      "        float lockDeg = SteeringLockDeg;\n"
      "        float counterLock = lockDeg + 16f * DriftRecoveryWeight * rwdCounter;\n"
      "        mechanicalInputLimit = lockDeg / (1f + CurrentHandlingParameters.steeringSensitivity * speed * speed);\n")
c.rep("        commandLimit = maximumSteeringAngle;\n", "        commandLimit = lockDeg;\n")
c.rep("        float lockSeconds = Mathf.Lerp(arcade ? .105f : .12f, ActivePhysicsProfile.digitalSteeringLockSeconds,\n",
      "        float lockSeconds = SetupSteeringLockSecondsScale * Mathf.Lerp(arcade ? .105f : .12f, ActivePhysicsProfile.digitalSteeringLockSeconds,\n")
c.rep("            ApplyAntiRoll(suspensionProfile.frontAntiRollNPerM * barScale, suspensionProfile.rearAntiRollNPerM * barScale);\n",
      "            barScale *= SetupAntiRollScale;\n"
      "            ApplyAntiRoll(suspensionProfile.frontAntiRollNPerM * barScale, suspensionProfile.rearAntiRollNPerM * barScale);\n")
c.save()

# --- drift support -----------------------------------------------------------
d = Patch(S + "PrototypeCarController.DriftRecovery.cs")
d.rep("    internal bool DriftAssistCar => DriftRecoveryWeight > 0f &&\n",
      "    // The grip build has no slide support; the anti-spin floor below stays.\n"
      "    internal bool DriftAssistCar => DriftRecoveryWeight > 0f && GripSetup < .5f &&\n")
d.rep("        if (scale <= CorneringDriveGripScale || wheel.steering || !wheel.driven) return scale;\n",
      "        // Drift build: the whole launch share fades (1.0); grip build: none.\n"
      "        float corneringScale = Mathf.Lerp(CorneringDriveGripScale, 1f, DriftSetup);\n"
      "        if (scale <= corneringScale || GripSetup > 0f || wheel.steering || !wheel.driven) return scale;\n")
d.rep("        return Mathf.Lerp(scale, CorneringDriveGripScale, driveGripUse);\n",
      "        return Mathf.Lerp(scale, corneringScale, driveGripUse);\n")
d.rep("            float end=m4?(arcade?34f:38f):(arcade?24f:38f);\n",
      "            float end=m4?(arcade?34f:38f):(arcade?24f:38f);\n"
      "            // Drift build with the aids off: the anti-spin support starts\n"
      "            // later, so the 52-degree lock can hold 40-50 degree drifts.\n"
      "            float deepDrift=DriftAidsReleased?DriftSetup:0f;\n"
      "            onset+=16f*deepDrift; end+=20f*deepDrift;\n")
d.rep("            return Mathf.Clamp(travel*alignment*caster,-maximumSteeringAngle,maximumSteeringAngle);",
      "            return Mathf.Clamp(travel*alignment*caster,-SteeringLockDeg,SteeringLockDeg);")
d.save()

# --- workshop texts -----------------------------------------------------------
u = Patch(S + "VehicleTuning.WorkshopUI.cs")
u.rep("            case NeonTuningProfile.HandlingStyleCategory: return \"Drift erleichtert das Ausbrechen des Hecks. Grip erhöht die Seitenhaftung.\";",
      "            case NeonTuningProfile.HandlingStyleCategory: return \"Ganz links Drift-Setup: 52° Lenkwinkel, Driftreifen hinten, gesperrtes Differenzial. Zum Driften Fahrhilfen aus (V). \" +\n"
      "                \"Ganz rechts Grip-Setup: griffigere Reifen, direktere Lenkung, steifere Stabilisatoren. Mitte: Serie.\";")
u.rep("        if (item == 17 && level == 0 && !car.ActivePhysicsProfile.usesForcedInduction) return \"Serie · Saugmotor\";\n        return profile.OptionName(item);",
      "        if (item == 17 && level == 0 && !car.ActivePhysicsProfile.usesForcedInduction) return \"Serie · Saugmotor\";\n"
      "        if (item == NeonTuningProfile.HandlingStyleCategory)\n"
      "            return level <= 0 ? \"Drift-Setup\" : level == 1 ? \"Drift-betont\" : level == 2 ? \"Serie\" : level == 3 ? \"Grip-betont\" : \"Grip-Setup\";\n"
      "        return profile.OptionName(item);")
u.save()
print("setup ok")
