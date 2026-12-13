using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NeonDistrict.LivingCity;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Opt-in inspection of the live Windows map. The anchor is repositioned;
// vehicle handling is covered by the separate physical drive acceptance.
[DefaultExecutionOrder(14600)]
public sealed partial class NeonWorldCoverageQa : MonoBehaviour
{
    private const string Flag = "-neon-world-coverage-qa";
    private readonly Dictionary<Vector2Int, List<Sample>> samples = new Dictionary<Vector2Int, List<Sample>>();
    private readonly RaycastHit[] hits = new RaycastHit[16];
    private readonly StringBuilder cells = new StringBuilder("x;z;district;lanes;movements;roadHits;noRoad;possibleObstruction;frontages;image;regionalEdgeLines;regionalPosts\n");
    private readonly StringBuilder findings = new StringBuilder("cellX;cellZ;id;x;y;z;result;collider\n");
    private readonly StringBuilder access = new StringBuilder("site;roadX;station;side;driveSamples;driveHits;uncoveredDriveSamples;walkers;walkerMetres;image\n");
    private readonly WaitForEndOfFrame endFrame = new WaitForEndOfFrame();
    private string output;
    private Camera view;
    private NeonWorldStreamer streamer;
    private Transform anchor;
    private bool renderTiles;
    private int total, absent, blocked, regions, surveyed, driverPictures;
    private static bool DriverViews => Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-world-coverage-driver-views") >= 0;
    private readonly StringBuilder driverViews = new StringBuilder("cellX;cellZ;lane;carX;carY;carZ;eyeX;eyeY;eyeZ;image;focused\n");

