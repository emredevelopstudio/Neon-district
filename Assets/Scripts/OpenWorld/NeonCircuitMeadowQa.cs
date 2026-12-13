using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Explicit Windows-only stationary vegetation inspection. Uses the existing
// circuit constructors, production loading gates and the main game framebuffer.
// It never starts a race, changes saved settings or claims a visual match.
public sealed class NeonCircuitMeadowQa : MonoBehaviour
{
    const string Flag = "-neon-circuit-meadow-qa";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static string requestedOutput;
    [Serializable] public sealed class View
    {
        public string circuit, name, image, groundCollider, treeSource;
        public float station, fov;
        public Vector3 roadPosition, groundPosition, eye, aim;
        public int expected, missing, visibleExpected, visibleMissing, submittedInstances, grassDraws;
        public int registeredTrees, ringVisibleTrees, ringSubmittedTreeParts;
        public double loadSeconds;
        public bool localSurface, passed, imageValid;
    }
    [Serializable] public sealed class Report
    {
        public string build, unity, gpu, graphics, quality, reason;
        public string method = "Stationary inspection of production Suzuka and Neon Ring at three circuit stations each. Each near/eye/road view uses the native main camera, native daylight and the production loading gate before an unmodified 1920x1080 framebuffer capture. Tile coverage and submitted instances are functional evidence, not a vegetation density/similarity metric. No driving or 220 km/h performance is tested here. Trees are counted from each circuit's actual production tree source.";
        public bool passed, saveProtected, daylight, shadersReady, postProcessing;
        public float renderScale;
        public int mipLimit;
        public List<View> views = new List<View>();
        public List<string> issues = new List<string>();
        public List<string> observations = new List<string>();
    }
    readonly Report report = new Report();
    string output;
    bool finished;
    double deadline;
    Camera live;
    PrototypeCarController car;
    Rigidbody body;
    NeonWorldStreamer streamer;
    NeonInstancedGrass grass;
    Transform circuitOwner;
    NeonRingEnvironment ringEnvironment;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        string[] args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, Flag);
        if (Application.isEditor || index < 0) return;
        if (index + 1 >= args.Length || args[index + 1].StartsWith("-", StringComparison.Ordinal) || !Path.IsPathRooted(args[index + 1]))
        { Debug.LogError(Flag + " requires an absolute output directory"); Application.Quit(2); return; }
        requestedOutput = Path.GetFullPath(args[index + 1]);
        new GameObject("Circuit meadow Windows inspection").AddComponent<NeonCircuitMeadowQa>();
    }
    IEnumerator Start()
    {
        output = requestedOutput; Directory.CreateDirectory(output); Application.runInBackground = true;
        report.build = Application.buildGUID; report.unity = Application.unityVersion;
        report.gpu = SystemInfo.graphicsDeviceName; report.graphics = SystemInfo.graphicsDeviceType.ToString();
        report.saveProtected = NeonSaveSystem.IsDiagnosticRun;
        deadline = Time.realtimeSinceStartupAsDouble + 900;
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        try
        {
            while (stack.Count > 0 && !finished)
            {
                var current = stack.Peek(); bool more = false; object next = null; Exception failure = null;
                try
                {
                    Require(Time.realtimeSinceStartupAsDouble < deadline, "Circuit inspection deadline exceeded");
                    more = current.MoveNext(); if (more) next = current.Current;
                }
                catch (Exception error) { failure = error; }
                if (failure != null) { Finish(false, failure.ToString()); break; }
                if (!more) { (current as IDisposable)?.Dispose(); stack.Pop(); continue; }
                if (next is IEnumerator nested) { stack.Push(nested); continue; }
                yield return next;
            }
            if (!finished) Finish(report.issues.Count == 0, "Six circuit locations captured with three prepared main-camera views each. Coverage is functional evidence; inspect PNGs for vegetation quality.");
        }
        finally { while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose(); }
    }
    IEnumerator Run()
    {
        Require(report.saveProtected, "Diagnostic save protection missing");
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "Real Windows graphics device required");
        Require(Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-skip-menu") >= 0, "Use -neon-skip-menu for circuit diagnostics");
        for (int frame = 0; frame < 50; frame++) yield return null;
        double stageDeadline = Time.realtimeSinceStartupAsDouble + 190;
        while (NeonWorldLoading.IsLoading)
        { Require(Time.realtimeSinceStartupAsDouble < stageDeadline, "Startup loading did not finish"); yield return null; }
        car = FindFirstObjectByType<PrototypeCarController>(); live = Camera.main;
        streamer = FindFirstObjectByType<NeonWorldStreamer>();
        Require(car != null && live != null && streamer != null, "Production car, camera or streamer missing");
        body = car.GetComponent<Rigidbody>(); Require(body != null, "Production rigidbody missing");
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Private).Invoke(walker, null);
        Require(walker == null || !walker.IsOnFoot, "Could not leave walking state");
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Could not leave villa");
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if (follow != null) { follow.enabled = false; follow.target = null; }
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        if (pause != null && NeonPauseMenu.IsPaused) typeof(NeonPauseMenu).GetMethod("Resume", Private).Invoke(pause, null);
        if (pause != null) pause.enabled = false;
        // Discovery writes PlayerPrefs directly, independently of save-system
        // protection. This stationary diagnostic does not exercise the map.
        Disable(FindFirstObjectByType<NeonWorldMap>());
        Disable(villa); Disable(car.GetComponent<PrototypeDrivingHUD>()); Disable(car.GetComponent<PrototypeTimeTrial>());
        Disable(car.GetComponent<NeonRidgeSession>()); Disable(car.GetComponent<NeonRingSession>());
        car.ClearDriverInput(); car.EngineRunning = false; car.enabled = false;
        body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.None;
        foreach (var renderer in car.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
        streamer.player = car.transform;
        var lighting = FindFirstObjectByType<NeonCityLighting>(); Require(lighting != null, "Native daylight controller missing");
        lighting.SetNight(false); report.daylight = !lighting.IsNight;
        Time.timeScale = 1; QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        live.enabled = true; live.targetTexture = null; live.nearClipPlane = .05f; live.farClipPlane = 1800;
        report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
        report.mipLimit = QualitySettings.globalTextureMipmapLimit;
        report.renderScale = (GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset)?.renderScale ?? 1;
        report.postProcessing = live.GetUniversalAdditionalCameraData().renderPostProcessing;
        yield return null;

        Place(NeonSuzukaCircuit.Point(800), NeonSuzukaCircuit.Forward(800));
        stageDeadline = Time.realtimeSinceStartupAsDouble + 180;
        while (!NeonSuzukaRuntime.EnsureAvailable() || !NeonSuzukaRuntime.Instance.Ready)
        { Require(Time.realtimeSinceStartupAsDouble < stageDeadline, "Suzuka construction did not finish"); yield return null; }
        grass = NeonSuzukaRuntime.Instance.Grass; circuitOwner = NeonSuzukaRuntime.Instance.Circuit.transform;
        Require(grass != null && grass.IsLocalSurface, "Production Suzuka local meadow missing");
        stageDeadline = Time.realtimeSinceStartupAsDouble + 180;
        while (!NeonSuzukaRuntime.Instance.TreesReady)
        { Require(Time.realtimeSinceStartupAsDouble < stageDeadline, "Suzuka original tree bank did not register"); yield return null; }
        Require(NeonNaturePresentation.TreeInstanceCount(circuitOwner) > 0, "Suzuka has no registered original tree instances");
        foreach (float station in new[] { 800f, 2600f, 4400f })
            yield return Station("Suzuka", station, NeonSuzukaCircuit.Point(station), NeonSuzukaCircuit.Forward(station));

        Place(NeonRingCircuit.Point(1200), NeonRingCircuit.Forward(1200));
        stageDeadline = Time.realtimeSinceStartupAsDouble + 180;
        while (!NeonRingRuntime.EnsureAvailable() || !NeonRingRuntime.Instance.EnvironmentReady)
        { Require(Time.realtimeSinceStartupAsDouble < stageDeadline, "Neon Ring environment did not finish"); yield return null; }
        circuitOwner = NeonRingRuntime.Instance.Circuit.transform;
        ringEnvironment = circuitOwner.GetComponent<NeonRingEnvironment>();
        Require(ringEnvironment != null && ringEnvironment.ForestReady, "Production Ring forest not ready");
        grass = null;
        foreach (var candidate in FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None))
            if (!candidate.IsLocalSurface && candidate.gameObject.scene == streamer.gameObject.scene) { grass = candidate; break; }
        Require(grass != null, "Production main-world meadow missing for Ring");
        foreach (float station in new[] { 1200f, NeonRingCircuit.Length * .45f, NeonRingCircuit.Length * .78f })
            yield return Station("Neon-Ring", station, NeonRingCircuit.Point(station), NeonRingCircuit.Forward(station));
        report.shadersReady = NeonVegetationWarmup.Ready;
        Require(report.shadersReady && report.views.Count == 18, "Incomplete circuit inspection");
    }
    IEnumerator Station(string circuit, float station, Vector3 road, Vector3 direction)
    {
        Vector3 forward = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
        Vector3 side = new Vector3(-forward.z, 0, forward.x);
        Place(road, forward);
        // The first gate loads the actual terrain before any diagnostic raycast.
        Pose(road - forward * 8 + Vector3.up * 2.5f, road + forward * 28 + Vector3.up, 60);
        yield return Prepare(road);
        Physics.SyncTransforms();
        Require(FindMeadow(road, side, out Vector3 ground, out string groundName), "No loaded meadow beside " + circuit + " station " + station);
        Vector3 aimGround = GroundOr(ground + forward * 26 + side * 8, ground.y);
        string prefix = circuit + "-" + Mathf.RoundToInt(station);
        yield return ViewAt(circuit, station, prefix + "-Wiese", road, ground, groundName,
            ground + Vector3.up * 1.45f, aimGround + Vector3.up * .75f, 60);
        yield return ViewAt(circuit, station, prefix + "-Nah", road, ground, groundName,
            ground + Vector3.up * .62f, GroundOr(ground + forward * 5, ground.y) + Vector3.up * .12f, 66);
        yield return ViewAt(circuit, station, prefix + "-Strecke", road, ground, groundName,
            road - forward * 8 + Vector3.up * 2.5f, road + forward * 28 + side * 5 + Vector3.up * .6f, 60);
    }
    IEnumerator ViewAt(string circuit, float station, string name, Vector3 road, Vector3 ground, string groundName, Vector3 eye, Vector3 aim, float fov)
    {
        Pose(eye, aim, fov); yield return Prepare(ground);
        double settle = Time.realtimeSinceStartupAsDouble + .6;
        while (Time.realtimeSinceStartupAsDouble < settle) yield return null;
        yield return new WaitForEndOfFrame();
        var view = new View { circuit = circuit, station = station, name = name, roadPosition = road, groundPosition = ground,
            groundCollider = groundName, eye = live.transform.position, aim = aim, fov = live.fieldOfView,
            localSurface = grass.IsLocalSurface, loadSeconds = NeonWorldLoading.LastLoadSeconds };
        report.views.Add(view);
        view.passed = grass.AreaReady(ground, live, out view.expected, out view.missing);
        grass.Coverage(live, out view.visibleExpected, out view.visibleMissing);
        view.submittedInstances = grass.Instances; view.grassDraws = grass.DrawCalls;
        if (grass.IsLocalSurface)
        {
            view.treeSource = "NeonNaturePresentation registered original tree bank";
            view.registeredTrees = NeonNaturePresentation.TreeInstanceCount(circuitOwner);
        }
        else
        {
            view.treeSource = "NeonRingEnvironment original pine/fir/broadleaf mesh and billboard bank";
            view.registeredTrees = ringEnvironment.TreeCount + ringEnvironment.InstancedTreeCount;
            view.ringVisibleTrees = ringEnvironment.LastVisibleTrees;
            view.ringSubmittedTreeParts = ringEnvironment.LastSubmittedTreeInstances;
        }
        Require(!NeonWorldLoading.IsLoading, "Loading overlay present at " + name);
        Texture2D pixels = null;
        try
        {
            pixels = ScreenCapture.CaptureScreenshotAsTexture();
            Require(pixels != null && pixels.width == 1920 && pixels.height == 1080, "Expected 1920x1080 framebuffer at " + name);
            var colours = pixels.GetPixels32(); int low = 255, high = 0, lit = 0, samples = 0;
            for (int i = 0; i < colours.Length; i += 127)
            { int value = Mathf.Max(colours[i].r, colours[i].g, colours[i].b); low = Math.Min(low, value); high = Math.Max(high, value); if (value > 24) lit++; samples++; }
            view.imageValid = high - low > 24 && lit > samples * .05f;
            view.image = name + ".png"; File.WriteAllBytes(Path.Combine(output, view.image), pixels.EncodeToPNG());
        }
        finally { if (pixels != null) Destroy(pixels); }
        view.passed &= view.expected > 0 && view.missing == 0 && view.visibleExpected > 0 && view.visibleMissing == 0 &&
            view.submittedInstances > 0 && view.grassDraws > 0 && view.registeredTrees > 0 && view.imageValid;
        if (!view.passed) report.issues.Add("Coverage/submission/framebuffer check failed at " + name);
        Save(); Debug.Log("CIRCUIT MEADOW VIEW " + JsonUtility.ToJson(view));
    }
    IEnumerator Prepare(Vector3 centre)
    {
        if (grass.IsLocalSurface) yield return NeonWorldLoading.PrepareLocal(grass, centre);
        else yield return NeonWorldLoading.Prepare(centre);
        Require(NeonWorldLoading.Succeeded && string.IsNullOrEmpty(NeonWorldLoading.Error), "Production meadow loading gate failed: " + NeonWorldLoading.Error);
    }
    bool FindMeadow(Vector3 road, Vector3 side, out Vector3 point, out string name)
    {
        foreach (float offset in new[] { 24f, 36f, 50f, 70f, -24f, -36f, -50f, -70f })
            if (TryGround(road + side * offset, out point, out name)) return true;
        point = road; name = null; return false;
    }
    Vector3 GroundOr(Vector3 position, float fallbackHeight)
    { return TryGround(position, out Vector3 point, out _) ? point : new Vector3(position.x, fallbackHeight, position.z); }
    bool TryGround(Vector3 position, out Vector3 point, out string name)
    {
        point = position; name = null; float nearest = float.PositiveInfinity; RaycastHit selected = default;
        foreach (var hit in Physics.RaycastAll(new Vector3(position.x, 512, position.z), Vector3.down, 1024, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.attachedRigidbody != null || grass.IsLocalSurface && !hit.collider.transform.IsChildOf(circuitOwner)) continue;
            if (hit.distance < nearest) { nearest = hit.distance; selected = hit; }
        }
        if (!float.IsFinite(nearest) || selected.normal.y < .6f) return false;
        var renderer = selected.collider.GetComponent<Renderer>(); Material material = renderer != null ? renderer.sharedMaterial : null;
        if (material != NeonLandscapeSurface.Ground && (material == null || material.name != "Neon Ring local ground blend")) return false;
        point = selected.point; name = selected.collider.name; return true;
    }
    void Place(Vector3 road, Vector3 forward)
    {
        body.position = road + Vector3.up * .85f; body.rotation = Quaternion.LookRotation(forward);
        body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
    }
    void Pose(Vector3 eye, Vector3 aim, float fov)
    { live.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye)); live.fieldOfView = fov; }
    static void Disable(Behaviour value) { if (value != null) value.enabled = false; }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    void Save() { if (output != null) File.WriteAllText(Path.Combine(output, "Circuit-Meadow-QA.json"), JsonUtility.ToJson(report, true)); }
    void Finish(bool passed, string reason)
    {
        if (finished) return; finished = true; report.passed = passed; report.reason = reason;
        if (!passed) report.issues.Add(reason); Save();
        Debug.Log("CIRCUIT MEADOW QA " + (passed ? "PASS " : "FAIL ") + reason); Application.Quit(passed ? 0 : 1);
    }
}
