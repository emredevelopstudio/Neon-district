using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Opt-in acceptance flight in the actual main Windows player. All captures and
// metrics come from the production camera/controller; user saves are isolated.
[DefaultExecutionOrder(18000)]
public sealed class NeonDroneWindowsQa : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] sealed class SiteResult
    {
        public string name; public Vector3 position;
        public int samples, chunks, waits, crossedCells; public float averageFps, p95Ms, worstMs, memoryMb, distance;
    }
    [Serializable] sealed class Result
    {
        public bool passed, physicsFrozen, exactReturn, raceBlocked, onlineBlocked, collision, noClip, acceleration, braking, speedWheel, saveBlocked, screenshot, terrainCollision, buildingCollision, footReturn, ridgeBlocked, ringBlocked, suzukaBlocked, boost, vertical;
        public string reason, graphics, build, quality, product;
        public int width, height, exceptions; public float seconds, renderScale;
        public List<SiteResult> sites = new List<SiteResult>();
    }
    string output; Result result = new Result();
    PrototypeCarController car; Rigidbody body; NeonPauseMenu menu; NeonDroneMode drone; NeonWorldStreamer streamer;
    Vector3 parked, parkedVelocity, parkedAngular, originalCamera; Quaternion parkedRotation, originalRotation;
    float originalFov, simulationTime, startTime; bool done;
    List<float> frames = new List<float>();
    static bool Smoke => Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-drone-qa-smoke") >= 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-drone-qa") < 0) return;
        new GameObject("Drone main-build acceptance flight").AddComponent<NeonDroneWindowsQa>();
    }
    IEnumerator Start()
    {
        Application.runInBackground = true;
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        output = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "../../..")), "Projektmaterial/Drohnenmodus/" + (Smoke ? "Windows-Smoke" : "Windows"));
        Directory.CreateDirectory(output); startTime = Time.realtimeSinceStartup;
        Application.logMessageReceived += Log;
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        while (stack.Count > 0 && !done)
        {
            object next = null; bool more = false; Exception error = null;
            try { more = stack.Peek().MoveNext(); if (more) next = stack.Peek().Current; } catch (Exception e) { error = e; }
            if (error != null) { Finish(false, error.ToString()); yield break; }
            if (!more) { stack.Pop(); continue; }
            if (next is IEnumerator nested) stack.Push(nested); else yield return next;
        }
    }
    void Log(string message, string trace, LogType type) { if (type == LogType.Exception) result.exceptions++; }
    static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    IEnumerator Until(Func<bool> condition, string stage, float timeout = 180)
    {
        File.WriteAllText(Path.Combine(output, "Progress.txt"), stage);
        Debug.Log("DRONE QA: " + stage);
        float deadline = Time.realtimeSinceStartup + timeout;
        while (!condition()) { Require(Time.realtimeSinceStartup < deadline, "Timeout: " + stage); yield return null; }
    }
    IEnumerator Run()
    {
        for (int i = 0; i < 30; i++) yield return null;
        Require(NeonSaveSystem.IsDiagnosticRun && NeonAudioOutput.TestMuted, "Diagnostic/save/audio isolation missing");
        result.graphics = SystemInfo.graphicsDeviceName + " / " + SystemInfo.graphicsDeviceType;
        result.build = Application.dataPath;
        result.product = Application.productName;
        if(Smoke)Require(Application.productName == "NeonDistrictUnity", "Regular release product profile missing");
        result.width = Screen.width; result.height = Screen.height;
        Require(Screen.width == 1920 && Screen.height == 1080 && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12, "1920x1080 DirectX 12 required");
        car = FindFirstObjectByType<PrototypeCarController>(); body = car.GetComponent<Rigidbody>();
        menu = FindFirstObjectByType<NeonPauseMenu>(); streamer = FindFirstObjectByType<NeonWorldStreamer>();
        Require(car != null && menu != null && streamer != null, "Production scene components missing");
        if (NeonPauseMenu.IsPaused) typeof(NeonPauseMenu).GetMethod("Resume", Hidden).Invoke(menu, null);
        yield return Until(() => !NeonWorldLoading.IsLoading && NeonWorldMap.NeighborhoodReady(streamer, body.position), "Prepare original neighbourhood");
        // Apply the normal high profile at native render resolution, no reduced
        // screenshot-only scene or simplified shaders.
        NeonGraphicsQuality.Apply(3); NeonGraphicsQuality.ApplyUserOptions(3, 0, 1, 2, 2);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
        result.quality = "Hoch / 2x MSAA / native 100% / normal shadows, vegetation and traffic";
        result.renderScale = (QualitySettings.renderPipeline as UniversalRenderPipelineAsset).renderScale;
        var trial = car.GetComponent<PrototypeTimeTrial>();
        trial.SetTimeTrialActive(true); result.raceBlocked = !NeonDroneMode.CanEnter(car, out _); trial.SetTimeTrialActive(false);
        Require(result.raceBlocked, "Active time trial allowed drone entry");
        var ridge = car.GetComponent<NeonRidgeSession>();
        Require(ridge != null, "Ridge session unavailable");
        var ridgeState = typeof(NeonRidgeSession).GetField("inSession", Hidden);
        ridgeState.SetValue(ridge, true); result.ridgeBlocked = !NeonDroneMode.CanEnter(car, out _); ridgeState.SetValue(ridge, false);
        var ring = car.GetComponent<NeonRingSession>();
        Require(ring != null, "Ring session unavailable");
        var ringState = typeof(NeonRingSession).GetProperty("SessionActive");
        ringState.SetValue(ring, true); result.ringBlocked = !NeonDroneMode.CanEnter(car, out _); ringState.SetValue(ring, false);
        var suzuka = FindFirstObjectByType<NeonSuzukaLapTimer>();
        Require(suzuka != null, "Suzuka session unavailable");
        var suzukaState = typeof(NeonSuzukaLapTimer).GetField("timedSelected", Hidden);
        suzukaState.SetValue(suzuka, true); result.suzukaBlocked = !NeonDroneMode.CanEnter(car, out _); suzukaState.SetValue(suzuka, false);
        Require(result.ridgeBlocked && result.ringBlocked && result.suzukaBlocked, "Circuit session guard failed");
        // Test the actual online-state entry guard without contacting a server.
        var fake = new GameObject("QA offline online-presence sentinel").AddComponent<NeonVillaPresence>();
        var active = typeof(NeonVillaPresence).GetProperty("Active", BindingFlags.NonPublic | BindingFlags.Static);
        active.SetValue(null, fake); result.onlineBlocked = !NeonDroneMode.CanEnter(car, out _); active.SetValue(null, null); Destroy(fake.gameObject);
        Require(result.onlineBlocked, "Online presence allowed drone entry");
        // Settle the untouched production vehicle before the pause snapshot.
        yield return new WaitForSecondsRealtime(2);
        parked = body.position; parkedRotation = body.rotation; parkedVelocity = body.linearVelocity; parkedAngular = body.angularVelocity;
        originalCamera = Camera.main.transform.position; originalRotation = Camera.main.transform.rotation; originalFov = Camera.main.fieldOfView;
        simulationTime = Time.time;
        typeof(NeonPauseMenu).GetMethod("Pause", Hidden).Invoke(menu, null);
        Require(NeonPauseMenu.IsPaused && menu.StartDrone(), "Pause-menu drone entry failed");
        drone = NeonDroneMode.Active; drone.DiagnosticControl = true;
        object[] saveReason = { null };
        result.saveBlocked = !(bool)typeof(NeonSaveSystem).GetMethod("SaveReady", Hidden).Invoke(NeonSaveSystem.Instance, saveReason) &&
            saveReason[0] is string blockedReason && blockedReason.Contains("Drohnenmodus") && !NeonSaveSystem.Instance.TrySave(out _);
        Require(result.saveBlocked, "Drone-specific save guard missing");
        yield return Capture("00-Drohnen-HUD");
        if(Smoke)
        {
            yield return Visit("Rueckkehr-vom-Weltrand", new Vector3(-4800,120,-4800),20,1);
        }
        else
        {
        yield return Visit("Innenstadt", new Vector3(0, 95, -180), 15);
        yield return MotionChecks();
        yield return CollisionChecks();
        yield return Visit("Hafen", new Vector3(-1700, 95, -3840), 22);
        yield return Visit("Rennstrecke-Neon-Ring", new Vector3(4070, 100, -4510), 20);
        yield return Visit("Rennstrecke-Suzuka", new Vector3(6200, 100, -1800), 18);
        yield return Visit("Autobahn", new Vector3(-1200, 45, NeonPhase5A3Highway.CenterZ(-1200)), 20);
        yield return Visit("Tunnel-Nordberg", new Vector3(-650, NeonPhase5A3Highway.HighwayY(-650) + 2, NeonPhase5A3Highway.CenterZ(-650) - 5), 0);
        var tunnel = FindFirstObjectByType<NeonAutobahnEnvironment>();
        Require(tunnel != null && tunnel.TunnelBlend > .8f && tunnel.ActiveLights > 0, "Drone tunnel lighting did not follow camera");
        yield return Visit("Villa-1", new Vector3(-45, 42, -48), 18);
        yield return Visit("Villa-2", new Vector3(110, 40, 30), 20);
        yield return Visit("Welt-Suedwest", new Vector3(-4800, 120, -4800), 24);
        yield return Visit("Welt-Nordwest", new Vector3(-4800, 120, 4800), 24);
        yield return Visit("Welt-Nordost", new Vector3(4800, 120, 4800), 24);
        yield return Visit("Welt-Suedost", new Vector3(4800, 120, -4800), 24);
        // A real cross-cell flight through the ordinary streaming/movement path.
        yield return Visit("Chunk-Grenzflug", new Vector3(850, 110, 350), 12, 12);
        }
        result.physicsFrozen = Frozen(); Require(result.physicsFrozen, "Vehicle moved or simulation clock advanced during drone mode");
        drone.Restored += () => result.exactReturn = body.position == parked && Quaternion.Angle(body.rotation, parkedRotation) < .0001f &&
            Vector3.Distance(Camera.main.transform.position, originalCamera) < .0001f && Quaternion.Angle(Camera.main.transform.rotation, originalRotation) < .001f &&
            Mathf.Abs(Camera.main.fieldOfView - originalFov) < .0001f && body.linearVelocity == parkedVelocity && body.angularVelocity == parkedAngular;
        drone.RequestExit();
        yield return Until(() => !NeonDroneMode.IsActive, "Return to original player and perspective");
        Require(result.exactReturn && !NeonPauseMenu.IsPaused && car.enabled && Time.timeScale > 0, "Exact return or control restoration failed");
        // Re-enter through Pause after a frame of normal gameplay, then exit a
        // second time to expose leaked state/cursor/camera ownership.
        yield return null;
        typeof(NeonPauseMenu).GetMethod("Pause", Hidden).Invoke(menu, null);
        Require(menu.StartDrone(), "Second drone entry failed");
        NeonDroneMode.Active.RequestExit();
        yield return Until(() => !NeonDroneMode.IsActive, "Repeated entry/exit restores pause ownership");
        yield return FootCheck();
        Require(result.exceptions == 0, "Runtime exceptions during acceptance flight");
        Finish(true, Smoke ? "Regular-profile release: remote return, repeat entry/exit, pedestrian movement and exact return passed." : "Production camera flight, region captures, continuous chunk crossing, collision/no-clip, pause/return and entry guards passed. Online guard uses offline sentinel, no live competitive session test.");
    }
    bool Frozen() => body.position == parked && Quaternion.Angle(body.rotation, parkedRotation) < .0001f &&
        body.linearVelocity == parkedVelocity && body.angularVelocity == parkedAngular && Mathf.Abs(Time.time - simulationTime) < .0001f && !car.enabled;

    IEnumerator Place(Vector3 p, float pitch)
    {
        drone.StreamingAnchor.position = new Vector3(p.x, 0, p.z);
        yield return Until(() => drone.ReadyAt(p), "Stream drone region " + p);
        drone.View.transform.SetPositionAndRotation(p, Quaternion.Euler(pitch, 60, 0));
        typeof(NeonDroneMode).GetField("yaw", Hidden).SetValue(drone, 60f); typeof(NeonDroneMode).GetField("wantedYaw", Hidden).SetValue(drone, 60f);
        typeof(NeonDroneMode).GetField("pitch", Hidden).SetValue(drone, pitch); typeof(NeonDroneMode).GetField("wantedPitch", Hidden).SetValue(drone, pitch);
        Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(3);
    }
    IEnumerator Visit(string name, Vector3 p, float pitch, float duration = 5)
    {
        yield return Place(p, pitch);
        var site = new SiteResult { name = name, position = p };
        frames.Clear(); float end = Time.realtimeSinceStartup + duration;
        var cells = new HashSet<Vector2Int>();
        while (Time.realtimeSinceStartup < end)
        {
            Vector3 before = drone.View.transform.position;
            drone.Step(Vector3.forward, new Vector2(.015f, 0), name == "Chunk-Grenzflug", 0, Time.unscaledDeltaTime);
            site.distance += Vector3.Distance(before, drone.View.transform.position);
            cells.Add(NeonWorldStreamer.Cell(drone.View.transform.position));
            if (drone.WaitingForWorld) site.waits++;
            frames.Add(Time.unscaledDeltaTime * 1000);
            Require(Frozen(), "Frozen state lost in " + name);
            yield return null;
        }
        frames.Sort(); float sum = 0; foreach (float f in frames) sum += f;
        site.samples = frames.Count; site.averageFps = 1000 * frames.Count / sum;
        site.p95Ms = frames[Mathf.Min(frames.Count - 1, Mathf.FloorToInt(frames.Count * .95f))]; site.worstMs = frames[frames.Count - 1];
        site.chunks = streamer.LoadedCount; site.memoryMb = Profiler.GetTotalAllocatedMemoryLong() / 1048576f;
        site.crossedCells = cells.Count;
        if(name == "Chunk-Grenzflug")Require(site.distance > 600 && cells.Count >= 2, "Continuous streaming flight did not cross cell boundary");
        result.sites.Add(site);
        typeof(NeonDroneMode).GetField("velocity", Hidden).SetValue(drone, Vector3.zero);
        yield return Capture(name);
        File.WriteAllText(Path.Combine(output, "Result-in-progress.json"), JsonUtility.ToJson(result, true));
    }
    IEnumerator Capture(string name)
    {
        yield return new WaitForEndOfFrame();
        var photo = ScreenCapture.CaptureScreenshotAsTexture();
        Require(photo != null && photo.width == 1920 && photo.height == 1080, "Invalid GPU capture");
        File.WriteAllBytes(Path.Combine(output, name + ".png"), photo.EncodeToPNG()); Destroy(photo);
        yield return null; yield return null; // Encoding time excluded from flight metrics.
    }
    IEnumerator MotionChecks()
    {
        Vector3 p = drone.View.transform.position;
        drone.View.transform.position = new Vector3(p.x, 400, p.z);
        drone.Step(Vector3.forward, Vector2.zero, false, 0, .016f); float initial = drone.SpeedMetresPerSecond;
        for (int i = 0; i < 60; i++) drone.Step(Vector3.forward, new Vector2(.1f, .05f), false, 0, .016f);
        result.acceleration = initial > 0 && initial < drone.SpeedMetresPerSecond;
        float fast = drone.SpeedMetresPerSecond;
        for (int i = 0; i < 90; i++) drone.Step(Vector3.zero, Vector2.zero, false, 0, .016f);
        result.braking = drone.SpeedMetresPerSecond < fast * .01f;
        float speed = drone.CruiseSpeed; drone.Step(Vector3.zero, Vector2.zero, false, 3, .016f);
        result.speedWheel = drone.CruiseSpeed > speed;
        for (int i = 0; i < 90; i++) drone.Step(Vector3.forward, Vector2.zero, false, 0, .016f);
        float cruise = drone.SpeedMetresPerSecond;
        for (int i = 0; i < 90; i++) drone.Step(Vector3.forward, Vector2.zero, true, 0, .016f);
        result.boost = drone.SpeedMetresPerSecond > cruise * 2.5f;
        for (int i = 0; i < 90; i++) drone.Step(Vector3.up, Vector2.zero, false, 0, .016f);
        float high = drone.View.transform.position.y;
        for (int i = 0; i < 120; i++) drone.Step(Vector3.down, Vector2.zero, false, 0, .016f);
        result.vertical = drone.View.transform.position.y < high - 5;
        for (int i = 0; i < 90; i++) drone.Step(Vector3.zero, Vector2.zero, false, 0, .016f);
        Require(result.acceleration && result.braking && result.speedWheel, "Smooth movement or wheel speed failed");
        Require(result.boost && result.vertical, "Boost or vertical controls failed");
        drone.View.transform.position = p;
        var visible = typeof(NeonDroneMode).GetProperty("HudVisible"); visible.SetValue(drone, false);
        yield return Capture("Screenshot-ohne-HUD"); result.screenshot = !drone.HudVisible; visible.SetValue(drone, true);
        yield return null;
    }
    IEnumerator CollisionChecks()
    {
        // Deterministic thick wall + actual streamed terrain. The sphere sweep
        // is also probed with a boost-sized displacement larger than the wall.
        Vector3 p = drone.View.transform.position;
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.name = "QA collision wall";
        wall.transform.position = p + Vector3.right * 5; wall.transform.localScale = new Vector3(.4f, 10, 10); Physics.SyncTransforms();
        Vector3 blocked = drone.Collide(p, p + Vector3.right * 20);
        result.collision = blocked.x < p.x + 4.5f;
        drone.SetCollisions(false); result.noClip = !drone.Collisions;
        Vector3 worldRight = Quaternion.Inverse(Quaternion.Euler(0, drone.View.transform.eulerAngles.y, 0)) * Vector3.right;
        for(int i=0;i<60;i++)drone.Step(worldRight,Vector2.zero,false,0,.016f);
        result.noClip &= drone.View.transform.position.x > p.x + 8;
        drone.View.transform.position = wall.transform.position;
        Require(!drone.SetCollisions(true), "Collision re-enabled inside wall");
        drone.View.transform.position = p; Require(drone.SetCollisions(true), "Collision did not re-enable in free space");
        Destroy(wall);
        RaycastHit ground;
        Require(Physics.Raycast(p, Vector3.down, out ground, 500, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "Actual city ground unavailable for collision test");
        Vector3 aboveGround = ground.point + Vector3.up * 5;
        Vector3 groundStop = drone.Collide(aboveGround, ground.point - Vector3.up * 5);
        result.terrainCollision = groundStop.y > ground.point.y + .35f;
        foreach(var building in FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
        {
            if(building == null || building.isTrigger || building.attachedRigidbody != null || building.bounds.size.y < 8 ||
                Vector3.Distance(building.bounds.center, p) > 400) continue;
            Bounds b = building.bounds;
            Vector3 outside = b.center + Vector3.right * (b.extents.x + 4);
            if(!drone.ClearAt(outside))continue;
            Vector3 stop = drone.Collide(outside, b.center);
            result.buildingCollision = stop.x > b.max.x + .3f;
            if(result.buildingCollision)break;
        }
        Require(result.collision && result.noClip, "Collision sweep failed");
        Require(result.terrainCollision && result.buildingCollision, "Actual terrain/building collision failed");
        yield return null;
    }
    IEnumerator FootCheck()
    {
        Require(menu.StartInHouse(), "On-foot house setup failed");
        yield return new WaitForSecondsRealtime(2);
        var walker = car.GetComponent<GarageFirstPerson>();
        Require(walker.IsOnFoot, "Walking player absent");
        Camera camera = Camera.main; Transform person = camera.transform.parent;
        Vector3 footPosition = person.position, vehiclePosition = body.position, eye = camera.transform.position;
        Quaternion footRotation = person.rotation, eyeRotation = camera.transform.rotation;
        float fov = camera.fieldOfView;
        typeof(NeonPauseMenu).GetMethod("Pause", Hidden).Invoke(menu, null);
        Require(menu.StartDrone(), "On-foot drone entry failed");
        var footDrone = NeonDroneMode.Active; footDrone.DiagnosticControl = true;
        float until = Time.realtimeSinceStartup + 2;
        while(Time.realtimeSinceStartup < until)
        {
            footDrone.Step(Vector3.up, new Vector2(.1f, 0), false, 0, Time.unscaledDeltaTime);
            Require(person.position == footPosition && person.rotation == footRotation && body.position == vehiclePosition, "On-foot player or parked vehicle moved");
            yield return null;
        }
        Require(Vector3.Distance(camera.transform.position, eye) > .05f, "On-foot camera could not leave its own capsule");
        footDrone.Restored += () => result.footReturn = walker.IsOnFoot && person.position == footPosition && person.rotation == footRotation &&
            body.position == vehiclePosition && Vector3.Distance(camera.transform.position, eye) < .0001f && Quaternion.Angle(camera.transform.rotation, eyeRotation) < .001f && Mathf.Abs(camera.fieldOfView-fov)<.0001f;
        footDrone.RequestExit(); yield return Until(() => !NeonDroneMode.IsActive, "On-foot exact perspective restoration");
        Require(result.footReturn, "On-foot state or eye perspective not restored");
    }
    void Finish(bool passed, string reason)
    {
        if (done) return; done = true; result.passed = passed; result.reason = reason; result.seconds = Time.realtimeSinceStartup - startTime;
        File.WriteAllText(Path.Combine(output, "Result.json"), JsonUtility.ToJson(result, true));
        Debug.Log("DRONE QA " + (passed ? "PASS " : "FAIL ") + reason);
        Application.logMessageReceived -= Log;
        Application.Quit(passed ? 0 : 1);
    }
}
