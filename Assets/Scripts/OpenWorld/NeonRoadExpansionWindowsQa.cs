using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Explicit Windows-only diagnostic. The production controller supplies every
// wheel force; only the initial placement of each independent fixture is set.
[DefaultExecutionOrder(12000)]
public sealed class NeonRoadExpansionWindowsQa : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] sealed class Fixture
    {
        public string road, district, failure, screenshot, lastSampledUtc, gear;
        public bool passed, curved, engineRunning, lastBraking;
        public float plannedMetres, drivenMetres, reachedMetres, maxDeviation, maxSpeedKmh, seconds, fps, onePercentLowFps;
        public float engineRpm, signedSpeedKmh, lastThrottle, roadGradePercent, sampledAtFixtureSeconds;
        public Vector3 sampledPosition;
        public int actualCameraRenders;
        public NeonRoadExpansionRenderProof.CameraState actualCamera;
        public NeonRoadExpansionRenderProof.FrameState beforeFrame, afterFrame;
        public int physicsSteps, groundedSteps, asphaltProbes, asphaltFailures, initialPlacements, routeTeleports, motionOutliers;
    }
    [Serializable] sealed class Issue { public string road, collider, kind; public Vector3 position; }
    [Serializable] sealed class Report
    {
        public bool passed, saveProtected, muted;
        public string reason, phase, graphics, quality, fpsScope = "Rendered engine-driven frames; diagnostic corridor probes enabled; loading and screenshots excluded";
        public float seconds;
        public int width, height, scannedRoads, lateralProbes, unsupportedProbes, staticObstacles;
        public List<Fixture> fixtures = new List<Fixture>();
        public List<Issue> issues = new List<Issue>();
        public NeonRoadExpansionRenderProof.CameraState initialCamera;
    }
    readonly Report report = new Report(); readonly List<Vector3> path = new List<Vector3>();
    readonly List<float> stations = new List<float>(), frames = new List<float>();
    readonly HashSet<string> scanned = new HashSet<string>();
    PrototypeCarController car; Rigidbody body; NeonWorldStreamer streamer; Transform anchor;
    Camera gameplayCamera; int actualRenders, fixtureRenderStart;
    FieldInfo gas, steer, brake, handbrake; Fixture current;
    string output; double began; float station, fixtureBegan, nextProbe, lastProgress, nextWrite;
    int segment, airSteps, scanCursor; bool driving, done; Vector3 previous;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-road-expansion-qa") < 0) return;
        new GameObject("Opt-in road expansion Windows QA").AddComponent<NeonRoadExpansionWindowsQa>();
    }
    IEnumerator Start()
    {
        began = Time.realtimeSinceStartupAsDouble; Application.runInBackground = true;
        IEnumerator work = Run();
        while (!done)
        {
            bool more = false; object next = null; Exception error = null;
            try { more = work.MoveNext(); if (more) next = work.Current; } catch (Exception e) { error = e; }
            if (error != null) { Finish(false, error.ToString()); yield break; }
            if (!more) yield break;
            yield return next;
        }
    }
    IEnumerator Run()
    {
        string[] args = Environment.GetCommandLineArgs(); int arg = Array.IndexOf(args, "-neon-road-expansion-qa");
        Require(arg + 1 < args.Length && Path.IsPathRooted(args[arg + 1]), "QA output must be an absolute directory");
        output = args[arg + 1]; Directory.CreateDirectory(output);
        for (int i = 0; i < 30; i++) yield return null;
        report.saveProtected = NeonSaveSystem.IsDiagnosticRun; report.muted = NeonAudioOutput.TestMuted;
        report.graphics = SystemInfo.graphicsDeviceName + " / " + SystemInfo.graphicsDeviceType;
        Require(report.saveProtected && report.muted, "Use -neon-mute-audio and diagnostic flags");
        Require(Array.IndexOf(args, "-neon-skip-menu") >= 0 && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "Use -neon-skip-menu and a rendered Windows player");
        report.phase = "waiting for production startup loading"; float startupDeadline = Time.realtimeSinceStartup + 240f;
        while (NeonWorldLoading.IsLoading || (car = FindAnyObjectByType<PrototypeCarController>()) == null || !car.enabled || Time.timeScale <= 0)
        { Require(Time.realtimeSinceStartup < startupDeadline, "Startup loading exceeded 240 seconds: " + NeonWorldLoading.Stage); yield return null; }
        Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
        Require(NeonGameSettings.Instance != null, "Graphics settings unavailable"); NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(2);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        for (int i = 0; i < 3; i++) yield return null;
        report.width = Screen.width; report.height = Screen.height; report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
        streamer = FindAnyObjectByType<NeonWorldStreamer>();
        Require(car != null && streamer != null, "Production vehicle or procedural streamer missing"); body = car.GetComponent<Rigidbody>();
        var pause = FindAnyObjectByType<NeonPauseMenu>();
        if (pause != null && NeonPauseMenu.IsPaused) typeof(NeonPauseMenu).GetMethod("Resume", Private).Invoke(pause, null);
        Time.timeScale = 1f;
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Private).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>(); if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Villa exit failed");
        var selector = car.GetComponent<VillaVehicleSelection>();
        Require(selector != null && (bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private).Invoke(selector, new object[] { "bmw_m4_f82", false }), "F82 unavailable");
        typeof(PrototypeCarController).GetField("manualTransmission", Private).SetValue(car, false);
        gas = typeof(PrototypeCarController).GetField("throttle", Private); steer = typeof(PrototypeCarController).GetField("steering", Private);
        brake = typeof(PrototypeCarController).GetField("braking", Private); handbrake = typeof(PrototypeCarController).GetField("handbraking", Private);
        Require(gas != null && steer != null && brake != null && handbrake != null, "Production input adapter unavailable");
        var follow = FindFirstObjectByType<PrototypeFollowCamera>(); gameplayCamera = follow != null ? follow.GetComponent<Camera>() : null;
        Require(gameplayCamera != null, "Actual production follow camera missing"); report.initialCamera = NeonRoadExpansionRenderProof.Snapshot(gameplayCamera);
        follow.enabled = true; follow.SetForceChaseView(true);
        NeonWorldLoading.DismissCover(); NeonWorldLoading.ClearGarageLaunchCover(); NeonLaunchCover.Hide();
        NeonRoadExpansionRenderProof.EnsureWorldCamera(gameplayCamera); RenderPipelineManager.endCameraRendering += OnRendered;
        anchor = new GameObject("Transient road expansion streaming anchor").transform;
        var selected = SelectRoads(); Require(selected.Count == 4, "Four suitable distinct map-road fixtures unavailable");
        if(NeonMasterPlanRoundabouts.Enabled)selected.Add(RoundaboutRoute());
        foreach (var road in selected)
        {
            current = new Fixture { road = road.id, district = NeonWorldExpansionPlan.ForCell(road.cellX, road.cellZ).district, curved = Bend(road) > 12f };
            report.fixtures.Add(current); report.phase = "loading " + road.id; fixtureBegan = Time.realtimeSinceStartup;
            BuildPath(road); body.constraints = RigidbodyConstraints.FreezeAll; Input(0, 0, true);
            anchor.position = path[path.Count / 2]; streamer.player = anchor; streamer.CoveredBurst = true;
            while (!streamer.NeighborhoodReadyAt(anchor.position, 1)) { Require(Time.realtimeSinceStartup - fixtureBegan < 120f, "Fixture streaming timeout"); yield return null; }
            body.position = path[0] + Vector3.up * .85f; body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(path[1] - path[0], Vector3.up));
            body.linearVelocity = body.angularVelocity = Vector3.zero; Physics.SyncTransforms(); current.initialPlacements++;
            streamer.player = car.transform; streamer.CoveredBurst = false;
            for (int i = 0; i < 12; i++) yield return null;
            car.ResetDrivetrainForVehicleSelection(); car.ClearDriverInput(); car.EngineRunning = true; Input(0, 0, true);
            body.constraints = RigidbodyConstraints.None; float settle = Time.realtimeSinceStartup + 8f;
            while (Contacts() < 3 && Time.realtimeSinceStartup < settle) yield return null;
            Require(Contacts() >= 3, "F82 did not settle on " + road.id);
            Capture("start"); yield return new WaitForEndOfFrame();
            current.beforeFrame = NeonRoadExpansionRenderProof.Capture(Path.Combine(output, report.fixtures.Count.ToString("D2") + "-gameplay-before.png"));
            Require(current.beforeFrame.valid, "Actual gameplay framebuffer blank before physical drive");
            for (int i = 0; i < 3; i++) yield return null;
            frames.Clear(); station = nextProbe = 0f; segment = airSteps = 0;
            fixtureRenderStart = actualRenders; previous = body.position; lastProgress = Time.realtimeSinceStartup; report.phase = "driving " + road.id; driving = true;
            while (driving && !done) yield return null;
            if (done) yield break;
            Input(0, 0, true); current.seconds = Time.realtimeSinceStartup - fixtureBegan; Metrics();
            current.actualCameraRenders = actualRenders - fixtureRenderStart; current.actualCamera = NeonRoadExpansionRenderProof.Snapshot(gameplayCamera);
            yield return new WaitForEndOfFrame();
            current.afterFrame = NeonRoadExpansionRenderProof.Capture(Path.Combine(output, report.fixtures.Count.ToString("D2") + "-gameplay-after.png"));
            Require(current.afterFrame.valid && current.actualCameraRenders >= frames.Count * .95f, "Actual gameplay rendering absent during physical-drive FPS measurement");
            Capture("finish");
            current.passed = current.reachedMetres >= current.plannedMetres - 5f && current.drivenMetres >= current.plannedMetres * .95f &&
                current.physicsSteps >= 100 && current.groundedSteps >= current.physicsSteps * .95f && current.asphaltProbes >= (current.plannedMetres < 150f ? 4 : 8) && current.asphaltFailures == 0 && current.motionOutliers == 0;
            Require(current.passed, "Drive contact, asphalt, distance or motion gate failed: " + JsonUtility.ToJson(current)); Write();
        }
        // Scan every currently loaded map corridor, including streets that are
        // not one of the four engine-driven fixtures. This is geometry QA only.
        while (ScanLoaded()) yield return null;
        Require(report.scannedRoads > 0 && report.unsupportedProbes == 0 && report.staticObstacles == 0, "Loaded map-road corridor collision audit failed");
        Finish(true, report.fixtures.Count+" independent continuous F82 drives, including the authored roundabout; no within-fixture teleports; real contacts, asphalt, rendered FPS and static corridor audits");
    }
    NeonWorldExpansionPlan.Road RoundaboutRoute()
    {
        Vector3 centre=NeonMasterPlanRoundabouts.Center;
        Vector3 from=centre+Vector3.left*85f+Vector3.back*3.5f;
        Vector3 to=centre+Vector3.forward*85f+Vector3.right*3.5f;
        var gps=new NeonGpsRoute();
        Require(gps.Calculate(from+Vector3.up*.8f,new Vector2(to.x,to.z),NeonGpsRoute.TargetLevel.Ground),"Roundabout engine-drive GPS unavailable");
        var points=new List<Vector3>(gps.WorldPoints);float length=0f;
        for(int i=1;i<points.Count;i++)length+=Vector3.Distance(points[i-1],points[i]);
        Require(length>195f&&length<450f,"Roundabout test must use the real circular junction");
        // This is only an input route over existing asphalt; no geometry or
        // scene object is created for the fixture. GPS already offsets lanes.
        return new NeonWorldExpansionPlan.Road{id="qa:roundabout:gps-west-to-north",cellX=9,cellZ=3,width=0f,length=length,points=points.ToArray()};
    }
    List<NeonWorldExpansionPlan.Road> SelectRoads()
    {
        var candidates = new List<NeonWorldExpansionPlan.Road>();
        foreach (var r in NeonWorldExpansionPlan.Roads)
            if (r.masterPlan && r.length >= (NeonWorldExpansionPlan.ForCell(r.cellX, r.cellZ).character == NeonWorldExpansionPlan.Character.Urban ? 105f : 205f) && r.points.Length > 3 && Bend(r) < 110f) candidates.Add(r);
        candidates.Sort((a, b) => string.CompareOrdinal(a.id, b.id)); var chosen = new List<NeonWorldExpansionPlan.Road>(); var districts = new HashSet<string>();
        for (int slot = 0; slot < 4; slot++)
        {
            NeonWorldExpansionPlan.Road best = null; float score = float.NegativeInfinity;
            foreach (var r in candidates)
            {
                if (chosen.Contains(r)) continue; var c = NeonWorldExpansionPlan.ForCell(r.cellX, r.cellZ);
                if (slot > 0 && r.length < 205f) continue;
                float s = Mathf.Min(r.length, 450f) * .01f + (districts.Contains(c.district) ? 0 : 100);
                if (slot == 0 && c.character == NeonWorldExpansionPlan.Character.Urban) s += 1000;
                if (slot == 1 && Bend(r) > 12f) s += 1000;
                if (s > score) { score = s; best = r; }
            }
            if (best == null) break; chosen.Add(best); districts.Add(NeonWorldExpansionPlan.ForCell(best.cellX, best.cellZ).district);
        }
        Require(chosen.Count > 0 && NeonWorldExpansionPlan.ForCell(chosen[0].cellX, chosen[0].cellZ).character == NeonWorldExpansionPlan.Character.Urban, "No suitable actual city fixture");
        Require(chosen.Exists(r => Bend(r) > 12f), "No suitable curved fixture"); return chosen;
    }
    static float Bend(NeonWorldExpansionPlan.Road r)
    {
        float total = 0f;
        for (int i = 2; i < r.points.Length; i++) total += Vector3.Angle(Vector3.ProjectOnPlane(r.points[i - 1] - r.points[i - 2], Vector3.up), Vector3.ProjectOnPlane(r.points[i] - r.points[i - 1], Vector3.up));
        return total;
    }
    void BuildPath(NeonWorldExpansionPlan.Road road)
    {
        var surface=OpenWorldLandscape.CreateExpansionJunctionWarp(road);
        bool shortCity = road.length < 205f && NeonWorldExpansionPlan.ForCell(road.cellX, road.cellZ).character == NeonWorldExpansionPlan.Character.Urban;
        path.Clear(); stations.Clear(); float trim = shortCity ? 12f : 22f, walked = 0f, end = Mathf.Min(road.length - trim, 420f);
        for (int i = 1; i < road.points.Length; i++)
        {
            Vector3 a = road.points[i - 1], b = road.points[i], d = b - a; float span = d.magnitude;
            for (float s = Mathf.Max(trim, walked); s < Mathf.Min(end, walked + span); s += 2f)
            {
                float t=(s-walked)/Mathf.Max(.001f,span);
                Vector3 right=Vector3.Lerp(RoadRight(road,i-1),RoadRight(road,i),t)*Mathf.Min(road.width*.25f,2.4f);
                Vector3 p=surface.Warp(Vector3.Lerp(a,b,t)+right,0f);
                if(path.Count==0||Vector3.Distance(path[path.Count-1],p)>.1f)path.Add(p);
            }
            walked += span; if (walked >= end) break;
        }
        stations.Add(0); for (int i = 1; i < path.Count; i++) stations.Add(stations[i - 1] + Vector3.Distance(path[i - 1], path[i]));
        current.plannedMetres = stations[stations.Count - 1]; Require(current.plannedMetres >= (shortCity ? 70f : 150f), "Fixture route shorter than required city/region coverage");
    }
    Vector3 At(float s)
    {
        int i = stations.BinarySearch(Mathf.Clamp(s, 0, current.plannedMetres)); if (i >= 0) return path[i]; i = ~i;
        if (i >= path.Count) return path[path.Count - 1]; return Vector3.Lerp(path[i - 1], path[i], Mathf.InverseLerp(stations[i - 1], stations[i], s));
    }
    void LateUpdate()
    {
        if (done) return;
        if (gameplayCamera != null) NeonRoadExpansionRenderProof.EnsureWorldCamera(gameplayCamera);
        if (!driving) return;
        try
        {
            float best = float.PositiveInfinity, tBest = 0; int index = segment;
            for (int i = Mathf.Max(0, segment - 2); i < Mathf.Min(path.Count - 1, segment + 25); i++)
            { Vector3 a = path[i] + Vector3.up * .8f, d = path[i + 1] - path[i]; float t = Mathf.Clamp01(Vector3.Dot(body.position - a, d) / Mathf.Max(.001f, d.sqrMagnitude)); float q = (body.position - a - d * t).sqrMagnitude; if (q < best) { best = q; index = i; tBest = t; } }
            segment = Mathf.Max(segment, index); float next = Mathf.Lerp(stations[index], stations[index + 1], tBest);
            if (next > station + .15f) { station = next; lastProgress = Time.realtimeSinceStartup; }
            float deviation = Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(At(station).x, At(station).z));
            current.maxDeviation = Mathf.Max(current.maxDeviation, deviation); current.maxSpeedKmh = Mathf.Max(current.maxSpeedKmh, car.SpeedKmh);
            float moved = Vector3.Distance(previous, body.position); if (moved > Mathf.Max(8f, Time.unscaledDeltaTime * 70f)) current.motionOutliers++;
            current.drivenMetres += moved; previous = body.position; current.reachedMetres = station; frames.Add(Time.unscaledDeltaTime);
            Require(deviation < 3.3f && airSteps < 30, "Vehicle left supported lane"); Require(Time.realtimeSinceStartup - lastProgress < 20f, "Vehicle stalled");
            Require(Time.realtimeSinceStartup - fixtureBegan < 120f, "Fixture exceeded 120 seconds");
            float limit = 43f;
            for (float a = 6; a <= 40; a += 6)
            { Vector3 p = At(station + a - 4), q = At(station + a), r = At(station + a + 4); float k = 2 * Vector3.Cross(q - p, r - q).magnitude / Mathf.Max(.001f, (q - p).magnitude * (r - q).magnitude * (r - p).magnitude); limit = Mathf.Min(limit, Mathf.Sqrt(1.6f / Mathf.Max(k, .0001f)) * 3.6f); }
            Vector3 local = body.transform.InverseTransformPoint(At(station + Mathf.Clamp(4f + car.SpeedKmh * .12f, 5f, 11f)) + Vector3.up * .8f);
            float angle = Mathf.Atan2(2 * car.Wheelbase * local.x, Mathf.Max(1, local.x * local.x + local.z * local.z)) * Mathf.Rad2Deg;
            float demand = car.SpeedKmh < limit - 1 ? Mathf.Clamp(.13f + (limit - car.SpeedKmh) * .04f, .13f, .48f) : 0;
            // The real F82 clutch needs a decisive accelerator demand on the
            // map's 12% grades. Do not disguise rollback with force or pose edits.
            if (demand > 0 && (car.SpeedKmh < 12f || station < 15f))
                demand = Vector3.Dot(body.linearVelocity, body.transform.forward) < .2f ? 1f : Mathf.Max(demand, .85f);
            Input(demand, car.SteeringInputForAngle(angle), car.SpeedKmh > limit + 1.5f);
            if (station >= nextProbe) { current.asphaltProbes++; if (!RoadHit(body.position, true)) current.asphaltFailures++; nextProbe = station + 15f; }
            if (station >= current.plannedMetres - 4f) driving = false;
        }
        catch (Exception e) { Finish(false, e.ToString()); }
    }
    void OnRendered(ScriptableRenderContext context, Camera camera) { if (camera == gameplayCamera && camera.enabled && camera.cullingMask != 0 && camera.targetTexture == null && !NeonWorldLoading.SuppressCameraRendering(camera)) actualRenders++; }
    void FixedUpdate() { if (driving && !done) { current.physicsSteps++; if (Contacts() >= 3) { current.groundedSteps++; airSteps = 0; } else airSteps++; } }
    int Contacts() { int n = 0; foreach (var w in car.wheels) if (w?.collider != null && w.collider.GetGroundHit(out _)) n++; return n; }
    void Input(float g, float s, bool b) { gas.SetValue(car, g); steer.SetValue(car, s); brake.SetValue(car, b); handbrake.SetValue(car, false); }
    bool RoadHit(Vector3 p, bool vehicle)
    {
        foreach (var h in Physics.RaycastAll(p + Vector3.up * (vehicle ? .25f : .35f), Vector3.down, vehicle ? 3f : .8f, ~0, QueryTriggerInteraction.Ignore))
            if (h.collider.attachedRigidbody == null && h.normal.y > .75f)
            { if (!vehicle && NeonRoadFastTravel.IsRoadSurface(h.collider)) return true; var r = h.collider.GetComponent<Renderer>(); if (r != null && Array.IndexOf(r.sharedMaterials, NeonRoadSurface.Shared) >= 0) return true; }
        return false;
    }
    bool ScanLoaded()
    {
        if (streamer == null) return false; var roads = NeonWorldExpansionPlan.Roads;
        for (int n = 0; n < roads.Count; n++)
        {
            var road = roads[(scanCursor++) % roads.Count]; if (!road.masterPlan || scanned.Contains(road.id) || !streamer.NeighborhoodReadyAt(road.points[road.points.Length / 2], 0)) continue;
            scanned.Add(road.id); report.scannedRoads++;
            var surface=OpenWorldLandscape.CreateExpansionJunctionWarp(road);
            for (int i = 1; i < road.points.Length; i += 5)
            {
                Vector3 p = road.points[i], d = road.points[Mathf.Min(road.points.Length - 1, i + 1)] - road.points[Mathf.Max(0, i - 1)], right = new Vector3(d.z, 0, -d.x).normalized;
                for (int lane = -1; lane <= 1; lane++)
                {
                    Vector3 q = surface.Warp(p + right * lane * road.width * .26f,0f); report.lateralProbes++;
                    if (!RoadHit(q, false)) { report.unsupportedProbes++; IssueAt(road.id, "", "unsupported road", q); }
                    foreach (var h in Physics.RaycastAll(q + Vector3.up * 4f, Vector3.down, 3.65f, ~0, QueryTriggerInteraction.Ignore))
                        if (h.collider.attachedRigidbody == null && h.collider.GetComponentInParent<CharacterController>() == null && !NeonWorldStreamer.IsPreparingTransform(h.transform) && h.point.y > q.y + .35f)
                        { report.staticObstacles++; IssueAt(road.id, h.collider.name, "static above driving surface", h.point); break; }
                }
            }
            return true;
        }
        return false;
    }
    static Vector3 RoadRight(NeonWorldExpansionPlan.Road road,int index)
    {
        Vector3 direction=road.points[Mathf.Min(road.points.Length-1,index+1)]-road.points[Mathf.Max(0,index-1)];
        return new Vector3(direction.z,0,-direction.x).normalized;
    }
    void IssueAt(string road, string collider, string kind, Vector3 p) { if (report.issues.Count < 200) report.issues.Add(new Issue { road = road, collider = collider, kind = kind, position = p }); }
    void Update()
    {
        if (done) return;
        try { if (Time.realtimeSinceStartupAsDouble - began > 600) { Finish(false, "Overall 600 second timeout"); return; } if (output != null && Time.realtimeSinceStartup >= nextWrite) { ScanLoaded(); Write(); nextWrite = Time.realtimeSinceStartup + 5; } }
        catch (Exception e) { Finish(false, e.ToString()); }
    }
    void Metrics()
    {
        if (current == null || frames.Count == 0) return; float sum = 0; foreach (float dt in frames) sum += dt; current.fps = frames.Count / sum;
        var sorted = new List<float>(frames); sorted.Sort(); int count = Mathf.Max(1, Mathf.CeilToInt(sorted.Count * .01f)); sum = 0;
        for (int i = sorted.Count - count; i < sorted.Count; i++) sum += sorted[i]; current.onePercentLowFps = count / sum;
    }
    void Capture(string suffix)
    {
        string file = Path.Combine(output, report.fixtures.Count.ToString("D2") + "-" + suffix + ".png");
        var owner = new GameObject("Actual Windows expansion QA camera"); var camera = owner.AddComponent<Camera>(); camera.enabled = false;
        camera.nearClipPlane = .1f; camera.farClipPlane = 1500f; camera.fieldOfView = 62f; owner.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
        Vector3 eye = body.position - body.transform.forward * 8f + Vector3.up * 3.2f; camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(body.position + body.transform.forward * 10f - eye));
        var target = new RenderTexture(1280, 720, 24); var texture = new Texture2D(1280, 720, TextureFormat.RGB24, false); var before = RenderTexture.active;
        try { camera.targetTexture = target; camera.Render(); RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); texture.Apply(); File.WriteAllBytes(file, texture.EncodeToPNG()); current.screenshot = file; }
        finally { camera.targetTexture = null; RenderTexture.active = before; Destroy(target); Destroy(texture); Destroy(owner); }
    }
    void RecordDriverState()
    {
        if (current == null || car == null || body == null) return;
        current.lastSampledUtc = DateTime.UtcNow.ToString("O"); current.sampledAtFixtureSeconds = Time.realtimeSinceStartup - fixtureBegan;
        current.sampledPosition = body.position; current.engineRunning = car.EngineRunning; current.engineRpm = car.EngineRpm; current.gear = car.GearLabel;
        current.signedSpeedKmh = Vector3.Dot(body.linearVelocity, body.transform.forward) * 3.6f; current.lastThrottle = car.ThrottleInput;
        current.lastBraking = brake != null && (bool)brake.GetValue(car);
        if (path.Count > 1) { Vector3 rise = At(station + 5f) - At(station); current.roadGradePercent = rise.y / Mathf.Max(.001f, new Vector2(rise.x, rise.z).magnitude) * 100f; }
    }
    void Write() { report.seconds = (float)(Time.realtimeSinceStartupAsDouble - began); if (!done) RecordDriverState(); if (output != null) File.WriteAllText(Path.Combine(output, "Windows-RoadExpansion-Progress.json"), JsonUtility.ToJson(report, true)); Debug.Log("ROAD EXPANSION QA " + report.phase + " / " + report.seconds.ToString("F1") + " s / driven=" + (current == null ? "0" : current.drivenMetres.ToString("F0"))); }
    static void Require(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
    void Finish(bool passed, string reason)
    {
        if (done) return; RecordDriverState(); done = true; driving = false; Metrics(); report.passed = passed; report.reason = reason; RenderPipelineManager.endCameraRendering -= OnRendered;
        if (current != null && gameplayCamera != null) { current.actualCamera = NeonRoadExpansionRenderProof.Snapshot(gameplayCamera); current.actualCameraRenders = actualRenders - fixtureRenderStart; }
        if (current != null && !current.passed) { current.failure = reason; current.seconds = Time.realtimeSinceStartup - fixtureBegan; }
        try { if (car != null) car.ClearDriverInput(); if (streamer != null) { streamer.CoveredBurst = false; if (car != null) streamer.player = car.transform; } Write(); if (output != null) File.WriteAllText(Path.Combine(output, "Windows-RoadExpansion.json"), JsonUtility.ToJson(report, true)); }
        catch (Exception e) { Debug.LogError("QA report write failed: " + e); }
        Debug.Log("ROAD EXPANSION WINDOWS " + (passed ? "PASS " : "FAIL ") + JsonUtility.ToJson(report)); Application.Quit(passed ? 0 : 1);
    }
}
