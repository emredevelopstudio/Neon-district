#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

/// <summary>Actual F82/WheelCollider drives against runtime-only controlled fixtures.
/// Run in the existing project, batch mode, without -quit. Never builds or saves scenes.</summary>
[InitializeOnLoad]
public static class NeonEnvironmentValidation
{
    internal const string Flag = "NeonEnvironmentValidation.Running";
    private const string Started = "NeonEnvironmentValidation.Started";
    static NeonEnvironmentValidation()
    {
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.update += Watchdog;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void MuteValidationAudio()
    {
        if(!SessionState.GetBool(Flag,false)&&!SessionState.GetBool(NeonEnvironmentStreamingValidation.Flag,false))return;
        // Process-local silence covers FMOD as well as Unity; never persist volume preferences.
        AudioListener.pause=true;
        var result=FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out var output);
        if(result!=FMOD.RESULT.OK||output.setMute(true)!=FMOD.RESULT.OK)
            throw new InvalidOperationException("Environment validation could not mute FMOD output.");
        Debug.Log("ENVIRONMENT TEST AUDIO muted Unity and FMOD for this validation process");
    }
    public static void Run()
    {
        NeonPhase5AIsolatedPrefs.Begin(Flag);
        try
        {
            SessionState.SetFloat(Started, (float)EditorApplication.timeSinceStartup);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch { NeonPhase5AIsolatedPrefs.End(Flag); throw; }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP environment drive validation").AddComponent<NeonEnvironmentValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    private static void Watchdog()
    {
        if (!SessionState.GetBool(Flag, false) || SessionState.GetBool(Flag + ".Complete", false)) return;
        if (EditorApplication.timeSinceStartup - SessionState.GetFloat(Started, 0) < 480) return;
        Debug.LogError("ENVIRONMENT DRIVE FAIL: 480-second Editor watchdog");
        if (EditorApplication.isPlaying) NeonPhase5AIsolatedPrefs.Complete(Flag, false);
        else { NeonPhase5AIsolatedPrefs.End(Flag); EditorApplication.Exit(1); }
    }
}

[DefaultExecutionOrder(-450)]
public sealed class NeonEnvironmentValidationRunner : MonoBehaviour
{
    private const float PadY = 500f;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private readonly string[] names = { "sign_30", "signal_80", "lamp_120", "tree_100", "barriers_150", "weak_signal_3", "bin_30" };
    private readonly float[] speeds = { 30f, 80f, 120f, 100f, 150f, 3f, 30f };
    private readonly NeonEnvironmentProp.Kind[] kinds = { NeonEnvironmentProp.Kind.Sign, NeonEnvironmentProp.Kind.Signal,
        NeonEnvironmentProp.Kind.Lamp, NeonEnvironmentProp.Kind.Solid, NeonEnvironmentProp.Kind.Barrier,
        NeonEnvironmentProp.Kind.Signal, NeonEnvironmentProp.Kind.Bin };
    private readonly Dictionary<NeonEnvironmentProp.Kind, NeonEnvironmentProp> templates = new Dictionary<NeonEnvironmentProp.Kind, NeonEnvironmentProp>();
    private readonly List<NeonEnvironmentProp> targets = new List<NeonEnvironmentProp>();
    private readonly HashSet<NeonEnvironmentProp> touched = new HashSet<NeonEnvironmentProp>();
    private readonly List<Material> ownedMaterials = new List<Material>();
    private PrototypeCarController car;
    private Rigidbody body;
    private FieldInfo throttle, steering, braking, handbraking;
    private GameObject pad, fixtureRoot;
    private StreamWriter csv;
    private int test, lastTest, stage, passedCases, completedCases, peakBodies, frameCount;
    private float stageTime, testTime, preStepSpeed, impactTime, impactSpeed, speed01, speed05, maxTilt, maxY, airborne, maxAirborne, gas;
    private float maxFrameMs, totalFrameMs, maxPropTilt, signedAtMaxTilt, signedAt45;
    private long initialMemory, peakMemory;
    private Vector3 targetStart;
    private bool ready, done, allPass = true, impacted, screenshot, integrationPass;
    private double wallStarted;
    private Material fixtureMaterial;
    private BoxCollider solidTemplate;
    private int debrisSupportSteps;private float maximumSuspensionForce;
    private string output;

    private IEnumerator Start()
    {
        yield return null;
        yield return null;
        yield return new WaitForSecondsRealtime(3f);
        try { Setup(); }
        catch (Exception ex) { Finish(false, "setup: " + ex); }
    }
    private void Setup()
    {
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("Save isolation absent");
        car = FindFirstObjectByType<PrototypeCarController>();
        if (car == null) throw new InvalidOperationException("Original vehicle missing");
        body = car.GetComponent<Rigidbody>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        var select = typeof(VillaVehicleSelection).GetMethod("ApplyModel", Private);
        if (body == null || selection == null || select == null || !(bool)select.Invoke(selection, new object[] { "bmw_m4_f82" }))
            throw new InvalidOperationException("F82 selection failed");
        if (selection.ActiveVehicleId != "bmw_m4_f82" || car.wheels == null || car.wheels.Length != 4)
            throw new InvalidOperationException("F82 or its original four WheelColliders missing");
        if (car.GetComponent<NeonEnvironmentVehicle>() == null) throw new InvalidOperationException("Runtime environment vehicle integration absent");
        throttle = typeof(PrototypeCarController).GetField("throttle", Private);
        steering = typeof(PrototypeCarController).GetField("steering", Private);
        braking = typeof(PrototypeCarController).GetField("braking", Private);
        handbraking = typeof(PrototypeCarController).GetField("handbraking", Private);
        if (throttle == null || steering == null || braking == null || handbraking == null) throw new InvalidOperationException("Controller input fields unavailable");
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        if (pause != null && NeonPauseMenu.IsPaused) pause.enabled = false;
        var probe = car.gameObject.AddComponent<NeonEnvironmentContactProbe>();
        probe.runner = this;
        Time.timeScale = 1f;
        car.EngineRunning = true;
        string[] args = Environment.GetCommandLineArgs();
        int arg = Array.IndexOf(args, "-neon-environment-case");
        test = 0; lastTest = names.Length - 1;
        if (arg >= 0)
        {
            if (arg + 1 >= args.Length || !int.TryParse(args[arg + 1], out test) || test < 0 || test >= names.Length)
                throw new InvalidOperationException("-neon-environment-case needs an index 0..6");
            lastTest = test;
        }
        output = Path.GetFullPath(Path.Combine(Application.dataPath, "../Projektmaterial/EnvironmentPhysics-Drive" + (arg >= 0 ? "-Case" + test : "") + ".csv"));
        // Preserve prior measurements: use a timestamp suffix for an explicit rerun.
        if (File.Exists(output)) output = Path.Combine(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output) + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", C) + ".csv");
        csv = new StreamWriter(new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
        csv.WriteLine("case,t_s,stage,speed_kmh,impact_kmh,car_y_m,car_tilt_deg,grounded_wheels,prop_broken,prop_tilt_deg,prop_displacement_m,simulated_bodies,mass_kg");
        InspectWorld();
        CreatePad();
        initialMemory = peakMemory = Profiler.GetTotalAllocatedMemoryLong();
        wallStarted = Time.realtimeSinceStartupAsDouble;
        Application.logMessageReceived += Log;
        ready = true;
        Debug.Log("ENVIRONMENT DRIVE BEGIN actual F82, original controller and WheelColliders, stock isolated preferences, initial mass before deferred calibration=" + F(body.mass) +
            "kg; standing starts; no nonzero velocity or pose injection during driving; controlled runtime fixtures at y=500, source collider geometry copied where available, not a drive through the street scene; timescale=1; telemetry=" + output);
        BeginCase();
    }
    private void InspectWorld()
    {
        int lamps = 0, signals = 0, signs = 0, bins = 0, trees = 0;
        foreach (var p in NeonEnvironmentSystem.Props)
        {
            if (p == null || p.IsBroken) continue;
            if (!templates.ContainsKey(p.kind) && p.GetComponentsInChildren<BoxCollider>().Length > 0) templates.Add(p.kind, p);
            if (p.kind == NeonEnvironmentProp.Kind.Lamp) lamps++;
            if (p.kind == NeonEnvironmentProp.Kind.Signal) signals++;
            if (p.kind == NeonEnvironmentProp.Kind.Sign) signs++;
            if (p.kind == NeonEnvironmentProp.Kind.Bin) bins++;
        }
        foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
            if (c.name.StartsWith("Fixed ", StringComparison.Ordinal) && (c.name.Contains("tree") || c.name.Contains("trunk")))
            { trees++;if(c is BoxCollider box&&box.enabled&&box.bounds.size.y>2f&&(solidTemplate==null||box.bounds.size.x<solidTemplate.bounds.size.x))solidTemplate=box; }
        integrationPass = lamps > 0 && signals > 0 && signs > 0 && bins > 0 && trees > 0;
        Debug.Log("ENVIRONMENT WORLD INTEGRATION " + (integrationPass ? "PASS" : "FAIL") + " active registered lamps=" + lamps + " signals=" + signals + " signs=" + signs + " bins=" + bins + " fixedTreeColliders=" + trees + "; loaded chunks only");
    }
    private void CreatePad()
    {
        foreach (var c in Physics.OverlapBox(new Vector3(0, PadY, 1000), new Vector3(65, 12, 2005), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            if (!c.transform.IsChildOf(car.transform)) throw new InvalidOperationException("Temporary pad volume occupied by " + c.name);
        pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.name = "TEMP environment validation road";
        pad.transform.position = new Vector3(0, PadY - .5f, 1000);
        pad.transform.localScale = new Vector3(120, 1, 4000);
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader != null)
        {
            var road = new Material(shader) { color = new Color(.15f, .17f, .18f) };
            fixtureMaterial = new Material(shader) { color = new Color(.63f, .45f, .19f) };
            ownedMaterials.Add(road); ownedMaterials.Add(fixtureMaterial);
            pad.GetComponent<Renderer>().sharedMaterial = road;
        }
        Physics.SyncTransforms();
    }
    private void BeginCase()
    {
        if (fixtureRoot != null) { fixtureRoot.SetActive(false); Destroy(fixtureRoot); }
        targets.Clear(); touched.Clear();
        fixtureRoot = new GameObject("TEMP fixture " + names[test]);
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0, PadY + .8f, 0);
        body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        car.ClearDriverInput(); car.ResetDrivetrainForVehicleSelection(); car.EngineRunning = true;
        debrisSupportSteps=0;maximumSuspensionForce=0;
        gas = 0; stage = 0; stageTime = testTime = Time.fixedTime;
        impacted = screenshot = false; impactTime = impactSpeed = 0;
        speed01 = speed05 = -1; maxTilt = maxY = airborne = maxAirborne = maxPropTilt = signedAtMaxTilt = 0; signedAt45 = -2f;
        Physics.SyncTransforms();
        Debug.Log("ENVIRONMENT CASE BEGIN " + names[test] + " target=" + speeds[test] + "km/h");
    }
    private void FixedUpdate()
    {
        if (!ready || done) return;
        try
        {
            if (Time.fixedTime - testTime > 65f) { EndCase(false, "case timeout before completed collision"); return; }
            if (stage == 0)
            {
                gas = 0;
                if (Time.fixedTime - stageTime >= 2f && body.constraints != RigidbodyConstraints.FreezeAll)
                { stage = 1; stageTime = Time.fixedTime; }
            }
            else if (stage == 1)
            {
                gas = Mathf.Clamp01((speeds[test] - car.SpeedKmh) * .25f + .04f + speeds[test] * .0022f);
                if (targets.Count == 0 && car.SpeedKmh >= speeds[test] * .998f) SpawnTargets();
                if (!impacted && targets.Count > 0)
                    foreach (var p in targets) if (p != null && p.IsBroken) { Impact(p); break; }
                if (impacted) { stage = 2; stageTime = impactTime; gas = 0; }
            }
            else if (stage == 2)
            {
                gas = 0;
                float since = Time.fixedTime - impactTime;
                if (speed01 < 0 && since >= .1f) speed01 = car.SpeedKmh;
                if (speed05 < 0 && since >= .5f) speed05 = car.SpeedKmh;
                if (since >= 7f) { Assess(); return; }
            }
            int grounded = 0;
            foreach (var w in car.wheels) if (w != null && w.collider != null && w.collider.GetGroundHit(out var hit))
            {grounded++;maximumSuspensionForce=Mathf.Max(maximumSuspensionForce,hit.force);if(hit.collider!=null&&hit.collider.GetComponentInParent<NeonEnvironmentProp>()!=null)debrisSupportSteps++;}
            if (stage > 0)
            {
                float tilt = Vector3.Angle(car.transform.up, Vector3.up);
                maxTilt = Mathf.Max(maxTilt, tilt); maxY = Mathf.Max(maxY, body.position.y - PadY);
                if (grounded == 0) airborne += Time.fixedDeltaTime; else airborne = 0;
                maxAirborne = Mathf.Max(maxAirborne, airborne);
                peakBodies = Mathf.Max(peakBodies, NeonEnvironmentSystem.SimulatedCount);
                var p = targets.Count > 0 ? targets[0] : null;
                if (p != null)
                {
                    float propTilt = Vector3.Angle(p.transform.up, Vector3.up);
                    float signedFall = Vector3.Dot(p.transform.up, Vector3.forward);
                    if (propTilt > maxPropTilt) { maxPropTilt = propTilt; signedAtMaxTilt = signedFall; }
                    if (signedAt45 < -1f && propTilt >= 45f) signedAt45 = signedFall;
                }
                csv.WriteLine(names[test] + "," + F(Time.fixedTime - testTime) + "," + stage + "," + F(car.SpeedKmh) + "," + F(impactSpeed) + "," + F(body.position.y) + "," + F(tilt) + "," + grounded + "," +
                    (p != null && p.IsBroken ? "1" : "0") + "," + F(p != null ? Vector3.Angle(p.transform.up, Vector3.up) : 0) + "," + F(p != null ? Vector3.Distance(p.transform.position, targetStart) : 0) + "," + NeonEnvironmentSystem.SimulatedCount + "," + F(body.mass));
            }
            ApplyInput();
            preStepSpeed = car.SpeedKmh;
        }
        catch (Exception ex) { Finish(false, "fixed-step: " + ex); }
    }
    private void SpawnTargets()
    {
        float lead = 2.35f + Mathf.Max(.2f, car.SpeedKmh / 3.6f * .25f);
        targetStart = new Vector3(body.position.x, PadY, body.position.z + lead);
        int count = test == 4 ? 6 : 1;
        for (int i = 0; i < count; i++) targets.Add(MakeFixture(kinds[test], targetStart + Vector3.forward * i * 5f, "validation/" + names[test] + "/" + i));
        Physics.SyncTransforms();
    }
    private NeonEnvironmentProp MakeFixture(NeonEnvironmentProp.Kind kind, Vector3 position, string id)
    {
        var go = new GameObject("Controlled " + kind);
        go.transform.SetParent(fixtureRoot.transform, false); go.transform.position = position;
        bool copied = false;
        if (templates.TryGetValue(kind, out var template) && template != null)
        {
            foreach (var box in template.GetComponentsInChildren<BoxCollider>())
            {
                if (!box.enabled || box.isTrigger) continue;
                Vector3 scale = box.transform.lossyScale;
                var part = Box(go.transform, template.transform.InverseTransformPoint(box.transform.TransformPoint(box.center)), Vector3.Scale(box.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z))));
                part.localRotation = Quaternion.Inverse(template.transform.rotation) * box.transform.rotation;
                copied = true;
            }
        }
        if(!copied && kind==NeonEnvironmentProp.Kind.Solid && solidTemplate!=null)
        { Vector3 size=solidTemplate.bounds.size;Box(go.transform,Vector3.up*size.y*.5f,size);copied=true; }
        if (!copied)
        {
            if (kind == NeonEnvironmentProp.Kind.Solid) Box(go.transform, new Vector3(0, 1.8f, 0), new Vector3(.65f, 3.6f, .65f));
            else if (kind == NeonEnvironmentProp.Kind.Bin) Box(go.transform, new Vector3(0, .7f, 0), new Vector3(.7f, 1.4f, .7f));
            else if (kind == NeonEnvironmentProp.Kind.Barrier) Box(go.transform, new Vector3(0, .5f, 0), new Vector3(2.4f, 1f, .22f));
            else
            {
                float h = kind == NeonEnvironmentProp.Kind.Lamp ? 5f : kind == NeonEnvironmentProp.Kind.Signal ? 4.8f : 4.4f;
                float width = kind == NeonEnvironmentProp.Kind.Lamp ? .24f : kind == NeonEnvironmentProp.Kind.Signal ? .18f : .10f;
                Box(go.transform, new Vector3(0, h * .5f, 0), new Vector3(width, h, width));
                Box(go.transform, new Vector3(0, h - .45f, 0), kind == NeonEnvironmentProp.Kind.Signal ? new Vector3(.38f, 1f, .28f) : new Vector3(.7f, .35f, .18f));
            }
        }
        var prop = go.AddComponent<NeonEnvironmentProp>(); prop.Configure(kind, id);
        if (template != null)
        { prop.mass = template.mass; prop.breakEnergy = template.breakEnergy; prop.minimumNormalSpeed = template.minimumNormalSpeed; prop.surface = template.surface; }
        Debug.Log("ENVIRONMENT FIXTURE " + kind + " source=" + (copied ? "copied live collider geometry/profile" : "controlled primitive fallback") + " mass=" + F(prop.mass)+" colliderShapes="+prop.GetComponentsInChildren<Collider>().Length);
        return prop;
    }
    private Transform Box(Transform parent, Vector3 center, Vector3 size)
    {
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.transform.SetParent(parent, false); cube.transform.localPosition = center; cube.transform.localScale = size;
        if (fixtureMaterial != null) cube.GetComponent<Renderer>().sharedMaterial = fixtureMaterial;
        return cube.transform;
    }
    internal void Impact(NeonEnvironmentProp prop)
    {
        if (done || !ready || !targets.Contains(prop)) return;
        touched.Add(prop);
        if (impacted) return;
        impacted = true; impactTime = Time.fixedTime; impactSpeed = preStepSpeed;
        Debug.Log("ENVIRONMENT CONTACT " + names[test] + " measured_pre_step_kmh=" + F(impactSpeed) + " prop=" + prop.kind + " actual_mass_kg=" + F(body.mass));
    }
    private void ApplyInput()
    {
        if (car == null) return;
        throttle.SetValue(car, gas); steering.SetValue(car, 0f);
        braking.SetValue(car, stage == 0); handbraking.SetValue(car, false);
    }
    private void LateUpdate()
    {
        if (!ready || done) return;
        try
        {
            ApplyInput();
            frameCount++; totalFrameMs += Time.unscaledDeltaTime * 1000f; maxFrameMs = Mathf.Max(maxFrameMs, Time.unscaledDeltaTime * 1000f);
            peakMemory = Math.Max(peakMemory, Profiler.GetTotalAllocatedMemoryLong());
            if (stage == 2 && !screenshot && Time.fixedTime - impactTime >= 2f)
            { screenshot = true; Capture(); }
        }
        catch (Exception ex) { Finish(false, "late-step: " + ex); }
    }
    private void Assess()
    {
        var p = targets[0];
        float angle = Vector3.Angle(p.transform.up, Vector3.up), movement = Vector3.Distance(p.transform.position, targetStart);
        bool pass = impacted && Mathf.Abs(impactSpeed - speeds[test]) <= Mathf.Max(.5f, speeds[test] * .05f);
        bool stable = maxTilt < 30f && maxAirborne < .3f && body.position.y > PadY - .1f;
        pass &= stable;
        string detail;
        if (test == 3)
        {
            bool blocked = !p.IsBroken && p.Body == null && movement < .001f && speed05 < 15f && car.SpeedKmh < 5f && body.position.z < targetStart.z + .65f;
            pass &= blocked; detail = "solid_stopped=" + blocked;
        }
        else if (test == 5)
        { pass &= !p.IsBroken && movement < .001f; detail = "weak_contact_stayed_fixed=" + !p.IsBroken; }
        else
        {
            bool reacted = true;
            foreach (var target in targets) reacted &= target.IsBroken;
            if (test < 3) reacted &= angle >= 45f && signedAt45 > .15f;
            else reacted &= movement >= .5f;
            bool retained = speed01 >= impactSpeed * .72f && speed05 >= impactSpeed * .55f;
            pass &= reacted && retained;
            bool restored = RoundTrip(p);
            pass &= restored; detail = "reacted=" + reacted + " speed_retained=" + retained + " state_roundtrip=" + restored;
        }
        pass &= peakBodies <= NeonEnvironmentSystem.MaximumSimulatedBodies;
        EndCase(pass, detail + " impact=" + F(impactSpeed) + "km/h after0.1=" + F(speed01) + " after0.5=" + F(speed05) + " breakNormalMS="+F(p.LastImpactSpeed)+" breakEnergyJ="+F(p.LastImpactEnergy)+" propTilt=" + F(angle) + " propMoved=" + F(movement) +
            " signedFallAt45=" + F(signedAt45) + " signedFallAtMaxTilt=" + F(signedAtMaxTilt) + " finalSignedFall=" + F(Vector3.Dot(p.transform.up, Vector3.forward)) + " maxCarTilt=" + F(maxTilt) + " maxCarHeight=" + F(maxY) + " noGroundSeconds=" + F(maxAirborne) + " peakBodies=" + peakBodies+" debrisWheelSupportSamples="+debrisSupportSteps+" maxSuspensionForce="+F(maximumSuspensionForce));
    }
    private bool RoundTrip(NeonEnvironmentProp p)
    {
        p.Freeze(); NeonEnvironmentSystem.Remember(p);
        Vector3 position = p.transform.position; Quaternion rotation = p.transform.rotation;
        string id = p.persistentId; var kind = p.kind;
        // Recreate the same stable identity, as a regenerated chunk would. This checks
        // the state contract, not the streamer's asynchronous unload/load scheduling.
        p.gameObject.SetActive(false); Destroy(p.gameObject);
        var restored = MakeFixture(kind, targetStart, id);
        NeonEnvironmentSystem.Restore(restored);
        bool pass = restored.IsBroken && Vector3.Distance(restored.transform.position, position) < .001f && Quaternion.Angle(restored.transform.rotation, rotation) < .01f && !restored.Simulating;
        if (kind == NeonEnvironmentProp.Kind.Signal) pass &= !NeonEnvironmentSystem.IsSignalOperational(id);
        return pass;
    }
    private void EndCase(bool pass, string detail)
    {
        completedCases++; if (pass) passedCases++; allPass &= pass; csv.Flush();
        Debug.Log("ENVIRONMENT DRIVE " + (pass ? "PASS " : "FAIL ") + names[test] + " " + detail);
        if (test >= lastTest) { Finish(allPass && integrationPass, "cases=" + passedCases + "/" + completedCases + " integration=" + integrationPass); return; }
        test++; BeginCase();
    }
    private void Capture()
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
        var cameraObject = new GameObject("TEMP environment evidence camera");
        RenderTexture rt = null; Texture2D image = null; RenderTexture previous = RenderTexture.active;
        try
        {
            var camera = cameraObject.AddComponent<Camera>(); camera.enabled = false;
            Vector3 subject = targets[0] != null ? targets[0].transform.position : targetStart;
            camera.transform.position = subject + new Vector3(-10, 6, -12);
            camera.transform.LookAt(subject + Vector3.up);
            camera.nearClipPlane = .1f; camera.farClipPlane = 90f; camera.fieldOfView = 56f;
            rt = new RenderTexture(1280, 720, 24); camera.targetTexture = rt; camera.Render();
            RenderTexture.active = rt; image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Projektmaterial/Vorschauen")); Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "EnvironmentPhysics-" + names[test] + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", C) + ".png");
            File.WriteAllBytes(path, image.EncodeToPNG()); Debug.Log("ENVIRONMENT EVIDENCE " + path);
        }
        finally
        {
            RenderTexture.active = previous;
            if (rt != null) { rt.Release(); Destroy(rt); }
            if (image != null) Destroy(image);
            Destroy(cameraObject);
        }
    }
    private void Log(string message, string stack, LogType type)
    {
        if (type == LogType.Exception && !done) Finish(false, "runtime exception: " + message);
    }
    private void Finish(bool pass, string detail)
    {
        if (done) return; done = true; ready = false;
        Application.logMessageReceived -= Log;
        if (csv != null) { csv.Flush(); csv.Dispose(); csv = null; }
        if (car != null) car.ClearDriverInput();
        Time.timeScale = 1f;
        Debug.Log("ENVIRONMENT VALIDATION " + (pass ? "PASS " : "FAIL ") + detail + " wallSeconds=" + F((float)(Time.realtimeSinceStartupAsDouble - wallStarted)) +
            " frameMeanMs=" + F(totalFrameMs / Mathf.Max(1, frameCount)) + " frameMaxMs=" + F(maxFrameMs) + " memoryGrowthMiB=" + F((peakMemory - initialMemory) / 1048576f) +
            "; Editor batch measurements include streaming/rendering and are not representative Windows-build performance; scripted real physics, not keyboard or human visual/audio approval");
        NeonPhase5AIsolatedPrefs.Complete(NeonEnvironmentValidation.Flag, pass);
    }
    private void OnDestroy()
    {
        Application.logMessageReceived -= Log;
        if (csv != null) csv.Dispose();
        foreach (var material in ownedMaterials) if (material != null) Destroy(material);
    }
    private static string F(float value) { return value.ToString("F4", C); }
}

public sealed class NeonEnvironmentContactProbe : MonoBehaviour
{
    public NeonEnvironmentValidationRunner runner;
    private void OnCollisionEnter(Collision collision)
    {
        if (runner == null || collision.collider == null) return;
        var prop = collision.collider.GetComponentInParent<NeonEnvironmentProp>();
        if (prop != null) runner.Impact(prop);
    }
}
#endif




