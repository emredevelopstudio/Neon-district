#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Batch mode without -quit: -executeMethod NeonTyreEffectsValidation.Run
// Uses the existing open-world road, car and WheelColliders. No save data is
// written: the project's Editor-only PlayerPrefs isolation must be available.
[InitializeOnLoad]
public static class NeonTyreEffectsValidation
{
    private const string Running = "NeonTyreEffectsValidation.Running";
    static NeonTyreEffectsValidation() { EditorApplication.playModeStateChanged += OnPlayMode; }

    public static void Run()
    {
        try
        {
            foreach (Type type in typeof(NeonTyreEffectsValidation).Assembly.GetTypes())
            {
                if (type == typeof(NeonTyreEffectsValidation) || !Attribute.IsDefined(type, typeof(InitializeOnLoadAttribute))) continue;
                foreach (string name in new[] { "Flag", "Running", "RunningKey" })
                {
                    var field = type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (field == null || !field.IsLiteral || field.FieldType != typeof(string)) continue;
                    if (SessionState.GetBool((string)field.GetRawConstantValue(), false))
                        throw new InvalidOperationException("Another validation is pending: " + type.Name);
                }
            }
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("An open scene has unsaved changes.");
            foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
            {
                string normalized = path.Replace('\\', '/');
                if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
                string source = File.ReadAllText(path);
                if (!Regex.IsMatch(source, @"\bPlayerPrefs\s*\.")) continue;
                if (source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !source.Contains("UnityEngine.PlayerPrefs")) continue;
                throw new InvalidOperationException("Unisolated runtime PlayerPrefs use in " + path);
            }
            NeonEditorTestPlayerPrefs.ClearMemory();
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Running, true);
            EditorApplication.isPlaying = true;
        }
        catch (Exception e)
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
            Debug.LogError("TYRE EFFECTS NOT RUN: " + e.Message);
            EditorApplication.Exit(1);
        }
    }

    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Running, false))
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
        }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
        new GameObject("Tyre effects validation (temporary)").AddComponent<NeonTyreEffectsValidationRunner>();
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonTyreEffectsValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private PrototypeCarController car;
    private Rigidbody body;
    private ParticleSystem smoke;
    private NeonDrivingSound drivingSound;
    private NeonTyreMarkWorld marks;
    private FieldInfo throttle, steering, brake, handbrake;
    private int phase, contacts, slipContacts, brakeSlipContacts, peakParticles, brakePeakParticles, maxMarks;
    private float phaseStart, maxSlip, maxSpeed, peakWind, peakRolling, peakBrakeAudio;
    private double wallStart;
    private bool done;

    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        var effects = car != null ? car.GetComponent<NeonTyreEffects>() : null;
        drivingSound = car != null ? car.GetComponent<NeonDrivingSound>() : null;
        Transform smokePool = effects != null ? effects.transform.Find("Tyre smoke pool") : null;
        smoke = smokePool != null ? smokePool.GetComponent<ParticleSystem>() : null;
        marks = FindFirstObjectByType<NeonTyreMarkWorld>();
        var type = typeof(PrototypeCarController);
        throttle = type.GetField("throttle", Private); steering = type.GetField("steering", Private);
        brake = type.GetField("braking", Private); handbrake = type.GetField("handbraking", Private);
        if (car == null || body == null || effects == null || smoke == null || marks == null || drivingSound == null ||
            throttle == null || steering == null || brake == null || handbrake == null)
        { Finish(false, "vehicle, effects, or control fields unavailable"); return; }
        if (!HasSignal(drivingSound.WindSource) || !HasSignal(drivingSound.RollingSource) ||
            !HasSignal(drivingSound.TyreSource) || !HasSignal(drivingSound.NitroSource) || !HasSignal(drivingSound.EngineSource))
        { Finish(false, "generated driving audio sources or non-silent clips unavailable"); return; }
        if (drivingSound.RollingSource.clip.name != "TyreRollRecorded" ||
            drivingSound.TyreSource.clip.name != "TyreSkidRecorded" ||
            !HasContinuousLoopBoundary(drivingSound.RollingSource.clip) ||
            !HasContinuousLoopBoundary(drivingSound.TyreSource.clip))
        { Finish(false, "recorded tyre clips missing or loop boundary discontinuous"); return; }
        float Signal(float forward,float side,float scrub,float lateral,float rolling,bool driven,bool braking,float motor) =>
            NeonTyreEffects.FrictionResponse(forward,side,scrub,lateral,rolling,driven,braking,motor);
        float idle=Signal(1.8f,0f,0f,0f,0f,true,false,0f);
        float gentleLaunch=Signal(.1f,.1f,.2f,.1f,5f,true,false,500f);
        float gentleBrake=Signal(.3f,.1f,.3f,.1f,16f,true,true,0f);
        float serviceLock=Signal(1f,.1f,16f,0f,16f,false,true,0f);
        float handbrakeLock=Signal(1.6f,.1f,20f,0f,20f,true,true,0f);
        float slide=Signal(0f,.9f,0f,4f,16f,false,false,0f);
        float burnout=Signal(1.6f,0f,10f,0f,0f,true,false,500f);
        float coastingBurnout=Signal(1.6f,0f,10f,0f,0f,true,false,0f);
        if(idle>.001f||gentleLaunch>.001f||gentleBrake>.001f||serviceLock<=0f||handbrakeLock<=serviceLock||
            slide<=0f||burnout<=0f||Mathf.Abs(burnout-coastingBurnout)>.0001f||
            Mathf.Abs(slide-Signal(0f,-.9f,0f,4f,16f,false,false,0f))>.0001f)
        {Finish(false,"Actual scrub response: idle, rolling, braking, sliding or torque-cut continuity incorrect");return;}
        Debug.Log($"TYRE AUDIO RESPONSE idle={idle:F3} gentleLaunch={gentleLaunch:F3} gentleBrake={gentleBrake:F3} serviceLock={serviceLock:F3} handbrakeLock={handbrakeLock:F3} slide={slide:F3} burnout={burnout:F3} coastingBurnout={coastingBurnout:F3}");
        // Setup teleport only: after settling, movement is produced by the
        // existing controller and actual wheel forces on the existing road.
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, .8f, 200f);
        body.rotation = Quaternion.identity;
        Physics.SyncTransforms();
        car.EngineRunning = true;
        Time.timeScale = 2f;
        wallStart = Time.realtimeSinceStartupAsDouble;
        phaseStart = Time.time;
        Debug.Log("TYRE EFFECTS TEST: real scene/road, real WheelCollider contacts, scripted controls and one setup teleport; isolated Editor preferences");
    }

    private void LateUpdate()
    {
        if (done || body == null) return;
        if (phase == 0) SetInput(0f, 0f, true, false);
        else if (phase == 1)
        {
            float heading = Mathf.DeltaAngle(0f, body.rotation.eulerAngles.y);
            float turn = Mathf.Clamp(-.035f * body.position.x - .012f * heading - .015f * body.linearVelocity.x, -.35f, .35f);
            SetInput(1f, turn, false, false);
        }
        else SetInput(0f, 0f, false, true);
        if (body.position.y < -5f || Mathf.Abs(body.position.x) > 12f) Finish(false, "vehicle left the road at " + body.position);
        else if (drivingSound.RollingSource.pitch < .939f || drivingSound.RollingSource.pitch > 1.081f)
            Finish(false, "rolling pitch outside its smooth speed range");
        else if (Time.realtimeSinceStartupAsDouble - wallStart > 150) Finish(false, "wall-clock timeout");
    }

    private void FixedUpdate()
    {
        if (done || car == null) return;
        foreach (var wheel in car.wheels)
        {
            if (wheel?.collider == null || !wheel.collider.GetGroundHit(out WheelHit hit) || hit.force <= 1f) continue;
            contacts++;
            float slip = Mathf.Max(Mathf.Abs(hit.forwardSlip), Mathf.Abs(hit.sidewaysSlip));
            maxSlip = Mathf.Max(maxSlip, slip);
            if (slip > .38f) { slipContacts++; if (phase == 2) brakeSlipContacts++; }
        }
        maxSpeed = Mathf.Max(maxSpeed, car.SpeedKmh);
        int liveParticles = smoke.particleCount;
        peakParticles = Mathf.Max(peakParticles, liveParticles);
        if (phase == 0 && Time.time - phaseStart >= 3f)
        {
            if (contacts == 0) { Finish(false, "no grounded WheelCollider contact during settle"); return; }
            if (peakParticles != 0 || CountVisibleMarks() != 0 || drivingSound.TyreTarget > .001f)
            { Finish(false, "smoke, marks or tyre audio appeared while stationary"); return; }
            phase = 1; phaseStart = Time.time;
        }
        else if (phase == 1)
        {
            peakWind = Mathf.Max(peakWind, drivingSound.WindTarget);
            peakRolling = Mathf.Max(peakRolling, drivingSound.RollingTarget);
            if (car.SpeedKmh >= 55f) { phase = 2; phaseStart = Time.time; }
            else if (Time.time - phaseStart > 35f) { Finish(false, "vehicle did not reach braking speed"); return; }
        }
        else if (phase == 2)
        {
            maxMarks = Mathf.Max(maxMarks, CountVisibleMarks());
            brakePeakParticles = Mathf.Max(brakePeakParticles, liveParticles);
            peakBrakeAudio = Mathf.Max(peakBrakeAudio, drivingSound.TyreTarget);
            if (Time.time - phaseStart >= 3f)
            {
                if (brakeSlipContacts <= 0 || brakePeakParticles <= 0 || maxMarks <= 0 || peakWind <= .005f || peakRolling <= .005f || peakBrakeAudio <= .005f)
                { Finish(false, "missing slip, smoke, marks or generated audio response; wind=" + peakWind.ToString("F3") + ", rolling=" + peakRolling.ToString("F3") + ", tyre=" + peakBrakeAudio.ToString("F3")); return; }
                NeonDrivingSound.EnvironmentGain = NeonDrivingSound.TyreGain = 0f;
                phase = 3; phaseStart = Time.time;
            }
        }
        else if (phase == 3 && Time.time - phaseStart >= .2f)
            Finish(drivingSound.WindTarget <= .0001f && drivingSound.RollingTarget <= .0001f && drivingSound.TyreTarget <= .0001f,
                "contacts=" + contacts + ", brakeSlipContacts=" + brakeSlipContacts + ", peakBrakeParticles=" + brakePeakParticles +
                ", visibleMarkQuads=" + maxMarks + ", generated audio targets wind=" + peakWind.ToString("F3") +
                ", rolling=" + peakRolling.ToString("F3") + ", tyre=" + peakBrakeAudio.ToString("F3") + "; both gain controls muted");
    }

    private int CountVisibleMarks()
    {
        return marks != null ? marks.VisibleSegments : 0;
    }

    private static bool HasSignal(AudioSource source)
    {
        if (source == null || source.clip == null || source.clip.samples < 1024) return false;
        var samples = new float[1024];
        if (!source.clip.GetData(samples, 0)) return false;
        float energy = 0f;
        foreach (float sample in samples) energy += sample * sample;
        return energy > .01f;
    }

    private static bool HasContinuousLoopBoundary(AudioClip clip)
    {
        if (clip == null || clip.channels != 1 || clip.samples < 2) return false;
        var first = new float[1]; var last = new float[1];
        return clip.GetData(first, 0) && clip.GetData(last, clip.samples - 1) && Mathf.Abs(first[0] - last[0]) < .01f;
    }

    private void SetInput(float gas, float turn, bool serviceBrake, bool parkBrake)
    {
        throttle.SetValue(car, gas); steering.SetValue(car, turn);
        brake.SetValue(car, serviceBrake); handbrake.SetValue(car, parkBrake);
    }

    private void Finish(bool pass, string detail)
    {
        if (done) return;
        done = true;
        Time.timeScale = 1f;
        NeonDrivingSound.EnvironmentGain = NeonDrivingSound.TyreGain = 1f;
        string suffix = "; headless scripted-input contact and audio-state test, not a visual, keyboard, audible, drift handling or performance test";
        if (pass) Debug.Log("TYRE EFFECTS PASS: " + detail + suffix);
        else Debug.LogError("TYRE EFFECTS FAIL: " + detail + suffix);
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
