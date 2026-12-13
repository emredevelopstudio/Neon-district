using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Records one take of the YouTube trailer in the real game (developer tool, never part of normal play).
// -loading-trailer <dir> <take>  writes <dir>/<take>/f00000.jpg ... (30 fps film frames).
// -loading-trailer-size W H (default 2560 1440), -loading-trailer-blur N (renders averaged per frame, default 8),
// -loading-trailer-stride N (preview: only every Nth frame).
// The racers run on rails along the start intro's route and race (NeonIntroFilmDirector); a take picks a
// window of that race, a camera, the hero car and the time of day. The camera renders into its own texture,
// so no HUD reaches the film. Cut, titles and sound: Tools/Trailer20261213.
[DefaultExecutionOrder(32000)]
internal sealed class NeonTrailerDirector : MonoBehaviour
{
    internal const string Arg = "-loading-trailer";
    const float Fps = 30f, CornerTime = 9f, TrimStart = 405f, Step = 1f / 240f, PoliceStart = 23.5f, RaceLength = 42f;
    static readonly Vector2[] Stops = { new Vector2(552.25f, 76f), new Vector2(552.25f, 647.25f), new Vector2(-520f, 647.25f) };
    enum Place { Route, Caravan, Villa }

    // A car on rails: its ride height and the wheel transforms the film turns (rest pose relative to the car).
    sealed class FilmCar
    {
        internal float ride = .7f;
        internal readonly List<Transform> wheels = new List<Transform>();
        internal readonly List<Quaternion> rest = new List<Quaternion>();
        internal readonly List<bool> front = new List<bool>();
        internal readonly List<float> radius = new List<float>();
    }

    // ---------- take ----------
    string take, shot, folder, heroId = GarageVehicleCollection.E46Id;
    float start, end, slow = 1f, fillIntensity = 2.2f;
    int daytime;                 // 0 night, 1 evening, 2 day
    bool withRival, withPolice, failed, ready;
    Place place = Place.Route;

    bool Configure(string name)
    {
        take = name;
        void Race(float a, float b, string camera, float speed = 1f) { start = a; end = b; shot = camera; slow = speed; withRival = withPolice = true; }
        switch (name)
        {
            case "rennen-start": Race(0f, 5f, "start"); return true;
            case "rennen-vorbei": Race(4.3f, 7.3f, "vorbei-rennen"); return true;
            case "rennen-drohne": Race(6.8f, 11.8f, "drohne-kurve"); return true;
            case "rennen-spiegel": Race(10.8f, 15f, "spiegel"); return true;
            case "rennen-mitte": Race(10.6f, 14.6f, "mitte"); return true;
            case "rennen-rad": Race(15f, 19.5f, "rad"); return true;
            case "rennen-zeitlupe": Race(19.4f, 21f, "orbit", .22f); return true;
            case "polizei-anflug": Race(23.8f, 29.2f, "anflug"); return true;
            case "polizei-blaulicht": Race(28.6f, 34.2f, "blaulicht"); return true;
            case "finale-zeitlupe": Race(33f, 36.5f, "finale", .3f); return true;
            case "ort-luft": start = 0; end = 8; shot = "luft"; fillIntensity = 0; return true;
            case "ort-wohnwagen": start = 0; end = 7; shot = "wohnwagen"; place = Place.Caravan; fillIntensity = 1.2f; return true;
            case "ort-villa": start = 0; end = 7; shot = "villa"; place = Place.Villa; heroId = "lamborghini_svj"; fillIntensity = 1.2f; return true;
            // Scouting: one slow circle (radius 22 m, 10 m up) around the parked car.
            case "blick-wohnwagen": start = 0; end = 8; shot = "blick"; place = Place.Caravan; fillIntensity = 0; return true;
            case "blick-villa": start = 0; end = 8; shot = "blick"; place = Place.Villa; heroId = "lamborghini_svj"; fillIntensity = 0; return true;
        }
        // auto-<camera>-<car id>: one car alone on the straight before the corner.
        if (name.StartsWith("auto-"))
        {
            int cut = name.IndexOf('-', 5);
            if (cut < 0) return false;
            shot = name.Substring(5, cut - 5); heroId = name.Substring(cut + 1);
            start = .8f; end = 4.4f;
            return true;
        }
        return false;
    }

