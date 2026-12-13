using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NeonDistrict.LivingCity;
using UnityEngine;

// Records the opening film in the real night city (developer tool, never part of
// normal play). -loading-intro-film <dir> writes one JPG per film frame at 30 fps;
// -loading-intro-film-audio plays the same timeline in real time for a loopback
// sound recording (a 1 kHz beep marks film time -1 s).
// Story: you (your own M3 E46) race the drivable Z-Tune R34 at night;
// late in the run a patrol closes in from behind.
[DefaultExecutionOrder(32000)]
internal sealed class NeonIntroFilmDirector : MonoBehaviour
{
    internal const float Fps = 30f, Length = 40f, CornerTime = 9.0f, TrimStart = 405f;
    static readonly Vector2[] Stops = { new Vector2(552.25f, 76f), new Vector2(552.25f, 647.25f), new Vector2(-520f, 647.25f) };
    const float ChassisHeight = .67f, Step = 1f / 240f;

    readonly List<Vector3> points = new List<Vector3>();
    readonly List<float> stations = new List<float>();
    float cornerStation;
    float[] heroTable;
    bool audioMode, ready;
    string folder;
    float clock;
    Transform hero, rival, police, policeModel;
    PrototypeCarController heroCar;
    // A player-model car in the film: ride height and its wheel pivots, rolled by the film.
    sealed class FilmCar
    {
        internal float ride = .7f, roll, radius = .32f;
        internal readonly Transform[] steer = new Transform[4], rollers = new Transform[4];
        internal readonly Vector3[] rest = new Vector3[4];
        internal readonly List<Transform> spins = new List<Transform>();
    }

