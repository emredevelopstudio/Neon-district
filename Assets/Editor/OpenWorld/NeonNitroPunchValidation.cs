#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Focused real-physics thrust and shutoff checks. Road acceleration remains
// covered by NeonNitroAccelerationValidation.RunPowertrainComparison.
[InitializeOnLoad]
public static class NeonNitroPunchValidation
{
    private const string Flag = "NeonNitroPunchValidation.Running";
    static NeonNitroPunchValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(Flag, true);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        SessionState.SetBool(Flag, false);
        new GameObject("TEMP nitro punch validation").AddComponent<NeonNitroPunchValidationRunner>();
    }
}

public sealed class NeonNitroPunchValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const float StepSeconds = .01f;
    private static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Private).Invoke(obj, args);
    private static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Private).SetValue(obj, value);
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

    private sealed class Fixture
    {
        internal GameObject go;
        internal Rigidbody body;
        internal PrototypeCarController car;
        internal VehicleNitro nitro;
        internal VehicleTuning tuning;
    }

    private IEnumerator Start()
    {
        yield return null;
        int exitCode = 0;
        SimulationMode previousMode = Physics.simulationMode;
        float previousStep = Time.fixedDeltaTime;
        try
        {
            Physics.simulationMode = SimulationMode.Script;
            Time.fixedDeltaTime = StepSeconds;
            ValidateSupply();
            Validate();
            Debug.Log("NEON NITRO PUNCH PASS: bottle durations and delayed recharge, real grounded WheelCollider contacts, immediate mass-independent thrust, upgrade scaling, release/brake/neutral/reverse/engine-off and airborne shutoff; passive wheels isolate thrust, road acceleration tested separately");
        }
        catch (Exception e) { Debug.LogError("NEON NITRO PUNCH FAIL: " + e); exitCode = 1; }
        finally
        {
            Physics.simulationMode = previousMode;
            Time.fixedDeltaTime = previousStep;
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }
        EditorApplication.Exit(exitCode);
    }

    private static Fixture Create(float x, float mass)
    {
        var f = new Fixture { go = new GameObject("TEMP passive wheel thrust fixture") };
        f.go.transform.position = new Vector3(x, .55f, 0f);
        f.body = f.go.AddComponent<Rigidbody>();
        f.body.mass = mass;
        f.body.constraints = RigidbodyConstraints.FreezeRotation;
        f.car = f.go.AddComponent<PrototypeCarController>(); f.car.enabled = false;
        f.nitro = f.go.GetComponent<VehicleNitro>(); f.nitro.enabled = false;
        f.tuning = f.go.GetComponent<VehicleTuning>(); f.tuning.enabled = false;
        f.go.GetComponent<VehicleAssistSystem>().SetMode(VehicleAssistSystem.DriveMode.Off);
        f.car.wheels = new PrototypeCarController.Wheel[4];
        for (int i = 0; i < 4; i++)
        {
            var wheel = new GameObject("TEMP passive contact wheel");
            wheel.transform.SetParent(f.go.transform, false);
            wheel.transform.localPosition = new Vector3(i % 2 == 0 ? -.8f : .8f, 0f, i < 2 ? 1.3f : -1.3f);
            var collider = wheel.AddComponent<WheelCollider>();
            collider.radius = .35f; collider.suspensionDistance = .25f;
            collider.suspensionSpring = new JointSpring { spring = 35000f, damper = 4500f, targetPosition = .5f };
            // Passive wheels keep engine torque out of the comparison while
            // real suspension/contact physics still governs the ground gate.
            f.car.wheels[i] = new PrototypeCarController.Wheel { collider = collider, driven = false };
        }
        Set(f.tuning, "nitroVehicleId", "bmw"); Set(f.tuning, "vehicleNitroLevel", 0);
        Set(f.tuning, "gearCountVehicleId", "bmw"); Set(f.tuning, "gearCount", 6);
        return f;
    }

    private static void Configure(Fixture f, string gate, int level)
    {
        f.car.EngineRunning = gate != "engineOff";
        Set(f.car, "manualTransmission", true); Set(f.car, "displayGear", gate == "neutral" ? 0 : 1);
        Set(f.car, "displayReverse", gate == "reverse"); Set(f.car, "shiftTimeRemaining", 0f);
        Set(f.car, "launchClutchArmed", false); Set(f.car, "throttle", 1f); Set(f.car, "driveInput", 1f);
        Set(f.car, "steering", 0f); Set(f.car, "braking", gate == "brake"); Set(f.car, "handbraking", false);
        Set(f.nitro, "charge", 1f); Set(f.nitro, "mustRelease", false);
        Set(f.tuning, "vehicleNitroLevel", level);
    }

    private static int Contacts(Fixture f)
    {
        int count = 0;
        foreach (var w in f.car.wheels) if (w.collider.GetGroundHit(out _)) count++;
        return count;
    }

    private static void ValidateSupply()
    {
        Fixture f = Create(0f, 1500f);
        try
        {
            float[] durations = { 8f, 12f, 16f, 20f };
            Check(Mathf.Approximately(f.nitro.rechargeDelay, 2f), "unexpected recharge delay");
            for (int level = 0; level < durations.Length; level++)
            {
                Configure(f, "grounded", level);
                Set(f.nitro, "rechargeDelayRemaining", 0f);
                Call(f.nitro, "UpdateBoost", true, 1f);
                Check(f.nitro.IsBoosting && Mathf.Abs(f.nitro.Charge01 - (1f - 1f / durations[level])) < .0001f,
                    "incorrect consumption for nitro level " + level);
                Call(f.nitro, "UpdateBoost", true, durations[level]);
                Check(!f.nitro.IsBoosting && f.nitro.Charge01 == 0f, "bottle failed to empty");
                Call(f.nitro, "UpdateBoost", true, .5f);
                Check(!f.nitro.IsBoosting && f.nitro.Charge01 == 0f, "empty held bottle restarted");
                Call(f.nitro, "UpdateBoost", false, 1f);
                Check(f.nitro.Charge01 == 0f, "recharged during cooldown");
                Call(f.nitro, "UpdateBoost", false, .5f);
                Check(f.nitro.Charge01 == 0f, "recharged before cooldown ended");
                Call(f.nitro, "UpdateBoost", false, .35f);
                Check(Mathf.Abs(f.nitro.Charge01 - .01f) < .0001f, "recharge did not begin after cooldown");
            }

            Configure(f, "grounded", 0);
            Call(f.nitro, "UpdateBoost", true, 1f);
            var saved = f.nitro.CaptureState();
            Call(f.nitro, "UpdateBoost", false, 1f);
            f.nitro.RestoreState(saved);
            float restoredCharge = f.nitro.Charge01;
            Call(f.nitro, "UpdateBoost", false, 1f);
            Check(f.nitro.Charge01 == restoredCharge, "restoring nitro state lost the recharge delay");
            Call(f.nitro, "UpdateBoost", true, .1f);
            Check(f.nitro.IsBoosting, "remaining nitro could not be used during the recharge delay");
            float afterReuse = f.nitro.Charge01;
            Call(f.nitro, "UpdateBoost", false, 1f);
            Check(f.nitro.Charge01 == afterReuse, "using nitro again did not restart the recharge delay");
            Configure(f, "grounded", 0);
            f.body.linearVelocity = Vector3.forward * ((f.car.EffectiveElectronicSpeedLimitKmh + 1f) / 3.6f);
            float beforeLimit = f.nitro.Charge01;
            Call(f.nitro, "UpdateBoost", true, 1f);
            Check(!f.nitro.IsBoosting && f.nitro.Charge01 == beforeLimit, "nitro consumed charge above the speed limit");
        }
        finally { DestroyImmediate(f.go); }
    }

    private static float Compare(string gate, int level, float mass)
    {
        Fixture normal = Create(-3f, mass), boosted = Create(3f, mass);
        try
        {
            // Settle real suspension first; no velocity is injected during
            // either measured interval below.
            for (int i = 0; i < 250; i++) Physics.Simulate(StepSeconds);
            Check(Contacts(normal) == 4 && Contacts(boosted) == 4, gate + ": suspension did not settle on all wheels");
            Configure(normal, gate, level); Configure(boosted, gate, level);
            if (gate == "airborne")
            {
                normal.body.position += Vector3.up * 12f;
                boosted.body.position += Vector3.up * 12f;
            }
            normal.body.linearVelocity = boosted.body.linearVelocity = Vector3.forward * (60f / 3.6f);
            normal.body.angularVelocity = boosted.body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            if (gate == "airborne") Physics.Simulate(StepSeconds);
            Check(gate != "airborne" || (Contacts(normal) == 0 && Contacts(boosted) == 0), "airborne fixture retained contact");
            float startNormal = normal.body.linearVelocity.z, startBoosted = boosted.body.linearVelocity.z;
            bool held = gate != "release";
            for (int i = 0; i < 20; i++)
            {
                Call(normal.nitro, "UpdateBoost", false, StepSeconds);
                Call(boosted.nitro, "UpdateBoost", held, StepSeconds);
                Call(normal.car, "FixedUpdate"); Call(boosted.car, "FixedUpdate");
                Physics.Simulate(StepSeconds);
            }
            float extraMps = (boosted.body.linearVelocity.z - startBoosted) - (normal.body.linearVelocity.z - startNormal);
            if (gate == "grounded")
            {
                Check(boosted.nitro.IsBoosting && Contacts(boosted) >= 3, "grounded boost did not remain engaged and contacting");
                float expected = (8f + 1.8f * level) * .2f;
                Check(extraMps > expected * .90f && extraMps < expected * 1.08f,
                    "grounded kick missing or unexpected: level=" + level + " mass=" + mass + " extra=" + extraMps);
                Call(boosted.nitro, "UpdateBoost", false, StepSeconds);
                Check(!boosted.nitro.IsBoosting && boosted.nitro.AccelerationBonus == 0f, "release retained thrust request");
            }
            else Check(Mathf.Abs(extraMps) < .035f, gate + ": extra nitro acceleration escaped shutoff: " + extraMps);
            Debug.Log("NITRO PUNCH PHYSICS gate=" + gate + " level=" + level + " mass=" + mass + " extraDeltaMps=" + extraMps.ToString("F3"));
            return extraMps;
        }
        finally { DestroyImmediate(normal.go); DestroyImmediate(boosted.go); }
    }

    private static void Validate()
    {
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "TEMP nitro validation road";
        floor.transform.position = new Vector3(0f, -.25f, 0f);
        floor.transform.localScale = new Vector3(100f, .5f, 100f);
        try
        {
            float standard = Compare("grounded", 0, 1500f);
            float upgrade = Compare("grounded", 3, 1500f);
            Check(upgrade > standard * 1.5f, "top nitro upgrade did not strengthen the immediate kick");
            float heavy = Compare("grounded", 0, 2100f);
            Check(Mathf.Abs(heavy - standard) < .08f, "vehicle mass masked nitro acceleration");
            foreach (string gate in new[] { "release", "brake", "neutral", "reverse", "engineOff", "airborne" }) Compare(gate, 0, 1500f);
        }
        finally { DestroyImmediate(floor); }
    }
}
#endif
