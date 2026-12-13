"""Adds the full-throttle test `vmax` to NeonSteerBrakeLab.cs: 0-100/200/300/400
times and top speed on the 12 km pad (about 9.8 km of run-up).
usage: python harness_vmax_patch.py <project root>"""
import sys, os
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "Fahrphysik20261111"))
from patchlib import Patch
h = Patch(sys.argv[1] + "/Assets/Editor/OpenWorld/NeonSteerBrakeLab.cs")
h.rep("    [Serializable] sealed class Report\n",
      "    [Serializable] public sealed class VmaxResult\n"
      "    {\n"
      "        public string id, mode, endGear = \"\", stopReason = \"\", shifts = \"\";\n"
      "        public float t100 = -1f, t200 = -1f, t300 = -1f, t400 = -1f, vmaxKmh, vmaxAtS, distanceM, limitKmh, endRpm, redlineRpm, massKg, peakPS;\n"
      "        public bool limiterHit, completed;\n"
      "    }\n"
      "    [Serializable] sealed class Report\n")
h.rep("        public List<DriftResult> drifts = new List<DriftResult>();\n",
      "        public List<DriftResult> drifts = new List<DriftResult>();\n"
      "        public List<VmaxResult> vmaxes = new List<VmaxResult>();\n")
h.rep("                if (tests.Contains(\"brake\"))\n",
      "                if (Array.IndexOf(tests.Split(','), \"vmax\") >= 0) yield return VmaxTest();\n"
      "                if (tests.Contains(\"brake\"))\n")
h.rep("    IEnumerator BrakeTest(float target)\n",
      "    // Full throttle from standstill with the heading hold, until the speed\n"
      "    // stops rising (less than 0.4 km/h in 6 s), the pad ends or 150 s pass.\n"
      "    IEnumerator VmaxTest()\n"
      "    {\n"
      "        var r = new VmaxResult { id = currentId, mode = modeLabel, limitKmh = car.EffectiveElectronicSpeedLimitKmh,\n"
      "            massKg = body.mass, peakPS = car.SimulatedPeakPowerPS(false) };\n"
      "        report.vmaxes.Add(r);\n"
      "        yield return ResetCar(1f);\n"
      "        float t0 = Time.fixedTime, best = 0f, bestAt = 0f, distance = 0f;\n"
      "        var history = new List<KeyValuePair<float, float>>(); string lastGear = car.GearLabel;\n"
      "        while (true)\n"
      "        {\n"
      "            if (car.CurrentHandlingMode != currentMode) car.SetHandlingMode(currentMode);\n"
      "            NeonInputBindings.SetValidationKeys(Approach(0f, true));\n"
      "            yield return new WaitForFixedUpdate();\n"
      "            float t = Time.fixedTime - t0, v = car.SpeedKmh;\n"
      "            distance += Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * Time.fixedDeltaTime;\n"
      "            if (r.t100 < 0f && v >= 100f) r.t100 = t;\n"
      "            if (r.t200 < 0f && v >= 200f) r.t200 = t;\n"
      "            if (r.t300 < 0f && v >= 300f) r.t300 = t;\n"
      "            if (r.t400 < 0f && v >= 400f) r.t400 = t;\n"
      "            if (v > best) { best = v; bestAt = t; }\n"
      "            if (car.IsRevLimiterActive) r.limiterHit = true;\n"
      "            if (car.GearLabel != lastGear) { lastGear = car.GearLabel; r.shifts += lastGear + \"@\" + Mathf.RoundToInt(v) + \"/\" + Mathf.RoundToInt(car.EngineRpm) + \" \"; }\n"
      "            history.Add(new KeyValuePair<float, float>(t, v));\n"
      "            while (history.Count > 0 && history[0].Key < t - 6f) history.RemoveAt(0);\n"
      "            Progress();\n"
      "            if (t > 12f && history.Count > 0 && v - history[0].Value < .4f) { r.stopReason = \"flat\"; break; }\n"
      "            if (distance > 9800f) { r.stopReason = \"pad end\"; break; }\n"
      "            if (t > 150f) { r.stopReason = \"timeout\"; break; }\n"
      "        }\n"
      "        r.vmaxKmh = best; r.vmaxAtS = bestAt; r.distanceM = distance;\n"
      "        r.endGear = car.GearLabel; r.endRpm = car.EngineRpm; r.redlineRpm = car.MaxEngineRpm;\n"
      "        r.completed = true;\n"
      "        NeonInputBindings.SetValidationKeys(KeyCode.S);\n"
      "        float until = Time.fixedTime + 25f;\n"
      "        while (car.SpeedKmh > 2f && Time.fixedTime < until) yield return new WaitForFixedUpdate();\n"
      "        NeonInputBindings.SetValidationKeys();\n"
      "        Debug.Log(\"STEERLAB VMAX \" + JsonUtility.ToJson(r));\n"
      "    }\n"
      "\n"
      "    IEnumerator BrakeTest(float target)\n")
h.save()
print("harness vmax ok")