    // The game's wheel rigs re-parent and re-pose their parts after the film binds them.
    // Once recording starts, each visible wheel's parts get a film pivot at their own hub
    // on the car's axle; nothing else touches it.
    void BindSpins(FilmCar film, Transform root, string partName)
    {
        if (film == null || root == null) return;
        var groups = new Dictionary<string, List<Renderer>>();
        foreach (var r in root.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.name.Contains(partName) || r.transform.parent == null) continue;
            int cut = r.name.LastIndexOf(' ');
            string key = (cut >= 0 ? r.name.Substring(cut + 1) : r.name) + "|" + r.transform.parent.GetHashCode();
            if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<Renderer>();
            list.Add(r);
        }
        foreach (var group in groups.Values)
        {
            Bounds b = group[0].bounds;
            foreach (var r in group) b.Encapsulate(r.bounds);
            var spin = new GameObject("Intro film wheel spin").transform;
            spin.SetParent(group[0].transform.parent, false);
            spin.SetPositionAndRotation(b.center, root.rotation);
            foreach (var r in group) r.transform.SetParent(spin, true);
            film.spins.Add(spin);
            if (root.InverseTransformPoint(b.center).z > 0) spin.name += " front";
        }
        Log($"{root.name}: {film.spins.Count} spinning wheel groups");
    }
    FilmCar heroFilm, rivalFilm;
    CityVehiclePresentation heroRig, rivalRig;
    readonly Transform[] policeWheels = new Transform[4];
    readonly Quaternion[] policeRest = new Quaternion[4];
    NeonPoliceLightbar lightbar;
    float policeRide, policeWheelRadius, policeRoll, flashSeconds = .32f;
    AudioSource siren;
    Camera view;
    NeonWorldStreamer streamer;
    float heroSpeed, rivalSpeed, policeSpeed;
    Vector3 heroPrevDir, rivalPrevDir;

    internal static bool Requested => Has("-loading-intro-film") || Has("-loading-intro-film-audio") || Has(NeonTrailerDirector.Arg);
    static bool Has(string arg) => Array.IndexOf(Environment.GetCommandLineArgs(), arg) >= 0;

    internal static void Install()
    {
        if (!Requested) return;
        // The trailer takes use the same startup path (no menu) with their own director.
        if (Has(NeonTrailerDirector.Arg)) { NeonTrailerDirector.Install(); return; }
        var owner = new GameObject("Intro film director");
        DontDestroyOnLoad(owner);
        owner.AddComponent<NeonIntroFilmDirector>();
    }

    IEnumerator Start()
    {
        // Keep recording when the window loses focus.
        Application.runInBackground = true;
        audioMode = Has("-loading-intro-film-audio");
        string[] args = Environment.GetCommandLineArgs();
        int index = Math.Max(Array.IndexOf(args, "-loading-intro-film"), Array.IndexOf(args, "-loading-intro-film-audio"));
        folder = index + 1 < args.Length && !args[index + 1].StartsWith("-") ? args[index + 1] : Path.Combine(Application.persistentDataPath, "IntroFilm");
        Directory.CreateDirectory(folder);
        Log("start; audio=" + audioMode + "; folder=" + folder);
        for (int i = 0; i < 5; i++) yield return null;

        streamer = FindFirstObjectByType<NeonWorldStreamer>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null)
        {
            car.ClearDriverInput();
            var body = car.GetComponent<Rigidbody>();
            if (body != null) body.isKinematic = true;
            heroCar = car;
            yield return SelectCars(car);
            QuietCar(car);
            foreach (var a in car.GetComponentsInChildren<AudioSource>(true)) a.mute = true;
        }
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if (follow != null) follow.enabled = false;
        var traffic = FindAnyObjectByType<CityWorldTraffic>();
        if (traffic != null) traffic.enabled = false;
        FindFirstObjectByType<NeonCityLighting>()?.SetNight(true);
        view = Camera.main;
        if (view == null || streamer == null) { Fail("camera or streamer missing"); yield break; }
        // Soft fill light on the camera, like a film crew's: dark paint stays readable up close.
        var fill = new GameObject("Intro film fill light").AddComponent<Light>();
        fill.type = LightType.Point; fill.range = 13f; fill.intensity = 2.2f; fill.color = new Color(.72f, .86f, 1f);
        fill.shadows = LightShadows.None; fill.renderMode = LightRenderMode.ForcePixel;
        fill.transform.SetParent(view.transform, false); fill.transform.localPosition = new Vector3(0, .6f, 0);

        if (!BuildRoute()) { Fail("route not found"); yield break; }
        BuildProfile();
        CreateCars();
        if (hero == null || rival == null) { Fail("cars missing"); yield break; }
        streamer.player = hero;
        Pose(0f);
        Log($"route {stations[stations.Count - 1]:F0} m, corner at {cornerStation:F0} m");
        var dump = new System.Text.StringBuilder();
        for (int i = 0; i < points.Count; i++) dump.AppendLine($"{stations[i]:F1};{points[i].x:F2};{points[i].y:F2};{points[i].z:F2}");
        File.WriteAllText(Path.Combine(folder, "route.csv"), dump.ToString());
        var map = FindAnyObjectByType<NeonWorldMap>();
        if (map != null) map.enabled = false;

        // World cells around the start, then time for props, lights and shaders.
        float deadline = Time.realtimeSinceStartup + 90f;
        while (!NeonWorldMap.NeighborhoodReady(streamer, At(Hero(0f)), NeonWorldMap.TravelReach) && Time.realtimeSinceStartup < deadline)
        { Pose(0f); yield return null; }
        if (follow != null) follow.enabled = false;
        if (traffic != null) traffic.enabled = false;
        if (car != null) QuietCar(car);
        Log("prepared; neighbourhood=" + NeonWorldMap.NeighborhoodReady(streamer, At(Hero(0f)), NeonWorldMap.TravelReach));
        // Settle lighting transitions and streamed props.
        float settle = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < settle) { Pose(0f); yield return null; }

        if (audioMode) yield return RecordAudioPass();
        else yield return RecordFrames();
        Log("done");
        File.WriteAllText(Path.Combine(folder, "done.txt"), DateTime.Now.ToString("s"));
        Application.Quit();
    }

    // Motion blur like a film camera: each film frame averages `blur` renders spread over half
    // the frame interval (180° shutter). Without it fast wheels strobe (look still or backwards).
    IEnumerator RecordFrames()
    {
        string[] args = Environment.GetCommandLineArgs();
        FilmWetness = Arg(args, "-loading-intro-film-wet", 85) / 100f;
        int stride = Arg(args, "-loading-intro-film-stride", 1), blur = Mathf.Clamp(Arg(args, "-loading-intro-film-blur", 8), 1, 32);
        int sub = blur == 1 ? 1 : blur * 2;
        Time.captureFramerate = Mathf.RoundToInt(Fps * sub);
        int total = Mathf.RoundToInt(Length * Fps), frame = 0, waits = 0;
        int[] sum = null;
        Color32[] mix = null;
        Texture2D output = null;
        BindSpins(heroFilm, hero, "wheel_rim");
        BindSpins(rivalFilm, rival, "Z-Tune rotating");
        Log("recording with " + blur + " samples per frame");
        while (frame < total)
        {
            clock = frame / Fps;
            yield return new WaitForEndOfFrame();
            if (!ready && waits < 240) { waits++; continue; }
            if (waits > 0) Log($"frame {frame} waited {waits} frames for streaming");
            for (int k = 0; k < sub; k++)
            {
                if (k > 0)
                {
                    clock = (frame + k / (float)sub) / Fps;
                    yield return new WaitForEndOfFrame();
                }
                if (k >= blur) continue;
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                var px = shot.GetPixels32();
                if (sum == null || sum.Length != px.Length * 3)
                {
                    sum = new int[px.Length * 3]; mix = new Color32[px.Length];
                    output = new Texture2D(shot.width, shot.height, TextureFormat.RGB24, false);
                }
                for (int i = 0, j = 0; i < px.Length; i++, j += 3) { sum[j] += px[i].r; sum[j + 1] += px[i].g; sum[j + 2] += px[i].b; }
                Destroy(shot);
            }
            for (int i = 0, j = 0; i < mix.Length; i++, j += 3)
            {
                mix[i] = new Color32((byte)(sum[j] / blur), (byte)(sum[j + 1] / blur), (byte)(sum[j + 2] / blur), 255);
                sum[j] = sum[j + 1] = sum[j + 2] = 0;
            }
            output.SetPixels32(mix); output.Apply(false);
            File.WriteAllBytes(Path.Combine(folder, $"f{frame:D5}.jpg"), output.EncodeToJPG(94));
            if (frame % 150 == 0) Log($"frame {frame}/{total}; waits={waits}");
            frame += stride; waits = 0;
        }
        if (output != null) Destroy(output);
        Time.captureFramerate = 0;
    }

    static int Arg(string[] args, string name, int fallback)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out int v) ? v : fallback;
    }

    IEnumerator RecordAudioPass()
    {
        var beep = gameObject.AddComponent<AudioSource>();
        beep.spatialBlend = 0; beep.ignoreListenerPause = true;
        var clip = AudioClip.Create("sync", 4410, 1, 44100, false);
        var data = new float[4410];
        for (int i = 0; i < data.Length; i++) data[i] = Mathf.Sin(i * 2 * Mathf.PI * 1000f / 44100f) * .5f;
        clip.SetData(data, 0);
        clock = -1.5f;
        float origin = Time.realtimeSinceStartup + 1.5f;
        bool beeped = false;
        while (clock < Length + 1f)
        {
            clock = Time.realtimeSinceStartup - origin;
            if (!beeped && clock >= -1f) { beep.PlayOneShot(clip); beeped = true; Log("sync beep"); }
            yield return null;
        }
    }

    static readonly System.Reflection.FieldInfo WetField = typeof(NeonWeatherSystem).GetField("<SurfaceWetness>k__BackingField",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    internal static float FilmWetness = .85f;

    void LateUpdate()
    {
        // Wet asphalt after rain: lamps and neon mirror in the road. Only the live value,
        // never NeonWeatherSettings (that would save rain into the player's settings).
        if (NeonWeatherSystem.Instance != null && WetField != null) WetField.SetValue(NeonWeatherSystem.Instance, FilmWetness);
        if (hero == null || view == null) return;
        Pose(Mathf.Max(0, clock));
    }

    // ---------- route ----------
    bool BuildRoute()
    {
        var gps = new NeonGpsRoute();
        Vector3 from = new Vector3(Stops[0].x, NeonOpenWorldRoads.RoadHeight + .8f, Stops[0].y);
        for (int leg = 1; leg < Stops.Length; leg++)
        {
            if (!gps.Calculate(from, Stops[leg], NeonGpsRoute.TargetLevel.Ground) || gps.WorldPoints.Count < 2) return false;
            foreach (var p in gps.WorldPoints)
            {
                float d = points.Count == 0 ? 0 : Vector3.Distance(p, points[points.Count - 1]);
                if (points.Count > 0 && d < .25f) continue;
                stations.Add(points.Count == 0 ? 0 : stations[stations.Count - 1] + d);
                points.Add(p);
            }
            from = points[points.Count - 1] + Vector3.up * .8f;
        }
        // Start after the two short bends; the film covers the straight north,
        // the left turn onto the west boulevard and the long run west.
        int first = stations.FindIndex(v => v >= TrimStart);
        if (first < 0) return false;
        float offset = stations[first];
        points.RemoveRange(0, first); stations.RemoveRange(0, first);
        for (int i = 0; i < stations.Count; i++) stations[i] -= offset;
        Vector3 turn = new Vector3(677f, 0, 647.25f); float best = float.MaxValue;
        for (int i = 0; i < points.Count; i++)
        {
            float d = Vector2.Distance(new Vector2(points[i].x, points[i].z), new Vector2(turn.x, turn.z));
            if (d < best) { best = d; cornerStation = stations[i]; }
        }
        return stations[stations.Count - 1] > 900;
    }

    Vector3 At(float s)
    {
        s = Mathf.Clamp(s, 0, stations[stations.Count - 1]);
        int lo = 0, hi = stations.Count - 1;
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (stations[mid] <= s) lo = mid; else hi = mid; }
        float span = stations[hi] - stations[lo];
        return Vector3.Lerp(points[lo], points[hi], span > 0 ? (s - stations[lo]) / span : 0);
    }

    Vector3 Dir(float s)
    {
        Vector3 d = At(s + 5f) - At(s - 5f); d.y = 0;
        return d.sqrMagnitude > .01f ? d.normalized : Vector3.forward;
    }

    Vector3 Lane(float s, float lateral)
    {
        Vector3 d = Dir(s);
        return At(s) + Vector3.Cross(Vector3.up, d) * lateral;
    }

    // ---------- choreography ----------
    void BuildProfile()
    {
        // Find the cruising speed that brings the hero to the corner at CornerTime.
        float lo = 18, hi = 60;
        for (int i = 0; i < 30; i++)
        {
            float mid = (lo + hi) * .5f;
            if (Simulate(mid, false) > CornerTime) lo = mid; else hi = mid;
        }
        Simulate((lo + hi) * .5f, true);
    }

    float Simulate(float cruise, bool store)
    {
        int n = Mathf.CeilToInt((Length + 2) / Step) + 1;
        if (store) heroTable = new float[n];
        float s = 0, v = cruise, cornerAt = float.MaxValue;
        const float cornerSpeed = 16f, braking = 9f, accel = 4.5f, exitSpeed = 37f;
        for (int i = 0; i < n; i++)
        {
            if (store) heroTable[i] = s;
            float target;
            if (s < cornerStation) target = Mathf.Min(cruise, Mathf.Sqrt(cornerSpeed * cornerSpeed + 2 * braking * Mathf.Max(0, cornerStation - 6 - s)));
            else target = exitSpeed;
            v = Mathf.MoveTowards(v, target, (target > v ? accel : braking) * Step);
            if (s < cornerStation && s + v * Step >= cornerStation) cornerAt = i * Step;
            s += v * Step;
        }
        return cornerAt;
    }

    float Hero(float t)
    {
        float k = Mathf.Clamp(t / Step, 0, heroTable.Length - 1.001f);
        int i = (int)k;
        return Mathf.Lerp(heroTable[i], heroTable[i + 1], k - i);
    }

    static float Smooth(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));

    // Rival's lead over the hero: ahead first, side by side at the corner, then passed.
    static float RivalLead(float t) =>
        Mathf.Lerp(8f, 2f, Smooth(0, 9, t)) + Mathf.Lerp(0, -2f, Smooth(9, 16, t)) + Mathf.Lerp(0, -5f, Smooth(20, 27, t)) +
        Mathf.Lerp(0, -7f, Smooth(26, 33, t)) + Mathf.Lerp(0, -3f, Smooth(33, 40, t));
    internal const float PoliceStart = 23.5f;
    static float PoliceGap(float t) => Mathf.Lerp(170f, 45f, Smooth(PoliceStart, 29f, t)) + Mathf.Lerp(0, -27f, Smooth(29f, 34f, t)) + Mathf.Sin(t * 1.1f) * 1.5f;

    void CreateCars()
    {
        hero = heroCar != null ? heroCar.transform : null;
        if (rival == null) rival = CreatePuppet(CityTrafficVehicleCatalog.NikoSkyline, "Intro film · rival", out rivalRig);
        var book = NeonPolicePursuitData.Current;
        var tier = book?.tiers != null && book.tiers.Length > 0 ? book.tiers[book.tiers.Length - 1] : null;
        if (tier?.Model?.Prefab == null) { Log("no police model"); return; }
        flashSeconds = Mathf.Max(.12f, book.flashSeconds);
        police = new GameObject("Intro film · police").transform;
        police.SetParent(transform, false);
        policeRide = NeonPolicePatrol.RideHeight(tier.Model);
        policeWheelRadius = Mathf.Max(.2f, tier.Model.WheelRadius);
        var model = Instantiate(tier.Model.Prefab, police, false);
        policeModel = model.transform;
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var a in model.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
        for (int i = 0; i < 4 && i < tier.Model.WheelPaths.Length; i++)
        {
            policeWheels[i] = model.transform.Find(tier.Model.WheelPaths[i]);
            if (policeWheels[i] != null) policeRest[i] = policeWheels[i].localRotation;
        }
        foreach (var lamp in tier.Model.Lamps ?? Array.Empty<CityTrafficLampBinding>())
        {
            if (lamp.Kind is not (CityTrafficLampKind.Headlight or CityTrafficLampKind.Tail)) continue;
            var renderer = model.transform.Find(lamp.RendererPath)?.GetComponent<Renderer>();
            if (renderer != null && lamp.OnMaterial != null) renderer.sharedMaterial = lamp.OnMaterial;
        }
        lightbar = model.GetComponent<NeonPoliceLightbar>();
        var sirenClip = string.IsNullOrEmpty(book.sirenResource) ? null : Resources.Load<AudioClip>(book.sirenResource);
        if (sirenClip != null)
        {
            siren = police.gameObject.AddComponent<AudioSource>();
            siren.clip = sirenClip; siren.loop = true; siren.spatialBlend = 1; siren.maxDistance = 140; siren.minDistance = 6;
            siren.volume = .55f; siren.dopplerLevel = .4f;
        }
        police.gameObject.SetActive(false);
    }

    // Both racers are player models with their own lamps. The player car first becomes the
    // drivable Z-Tune R34, lamps on; a copy of that model is kept as the rival. Then it
    // becomes the M3 E46, the hero. The swap destroys the R34 model and its generated
    // wheel meshes and materials, so the copy gets its own.
    IEnumerator SelectCars(PrototypeCarController car)
    {
        var selection = car.GetComponent<VillaVehicleSelection>();
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        if (selection == null) { Log("no vehicle selection"); yield break; }
        if (selection.TrySelectPrologueCar("nissan_skyline_rb26"))
        {
            if (lights != null && !lights.HeadlightsOn) lights.SetControls(false, false, false, true, false);
            yield return null; yield return null;
            var model = car.transform.Find("Selected car - nissan_skyline_rb26");
            if (model != null) rival = CopyModel(car.transform, model, "Intro film · rival R34", out rivalFilm, "Skyline Z-Tune");
            else Log("R34 model not found");
        }
        else Log("R34 not selectable");
        if (!selection.TrySelectPrologueCar(GarageVehicleCollection.E46Id)) { Log("E46 not selectable"); yield break; }
        if (lights != null && !lights.HeadlightsOn) lights.SetControls(false, false, false, true, false);
        heroFilm = Bind(car.transform, "E46", .32f);
        Log($"hero E46 ride {heroFilm.ride:F2} m; rival R34 " + (rivalFilm != null ? $"ride {rivalFilm.ride:F2} m" : "fallback story car"));
    }

    FilmCar Bind(Transform root, string pivotName, float radius)
    {
        var film = new FilmCar { radius = radius };
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            for (int i = 0; i < 4; i++)
            {
                if (t.name == pivotName + " steering pivot " + i) { film.steer[i] = t; film.rest[i] = t.localPosition; }
                else if (t.name == pivotName + " rolling pivot " + i) film.rollers[i] = t;
            }
        float bottom = float.MaxValue;
        foreach (var r in root.GetComponentsInChildren<Renderer>())
            if (r.enabled && r is MeshRenderer) bottom = Mathf.Min(bottom, r.bounds.min.y);
        if (bottom < float.MaxValue) film.ride = root.position.y - bottom;
        Log($"{pivotName}: {Array.FindAll(film.rollers, r => r != null).Length} wheels bound");
        return film;
    }

    Transform CopyModel(Transform car, Transform model, string name, out FilmCar film, string pivotName)
    {
        var root = new GameObject(name).transform;
        root.SetParent(transform, false);
        root.SetPositionAndRotation(car.position, car.rotation);
        root.gameObject.SetActive(false);
        var copy = Instantiate(model.gameObject, root, false).transform;
        copy.localPosition = model.localPosition; copy.localRotation = model.localRotation; copy.localScale = model.localScale;
        foreach (var b in copy.GetComponentsInChildren<MonoBehaviour>(true)) b.enabled = false;
        foreach (var c in copy.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var a in copy.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
        foreach (var f in copy.GetComponentsInChildren<MeshFilter>(true))
            if (f.sharedMesh != null && f.sharedMesh.isReadable) f.sharedMesh = Instantiate(f.sharedMesh);
        foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) if (mats[i] != null) mats[i] = new Material(mats[i]);
            r.sharedMaterials = mats;
        }
        // Low beams, if the lamp beams live on the car body rather than in the model.
        if (!Array.Exists(copy.GetComponentsInChildren<Light>(), l => l.enabled && l.type == LightType.Spot))
            foreach (float side in new[] { -.62f, .62f })
            {
                var beam = new GameObject("Intro film R34 beam").AddComponent<Light>();
                beam.type = LightType.Spot; beam.range = 60; beam.spotAngle = 50; beam.intensity = 14; beam.color = new Color(1f, .97f, .92f);
                beam.shadows = LightShadows.None;
                beam.transform.SetParent(root, false); beam.transform.localPosition = new Vector3(side, -.05f, 2.1f);
                beam.transform.localRotation = Quaternion.Euler(6, 0, 0);
            }
        root.gameObject.SetActive(true);
        film = Bind(root, pivotName, .33f);
        return root;
    }

    // Everything on the player car except driving, lamps and the listener goes quiet.
    static void QuietCar(PrototypeCarController car)
    {
        foreach (var hud in car.GetComponents<MonoBehaviour>())
            if (hud != null && hud != car && !(hud is AudioListener) && !(hud is NeonVehicleLightingSystem)) hud.enabled = false;
    }

    Transform CreatePuppet(string model, string name, out CityVehiclePresentation rig)
    {
        rig = null;
        var definition = CityTrafficVehicleCatalog.Get(model);
        if (definition == null) { Log("model missing: " + model); return null; }
        var root = new GameObject(name).transform;
        root.SetParent(transform, false);
        rig = CityVehiclePresentation.Create(root, model, definition.Size.z, definition.Size.x);
        return root;
    }

    void Pose(float t)
    {
        float hs = Hero(t), dt = 1f / 240f;
        heroSpeed = (Hero(t + dt) - Hero(t - dt)) / (2 * dt);
        float rs = hs + RivalLead(t);
        rivalSpeed = heroSpeed + (RivalLead(t + .05f) - RivalLead(t - .05f)) / .1f;
        PlacePuppet(hero, null, hs, 1.75f, heroSpeed, ref heroPrevDir, t);
        PlacePuppet(rival, rivalRig, rs, -1.75f, rivalSpeed, ref rivalPrevDir, t);
        if (police != null)
        {
            bool active = t >= PoliceStart;
            if (police.gameObject.activeSelf != active) police.gameObject.SetActive(active);
            if (active)
            {
                float ps = hs - PoliceGap(t);
                policeSpeed = heroSpeed - (PoliceGap(t + .05f) - PoliceGap(t - .05f)) / .1f;
                Vector3 d = Dir(ps);
                police.SetPositionAndRotation(Lane(ps, .2f) + Vector3.up * policeRide, Quaternion.LookRotation(d));
                policeRoll = Mathf.Repeat(ps / policeWheelRadius * Mathf.Rad2Deg, 360);
                for (int i = 0; i < 4; i++) if (policeWheels[i] != null) policeWheels[i].localRotation = policeRest[i] * Quaternion.Euler(policeRoll, 0, 0);
                lightbar?.Show(Mathf.FloorToInt(t / flashSeconds) & 1);
                if (siren != null && audioMode && !siren.isPlaying) siren.Play();
            }
        }
        PoseCamera(t);
        ready = NeonWorldMap.NeighborhoodReady(streamer, At(hs), 260f);
    }

    void PlacePuppet(Transform car, CityVehiclePresentation rig, float s, float lateral, float speed, ref Vector3 previous, float t)
    {
        if (car == null) return;
        Vector3 d = Dir(s);
        // Ackermann from the route's curvature: wheelbase 2.7 m, heading change over 6 m.
        float steering = Vector3.SignedAngle(Dir(s - 3), Dir(s + 3), Vector3.up) * 2.7f / 6f;
        previous = d;
        var film = car == hero ? heroFilm : car == rival ? rivalFilm : null;
        car.SetPositionAndRotation(Lane(s, lateral) + Vector3.up * (film != null ? film.ride : ChassisHeight), Quaternion.LookRotation(d));
        if (film != null)
        {
            film.roll = Mathf.Repeat(s / film.radius * Mathf.Rad2Deg, 360);
            for (int i = 0; i < 4; i++)
            {
                if (film.steer[i] != null) film.steer[i].localPosition = film.rest[i];
                if (film.steer[i] != null) film.steer[i].localRotation = Quaternion.AngleAxis(i < 2 ? Mathf.Clamp(steering, -28, 28) : 0, Vector3.up);
                if (film.rollers[i] != null) film.rollers[i].localRotation = Quaternion.AngleAxis(film.roll, Vector3.right);
            }
            float steer = Mathf.Clamp(steering, -28, 28);
            for (int i = 0; i < film.spins.Count; i++)
                film.spins[i].rotation = car.rotation * Quaternion.AngleAxis(film.spins[i].name.EndsWith(" front") ? steer : 0, Vector3.up) * Quaternion.AngleAxis(film.roll, Vector3.right);
        }
        rig?.Apply(Mathf.Max(0, speed), Mathf.Clamp(steering, -28, 28), t > 6.2f && t < CornerTime - .2f, 0, false, t > CornerTime ? 1f : .8f);
    }

    // ---------- cameras ----------
    void PoseCamera(float t)
    {
        // Calm, film-like shots: no hand-held shake, the two racers always in frame.
        float hs = Hero(t);
        Vector3 H = hero.position, R = rival.position, D = Dir(hs), right = Vector3.Cross(Vector3.up, D);
        Vector3 pair = Vector3.Lerp(H, R, .5f) + Vector3.up * .6f;
        Vector3 P = police != null && police.gameObject.activeSelf ? police.position : H - D * 60;
        Vector3 pos, look; float fov;
        if (t < 4.8f)
        {
            // Slow crane down behind the pair onto the boulevard.
            float u = Smooth(0, 4.8f, t);
            pos = pair - D * Mathf.Lerp(16, 10, u) + Vector3.up * Mathf.Lerp(6.5f, 2.2f, u) + right * Mathf.Lerp(3, 1.2f, u);
            look = pair + D * 11;   // tilted down: both cars clear the 2:1 film bars
            fov = 52;
        }
        else if (t < 7f)
        {
            // Low road camera before the corner, both cars rush past.
            float pass = Hero(5.7f);
            pos = Lane(pass, 5.2f) + Vector3.up * .42f;
            look = Vector3.Lerp(H, R, .35f) + Vector3.up * .7f;
            fov = 42;
        }
        else if (t < 11f)
        {
            // Raised camera on the outside of the left turn.
            Vector3 corner = At(cornerStation), d1 = Dir(cornerStation - 30), d2 = Dir(cornerStation + 30);
            pos = corner + d1 * 9 - d2 * 9 + Vector3.up * 4f;
            look = pair;
            fov = 40;
        }
        else if (t < 15f)
        {
            // Chase camera behind the E46, the R34 alongside.
            pos = H - D * 7.5f + Vector3.up * 1.5f + right * -1.4f;
            look = pair + D * 12;
            fov = 58;
        }
        else if (t < 19.5f)
        {
            // Wheel-height tracking shot beside the E46.
            float u = t - 15f;
            pos = H + right * 3.5f + Vector3.up * .7f + D * (1.4f - u * .5f);
            look = H - D * (1.0f + u * .45f) + Vector3.up * .55f;
            fov = 44;
        }
        else if (t < 24f)
        {
            // In front, looking back: door to door.
            float u = t - 19.5f;
            pos = pair + D * (10f + u * .2f) + Vector3.up * .5f + right * (.3f * Mathf.Sin(u * .4f));
            look = pair;
            fov = 40;
        }
        else if (t < 29f)
        {
            // Same view, longer lens: blue lights appear far behind them.
            float u = Smooth(24, 29, t);
            // Raised so the patrol shows between the two cars.
            pos = pair + D * Mathf.Lerp(14f, 18f, u) + Vector3.up * Mathf.Lerp(1.2f, 2.6f, u);
            look = Vector3.Lerp(pair, Vector3.Lerp(pair, P, .3f), u);
            fov = Mathf.Lerp(34, 30, u);
        }
        else if (t < 34.5f)
        {
            // Behind the patrol, its light bar in the foreground, the racers ahead.
            Vector3 pd = police != null ? police.forward : D;
            Vector3 pr = Vector3.Cross(Vector3.up, pd);
            pos = P - pd * 7.5f + Vector3.up * 1.9f + pr * 1.3f;
            look = Vector3.Lerp(pair, P, .18f);
            fov = 48;
        }
        else
        {
            // Rising behind the chase: racers and patrol head into the city, still in frame.
            float u = Smooth(34.5f, 40f, t);
            pos = P - D * Mathf.Lerp(8, 14, u) + Vector3.up * Mathf.Lerp(2.4f, 7.5f, u);
            look = Vector3.Lerp(pair, P, .3f) + D * Mathf.Lerp(6, 20, u);
            fov = 50;
        }
        view.transform.position = pos;
        view.transform.rotation = Quaternion.LookRotation(look - pos, Vector3.up);
        view.fieldOfView = fov;
    }

    void Log(string message) => Debug.Log("INTRO FILM: " + message);
    void Fail(string message)
    {
        Debug.LogError("INTRO FILM FAILED: " + message);
        try { File.WriteAllText(Path.Combine(folder, "failed.txt"), message); } catch { }
        Application.Quit();
    }
}
