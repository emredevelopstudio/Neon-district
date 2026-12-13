using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Explicit Windows-only visual survey. Screenshots are untouched game-framebuffer
/// captures, with the production materials, lighting and camera post processing.
/// Survey placements are teleports; this is not a driving or physics benchmark.
/// </summary>
[DefaultExecutionOrder(12500)]
public sealed class NeonReferenceRoadQa : MonoBehaviour
{
    const string Flag = "-neon-reference-road-qa";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static string requestedOutput;
    static bool raceSurvey;

    [Serializable] sealed class Report
    {
        public bool passed, diagnostic, muted, focused, daylight, groundingPassed, lightingCyclePassed;
        public string reason, unity, buildGuid, gpu, graphicsApi, colourSpace, quality, vehicle, captureMethod;
        public int width, height, screenshots, placements, loadedChunks, vSync, targetFrameRate, globalMipLimit;
        public float elapsedSeconds, renderScale, asphaltMetresPerTile;
        public string asphaltShader;
        public List<TextureInfo> textures = new List<TextureInfo>();
        public List<Photo> photos = new List<Photo>();
        public List<string> issues = new List<string>();
        public NeonRoadGroundingQa.Report grounding = new NeonRoadGroundingQa.Report();
    }
    [Serializable] sealed class TextureInfo
    {
        public string slot, texture, format, filter;
        public int width, height, mipCount, aniso;
        public float bias;
    }
    [Serializable] sealed class Photo
    {
        public string name, file, cameraMode, roadCollider, roadMaterial;
        public Vector3 carPosition, cameraPosition, cameraEuler, targetSurface;
        public float fov, meanFrameMs, medianFrameMs, p95FrameMs, maximumFrameMs;
        public float asphaltMetresPerTile, albedoGain, albedoContrast, normalStrength, smoothnessMultiplier;
        public int samples, loadedChunks, asphaltRenderers, whitePaintRenderers, yellowPaintRenderers;
        public bool focused, postProcessing, asphaltProbePassed, framebufferValid;
        public List<RendererInfo> renderers = new List<RendererInfo>();
    }
    [Serializable] sealed class RendererInfo
    {
        public string hierarchy, mesh, material, shader;
        public int vertices, submesh;
        public Vector3 boundsCenter, boundsSize;
        public bool propertyBlock;
    }
    sealed class Site
    {
        public string name;
        public Vector3 surface, heading, eye, look;
        public bool chase, local, probe = true;
        public float fov = 60;
    }

