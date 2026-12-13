"""Adds the corner tests `exit` (full throttle while cornering at the limit)
and `lift` (lifting off while cornering) to NeonSteerBrakeLab.cs.
usage: python harness_corner_patch.py <project root>"""
import sys, os
sys.path.insert(0, os.path.join(os.path.dirname(__file__), "..", "Fahrphysik20261111"))
from patchlib import Patch
root = sys.argv[1]
h = Patch(root + "/Assets/Editor/OpenWorld/NeonSteerBrakeLab.cs")

h.rep("    [Serializable] sealed class Report\n",
      "    [Serializable] public sealed class CornerResult\n"
      "    {\n"
      "        public string id, mode, kind;\n"
      "        public float targetKmh, entryKmh, actionKmh, exitKmh, latBeforeG, yawBeforeDegS, betaBeforeDeg;\n"
      "        public float yawPeakDegS, yawAfterDegS, yawGainPct, betaMaxDeg, betaAfterDeg, latAfterG, speedGainKmh;\n"
      "        public float peakRearSlip, meanRearSlip, recoverS = -1f, frontAlphaBeforeDeg, rearAlphaBeforeDeg;\n"
      "        public int espSamples, tcsSamples, minContacts = 4;\n"
      "        public bool spun, completed;\n"
      "        public string note = \"\";\n"
      "    }\n"
      "    [Serializable] sealed class Report\n")
h.rep("        public List<DriftResult> drifts = new List<DriftResult>();\n",
      "        public List<DriftResult> drifts = new List<DriftResult>();\n"
      "        public List<CornerResult> corners = new List<CornerResult>();\n")
h.rep("        if (car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Rwd)\n                    foreach (string kind in new[] { \"drift\",",
      "        foreach (string kind in new[] { \"exit\", \"lift\" })\n"
      "                    if (Array.IndexOf(tests.Split(','), kind) >= 0)\n"
      "                        foreach (float speed in cornerSpeeds) yield return CornerTest(speed, kind);\n"
      "                if (car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Rwd)\n                    foreach (string kind in new[] { \"drift\",")
h.rep("        float[] driftSpeeds =Array.ConvertAll(",
      "        float[] cornerSpeeds = Array.ConvertAll(Arg(\"-lab-corner-speeds\", \"60,100,150\").Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));\n"
      "        float[] driftSpeeds =Array.ConvertAll(")
