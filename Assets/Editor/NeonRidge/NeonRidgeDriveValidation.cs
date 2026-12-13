#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonRidgeDriveValidation
{
    private const string Flag = "NeonRidgeDriveValidation.Active";
    public const string RaceFlag = "NeonRidgeDriveValidation.Race";
    static NeonRidgeDriveValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run() { SessionState.SetBool(RaceFlag, false); Prepare(); }
    public static void RunRace() { SessionState.SetBool(RaceFlag, true); Prepare(); }
    private static void Prepare()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true); SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Ridge actual drive validation").AddComponent<NeonRidgeDriveValidationRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup() { Time.timeScale = 1; SessionState.SetBool(Flag, false); SessionState.SetBool(RaceFlag, false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory(); }
}
[DefaultExecutionOrder(10000)]
public sealed class NeonRidgeDriveValidationRunner : MonoBehaviour
{
    private PrototypeCarController car;
    private Rigidbody body;
    private NeonRidgeSession session;
    private NeonRidgeCircuit circuit;
    private FieldInfo throttle, steering, braking, handbrake, timingField;
    private int previousIndex = -1, progress, grounded, steps;
    private float maxDeviation, maxSpeed;
    private double startWall, nextLog;
    private bool ready, done, timedRace;
    private Vector3 originalPosition;
    private string originalVehicle;
    private void Start()
    {
        try
        {
            Time.timeScale = 3f; car = FindFirstObjectByType<PrototypeCarController>(); body = car.GetComponent<Rigidbody>(); session = car.GetComponent<NeonRidgeSession>();
            timedRace = SessionState.GetBool(NeonRidgeDriveValidation.RaceFlag, false);
            body.position=NeonRidgeEntrance.Center+Vector3.up*.8f; body.linearVelocity=Vector3.zero; Physics.SyncTransforms();
            originalPosition = body.position; originalVehicle = car.GetComponent<VillaVehicleSelection>().ActiveVehicleId;
            if (!session.OpenEntrance()) throw new Exception("entrance");
            var sf = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(NeonRidgeSession).GetField("mode", sf).SetValue(session, timedRace ? NeonRidgeTiming.RaceMode.TimedRace : NeonRidgeTiming.RaceMode.TimeAttack);
            if (timedRace)
            {
                typeof(NeonRidgeSession).GetField("laps", sf).SetValue(session, 1);
                typeof(NeonRidgeSession).GetField("selectedId", sf).SetValue(session, "c63_coupe");
            }
            if (!session.StartRace()) throw new Exception("start");
            circuit = FindFirstObjectByType<NeonRidgeCircuit>();
            var type = typeof(PrototypeCarController); throttle = type.GetField("throttle", sf); steering = type.GetField("steering", sf); braking = type.GetField("braking", sf); handbrake = type.GetField("handbraking", sf);
            timingField = typeof(NeonRidgeSession).GetField("timing", sf);
            if (circuit == null || throttle == null || steering == null || braking == null || handbrake == null || timingField == null) throw new Exception("missing components");
            startWall = Time.realtimeSinceStartupAsDouble; ready = true;
        }
        catch (Exception e) { Finish(false, e.ToString()); }
    }
    private void LateUpdate()
    {
        if (!ready || done) return;
        try
        {
            // The result screen intentionally freezes the body; inspect it
            // before the countdown/frozen-body early return.
            var completed = (NeonRidgeTiming)timingField.GetValue(session);
            if (timedRace && completed != null && completed.Finished)
            {
                string key = NeonRidgeSession.RecordPrefix + "c63_coupe.race.1";
                if (!completed.RaceValid || NeonEditorTestPlayerPrefs.GetInt(key, 0) <= 0)
                { Finish(false, "race did not save a valid result"); return; }
                if (!session.Leave() || car.GetComponent<VillaVehicleSelection>().ActiveVehicleId != originalVehicle || Vector3.Distance(body.position,originalPosition) > .05f)
                { Finish(false, "world vehicle or position not restored"); return; }
                Finish(true, "one-lap race finished, record saved, original vehicle and world position restored"); return;
            }
            if (body.constraints == RigidbodyConstraints.FreezeAll) return;
            Vector3 p = body.position;
            int closest = 0; float best = float.PositiveInfinity;
            for (int i = 0; i < NeonRidgeCircuit.Samples; i++)
            {
                Vector3 d = circuit.Point(i) - p; d.y = 0; if (d.sqrMagnitude < best) { best = d.sqrMagnitude; closest = i; }
            }
            float deviation = Mathf.Sqrt(best); maxDeviation = Mathf.Max(maxDeviation, deviation); maxSpeed = Mathf.Max(maxSpeed, car.SpeedKmh);
            if (previousIndex >= 0)
            {
                int delta = closest - previousIndex;
                if (delta < -NeonRidgeCircuit.Samples/2) delta += NeonRidgeCircuit.Samples;
                if (delta > NeonRidgeCircuit.Samples/2) delta -= NeonRidgeCircuit.Samples;
                progress += delta;
            }
            previousIndex = closest;
            Vector3 target = circuit.Point(closest + 6); Vector3 dpos = target - p; dpos.y = 0;
            float heading = Mathf.Atan2(dpos.x, dpos.z) * Mathf.Rad2Deg;
            float alpha = Mathf.DeltaAngle(body.rotation.eulerAngles.y, heading) * Mathf.Deg2Rad;
            float wheelAngle = Mathf.Atan2(2f * 2.7f * Mathf.Sin(alpha), Mathf.Max(1, dpos.magnitude)) * Mathf.Rad2Deg;
            float limit = car.maximumSteeringAngle / (1f + .00012f * car.SpeedKmh * car.SpeedKmh);
            throttle.SetValue(car, car.SpeedKmh < 48f ? .6f : 0f);
            steering.SetValue(car, Mathf.Clamp(wheelAngle / Mathf.Max(1, limit), -.8f, .8f));
            braking.SetValue(car, car.SpeedKmh > 55f); handbrake.SetValue(car, false);
            var timing = (NeonRidgeTiming)timingField.GetValue(session);
            if (Time.realtimeSinceStartupAsDouble >= nextLog)
            {
                nextLog = Time.realtimeSinceStartupAsDouble + 15;
                Debug.Log($"NEON RIDGE DRIVE progress={progress}/{NeonRidgeCircuit.Samples} speed={car.SpeedKmh:F1} deviation={deviation:F2} lap={(timing != null ? timing.LapsCompleted : -1)}");
            }
            if (p.y < 2400f || deviation > 9f) Finish(false, "left road or fell");
            else if (timing != null && timing.LapsCompleted >= 1)
            {
                if (timedRace)
                {
                    string key = NeonRidgeSession.RecordPrefix + "c63_coupe.race.1";
                    if (!timing.Finished || !timing.RaceValid || NeonEditorTestPlayerPrefs.GetInt(key, 0) <= 0)
                    { Finish(false, "race did not finish with a saved valid result"); return; }
                    if (!session.Leave() || car.GetComponent<VillaVehicleSelection>().ActiveVehicleId != originalVehicle || Vector3.Distance(body.position,originalPosition) > .05f)
                    { Finish(false, "world vehicle or position not restored"); return; }
                    Finish(true, "one-lap race finished, record saved, original vehicle and world position restored");
                }
                else Finish(true, "valid timed lap with wheel physics");
            }
            else if (Time.realtimeSinceStartupAsDouble - startWall > 300) Finish(false, "timeout");
        }
        catch (Exception e) { Finish(false, e.ToString()); }
    }
    private void FixedUpdate()
    {
        if (!ready || done) return; steps++;
        foreach (var wheel in car.wheels) if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) { grounded++; break; }
    }
    private void Finish(bool pass, string reason)
    {
        if (done) return; done = true;
        Debug.Log($"NEON RIDGE DRIVE {(pass ? "PASS" : "FAIL")} {reason}; samples={progress}; maxDeviation={maxDeviation:F2}m; maxSpeed={maxSpeed:F1}; grounded={grounded}/{steps}; automated input, no keyboard test");
        NeonRidgeDriveValidation.Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
