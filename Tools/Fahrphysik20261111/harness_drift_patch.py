import io, os, sys
from patchlib import Patch

# Replaces the drift test of NeonSteerBrakeLab.cs with the three-kind version.
path = sys.argv[1]
here = os.path.dirname(os.path.abspath(__file__))
h = Patch(path)
start = h.s.index("    // RWD power-oversteer drift with ESP/TCS OFF")
end = h.s.index("    static float Avg(List<Sample> list")
nl = "\r\n" if "\r\n" in h.s else "\n"
body = io.open(os.path.join(here, "DriftTest.cs.txt"), encoding="utf-8").read().replace("\r\n", "\n").replace("\n", nl)
h.s = h.s[:start] + body + h.s[end:]
h.rep("        public string id, mode;\n        public float targetKmh, entryKmh, maxAngleDeg, meanHoldAngleDeg, driftWindowS, recoverS = -1f, minSpeedKmh, initiatedAtS = -1f, holdEndKmh, longestWindowS;",
      "        public string id, mode, kind;\n        public float targetKmh, entryKmh, maxAngleDeg, meanHoldAngleDeg, driftWindowS, recoverS = -1f, minSpeedKmh, initiatedAtS = -1f, holdEndKmh, longestWindowS;\n"
      "        public float holdSeconds, peakRearSlip, transitionS = -1f, oppositeWindowS, oppositeMeanAngleDeg, oppositeMaxAngleDeg;")
h.rep('                if (tests.Contains("drift") && car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Rwd)\n'
      "                    foreach (float speed in driftSpeeds) yield return DriftTest(speed);",
      '                if (car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Rwd)\n'
      '                    foreach (string kind in new[] { "drift", "power", "transition", "pad", "padtrans" })\n'
      '                        if (Array.IndexOf(tests.Split(\',\'), kind == "power" ? "powerdrift" : kind) >= 0)\n'
      "                            foreach (float speed in driftSpeeds) yield return DriftTest(speed, kind);")
h.rep("""    float? analogSteer;
    FieldInfo steeringField;
    void LateUpdate()
    {
        if (!analogSteer.HasValue || car == null) return;
        if (steeringField == null) steeringField = typeof(PrototypeCarController).GetField("steering", Private);
        steeringField?.SetValue(car, Mathf.Clamp(analogSteer.Value, -1f, 1f));
    }""", """    float? analogSteer, analogThrottle;
    FieldInfo steeringField, throttleField;
    void LateUpdate()
    {
        if (car == null) return;
        if (steeringField == null) steeringField = typeof(PrototypeCarController).GetField("steering", Private);
        if (throttleField == null) throttleField = typeof(PrototypeCarController).GetField("throttle", Private);
        if (analogSteer.HasValue) steeringField?.SetValue(car, Mathf.Clamp(analogSteer.Value, -1f, 1f));
        if (analogThrottle.HasValue) throttleField?.SetValue(car, Mathf.Clamp01(analogThrottle.Value));
    }""")
h.rep("""        car.EngineRunning = true;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;""", """        car.EngineRunning = true;
        if (Arg("-lab-esp", "on") == "off") assist.SetAssists(false, false);
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;""")
h.save()
print("harness ok")