    // ---------- scene ----------
    readonly List<Vector3> points = new List<Vector3>();
    readonly List<float> stations = new List<float>();
    float cornerStation, clock;
    float[] heroTable;
    Transform hero, rival, police;
    FilmCar heroFilm, rivalFilm, policeFilm;
    NeonPoliceLightbar lightbar;
    float policeTop = 1.5f, flashSeconds = .32f;
    Camera view;
    Light fill;
    NeonWorldStreamer streamer;
    Vector3 parkedGround;
    Quaternion parkedRotation = Quaternion.identity;

    static bool Has(string arg) => Array.IndexOf(Environment.GetCommandLineArgs(), arg) >= 0;
    static int IntArg(string[] args, string name, int fallback, int offset = 1)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + offset < args.Length && int.TryParse(args[at + offset], out int v) ? v : fallback;
    }

    internal static void Install()
    {
        if (!Has(Arg) || FindFirstObjectByType<NeonTrailerDirector>() != null) return;
        // A new game's world: the starter caravan lot instead of the old Fontanelles house. Memory only:
        // -neon-trailer makes the run a diagnostic one, which never saves.
        NeonVillaGarageStorage.Restore(NeonVillaGarageStorage.NewStarter(), null);
        var owner = new GameObject("Trailer director");
        DontDestroyOnLoad(owner);
        owner.AddComponent<NeonTrailerDirector>();
    }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        AudioListener.volume = 0;   // the PC stays quiet; the trailer's sound is mixed afterwards
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, Arg);
        string root = index + 1 < args.Length && !args[index + 1].StartsWith("-") ? args[index + 1] : Path.Combine(Application.persistentDataPath, "Trailer");
        string name = index + 2 < args.Length && !args[index + 2].StartsWith("-") ? args[index + 2] : "rennen-start";
        folder = Path.Combine(root, name);
        Directory.CreateDirectory(folder);
        foreach (var old in Directory.GetFiles(folder, "*.txt")) File.Delete(old);
        if (!Configure(name)) { Fail("unknown take " + name); yield break; }
        Log($"take {take}: camera {shot}, car {heroId}, race {start:F1}-{end:F1} s x{slow:F2}, daytime {daytime}");
        QualitySettings.SetQualityLevel(5, true); NeonGraphicsQuality.Apply(5);
        for (int i = 0; i < 5; i++) yield return null;
        // Again after the save system's session start, before the hero reaches the lot's cell.
        NeonVillaGarageStorage.Restore(NeonVillaGarageStorage.NewStarter(), null);

        streamer = FindFirstObjectByType<NeonWorldStreamer>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car == null || streamer == null) { Fail("car or streamer missing"); yield break; }
        car.ClearDriverInput();
        var body = car.GetComponent<Rigidbody>();
        if (body != null) body.isKinematic = true;
        yield return SelectCars(car);
        if (failed) yield break;
        hero = car.transform;
        Quiet(car);
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if (follow != null) follow.enabled = false;
        var traffic = FindAnyObjectByType<NeonDistrict.LivingCity.CityWorldTraffic>();
        if (traffic != null) traffic.enabled = false;
        var lighting = FindFirstObjectByType<NeonCityLighting>();
        if (lighting != null) { if (daytime == 1) lighting.SetEvening(); else lighting.SetNight(daytime == 0); }
        view = Camera.main;
        if (view == null) { Fail("camera missing"); yield break; }
        fill = new GameObject("Trailer fill light").AddComponent<Light>();
        fill.type = LightType.Point; fill.range = 13f; fill.intensity = fillIntensity; fill.color = new Color(.72f, .86f, 1f);
        fill.shadows = LightShadows.None; fill.renderMode = LightRenderMode.ForcePixel;
        fill.transform.SetParent(view.transform, false); fill.transform.localPosition = new Vector3(0, .6f, 0);
        fill.enabled = fillIntensity > 0;

        if (!BuildRoute()) { Fail("route not found"); yield break; }
        BuildProfile();
        if (withPolice) CreatePolice();
        streamer.player = hero;
        var map = FindAnyObjectByType<NeonWorldMap>();
        if (map != null) map.enabled = false;
        Vector3 focus = place == Place.Caravan ? NeonFontanellesHouse.Point(new Vector3(5.5f, 0, 3.5f))
            : place == Place.Villa ? NeonMeditationVilla.Point(new Vector3(0, 0, -19.5f)) : At(Hero(start));
        parkedGround = focus;
        Pose(start);

        float deadline = Time.realtimeSinceStartup + 120f;
        while (!NeonWorldMap.NeighborhoodReady(streamer, focus, NeonWorldMap.TravelReach) && Time.realtimeSinceStartup < deadline)
        { Pose(start); yield return null; }
        if (follow != null) follow.enabled = false;
        if (traffic != null) traffic.enabled = false;
        Quiet(car);
        if (place != Place.Route) Park(focus);
        Log("prepared; neighbourhood=" + NeonWorldMap.NeighborhoodReady(streamer, focus, NeonWorldMap.TravelReach));
        float settle = Time.realtimeSinceStartup + 12f;
        while (Time.realtimeSinceStartup < settle) { Pose(start); yield return null; }

        yield return RecordFrames(args);
        Log("done");
        File.WriteAllText(Path.Combine(folder, "done.txt"), DateTime.Now.ToString("s"));
        Application.Quit();
    }

    // Motion blur like a film camera: each frame averages `blur` renders over half the frame interval.
    IEnumerator RecordFrames(string[] args)
    {
        int width = IntArg(args, "-loading-trailer-size", 2560), height = IntArg(args, "-loading-trailer-size", 1440, 2);
        int stride = Mathf.Max(1, IntArg(args, "-loading-trailer-stride", 1)), blur = Mathf.Clamp(IntArg(args, "-loading-trailer-blur", 8), 1, 32);
        int sub = blur == 1 ? 1 : blur * 2;
        var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        target.Create();
        view.targetTexture = target;
        Time.captureDeltaTime = slow / (Fps * sub);
        var grab = new Texture2D(width, height, TextureFormat.RGB24, false);
        var output = new Texture2D(width, height, TextureFormat.RGB24, false);
        var sum = new int[width * height * 3];
        var mix = new Color32[width * height];
        int total = Mathf.Max(1, Mathf.RoundToInt((end - start) / slow * Fps)), frame = 0, waits = 0;
        BindWheels();
        File.WriteAllText(Path.Combine(folder, "take.txt"), $"{take};{total};{Fps};{width}x{height};blur {blur};stride {stride}");
        Log($"recording {total} frames, {width}x{height}, blur {blur}, stride {stride}");
        while (frame < total)
        {
            clock = start + frame / Fps * slow;
            yield return new WaitForEndOfFrame();
            if (!ready && waits < 240) { waits++; continue; }
            if (waits > 0) Log($"frame {frame} waited {waits} frames for streaming");
            for (int k = 0; k < sub; k++)
            {
                if (k > 0)
                {
                    clock = start + (frame + k / (float)sub) / Fps * slow;
                    yield return new WaitForEndOfFrame();
                }
                if (k >= blur) continue;
                var active = RenderTexture.active;
                RenderTexture.active = target;
                grab.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                RenderTexture.active = active;
                var px = grab.GetPixels32();
                for (int i = 0, j = 0; i < px.Length; i++, j += 3) { sum[j] += px[i].r; sum[j + 1] += px[i].g; sum[j + 2] += px[i].b; }
            }
            for (int i = 0, j = 0; i < mix.Length; i++, j += 3)
            {
                mix[i] = new Color32((byte)(sum[j] / blur), (byte)(sum[j + 1] / blur), (byte)(sum[j + 2] / blur), 255);
                sum[j] = sum[j + 1] = sum[j + 2] = 0;
            }
            output.SetPixels32(mix); output.Apply(false);
            File.WriteAllBytes(Path.Combine(folder, $"f{frame:D5}.jpg"), output.EncodeToJPG(95));
            if (frame % 60 == 0) Log($"frame {frame}/{total}");
            frame += stride; waits = 0;
        }
        Time.captureDeltaTime = 0;
        view.targetTexture = null;
        Destroy(grab); Destroy(output); target.Release();
    }

    void LateUpdate()
    {
        // Wet asphalt after rain: only the live value, never the player's weather settings.
        if (NeonWeatherSystem.Instance != null && WetField != null) WetField.SetValue(NeonWeatherSystem.Instance, place == Place.Route || daytime == 0 ? .85f : .5f);
        if (hero == null || view == null || heroTable == null) return;
        Pose(Mathf.Max(start, clock));
    }
    static readonly System.Reflection.FieldInfo WetField = typeof(NeonWeatherSystem).GetField("<SurfaceWetness>k__BackingField",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    // ---------- cars ----------
    // The player car becomes the Z-Tune R34 first (lamps on) and a copy stays as the rival; then it
    // becomes the take's hero car. The swap destroys the R34 model, so the copy gets its own meshes.
    IEnumerator SelectCars(PrototypeCarController car)
    {
        var selection = car.GetComponent<VillaVehicleSelection>();
        var lights = car.GetComponent<NeonVehicleLightingSystem>();
        if (selection == null) { Fail("no vehicle selection"); yield break; }
        if (withRival && selection.TrySelectPrologueCar("nissan_skyline_rb26"))
        {
            LightsOn(lights);
            yield return null; yield return null;
            var model = car.transform.Find("Selected car - nissan_skyline_rb26");
            if (model != null) rival = CopyModel(car.transform, model, "Trailer · rival R34");
            else Log("R34 model not found");
        }
        if (!selection.TrySelectPrologueCar(heroId)) { Fail(heroId + " not selectable"); yield break; }
        LightsOn(lights);
        yield return null; yield return null;
        heroFilm = new FilmCar { ride = Ride(car.transform) };
        if (rival != null) rivalFilm = new FilmCar { ride = Ride(rival) };
        Log($"hero {heroId} ride {heroFilm.ride:F2} m" + (rivalFilm != null ? $"; rival R34 ride {rivalFilm.ride:F2} m" : ""));
    }

    static void LightsOn(NeonVehicleLightingSystem lights)
    {
        if (lights != null && !lights.HeadlightsOn) lights.SetControls(false, false, false, true, false);
    }

    static float Ride(Transform root)
    {
        float bottom = float.MaxValue;
        foreach (var r in root.GetComponentsInChildren<Renderer>())
            if (r.enabled && r is MeshRenderer) bottom = Mathf.Min(bottom, r.bounds.min.y);
        return bottom < float.MaxValue ? root.position.y - bottom : .7f;
    }

    Transform CopyModel(Transform car, Transform model, string name)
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
        if (!Array.Exists(copy.GetComponentsInChildren<Light>(), l => l.enabled && l.type == LightType.Spot))
            foreach (float side in new[] { -.62f, .62f })
            {
                var beam = new GameObject("Trailer R34 beam").AddComponent<Light>();
                beam.type = LightType.Spot; beam.range = 60; beam.spotAngle = 50; beam.intensity = 14; beam.color = new Color(1f, .97f, .92f);
                beam.shadows = LightShadows.None;
                beam.transform.SetParent(root, false); beam.transform.localPosition = new Vector3(side, -.05f, 2.1f);
                beam.transform.localRotation = Quaternion.Euler(6, 0, 0);
            }
        root.gameObject.SetActive(true);
        return root;
    }

    void CreatePolice()
    {
        var book = NeonPolicePursuitData.Current;
        var tier = book?.tiers != null && book.tiers.Length > 0 ? book.tiers[book.tiers.Length - 1] : null;
        if (tier?.Model?.Prefab == null) { Log("no police model"); return; }
        flashSeconds = Mathf.Max(.12f, book.flashSeconds);
        police = new GameObject("Trailer · police").transform;
        police.SetParent(transform, false);
        var model = Instantiate(tier.Model.Prefab, police, false);
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var a in model.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
        policeFilm = new FilmCar { ride = NeonPolicePatrol.RideHeight(tier.Model) };
        for (int i = 0; i < 4 && i < tier.Model.WheelPaths.Length; i++)
        {
            var wheel = model.transform.Find(tier.Model.WheelPaths[i]);
            if (wheel == null) continue;
            policeFilm.wheels.Add(wheel); policeFilm.rest.Add(Quaternion.Inverse(police.rotation) * wheel.rotation);
            policeFilm.front.Add(false); policeFilm.radius.Add(Mathf.Max(.2f, tier.Model.WheelRadius));
        }
        foreach (var lamp in tier.Model.Lamps ?? Array.Empty<NeonDistrict.LivingCity.CityTrafficLampBinding>())
        {
            if (lamp.Kind is not (NeonDistrict.LivingCity.CityTrafficLampKind.Headlight or NeonDistrict.LivingCity.CityTrafficLampKind.Tail)) continue;
            var renderer = model.transform.Find(lamp.RendererPath)?.GetComponent<Renderer>();
            if (renderer != null && lamp.OnMaterial != null) renderer.sharedMaterial = lamp.OnMaterial;
        }
        float top = 0;
        foreach (var r in model.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y - police.position.y);
        policeTop = Mathf.Clamp(top + policeFilm.ride, 1.2f, 2.2f);
        lightbar = model.GetComponent<NeonPoliceLightbar>();
        police.gameObject.SetActive(false);
    }

    // Wheels turn by distance: the game's own rigs read wheel colliders, which do not turn on rails.
    // The E46 and the Z-Tune re-parent their wheel parts after selection (see NeonIntroFilmDirector),
    // so their visible wheel groups get film pivots; other cars turn their "rolling pivot" transforms.
    void BindWheels()
    {
        if (heroFilm != null)
        {
            if (heroId == GarageVehicleCollection.E46Id) BindSpins(heroFilm, hero, "wheel_rim");
            else BindPivots(heroFilm, hero);
        }
        if (rivalFilm != null) { BindPivots(rivalFilm, rival); BindSpins(rivalFilm, rival, "Z-Tune rotating"); }
        Log($"wheels: hero {heroFilm?.wheels.Count}, rival {rivalFilm?.wheels.Count}, police {policeFilm?.wheels.Count}");
    }

    static void Add(FilmCar film, Transform root, Transform wheel, float radius)
    {
        film.wheels.Add(wheel);
        film.rest.Add(Quaternion.Inverse(root.rotation) * wheel.rotation);
        film.front.Add(root.InverseTransformPoint(wheel.position).z > 0);
        film.radius.Add(radius);
    }

    static void BindPivots(FilmCar film, Transform root)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>())
        {
            if (t.name.IndexOf("rolling pivot", StringComparison.OrdinalIgnoreCase) < 0) continue;
            float radius = 0;
            foreach (var r in t.GetComponentsInChildren<Renderer>()) radius = Mathf.Max(radius, r.bounds.extents.y);
            Add(film, root, t, radius > .2f && radius < .5f ? radius : .33f);
        }
    }

    static void BindSpins(FilmCar film, Transform root, string partName)
    {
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
            var spin = new GameObject("Trailer wheel spin").transform;
            spin.SetParent(group[0].transform.parent, false);
            spin.SetPositionAndRotation(b.center, root.rotation);
            foreach (var r in group) r.transform.SetParent(spin, true);
            Add(film, root, spin, Mathf.Clamp(b.extents.y, .25f, .45f));
        }
    }

    static void Quiet(PrototypeCarController car)
    {
        foreach (var hud in car.GetComponents<MonoBehaviour>())
            if (hud != null && hud != car && !(hud is AudioListener) && !(hud is NeonVehicleLightingSystem)) hud.enabled = false;
    }

    // Parked takes: the hero stands on the ground at the property, nose towards the camera side.
    void Park(Vector3 at)
    {
        parkedRotation = place == Place.Caravan ? NeonFontanellesHouse.Rotation * Quaternion.Euler(0, 180, 0)
            : NeonMeditationVilla.Rotation * Quaternion.Euler(0, 200, 0);
        if (place == Place.Caravan)
        {
            SwapToCaravan();
            var house = FindFirstObjectByType<NeonFontanellesHouse>();
            Log("starter lot: " + (house == null ? "missing" : house.name + (house.IsCaravan ? " (caravan)" : " (house)")));
            // On the gravel in front of pool and caravan, nose to the camera side.
            at = NeonFontanellesHouse.Point(new Vector3(1, .04f, -5));
            parkedRotation = NeonFontanellesHouse.Rotation * Quaternion.Euler(0, 200, 0);
        }
        float y = at.y;
        bool found = false;
        foreach (var hit in Physics.RaycastAll(at + Vector3.up * 30, Vector3.down, 80, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(hero) || hit.point.y > at.y + 1.5f) continue;   // never a roof
            if (!found || hit.point.y > y) { y = hit.point.y; found = true; }
        }
        parkedGround = new Vector3(at.x, y, at.z);
        Log($"parked at {parkedGround} (ground {(found ? "hit" : "missing")})");
    }

    // The starter lot's cell may already stand from before the take started (old house of an old save
    // state): replace it with the caravan lot the way NeonFontanellesHouse.BuildChunk builds it.
    void SwapToCaravan()
    {
        var house = FindFirstObjectByType<NeonFontanellesHouse>();
        if (house == null || house.IsCaravan) return;
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        var asset = typeof(NeonFontanellesHouse).GetMethod("CaravanModel", any)?.Invoke(null, null) as GameObject;
        if (asset == null) asset = Resources.Load<GameObject>("FontanellesStarter/Wohnhof");
        if (asset == null) { Log("caravan lot missing"); return; }
        var parent = house.transform.parent;
        house.gameObject.SetActive(false);
        Destroy(house.gameObject);
        var lot = Instantiate(asset, NeonFontanellesHouse.Origin, NeonFontanellesHouse.Rotation, parent);
        lot.name = "Wohnhof Fontanelles";
        lot.SetActive(false);
        var created = lot.AddComponent<NeonFontanellesHouse>();
        typeof(NeonFontanellesHouse).GetProperty("IsCaravan", any)?.SetValue(created, true);
        lot.SetActive(true);
        Log("starter lot swapped to the caravan");
    }

    // ---------- route and race (same as the start intro) ----------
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

    Vector3 Lane(float s, float lateral) => At(s) + Vector3.Cross(Vector3.up, Dir(s)) * lateral;

    void BuildProfile()
    {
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
        int n = Mathf.CeilToInt(RaceLength / Step) + 1;
        if (store) heroTable = new float[n];
        float s = 0, v = cruise, cornerAt = float.MaxValue;
        const float cornerSpeed = 16f, braking = 9f, accel = 4.5f, exitSpeed = 37f;
        for (int i = 0; i < n; i++)
        {
            if (store) heroTable[i] = s;
            float target = s < cornerStation ? Mathf.Min(cruise, Mathf.Sqrt(cornerSpeed * cornerSpeed + 2 * braking * Mathf.Max(0, cornerStation - 6 - s))) : exitSpeed;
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
    static float RivalLead(float t) =>
        Mathf.Lerp(8f, 2f, Smooth(0, 9, t)) + Mathf.Lerp(0, -2f, Smooth(9, 16, t)) + Mathf.Lerp(0, -5f, Smooth(20, 27, t)) +
        Mathf.Lerp(0, -7f, Smooth(26, 33, t)) + Mathf.Lerp(0, -3f, Smooth(33, 40, t));
    static float PoliceGap(float t) => Mathf.Lerp(170f, 45f, Smooth(PoliceStart, 29f, t)) + Mathf.Lerp(0, -27f, Smooth(29f, 34f, t)) + Mathf.Sin(t * 1.1f) * 1.5f;

    // ---------- posing ----------
    float hs, rs, ps;

    void Pose(float t)
    {
        hs = Hero(t);
        if (place != Place.Route)
        {
            hero.SetPositionAndRotation(parkedGround + Vector3.up * heroFilm.ride, parkedRotation);
            Turn(heroFilm, hero, 0, 0);
            PoseCamera(t);
            ready = NeonWorldMap.NeighborhoodReady(streamer, parkedGround, 260f);
            return;
        }
        rs = hs + RivalLead(t);
        Put(hero, heroFilm, hs, 1.75f);
        if (rival != null) Put(rival, rivalFilm, rs, -1.75f);
        if (police != null)
        {
            bool active = t >= PoliceStart;
            if (police.gameObject.activeSelf != active) police.gameObject.SetActive(active);
            if (active)
            {
                ps = hs - PoliceGap(t);
                Put(police, policeFilm, ps, .2f);
                lightbar?.Show(Mathf.FloorToInt(t / flashSeconds) & 1);
            }
        }
        PoseCamera(t);
        ready = NeonWorldMap.NeighborhoodReady(streamer, At(hs), 260f);
    }

    void Put(Transform car, FilmCar film, float s, float lateral)
    {
        if (car == null || film == null) return;
        Vector3 d = Dir(s);
        // Ackermann from the route's curvature: wheelbase 2.7 m, heading change over 6 m.
        float steering = Mathf.Clamp(Vector3.SignedAngle(Dir(s - 3), Dir(s + 3), Vector3.up) * 2.7f / 6f, -28, 28);
        car.SetPositionAndRotation(Lane(s, lateral) + Vector3.up * film.ride, Quaternion.LookRotation(d));
        Turn(film, car, s, steering);
    }

    static void Turn(FilmCar film, Transform car, float distance, float steering)
    {
        if (film == null) return;
        for (int i = 0; i < film.wheels.Count; i++)
        {
            if (film.wheels[i] == null) continue;
            float roll = Mathf.Repeat(distance / film.radius[i] * Mathf.Rad2Deg, 360);
            film.wheels[i].rotation = car.rotation * Quaternion.AngleAxis(film.front[i] ? steering : 0, Vector3.up) *
                Quaternion.AngleAxis(roll, Vector3.right) * film.rest[i];
        }
    }

    // ---------- cameras ----------
    void Aim(Vector3 pos, Vector3 look, float fov)
    {
        view.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
        view.fieldOfView = fov;
    }

    void PoseCamera(float t)
    {
        Vector3 up = Vector3.up, D = Dir(hs), right = Vector3.Cross(up, D);
        Vector3 H = Lane(hs, 1.75f), R = rival != null ? Lane(rs, -1.75f) : H, P = police != null && police.gameObject.activeSelf ? Lane(ps, .2f) : H - D * 60;
        Vector3 pair = rival != null ? Vector3.Lerp(H, R, .5f) : H;
        float u = Smooth(start, end, t), local = t - start;
        switch (shot)
        {
            case "start":   // in front of the pair, low, rising as they come on
                Aim(pair + D * Mathf.Lerp(13, 8.5f, u) + up * Mathf.Lerp(.35f, 2.8f, u) + right * Mathf.Lerp(-2.5f, 1.5f, u), pair + up * .7f + D * 1.5f, 40);
                break;
            case "vorbei-rennen":   // low at the kerb, both rush past
                Aim(Lane(Hero(5.7f), 3.3f) + up * .5f, Vector3.Lerp(H, R, .35f) + up * .6f, 40);
                break;
            case "drohne-kurve":   // straight down onto the left turn, drifting with the pair
            {
                Vector3 c = Vector3.Lerp(At(cornerStation), pair, .55f), d1 = Dir(cornerStation - 30);
                view.transform.SetPositionAndRotation(c + up * Mathf.Lerp(22, 15, u),
                    Quaternion.LookRotation(Vector3.down, Quaternion.AngleAxis(Mathf.Lerp(-25, 20, u), up) * d1));
                view.fieldOfView = 55;
                break;
            }
            case "spiegel":   // over the gap between the cars, looking back at the R34 alongside
                Aim(H - right * 1.0f + up * 1.25f + D * .3f, R + up * .4f + D * 2.5f, 60);
                break;
            case "mitte":   // between the lanes; they split around the camera
            {
                float s0 = Hero(13.4f);
                Aim(Lane(s0, 0) + up * .5f, Lane(s0 - 35, 0) + up * 1.1f, 52);
                break;
            }
            case "rad":   // rear wheel, close, looking along the flank
                Aim(H + right * 1.45f - D * 1.9f + up * .33f, H + D * 3.5f + up * .35f + right * .9f, 58);
                break;
            case "orbit":   // slow motion around the pair, door to door
                // Over the rival's side of the road: the kerb side has hedges and lamp posts.
                Aim(Clear(pair + up * .55f, pair + Quaternion.AngleAxis(Mathf.Lerp(-40, -150, u), up) * D * 6.5f + up * 1.2f), pair + up * .55f, 44);
                break;
            case "anflug":   // in front, long lens: blue lights appear far behind them
                Aim(pair + D * Mathf.Lerp(14f, 18f, u) + up * Mathf.Lerp(1.2f, 2.6f, u), Vector3.Lerp(pair, Vector3.Lerp(pair, P, .3f), u) + up * .6f, Mathf.Lerp(34, 30, u));
                break;
            case "blaulicht":   // over the patrol's light bar, the racers ahead
            {
                Vector3 pd = police != null ? police.forward : D, pr = Vector3.Cross(up, pd);
                Aim(P + up * (policeTop + .25f) - pd * 1.9f + pr * .35f, pair + up * .9f, 40);
                break;
            }
            case "finale":   // slow motion at the kerb: hero, rival and patrol rush past
            {
                float s0 = Hero(35f);
                Aim(Lane(s0, 3.2f) + up * .45f, Lane(s0 - 18, 1.2f) + up * .7f, 46);
                break;
            }
            case "luft":   // drone behind and above the E46, sinking towards the street; the skyline ahead
                Aim(At(hs - 22) + up * Mathf.Lerp(24, 12, u), At(hs + 220) + up * 6, 50);
                break;
            case "wohnwagen":   // the starter lot: drone sinking towards caravan, pool and the E46 on the gravel
            {
                Vector3 c = Site(NeonFontanellesHouse.Point(new Vector3(-1, 1, 1)));
                Aim(c + Quaternion.AngleAxis(Mathf.Lerp(215, 245, u), up) * NeonFontanellesHouse.Rotation * Vector3.forward * Mathf.Lerp(17, 12.5f, u)
                    + up * Mathf.Lerp(7.5f, 3.2f, u), c - up * Mathf.Lerp(.6f, .2f, u), 50);
                break;
            }
            case "villa":   // Villa Stadtblick: low at the car, crane up to the house
                Aim(Site(NeonMeditationVilla.Point(Vector3.Lerp(new Vector3(-3.2f, .55f, -27), new Vector3(-6.5f, 5f, -35), u))),
                    Site(NeonMeditationVilla.Point(Vector3.Lerp(new Vector3(0, .7f, -19.5f), new Vector3(0, 4, 6), u))), 45);
                break;
            case "blick":
                Aim(parkedGround + Quaternion.AngleAxis(360 * local / 8f, up) * Vector3.forward * 22 + up * 10, parkedGround + up * 1.5f, 60);
                break;
            // one car alone
            case "vorbei": Aim(Lane(Hero(start + 1.8f), 3.2f) + up * .5f, H + up * .55f, 38); break;
            case "front": Aim(H + D * 5 - right * 1.9f + up * .55f, H + up * .55f + D * .3f, 40); break;
            case "heck": Aim(H - D * 5.6f + right * 1.3f + up * .42f, H + up * .6f + D * 3, 46); break;
            case "seite": Aim(H - right * 3.3f + up * .55f + D * (.8f - .35f * local), H + up * .5f - D * (.2f * local), 40); break;
            case "hoch": Aim(H - D * 9 + up * 6 - right * 2, H + D * 8, 50); break;
            default: Aim(H - D * 7.5f + up * 1.5f, H + D * 12, 58); break;
        }
    }

    // Spring arm: a camera behind a wall, post or hedge collider moves in front of it.
    Vector3 Clear(Vector3 target, Vector3 wanted)
    {
        Vector3 d = wanted - target;
        float length = d.magnitude;
        if (length < .1f) return wanted;
        foreach (var hit in Physics.SphereCastAll(target, .25f, d / length, length, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(hero) || rival != null && hit.collider.transform.IsChildOf(rival)) continue;
            if (hit.distance > .5f && hit.distance < length) length = hit.distance - .15f;
        }
        return target + d.normalized * length;
    }

    // Property-local heights are measured from the parked car's ground.
    Vector3 Site(Vector3 p) => new Vector3(p.x, parkedGround.y + p.y - (place == Place.Caravan ? NeonFontanellesHouse.Origin.y : NeonMeditationVilla.Origin.y), p.z);

    void Log(string message) => Debug.Log("TRAILER: " + message);
    void Fail(string message)
    {
        failed = true;
        Debug.LogError("TRAILER FAILED: " + message);
        try { File.WriteAllText(Path.Combine(folder, "failed.txt"), message); } catch { }
        Application.Quit();
    }
}