    readonly Report report = new Report();
    readonly HashSet<Transform> checkedChunks = new HashSet<Transform>();
    string output;
    bool done;
    double started;
    PrototypeCarController car;
    Rigidbody body;
    PrototypeFollowCamera follow;
    Camera live;
    NeonWorldStreamer streamer;
    NeonCityLighting lighting;
    Material asphalt, whitePaint, yellowPaint;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor) return;
        string[] args = Environment.GetCommandLineArgs();
        raceSurvey = Array.IndexOf(args, "-neon-race-asphalt-qa") >= 0;
        int index = Array.IndexOf(args, raceSurvey ? "-neon-race-asphalt-qa" : Flag);
        if (index < 0) return;
        if (index + 1 >= args.Length || args[index + 1].StartsWith("-", StringComparison.Ordinal))
        { Debug.LogError(Flag + " requires an absolute output directory"); Application.Quit(2); return; }
        requestedOutput = Path.GetFullPath(args[index + 1]);
        new GameObject("Opt-in reference road framebuffer survey").AddComponent<NeonReferenceRoadQa>();
    }

    IEnumerator Start()
    {
        output = requestedOutput;
        Directory.CreateDirectory(output);
        started = Time.realtimeSinceStartupAsDouble;
        Application.runInBackground = true;
        // These settings are transient and never written to saved preferences.
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        yield return Guard(Run());
    }

    IEnumerator Guard(IEnumerator work)
    {
        // Explicit stack also catches exceptions thrown by nested site coroutines.
        var stack = new Stack<IEnumerator>();
        stack.Push(work);
        while (!done && stack.Count > 0)
        {
            bool more = false; object next = null; Exception error = null;
            try { more = stack.Peek().MoveNext(); if (more) next = stack.Peek().Current; }
            catch (Exception e) { error = e; }
            if (error != null) { Finish(false, error.ToString()); yield break; }
            if (!more) { stack.Pop(); continue; }
            if (next is IEnumerator nested) stack.Push(nested);
            else yield return next;
        }
    }

    IEnumerator Run()
    {
        for (int i = 0; i < 45; i++) yield return null;
        report.diagnostic = NeonSaveSystem.IsDiagnosticRun;
        report.muted = NeonAudioOutput.TestMuted;
        Require(report.diagnostic && report.muted, "Pass -neon-mute-audio; diagnostic save protection and output mute required");
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "A real Windows graphics device is required");
        var pause = FindAnyObjectByType<NeonPauseMenu>();
        if (pause != null && NeonPauseMenu.IsPaused) typeof(NeonPauseMenu).GetMethod("Resume", Private).Invoke(pause, null);
        Time.timeScale = 1;
        car = FindAnyObjectByType<PrototypeCarController>();
        Require(car != null, "Production vehicle missing");
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Private).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Cannot leave interior for road survey");
        body = car.GetComponent<Rigidbody>();
        Require(body != null, "Production rigidbody missing");
        car.ClearDriverInput(); car.enabled = false;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.constraints = RigidbodyConstraints.FreezeAll;
        body.isKinematic = true;
        var selection = car.GetComponent<VillaVehicleSelection>();
        if(selection!=null)
            Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private).Invoke(selection,new object[]{"bmw_m4_f82",false}),"Diagnostic BMW reference vehicle missing");
        report.vehicle = selection != null ? selection.ActiveVehicleId : car.name;
        streamer = FindAnyObjectByType<NeonWorldStreamer>();
        Require(streamer != null && streamer.enabled, "Production streamer missing");
        streamer.player = car.transform;
        follow = FindAnyObjectByType<PrototypeFollowCamera>();
        Require(follow != null, "Production follow camera missing");
        follow.target = car.transform;
        follow.SetShowroomActive(false);
        follow.SetForceChaseView(true);
        live = follow.GetComponent<Camera>();
        Require(live != null, "Production camera missing");
        live.enabled = true;
        live.targetTexture = null;
        lighting = FindAnyObjectByType<NeonCityLighting>();
        Require(lighting != null, "Production daylight controller missing");
        lighting.SetNight(false);
        report.daylight = !lighting.IsNight;
        asphalt = NeonRoadSurface.Shared;
        whitePaint = Resources.Load<Material>("NeonRoads/WhitePaint");
        yellowPaint = Resources.Load<Material>("NeonRoads/YellowPaint");
        Require(asphalt != null && whitePaint != null && yellowPaint != null, "Shared reference road materials missing");
        report.asphaltShader = asphalt.shader.name;
        Require(report.asphaltShader == NeonRoadSurface.ShaderName, "Asphalt shader mismatch");
        report.asphaltMetresPerTile = asphalt.GetFloat("_MetresPerTile");
        report.unity = Application.unityVersion; report.buildGuid = Application.buildGUID;
        report.gpu = SystemInfo.graphicsDeviceName; report.graphicsApi = SystemInfo.graphicsDeviceType.ToString();
        report.colourSpace = QualitySettings.activeColorSpace.ToString();
        report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
        report.globalMipLimit = QualitySettings.globalTextureMipmapLimit;
        report.renderScale = (GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset)?.renderScale ?? 1;
        report.vSync = QualitySettings.vSyncCount; report.targetFrameRate = Application.targetFrameRate;
        report.captureMethod = "ScreenCapture.CaptureScreenshotAsTexture after WaitForEndOfFrame. Original production framebuffer including HUD; no replacement materials, colour edits, supersampling or isolated render scene. Manual camera poses except explicitly named production chase view. Teleported survey, not a driving test. Frame intervals include the complete game and are not isolated shader timings.";
        foreach (string slot in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_AggregateMap", "_AggregateNormal", "_WearMap" })
        {
            if (!asphalt.HasProperty(slot) || !(asphalt.GetTexture(slot) is Texture2D t)) continue;
            report.textures.Add(new TextureInfo { slot = slot, texture = t.name, width = t.width, height = t.height,
                format = t.format.ToString(), mipCount = t.mipmapCount, filter = t.filterMode.ToString(), aniso = t.anisoLevel, bias = t.mipMapBias });
        }
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-road-lighting-diagnosis") >= 0)
        {
            yield return Survey(Sites()[4]);
            yield return DiagnoseLighting();
            Finish(report.issues.Count == 0, "Controlled road lighting diagnosis; temporary renderer changes restored.");
            yield break;
        }
        if (raceSurvey)
        {
            yield return RaceSites();
            Require(report.photos.Count == 10, "Incomplete circuit survey");
            Finish(report.issues.Count == 0, "Ring, Ridge and Suzuka asphalt inspection: ten Windows framebuffers, shared material audit and collider probes. Teleported inspection, not a driving test.");
            yield break;
        }
        foreach (Site site in Sites()) yield return Survey(site);
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-environment-lighting-qa") >= 0)
            yield return VerifyLightingCycle();
        Require(report.photos.Count >= 14, "Incomplete reference photo survey");
        int yellows = 0, whites = 0;
        foreach (Photo photo in report.photos) { yellows += photo.yellowPaintRenderers; whites += photo.whitePaintRenderers; }
        Require(yellows > 0 && whites > 0, "No live shared yellow/white marking renderers observed");
        report.groundingPassed = report.grounding.roadBeds > 0 && report.issues.Count == 0;
        report.grounding.passed = report.groundingPassed;
        report.grounding.reason = "Checks on streamed production chunks visited by the framebuffer survey; no replacement road meshes. See issues for any failures.";
        Finish(report.issues.Count == 0, report.issues.Count == 0
            ? "Windows framebuffer survey completed; independent visual comparison remains necessary. All recorded road probes use the shared asphalt and sampled road-bed checks passed."
            : "Screenshots completed with reported surface/grounding issues; inspect report before accepting.");
    }

    IEnumerator RaceSites()
    {
        Vector3 ringSurface = NeonRingCircuit.Surface(120f, 0);
        body.position = ringSurface + Vector3.up*.82f;
        body.rotation = Quaternion.LookRotation(NeonRingCircuit.Forward(120f));
        car.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
        double deadline = Time.realtimeSinceStartupAsDouble + 180;
        while (!NeonRingRuntime.EnsureAvailable() || !NeonRingRuntime.Instance.EnvironmentReady)
        { Require(Time.realtimeSinceStartupAsDouble < deadline, "Ring environment timeout"); yield return null; }
        Vector3 ringForward=NeonRingCircuit.Forward(120f);
        yield return Survey(new Site { name="01-Neon-Ring-Fahrzeugkamera",surface=ringSurface,heading=ringForward,chase=true });
        Vector3 close=NeonRingCircuit.Surface(145f,2f);
        yield return Survey(new Site { name="02-Neon-Ring-Asphalt-Nahaufnahme",surface=ringSurface,heading=ringForward,
            eye=close+Vector3.up*1.1f-ringForward*1.5f,look=close,fov=60 });
        Vector3 corner=NeonRingCircuit.Point(NeonRingCircuit.Length*.45f);
        Vector3 cornerForward=NeonRingCircuit.Forward(NeonRingCircuit.Length*.45f);
        yield return Survey(new Site { name="03-Neon-Ring-Kurve-Kerbs",surface=corner,heading=cornerForward,
            eye=corner-cornerForward*8+Vector3.up*3,look=corner+cornerForward*8,fov=65 });
        Vector3 pit=NeonRingCircuit.PitPoint(180f);
        yield return Survey(new Site { name="04-Neon-Ring-Boxengasse",surface=pit,heading=NeonRingCircuit.Forward(180f),chase=true });

        Vector3 suzuka=NeonSuzukaCircuit.Point(100f);
        body.position=suzuka+Vector3.up*.82f;body.rotation=Quaternion.LookRotation(NeonSuzukaCircuit.Forward(100f));
        car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
        deadline=Time.realtimeSinceStartupAsDouble+180;
        while(!NeonSuzukaRuntime.EnsureAvailable()||!NeonSuzukaRuntime.Instance.Ready)
        {Require(Time.realtimeSinceStartupAsDouble<deadline,"Suzuka loading timeout");yield return null;}
        yield return Survey(new Site { name="05-Suzuka-Fahrzeugkamera",surface=suzuka,heading=NeonSuzukaCircuit.Forward(100f),chase=true,local=true });
        Vector3 suzukaClose=NeonSuzukaCircuit.Surface(125f,2f),suzukaForward=NeonSuzukaCircuit.Forward(125f);
        yield return Survey(new Site { name="06-Suzuka-Asphalt-Nahaufnahme",surface=suzuka,heading=suzukaForward,
            eye=suzukaClose+Vector3.up*1.1f-suzukaForward*1.5f,look=suzukaClose,fov=60,local=true });
        yield return Survey(new Site { name="07-Suzuka-Boxengasse",surface=NeonSuzukaCircuit.PitPoint(180f),heading=NeonSuzukaCircuit.Forward(180f),chase=true,local=true });

        // Use the real session path, including its local-scene loading gate.
        body.isKinematic=false; body.constraints=RigidbodyConstraints.FreezeAll;
        body.position=NeonRidgeEntrance.Center+Vector3.up*.82f;
        body.rotation=Quaternion.LookRotation(Vector3.right);
        body.linearVelocity=body.angularVelocity=Vector3.zero;
        car.transform.SetPositionAndRotation(body.position,body.rotation); Physics.SyncTransforms();
        car.enabled=true;follow.enabled=true;
        for(int i=0;i<10;i++)yield return null;
        var session=car.GetComponent<NeonRidgeSession>();
        Require(session!=null&&session.OpenEntrance(), "Ridge entrance did not open");
        Require(session.StartRace(), "Ridge session did not start");
        deadline=Time.realtimeSinceStartupAsDouble+180;
        while(NeonWorldLoading.IsLoading||session.MenuOpen)
        { Require(Time.realtimeSinceStartupAsDouble<deadline,"Ridge loading timeout");yield return null; }
        var ridge=FindAnyObjectByType<NeonRidgeCircuit>();Require(ridge!=null,"Production Ridge circuit missing");
        // Freeze the inspection; preserve ordinary race timing and handling code.
        session.enabled=false;car.enabled=false;car.ClearDriverInput();
        body.linearVelocity=body.angularVelocity=Vector3.zero;body.constraints=RigidbodyConstraints.FreezeAll;body.isKinematic=true;
        foreach(string name in new[]{"Road","Pit lane","Paddock floor","Left curb","Right curb"})
            Require(ridge.transform.Find(name).GetComponent<MeshRenderer>().sharedMaterial==asphalt,"Ridge asphalt mismatch: "+name);
        yield return Survey(new Site { name="08-Neon-Ridge-Fahrzeugkamera",surface=ridge.Point(717),heading=ridge.Forward(717),chase=true,local=true });
        Vector3 near=ridge.Point(80);Vector3 forward=ridge.Forward(80);
        yield return Survey(new Site { name="09-Neon-Ridge-Asphalt-Nahaufnahme",surface=ridge.Point(76),heading=forward,
            eye=near+Vector3.up*1.1f-forward*1.5f,look=near,fov=60,local=true });
        yield return Survey(new Site { name="10-Neon-Ridge-Boxengasse",surface=ridge.PitSpawn-Vector3.up*.9f,
            heading=ridge.Forward(0),chase=true,local=true });
    }

    static List<Site> Sites()
    {
        const float y = NeonOpenWorldRoads.RoadHeight;
        var residential = NeonPhase5A3ResidentialRoads.Network.Roads[0].Centerline;
        Vector3 residentialForward = (residential[9] - residential[7]).normalized;
        Vector3 residentialLane = residential[8] + Vector3.Cross(Vector3.up, residentialForward) * 2.25f;
        var sites = new List<Site>
        {
            new Site { name = "01-Innenstadt-Kreuzung", surface = new Vector3(2.7f,y,99), heading = Vector3.right,
                eye = new Vector3(-1.5f,3.4f,94.8f), look = new Vector3(3.1f,.35f,99.3f), fov = 57 },
            new Site { name = "02-Asphalt-Nahaufnahme", surface = new Vector3(3.5f,y,170), heading = Vector3.forward,
                eye = new Vector3(3.5f,1.1f,180.5f), look = new Vector3(3.5f,y,182), fov = 60 },
            new Site { name = "03-Serien-Fahrzeugkamera", surface = new Vector3(3.5f,y,182), heading = Vector3.forward, chase = true },
            new Site { name = "04-Weisse-Fahrspurmarkierung", surface = new Vector3(502.5f,y,603), heading = Vector3.forward,
                eye = new Vector3(503,1.7f,612), look = new Vector3(505,y,620), fov = 56 },
            new Site { name = "05-Doppelte-Gelbe-Mittellinie", surface = new Vector3(3.5f,y,180), heading = Vector3.forward,
                eye = new Vector3(-1.7f,1.8f,191), look = new Vector3(0,y,204), fov = 55 },
            new Site { name = "06-Zebrastreifen-Haltelinie", surface = new Vector3(3.5f,y,75), heading = Vector3.forward,
                eye = new Vector3(6.6f,1.8f,87.5f), look = new Vector3(0,y,90), fov = 60 },
            new Site { name = "07-Landstrasse", surface = new Vector3(-3003.5f,y,-2480), heading = Vector3.forward, chase = true },
            new Site { name = "08-Autobahn", surface = NeonPhase5A3Highway.LanePoint(1550,-1,1), heading = Vector3.right, chase = true },
            new Site { name = "09-Tunnel", surface = NeonPhase5A3Highway.LanePoint(-500,-1,1), heading = Vector3.right, chase = true },
            new Site { name = "10-Auffahrt", surface = NeonAutobahnConnections.Driving(-2000,-1,false,.45f),
                heading = NeonAutobahnConnections.Driving(-2000,-1,false,.43f)-NeonAutobahnConnections.Driving(-2000,-1,false,.45f), chase = true },
            new Site { name = "11-Wohngebiet", surface = residentialLane, heading = residentialForward, chase = true },
            new Site { name = "12-Villa-Garagenzufahrt", surface = new Vector3(3.5f,y,3), heading = Vector3.forward,
                eye = new Vector3(5,3.5f,-7), look = new Vector3(-8,.08f,2), fov = 60 },
            new Site { name = "13-Werkstattzufahrt", surface = new Vector3(3.5f,y,-90), heading = Vector3.forward,
                eye = new Vector3(6,3.2f,-105), look = new Vector3(-19,.12f,-84), fov = 65 },
            new Site { name = "14-Chunkgrenze", surface = new Vector3(3.5f,y,1001), heading = Vector3.forward,
                eye = new Vector3(4,2.4f,993), look = new Vector3(3.5f,y,1005), fov = 60 },
            new Site { name = "15-Kurvenverbinder", surface = new Vector3(1148.9f,y,1148.9f), heading = new Vector3(-1,0,1), chase = true },
            new Site { name = "16-Bordstein-Gehweg", surface = new Vector3(3.5f,y,130), heading = Vector3.forward,
                eye = new Vector3(5.4f,.8f,138), look = new Vector3(7,.06f,142), fov = 60 }
        };
        return sites;
    }

    IEnumerator VerifyLightingCycle()
    {
        Require(QualitySettings.activeColorSpace == ColorSpace.Linear, "Environment PBR requires linear light");
        double deadline = Time.realtimeSinceStartupAsDouble + 25;
        while (!lighting.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
        Require(lighting.SkyReflectionReady, "Daytime sky reflection missing");
        int captures = lighting.SkyReflectionCaptures;
        float previousScale = Time.timeScale;
        try
        {
            // Loading and map menus pause scaled time. Sky refresh must still
            // finish there, without restarting on repeated SetNight calls.
            Time.timeScale = 0;
            foreach (bool night in new[] { true, false })
            {
                lighting.SetNight(night);
                deadline = Time.realtimeSinceStartupAsDouble + 25;
                while (!lighting.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Require(lighting.SkyReflectionReady && lighting.IsNight == night,
                    "Sky reflection failed after day/night change while paused");
                Require(RenderSettings.defaultReflectionMode == DefaultReflectionMode.Custom &&
                    RenderSettings.customReflectionTexture != null, "Map-wide environment reflection is absent");
                Require(lighting.SkyReflectionCaptures == ++captures, "Unexpected repeated sky capture");
                lighting.SetNight(night);
                for (int frame = 0; frame < 30; frame++) yield return null;
                Require(lighting.SkyReflectionCaptures == captures, "Unchanged sky was needlessly captured again");
                yield return new WaitForEndOfFrame();
                Texture2D pixels = ScreenCapture.CaptureScreenshotAsTexture();
                try { File.WriteAllBytes(Path.Combine(output, night ? "17-Nacht.png" : "18-Tag-zurueck.png"), pixels.EncodeToPNG()); }
                finally { Destroy(pixels); }
            }
            report.lightingCyclePassed = true;
            Debug.Log("ENVIRONMENT LIGHTING QA PASS: linear PBR, day/night/day reflections while paused, no duplicate captures");
        }
        finally { Time.timeScale = previousScale; lighting.SetNight(false); }
    }

    IEnumerator Survey(Site site)
    {
        follow.enabled = true;
        Vector3 forward = Vector3.ProjectOnPlane(site.heading, Vector3.up).normalized;
        body.position = site.surface + Vector3.up * .82f;
        body.rotation = Quaternion.LookRotation(forward);
        car.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        report.placements++;
        Vector2Int cell = NeonWorldStreamer.Cell(site.surface);
        // Require the complete current load ring before measuring a still frame.
        double deadline = Time.realtimeSinceStartupAsDouble + 100;
        while (!site.local && !Ready(cell))
        {
            Require(Time.realtimeSinceStartupAsDouble < deadline, "Streaming deadline at " + site.name);
            yield return null;
        }
        for (int i = 0; i < 90; i++) yield return null;
        lighting.SetNight(false);
        if (!site.chase)
        {
            follow.enabled = false;
            live.transform.SetPositionAndRotation(site.eye, Quaternion.LookRotation(site.look - site.eye));
            live.fieldOfView = site.fov;
        }
        for (int i = 0; i < 30; i++) yield return null;
        var photo = new Photo { name = site.name, targetSurface = site.surface, carPosition = body.position,
            cameraMode = site.chase ? "Unmodified production PrototypeFollowCamera chase pose" : "Production camera, explicit inspection pose",
            cameraPosition = live.transform.position, cameraEuler = live.transform.eulerAngles, fov = live.fieldOfView,
            loadedChunks = streamer.LoadedCount, focused = Application.isFocused,
            postProcessing = live.GetUniversalAdditionalCameraData().renderPostProcessing };
        photo.asphaltMetresPerTile = asphalt.GetFloat("_MetresPerTile");
        photo.albedoGain = asphalt.GetFloat("_AlbedoGain");
        photo.albedoContrast = asphalt.GetFloat("_AlbedoContrast");
        photo.normalStrength = asphalt.GetFloat("_BumpScale");
        photo.smoothnessMultiplier = asphalt.GetFloat("_Smoothness");
        var samples = new List<float>();
        for (int i = 0; i < 120; i++) { yield return null; samples.Add(Time.unscaledDeltaTime * 1000f); }
        samples.Sort();
        float total = 0; foreach (float sample in samples) total += sample;
        photo.samples = samples.Count; photo.meanFrameMs = total / samples.Count;
        photo.medianFrameMs = samples[samples.Count / 2]; photo.p95FrameMs = samples[Mathf.CeilToInt(samples.Count * .95f) - 1];
        photo.maximumFrameMs = samples[samples.Count - 1];
        yield return new WaitForEndOfFrame();
        var menu = FindAnyObjectByType<NeonPauseMenu>();
        Require(!NeonWorldLoading.IsLoading && (menu == null || !menu.MainMenuOpen),
            "Capture obstructed by startup/loading UI; run the road survey with -neon-skip-menu");
        Texture2D pixels = ScreenCapture.CaptureScreenshotAsTexture();
        Require(pixels != null, "Framebuffer capture failed at " + site.name);
        try
        {
            Require(pixels.width == 1920 && pixels.height == 1080, "Expected 1920x1080 framebuffer, got " + pixels.width + "x" + pixels.height);
            var colours=pixels.GetPixels32(); int minimum=255,maximum=0,visible=0,sampled=0;
            for(int i=0;i<colours.Length;i+=127)
            {
                int value=Mathf.Max(colours[i].r,colours[i].g,colours[i].b);
                minimum=Mathf.Min(minimum,value); maximum=Mathf.Max(maximum,value);
                if(value>24)visible++; sampled++;
            }
            photo.framebufferValid=maximum-minimum>24&&visible>sampled*.025f;
            Require(photo.framebufferValid,"Empty framebuffer: activate the Windows game window before capturing "+site.name);
            photo.file = Path.Combine(output, site.name + ".png");
            File.WriteAllBytes(photo.file, pixels.EncodeToPNG());
            report.width = pixels.width; report.height = pixels.height;
        }
        finally { Destroy(pixels); }
        Probe(site, photo);
        Inventory(photo);
        report.photos.Add(photo); report.screenshots++;
        // Deliberately outside the frame timing window and after its screenshot.
        foreach (Transform chunk in streamer.transform)
        {
            if (!chunk.name.StartsWith("Chunk ", StringComparison.Ordinal) || !checkedChunks.Add(chunk)) continue;
            try { NeonRoadGroundingQa.Check(chunk, report.grounding); report.grounding.chunks++; }
            catch (Exception error) { report.issues.Add("Grounding " + chunk.name + ": " + error.Message); }
        }
        WriteReport("progress.json");
        Debug.Log("REFERENCE ROAD CAPTURE " + site.name + " at " + site.surface + "; mean frame ms=" + photo.meanFrameMs);
    }

    IEnumerator DiagnoseLighting()
    {
        var roads = new List<MeshRenderer>();
        var reflections = new List<ReflectionProbeUsage>();
        var probes = new List<LightProbeUsage>();
        var info = new System.Text.StringBuilder();
        foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (Array.IndexOf(r.sharedMaterials, asphalt) < 0) continue;
            roads.Add(r); reflections.Add(r.reflectionProbeUsage); probes.Add(r.lightProbeUsage);
            if (r.bounds.min.z <= 204 && r.bounds.max.z >= 204 && r.bounds.min.x <= 2 && r.bounds.max.x >= -2)
            {
                info.AppendLine(Hierarchy(r.transform) + " bounds=" + r.bounds + " reflection=" + r.reflectionProbeUsage + " lightProbe=" + r.lightProbeUsage);
                var nearby = new List<ReflectionProbeBlendInfo>(); r.GetClosestReflectionProbes(nearby);
                foreach (var p in nearby) info.AppendLine("  probe=" + p.probe.name + " weight=" + p.weight);
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                float min = 1, max = -1;
                foreach (var n in mesh.normals) { float y=r.transform.TransformDirection(n).y; min=Mathf.Min(min,y);max=Mathf.Max(max,y); }
                info.AppendLine("  worldNormalY="+min+".."+max+" vertices="+mesh.vertexCount);
            }
        }
        try
        {
            foreach(var r in roads) r.reflectionProbeUsage=ReflectionProbeUsage.Off;
            yield return DiagnosticPhoto("D1-Ohne-lokale-Reflexionsproben");
            foreach(var r in roads) r.lightProbeUsage=LightProbeUsage.Off;
            yield return DiagnosticPhoto("D2-Zusaetzlich-ohne-Lichtproben");
        }
        finally
        {
            for(int i=0;i<roads.Count;i++)if(roads[i]!=null){roads[i].reflectionProbeUsage=reflections[i];roads[i].lightProbeUsage=probes[i];}
            File.WriteAllText(Path.Combine(output,"Lighting-Diagnosis.txt"),info.ToString());
        }
    }
    IEnumerator DiagnosticPhoto(string name)
    {
        for(int i=0;i<10;i++)yield return null;
        yield return new WaitForEndOfFrame();
        var pixels=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(output,name+".png"),pixels.EncodeToPNG());}
        finally{Destroy(pixels);}
    }

    bool Ready(Vector2Int cell)
    {
        int r = Mathf.Clamp(streamer.loadRadius, 1, 3);
        for (int z = cell.y - r; z <= cell.y + r; z++)
        for (int x = cell.x - r; x <= cell.x + r; x++)
        {
            if (x < 0 || x >= 10 || z < 0 || z >= 10) continue;
            if (streamer.transform.Find($"Chunk {x:D2}-{z:D2}") == null) return false;
        }
        return true;
    }

    void Probe(Site site, Photo photo)
    {
        if (!site.probe) return;
        RaycastHit? nearest = null;
        foreach (RaycastHit hit in Physics.RaycastAll(site.surface + Vector3.up * 1.5f, Vector3.down, 3, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.attachedRigidbody != null || hit.normal.y < .75f) continue;
            if (!nearest.HasValue || hit.distance < nearest.Value.distance) nearest = hit;
        }
        if (!nearest.HasValue) { report.issues.Add(site.name + ": no road collider at " + site.surface); return; }
        photo.roadCollider = Hierarchy(nearest.Value.collider.transform);
        var renderer = nearest.Value.collider.GetComponent<Renderer>();
        if (renderer != null)
        {
            photo.roadMaterial = renderer.sharedMaterial != null ? renderer.sharedMaterial.name : "null";
            photo.asphaltProbePassed = Array.IndexOf(renderer.sharedMaterials, asphalt) >= 0;
        }
        // Ring keeps a continuous collision mesh separate from its render sectors.
        // Audit every asphalt sector instead of pretending the collider renders.
        var ring = nearest.Value.collider.GetComponentInParent<NeonRingCircuit>();
        if (ring != null && renderer == null)
        {
            int sectors = 0; bool common = true;
            foreach (var r in ring.GetComponentsInChildren<MeshRenderer>())
                if (r.name.StartsWith("Ring surface sector ")) { sectors++; common &= r.sharedMaterial == asphalt; }
            photo.asphaltProbePassed = sectors > 20 && common;
            photo.roadMaterial = "Continuous Ring collider; all " + sectors + " visual sectors use " + asphalt.name;
        }
        var suzuka = nearest.Value.collider.GetComponentInParent<NeonSuzukaCircuit>();
        if (suzuka != null && renderer == null)
        {
            int sectors=0;bool common=true;
            foreach(var r in suzuka.GetComponentsInChildren<MeshRenderer>())
                if(r.name.StartsWith("Suzuka racing surface ")){sectors++;common &= r.sharedMaterial==asphalt;}
            photo.asphaltProbePassed=sectors>20&&common;
            photo.roadMaterial="Continuous Suzuka collider; all "+sectors+" visual sectors use "+asphalt.name;
        }
        if (!photo.asphaltProbePassed) report.issues.Add(site.name + ": target collider does not use shared asphalt: " + photo.roadCollider);
    }

    void Inventory(Photo photo)
    {
        Plane[] planes = GeometryUtility.CalculateFrustumPlanes(live);
        foreach (MeshRenderer renderer in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (!renderer.enabled || !GeometryUtility.TestPlanesAABB(planes, renderer.bounds)) continue;
            var filter = renderer.GetComponent<MeshFilter>();
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                Material material = materials[i];
                if (material != asphalt && material != whitePaint && material != yellowPaint) continue;
                if (material == asphalt) photo.asphaltRenderers++;
                if (material == whitePaint) photo.whitePaintRenderers++;
                if (material == yellowPaint) photo.yellowPaintRenderers++;
                var block = new MaterialPropertyBlock(); renderer.GetPropertyBlock(block);
                photo.renderers.Add(new RendererInfo { hierarchy = Hierarchy(renderer.transform), submesh = i,
                    material = material.name, shader = material.shader.name, mesh = filter?.sharedMesh != null ? filter.sharedMesh.name : "none",
                    vertices = filter?.sharedMesh != null ? filter.sharedMesh.vertexCount : 0, propertyBlock = !block.isEmpty,
                    boundsCenter = renderer.bounds.center, boundsSize = renderer.bounds.size });
            }
        }
    }

    static string Hierarchy(Transform target)
    {
        string path = target.name;
        while (target.parent != null) { target = target.parent; path = target.name + "/" + path; }
        return path;
    }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    void Update()
    {
        if (!done && Time.realtimeSinceStartupAsDouble - started > 1200) Finish(false, "Reference survey exceeded 20-minute deadline");
    }
    void WriteReport(string filename)
    {
        report.elapsedSeconds = (float)(Time.realtimeSinceStartupAsDouble - started);
        report.focused = Application.isFocused;
        report.loadedChunks = streamer != null ? streamer.LoadedCount : 0;
        File.WriteAllText(Path.Combine(output, filename), JsonUtility.ToJson(report, true));
    }
    void Finish(bool passed, string reason)
    {
        if (done) return;
        done = true; report.passed = passed; report.reason = reason;
        WriteReport("Windows-Reference-Road-QA.json");
        File.WriteAllText(Path.Combine(output, passed ? "complete.txt" : "FAILED.txt"), reason + "\n");
        Debug.Log("REFERENCE ROAD QA " + (passed ? "PASS " : "FAIL ") + reason);
        Application.Quit(passed ? 0 : 2);
    }
}