h.rep("    // Keyboard drift driver. `angle` is the slide angle in the wanted drift\n",
      "    // Cornering at the limit with the keyboard (full right lock, speed held),\n"
      "    // then one driver action while the steering stays held:\n"
      "    //   exit: full throttle for 2.5 s (corner exit with a heavy foot)\n"
      "    //   lift: throttle released for 2.5 s (lift-off rotation)\n"
      "    // Finally everything is released for 2.5 s.\n"
      "    IEnumerator CornerTest(float target, string kind)\n"
      "    {\n"
      "        var r = new CornerResult { id = currentId, mode = modeLabel, kind = kind, targetKmh = target };\n"
      "        report.corners.Add(r);\n"
      "        yield return ResetCar(1f);\n"
      "        bool reached = false; float best = 0f;\n"
      "        yield return AccelerateTo(target + 1.5f, 90f, (ok, value) => { reached = ok; best = value; });\n"
      "        if (!reached) { r.note = \"not reached, best \" + best.ToString(\"F1\", CultureInfo.InvariantCulture) + \" km/h\"; yield break; }\n"
      "        yield return Cruise(target, 1f, kind, false);\n"
      "        samples.Clear();\n"
      "        r.entryKmh = car.SpeedKmh;\n"
      "        const float settle = 2.2f, action = 2.5f, release = 2.5f;\n"
      "        float t0 = Time.fixedTime, lastOutside = -1f, slipSum = 0f; int slipN = 0;\n"
      "        bool throttle = false;\n"
      "        while (Time.fixedTime - t0 < settle + action + release)\n"
      "        {\n"
      "            float dt = Time.fixedTime - t0, speed = car.SpeedKmh;\n"
      "            var keys = new List<KeyCode>();\n"
      "            if (dt < settle + action) keys.Add(KeyCode.D);\n"
      "            if (dt < settle)\n"
      "            {\n"
      "                if (speed < target - 1f) throttle = true; else if (speed > target + .3f) throttle = false;\n"
      "                if (throttle) keys.Add(KeyCode.W);\n"
      "            }\n"
      "            else if (dt < settle + action && kind == \"exit\") keys.Add(KeyCode.W);\n"
      "            NeonInputBindings.SetValidationKeys(keys.ToArray());\n"
      "            yield return new WaitForFixedUpdate();\n"
      "            if (car.CurrentHandlingMode != currentMode) car.SetHandlingMode(currentMode);\n"
      "            var s = Measure(); samples.Add(s); Write(kind, target, s);\n"
      "            float st = s.t - t0, a = -s.beta;\n"
      "            r.minContacts = Mathf.Min(r.minContacts, s.contacts);\n"
      "            if (st >= settle && st < settle + action)\n"
      "            {\n"
      "                if (r.actionKmh <= 0f) r.actionKmh = s.speed;\n"
      "                r.yawPeakDegS = Mathf.Max(r.yawPeakDegS, s.yaw);\n"
      "                r.betaMaxDeg = Mathf.Max(r.betaMaxDeg, a);\n"
      "                r.peakRearSlip = Mathf.Max(r.peakRearSlip, s.rSlipRatio); slipSum += s.rSlipRatio; slipN++;\n"
      "                if (s.esp) r.espSamples++; if (s.tcs) r.tcsSamples++;\n"
      "                r.exitKmh = s.speed;\n"
      "            }\n"
      "            if (st >= settle && (Mathf.Abs(a) > 30f || Mathf.Abs(s.yaw) > 120f)) r.spun = true;\n"
      "            if (st >= settle + action && (Mathf.Abs(a) > 4f || Mathf.Abs(s.yaw) > 8f)) lastOutside = st - settle - action;\n"
      "        }\n"
      "        NeonInputBindings.SetValidationKeys();\n"
      "        r.latBeforeG = Avg(samples, t0 + settle - .6f, t0 + settle, s => s.latG);\n"
      "        r.yawBeforeDegS = Avg(samples, t0 + settle - .6f, t0 + settle, s => s.yaw);\n"
      "        r.betaBeforeDeg = -Avg(samples, t0 + settle - .6f, t0 + settle, s => s.beta);\n"
      "        r.frontAlphaBeforeDeg = Avg(samples, t0 + settle - .6f, t0 + settle, s => s.fAlpha);\n"
      "        r.rearAlphaBeforeDeg = Avg(samples, t0 + settle - .6f, t0 + settle, s => s.rAlpha);\n"
      "        r.yawAfterDegS = Avg(samples, t0 + settle + action - .6f, t0 + settle + action, s => s.yaw);\n"
      "        r.betaAfterDeg = -Avg(samples, t0 + settle + action - .6f, t0 + settle + action, s => s.beta);\n"
      "        r.latAfterG = Avg(samples, t0 + settle + action - .6f, t0 + settle + action, s => s.latG);\n"
      "        r.yawGainPct = r.yawBeforeDegS > .5f ? 100f * (r.yawPeakDegS - r.yawBeforeDegS) / r.yawBeforeDegS : 0f;\n"
      "        r.speedGainKmh = r.exitKmh - r.actionKmh;\n"
      "        r.meanRearSlip = slipN > 0 ? slipSum / slipN : 0f;\n"
      "        r.recoverS = lastOutside < 0f ? 0f : (lastOutside > release - .1f ? -1f : lastOutside);\n"
      "        r.completed = true;\n"
      "        Debug.Log(\"STEERLAB CORNER \" + JsonUtility.ToJson(r));\n"
      "    }\n"
      "\n"
      "    // Keyboard drift driver. `angle` is the slide angle in the wanted drift\n")
h.save()
print("corner tests added")