    private readonly struct Sample
    {
        public readonly string Id;
        public readonly Vector3 Point, Forward;
        public readonly bool Movement;
        public Sample(string id, Vector3 point, bool movement, Vector3 forward) { Id = id; Point = point; Movement = movement; Forward = forward; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Application.isEditor) return;
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, Flag);
        if (index < 0 || index + 1 >= args.Length) return;
        var audit = new GameObject("Opt-in world coverage QA").AddComponent<NeonWorldCoverageQa>();
        audit.output = Path.GetFullPath(args[index + 1]);
        audit.renderTiles = Array.IndexOf(args, "-neon-world-coverage-tiles") >= 0;
    }

    private IEnumerator Start()
    {
        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        var routine = Run();
        while (true)
        {
            object current;
            try
            {
                if (!routine.MoveNext()) break;
                current = routine.Current;
            }
            catch (Exception error)
            {
                WriteProgress();
                File.WriteAllText(Path.Combine(output, "FAILED.txt"), error.ToString());
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            yield return current;
        }
        Application.Quit(0);
    }

    private IEnumerator Run()
    {
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        for (int frame = 0; frame < 40; frame++) yield return null;
        if (!NeonSaveSystem.IsDiagnosticRun || Screen.width != 1920 || Screen.height != 1080)
            throw new InvalidOperationException("Requires the protected 1920 × 1080 Windows player.");
        int quality = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-world-coverage-native") >= 0
            ? QualitySettings.names.Length - 1 : 2;
        QualitySettings.SetQualityLevel(quality, true);
        NeonGraphicsQuality.Apply(quality);
        if(DriverViews)NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(quality);
        var urp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        File.WriteAllText(Path.Combine(output, "Settings.txt"), FormattableString.Invariant(
            $"Build={Application.buildGUID}\nGPU={SystemInfo.graphicsDeviceName} / {SystemInfo.graphicsDeviceType}\nCPU={SystemInfo.processorType}\nMemoryMB={SystemInfo.systemMemorySize}\nProfile={QualitySettings.names[quality]}\nFramebuffer={Screen.width}x{Screen.height}\nRenderScale={urp.renderScale:F2}\nUpscaler={urp.upscalingFilter}\n"));
        streamer = FindFirstObjectByType<NeonWorldStreamer>();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (streamer == null || follow == null || car == null) throw new InvalidOperationException("Missing world components.");
        var body = car.GetComponent<Rigidbody>();
        car.ClearDriverInput();
        car.enabled = false;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        if(DriverViews)
        {
            var selection=car.GetComponent<VillaVehicleSelection>();
            if(selection==null || !(bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(selection,new object[]{"bmw_m4_f82",false}))
                throw new InvalidOperationException("Coverage driver views require the actual F82 model");
        }
        follow.enabled = false;
        view = follow.GetComponent<Camera>();
        view.fieldOfView = 59;
        var lighting = FindFirstObjectByType<NeonCityLighting>();
        lighting.SetNight(false);
        if (quality == QualitySettings.names.Length - 1)
        {
            var hud = FindAnyObjectByType<PrototypeDrivingHUD>();
            if (hud != null) hud.enabled = false;
            var firstPerson = car.GetComponent<GarageFirstPerson>();
            if (firstPerson != null) firstPerson.enabled = false;
            var villa = car.GetComponent<VillaGarageTransition>();
            if (villa != null && !villa.InVilla) villa.enabled = false;
            var trial = FindAnyObjectByType<PrototypeTimeTrial>();
            if (trial != null) trial.enabled = false;
        }
        anchor = new GameObject("Coverage streaming anchor").transform;
        streamer.player = anchor;
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-turning-head-review")>=0)
        {
            yield return ReviewTurningHead(car,body);
            File.WriteAllText(Path.Combine(output,"Complete.txt"),"Turning head native driver views and contact review completed. Physical driving is a separate fixture.\n");
            yield break;
        }
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-world-coverage-tunnel") >= 0)
        {
            var vehicleLights = car.GetComponent<NeonVehicleLightingSystem>();
            foreach (var tunnel in NeonAutobahnScenery.Tunnels)
            {
                float x = tunnel.Start + 92f;
                Vector3 lane = NeonPhase5A3Highway.LanePoint(x, -1, 1);
                anchor.position = lane;
                body.position = lane + Vector3.up * .81f;
                body.rotation = Quaternion.LookRotation(Vector3.right);
                Pose(lane + new Vector3(-6.4f, 2.4f, 0), lane + new Vector3(12f, 1.45f, 0));
                double deadline = Time.realtimeSinceStartupAsDouble + 75;
                while (!NeonWorldMap.NeighborhoodReady(streamer, lane))
                {
                    if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException(tunnel.Name);
                    yield return null;
                }
                vehicleLights.ResetForVehicleSelection();
                for (int frame = 0; frame < 42; frame++) yield return null;
                yield return endFrame;
                Capture(tunnel.Name + "-Licht-aus");
                vehicleLights.SetControls(false, false, false, true, false);
                for (int frame = 0; frame < 6; frame++) yield return null;
                yield return endFrame;
                Capture(tunnel.Name + "-Abblendlicht");
                vehicleLights.enabled = false;
                foreach (Light beam in car.GetComponentsInChildren<Light>())
                    if (beam.type == LightType.Spot && beam.name.EndsWith("headlight beam", StringComparison.Ordinal))
                        beam.cookie = null;
                yield return null;
                yield return endFrame;
                Capture(tunnel.Name + "-Abblendlicht-ohne-Projektionsmaske");
                vehicleLights.enabled = true;
                vehicleLights.ResetForVehicleSelection();
                lane = NeonPhase5A3Highway.LanePoint(tunnel.Start - 50f, -1, 1);
                body.position = lane + Vector3.up * .81f;
                Pose(lane + new Vector3(-6.4f, 2.4f, 0), lane + new Vector3(14f, 1.5f, 0));
                for (int frame = 0; frame < 42; frame++) yield return null;
                yield return endFrame;
                Capture(tunnel.Name + "-Portal");
            }
            yield break;
        }
        var graph = NeonEuropeanRoadNetwork.Shared;
        foreach (var lane in graph.Lanes)
            Index(lane.Id, lane.Points, lane.Road.Kind == NeonEuropeanRoadNetwork.RoadKind.Motorway ||
                lane.Road.Kind == NeonEuropeanRoadNetwork.RoadKind.Ramp ? 4f : 16f, false);
        foreach (var move in graph.Movements) Index(move.Id, move.Points, 5f, true);
        if(NeonWorldExpansionPlan.Enabled)
        {
            var cell=new Vector2Int(6,4);
            if(!samples.TryGetValue(cell,out var portTests))samples[cell]=portTests=new List<Sample>();
            portTests.Add(new Sample("regression:06-04-curved-port",new Vector3(1007.016f,.019f,-482.623f),true,Vector3.right));
        }

        int edgeTiles = 0, regionalPosts = 0;
        for (int z = 0; z < OpenWorldLandscape.WorldChunks; z++)
        for (int column = 0; column < OpenWorldLandscape.WorldChunks; column++)
        {
            int x = (z & 1) == 0 ? column : OpenWorldLandscape.WorldChunks - 1 - column;
            string[] qaArgs=Environment.GetCommandLineArgs();int cellsArgument=Array.IndexOf(qaArgs,"-neon-world-coverage-cells");
            if(cellsArgument>=0&&Array.IndexOf(qaArgs[cellsArgument+1].Split(','),x+":"+z)<0)continue;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-world-coverage-curves-only") >= 0 &&
                NeonPhase5A2RegionalRoads.ForChunk(x, z) == null) continue;
            var cell = new Vector2Int(x, z);
            Vector3 centre = new Vector3(NeonWorldStreamer.WorldMin + (x + .5f) * NeonWorldStreamer.ChunkSize, 0,
                NeonWorldStreamer.WorldMin + (z + .5f) * NeonWorldStreamer.ChunkSize);
            anchor.position = centre;
            if(DriverViews)
            {
                car.enabled=false;body.isKinematic=true;car.ClearDriverInput();
                Vector3 centreCar=centre;centreCar.y=OpenWorldLandscape.GroundSurfaceHeight(centre.x,centre.z)+.82f;
                body.position=centreCar;car.transform.SetPositionAndRotation(centreCar,body.rotation);
                Physics.SyncTransforms();
            }
            Pose(centre + new Vector3(-240, 780, -350), centre);
            string name = $"Chunk {x:D2}-{z:D2}";
            double deadline = Time.realtimeSinceStartupAsDouble + 75;
            while (!NeonWorldMap.NeighborhoodReady(streamer, centre))
            {
                if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException(name);
                yield return null;
            }
            var root = streamer.transform.Find(name);
            if (root == null) throw new InvalidOperationException(name + " not published.");
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-world-coverage-expansion")>=0)
                yield return InspectExpansion(root,x,z,car,body);
            Pose(centre + new Vector3(-240, 780, -350), centre);
            int edgeLines = root.Find("Regional road edge lines") != null ? 1 : 0;
            Transform postMesh = root.Find("Regional delineator black panels");
            int posts = postMesh != null ? postMesh.GetComponent<MeshFilter>().sharedMesh.vertexCount / 24 : 0;
            edgeTiles += edgeLines;
            regionalPosts += posts;
            Physics.SyncTransforms();
            int laneCount = 0, movements = 0, missing = 0, obstacles = 0;
            if (samples.TryGetValue(cell, out List<Sample> tests))
            {
                foreach (Sample sample in tests)
                {
                    if (sample.Movement) movements++; else laneCount++;
                    Probe(cell, sample, ref missing, ref obstacles);
                }
            }
            string district = root.GetChild(0).name;
            string photo = "";
            if (renderTiles)
            {
                yield return endFrame;
                photo = Capture($"Kachel-{x:D2}-{z:D2}");
            }
            if(DriverViews && samples.TryGetValue(cell,out var driverSamples))
            {
                Sample chosen=default;float nearest=float.PositiveInfinity;
                foreach(var sample in driverSamples)
                {
                    if(sample.Movement || sample.Forward.sqrMagnitude<.5f)continue;
                    float distance=(sample.Point-centre).sqrMagnitude;
                    if(distance<nearest){nearest=distance;chosen=sample;}
                }
                if(!float.IsPositiveInfinity(nearest))
                {
                    chosen=ExpansionReferencePose(cell,chosen);
                    Vector3 forward=chosen.Forward;forward.y=0;forward.Normalize();
                    Vector3 carPoint=chosen.Point+Vector3.up*.82f;
                    anchor.position=chosen.Point;
                    body.position=carPoint;body.rotation=Quaternion.LookRotation(forward);
                    car.transform.SetPositionAndRotation(carPoint,body.rotation);Physics.SyncTransforms();
                    double driverLoadDeadline=Time.realtimeSinceStartupAsDouble+75;
                    while(!NeonWorldMap.NeighborhoodReady(streamer,chosen.Point))
                    {
                        if(Time.realtimeSinceStartupAsDouble>driverLoadDeadline)throw new TimeoutException("Driver-view neighbourhood "+name);
                        yield return null;
                    }
                    Vector3 eye=carPoint+Vector3.up*2.2f-forward*6;
                    Pose(eye,carPoint+Vector3.up*.5f+forward*9);
                    for(int frame=0;frame<42;frame++)yield return null;
                    double focusDeadline=Time.realtimeSinceStartupAsDouble+120;
                    bool allowBackgroundImages=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-world-coverage-background-images")>=0;
                    while(!allowBackgroundImages&&!Application.isFocused)
                    {
                        if(Time.realtimeSinceStartupAsDouble>focusDeadline)throw new TimeoutException("Driver view requires foreground: "+name);
                        yield return null;
                    }
                    yield return endFrame;
                    string file=Capture($"Fahrerblick-{x:D2}-{z:D2}");driverPictures++;
                    driverViews.AppendLine(FormattableString.Invariant($"{x};{z};{chosen.Id};{carPoint.x:F3};{carPoint.y:F3};{carPoint.z:F3};{eye.x:F3};{eye.y:F3};{eye.z:F3};{file};{Application.isFocused}"));
                }
            }
            int sites = 0;
            foreach (var site in OpenWorldLandscape.Frontages)
            {
                Transform plot = root.Find(site.Name);
                if (plot == null) continue;
                sites++;
                Vector3 road = new Vector3(site.RoadX, NeonOpenWorldRoads.RoadHeight, site.Station);
                if(DriverViews)
                {
                    anchor.position=road;Vector3 siteCar=road+Vector3.up*.82f;
                    car.enabled=false;body.isKinematic=true;car.ClearDriverInput();
                    body.position=siteCar;body.rotation=Quaternion.identity;
                    car.transform.SetPositionAndRotation(siteCar,Quaternion.identity);Physics.SyncTransforms();
                    double frontageLoadDeadline=Time.realtimeSinceStartupAsDouble+75;
                    while(!NeonWorldMap.NeighborhoodReady(streamer,road))
                    {
                        if(Time.realtimeSinceStartupAsDouble>frontageLoadDeadline)throw new TimeoutException("Frontage neighbourhood "+site.Name);
                        yield return null;
                    }
                    yield return null;
                }
                int supported = ProbeForecourt(site, out int uncovered);
                Pose(road + new Vector3(-site.Side * 8, 4.2f, -31), road + new Vector3(site.Side * 28, 2.5f, 3));
                for (int frame = 0; frame < 25; frame++) yield return null;
                yield return endFrame;
                string image = Capture(site.Name);
                if (quality == QualitySettings.names.Length - 1)
                {
                    float along = site.Kind == OpenWorldLandscape.FrontageKind.Rest ? -19f : site.Kind == OpenWorldLandscape.FrontageKind.Workshops ? -12f : 1f;
                    Pose(road + new Vector3(site.Side * 17f, 4.1f, along - 11f), road + new Vector3(site.Side * 44f, 3.2f, along));
                    for (int frame = 0; frame < 25; frame++) yield return null;
                    yield return endFrame;
                    Capture(site.Name + "-Nah");
                }
                var visitor = plot.GetComponentInChildren<CityPedestrian>();
                access.AppendLine(FormattableString.Invariant(
                    $"{site.Name};{site.RoadX};{site.Station};{site.Side};34;{supported};{uncovered};{(visitor != null ? 1 : 0)};{(visitor != null ? visitor.Travelled : 0):F2};{image}"));
            }
            surveyed++;
            int checks = laneCount + movements;
            total += checks; absent += missing; blocked += obstacles; regions += sites;
            cells.AppendLine($"{x};{z};{district};{laneCount};{movements};{checks - missing};{missing};{obstacles};{sites};{photo};{edgeLines};{posts}");
            if (surveyed % 10 == 0) WriteProgress();
        }
        WriteProgress();
        File.WriteAllText(Path.Combine(output, "Complete.txt"),
            $"Cells={surveyed}\nLaneAndMovementSamples={total}\nNoRoadCollider={absent}\nPotentialObstructions={blocked}\nFrontages={regions}\nRegionalEdgeTiles={edgeTiles}\nRegionalPosts={regionalPosts}\nDriverViewImages={driverPictures}\nDriverViewsArePhysicalDrives=False\n");
    }

    private void Index(string id, IReadOnlyList<Vector3> path, float spacing, bool movement)
    {
        for (int i = 1; i < path.Count; i++)
        {
            Vector3 a = path[i - 1], b = path[i];
            int subdivisions = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / spacing));
            for (int step = 0; step < subdivisions; step++)
            {
                Vector3 p = Vector3.Lerp(a, b, (step + .5f) / subdivisions);
                if (p.x < -5000 || p.z < -5000 || p.x >= 5000 || p.z >= 5000) continue;
                if (NeonRingSite.InDrivingCorridor(p.x, p.z, 2f) &&
                    (id.Contains("circuit") || id.Contains("pit"))) continue;
                var cell = NeonWorldStreamer.Cell(p);
                if (!samples.TryGetValue(cell, out var list)) samples[cell] = list = new List<Sample>();
                list.Add(new Sample(id, p, movement, (b-a).normalized));
            }
        }
    }

    private void Probe(Vector2Int cell, Sample sample, ref int missing, ref int obstacles)
    {
        Vector3 p = sample.Point;
        int count = Physics.RaycastNonAlloc(p + Vector3.up * 1.7f, Vector3.down, hits, 1.98f, ~0, QueryTriggerInteraction.Ignore);
        bool road = false;
        string obstruction = "";
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            if (hit.rigidbody != null || hit.normal.y < .70f) continue;
            float offset = hit.point.y - p.y;
            if (Mathf.Abs(offset) <= .15f && NeonRoadFastTravel.IsRoadSurface(hit.collider))
                road = true;
            else if (offset >= .19f)
                obstruction = hit.collider.name;
        }
        if (road && obstruction.Length == 0) return;
        var contacts=new StringBuilder();
        for(int i=0;i<count;i++)
        {
            var h=hits[i];var renderer=h.collider.GetComponent<Renderer>();
            contacts.Append(FormattableString.Invariant($"{h.collider.name}@{h.point.y:F3}/normalY={h.normal.y:F3}/material={renderer?.sharedMaterial?.name}/road={NeonRoadFastTravel.IsRoadSurface(h.collider)}|"));
        }
        File.AppendAllText(Path.Combine(output,"Kontakt-Details.txt"),FormattableString.Invariant($"{sample.Id} {p.x:F3},{p.y:F3},{p.z:F3}: {contacts}\n"));
        if (!road) missing++;
        if (obstruction.Length != 0) obstacles++;
        findings.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0};{1};{2};{3:F3};{4:F3};{5:F3};{6};{7}",
            cell.x, cell.y, sample.Id, p.x, p.y, p.z, road ? "obstruction" : "no-road", obstruction));
    }

    private int ProbeForecourt(OpenWorldLandscape.Frontage site, out int uncovered)
    {
        uncovered = 0;
        int supported = 0;
        for (int step = 7; step <= 40; step++)
        {
            float x = site.RoadX + (step + .17f) * site.Side;
            var origin = new Vector3(x, OpenWorldLandscape.GroundSurfaceHeight(x, site.Station) + 1.3f, site.Station);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 2f, ~0, QueryTriggerInteraction.Ignore);
            float paved = float.PositiveInfinity, terrain = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].normal.y <= .8f) continue;
                if (hits[i].collider.name == "Regional forecourt and drive") paved = Mathf.Min(paved, hits[i].distance);
                if (hits[i].collider.name == "Ground") terrain = Mathf.Min(terrain, hits[i].distance);
            }
            if (float.IsFinite(paved)) supported++;
            if (terrain + .012f < paved) uncovered++;
        }
        return supported;
    }

    private void Pose(Vector3 position, Vector3 look) =>
        view.transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position));

    private static void RequireFramebuffer(Texture2D pixels)
    {
        if (pixels == null || pixels.width != 1920 || pixels.height != 1080)
            throw new InvalidOperationException("Missing 1920 × 1080 framebuffer.");
    }

    private string Capture(string name)
    {
        Texture2D pixels = ScreenCapture.CaptureScreenshotAsTexture();
        try
        {
            RequireFramebuffer(pixels);
            string file = name + ".jpg";
            File.WriteAllBytes(Path.Combine(output, file), pixels.EncodeToJPG(91));
            return file;
        }
        finally { Destroy(pixels); }
    }

    private void WriteProgress()
    {
        File.WriteAllText(Path.Combine(output, "Kacheln.csv"), cells.ToString());
        File.WriteAllText(Path.Combine(output, "Strassenhinweise.csv"), findings.ToString());
        File.WriteAllText(Path.Combine(output, "Standorte.csv"), access.ToString());
        if(DriverViews)File.WriteAllText(Path.Combine(output,"Fahrerblicke.csv"),driverViews.ToString());
    }
}
