using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// One camera-local precipitation volume; no weather GameObjects per world cell.
[DefaultExecutionOrder(1100)]
public sealed class NeonWeatherSystem : MonoBehaviour
{
    public static NeonWeatherSystem Instance { get; private set; }
    // Rain-driven wetness: tyre grip, traffic grip and the meeting presentation.
    public static float Wetness => Instance != null ? Instance.PhysicalWetness : 0f;
    // What the road looks like: rain or the sunny "Nach dem Regen" state.
    public static float VisualWetness => Instance != null ? Instance.SurfaceWetness : 0f;
    public float SurfaceWetness { get; private set; }
    public float PhysicalWetness { get; private set; }
    public float AfterRainWetness { get; private set; }
    // 1 while it rains on a soaked road, then falling to 0 while the puddles dry.
    float puddles;
    // Puddles follow the rain at every hour: a dry night has a dry road.
    static bool SunnyHours => true;
    // Puddles stand almost unchanged for the first three quarters of the drying time
    // and only then shrink away; below about half the level the road reads as dry.
    static float Standing(float share) => share >= .25f ? Mathf.Lerp(.88f, 1f, (share - .25f) / .75f) : share / .25f * .88f;
    float AfterRainTarget => SunnyHours ? (NeonWeatherSettings.TestAfterRain ? 1f : Standing(puddles)) * NeonWeatherSettings.AfterRainLevel : 0f;
    public float CurrentRain { get; private set; }
    public int RainParticles => rain != null ? rain.particleCount : 0;
    public int SprayParticles => spray != null ? spray.particleCount : 0;
    public int ParticleBudget { get; private set; }
    public int RoofQueries { get; private set; }
    public bool CameraSheltered { get; private set; }
    public const float DryingSeconds = 180f;
    public const float SoakingSeconds = 24f;
    // Trace from above the tallest city towers, even when the camera is inside one.
    const float SkyHeight = 128f;
    readonly RaycastHit[] hits = new RaycastHit[32];
    readonly NeonVehicleWeather[] nearbyCabins=new NeonVehicleWeather[8];
    readonly float[] cabinDistances=new float[8];
    readonly Matrix4x4[] cabinMatrices=new Matrix4x4[8];
    readonly Vector4[] cabinShapes=new Vector4[8],cabinBounds=new Vector4[8],cabinCenters=new Vector4[8];
    ParticleSystem rain, spray, splashes;
    NeonCityLighting outdoorLighting;
    Material rainMaterial, sprayMaterial, splashMaterial;
    Camera view;
    PrototypeCarController car;
    NeonVehicleWeather playerWeather;
    GarageFirstPerson walker;
    VillaGarageTransition villa;
    Vector3 previousCamera;
    float rainRemainder, splashRemainder, nextShelter;
    bool initialFog;
    FogMode initialFogMode;
    float initialFogDensity;
    Color initialFogColor;
    float initialFogStart, initialFogEnd;
    readonly System.Random random = new System.Random(8112026);
    internal const string WetProbeName = "Time sliced local wet road reflections";
    ReflectionProbe wetProbe;
    int economyProbeSize;
    NeonWetLightEmitters wetEmitters;
    int probeRequest = -1;
    float nextProbe;
    Vector3 probePosition;
    public int ReflectionCaptures { get; private set; }
    public int WiperRunoffDrops { get; private set; }
    static readonly int WetId = Shader.PropertyToID("_NeonWeatherWetness");
    static readonly int NightPavementId = Shader.PropertyToID("_NeonNightPavementWetness");
    float nightPavementWetness;
    // The planar road mirror only runs over a wet road, by day and by night.
    internal bool MirrorWet => SurfaceWetness > .05f && (villa == null || !villa.InVilla) && !NeonDestinationPresentation.ShowroomVisitor;
    internal static float NightDryPavement = 0f;
    bool OutdoorNight => NeonCityLighting.NightActive && (villa == null || !villa.InVilla) && !NeonDestinationPresentation.ShowroomVisitor;
    static readonly int RainId = Shader.PropertyToID("_NeonWeatherRain");
    float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null; Shader.SetGlobalFloat(WetId, 0); Shader.SetGlobalFloat(RainId, 0);
        Shader.SetGlobalFloat(NightPavementId, 0);
        Shader.SetGlobalFloat("_NeonWeatherReflectionStrength",0); Shader.SetGlobalVector("_NeonWeatherCabin1",Vector4.zero);
        Shader.SetGlobalInt("_NeonWeatherCabinCount",0);
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Subscribe() { SceneManager.sceneLoaded -= SceneLoaded; SceneManager.sceneLoaded += SceneLoaded; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install() => SceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity" || Instance != null) return;
        var go = new GameObject("Neon weather · local precipitation");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<NeonWeatherSystem>();
    }
    void Awake()
    {
        Instance = this;
        gameObject.AddComponent<NeonRoadMirror>();
        gameObject.AddComponent<NeonBoulevardFrontage>();
        initialFog = RenderSettings.fog; initialFogMode = RenderSettings.fogMode;
        initialFogDensity = RenderSettings.fogDensity; initialFogColor = RenderSettings.fogColor;
        initialFogStart = RenderSettings.fogStartDistance; initialFogEnd = RenderSettings.fogEndDistance;
        // A saved rainy start begins with damp roads; switching rain on in play soaks them gradually.
        PhysicalWetness = NeonWeatherSettings.RainAmount * .55f;
        // A saved rainy start begins with its puddles; a dry start has none.
        puddles = NeonWeatherSettings.RainAmount > 0f ? 1f : 0f;
        AfterRainWetness = AfterRainTarget;
        SurfaceWetness = Mathf.Max(PhysicalWetness, AfterRainWetness);
        ParticleBudget = NeonGraphicsQuality.IsIntegratedIntel ? 2200 : 4200;
        rainMaterial = MakeMaterial("Rain streak", 1);
        sprayMaterial = MakeMaterial("Tyre water mist", 0);
        splashMaterial = MakeMaterial("Rain impact rings", 2);
        rain = CreateParticles("Local rain", rainMaterial, ParticleBudget, true);
        spray = CreateParticles("Pooled tyre spray", sprayMaterial, 700, false);
        splashes = CreateParticles("Pooled rain impacts", splashMaterial, 160, false);
        splashes.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        var probeOwner = new GameObject(WetProbeName); probeOwner.transform.SetParent(transform, false);
        wetProbe = probeOwner.AddComponent<ReflectionProbe>(); wetProbe.mode = ReflectionProbeMode.Realtime;
        wetProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting; wetProbe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        economyProbeSize = NeonGraphicsQuality.IsIntegratedIntel ? 32 : 64;
        wetProbe.resolution = NeonGraphicsQuality.WetResolution(QualitySettings.GetQualityLevel(), economyProbeSize); wetProbe.hdr = true;
        wetProbe.size = Vector3.zero; wetProbe.importance = 0;
        wetProbe.nearClipPlane = .5f; wetProbe.farClipPlane = 110; wetProbe.shadowDistance = 0;
        wetProbe.cullingMask = ~((1 << 2) | (1 << 5));
        wetEmitters = new NeonWetLightEmitters(probeOwner.transform);
    }
    Material MakeMaterial(string label, int shape)
    {
        var shader = Resources.Load<Shader>("Weather/WeatherParticle");
        if (shader == null || !shader.isSupported) { Debug.LogError("Weather particle shader missing or unsupported"); return null; }
        var material = new Material(shader) { name = label };
        material.SetFloat("_Shape", shape);
        return material;
    }
    ParticleSystem CreateParticles(string label, Material material, int budget, bool streak)
    {
        var go = new GameObject(label); go.layer = 2; go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main; main.playOnAwake = false; main.loop = true; main.maxParticles = budget;
        main.simulationSpace = ParticleSystemSimulationSpace.World; main.startSpeed = 0; main.startSize = .04f;
        main.startLifetime = 1; main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = ps.emission; emission.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        var renderer = ps.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        renderer.renderMode = streak ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
        renderer.velocityScale = streak ? .016f : 0; renderer.lengthScale = streak ? 1.8f : 1;
        renderer.maxParticleSize = .035f; renderer.sortMode = ParticleSystemSortMode.None;
        if (!streak)
        {
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient(); gradient.SetKeys(new[] { new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1) },
                new[] { new GradientAlphaKey(0,0), new GradientAlphaKey(1,.12f), new GradientAlphaKey(0,1) });
            fade.color = gradient;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,.45f),new Keyframe(1,1.5f)));
        }
        ps.useAutoRandomSeed = false; ps.randomSeed = 8112026; ps.Play(); return ps;
    }
    void LateUpdate()
    {
        if (car == null)
        {
            car = FindFirstObjectByType<PrototypeCarController>();
            if (car != null)
            {
                walker = car.GetComponent<GarageFirstPerson>(); villa = car.GetComponent<VillaGarageTransition>();
                if (car.GetComponent<NeonVehicleWeather>() == null) car.gameObject.AddComponent<NeonVehicleWeather>();
                playerWeather=car.GetComponent<NeonVehicleWeather>();
            }
        }
        if (view == null || !view.isActiveAndEnabled) view = Camera.main;
        PublishNearbyCabins();
        float dt = Mathf.Min(Time.deltaTime, .1f);
        CurrentRain = Mathf.MoveTowards(CurrentRain, NeonWeatherSettings.RainAmount, dt * .65f);
        if (outdoorLighting == null) outdoorLighting = FindAnyObjectByType<NeonCityLighting>();
        if (outdoorLighting != null) outdoorLighting.ApplyRainLight(CurrentRain);
        PhysicalWetness = AdvanceWetness(PhysicalWetness, NeonWeatherSettings.RainAmount, dt);
        if (NeonWeatherSettings.RainAmount > 0f) puddles = Mathf.Max(puddles, Mathf.Clamp01(PhysicalWetness / .45f));
        else puddles = Mathf.MoveTowards(puddles, 0f, dt / Mathf.Max(1f, NeonWeatherSettings.AfterRainSeconds));
        AfterRainWetness = Mathf.MoveTowards(AfterRainWetness, AfterRainTarget, dt * .4f);
        SurfaceWetness = Mathf.Max(PhysicalWetness, AfterRainWetness);
        // Grafik-Paket 3: the road copy keeps the full wetness, the other ground shaders get fewer puddles.
        Shader.SetGlobalFloat(WetId, NeonGrafikPaket3.GroundWetness(SurfaceWetness)); Shader.SetGlobalFloat(RainId, CurrentRain);
        nightPavementWetness = 0f;
        if (OutdoorNight && view != null)
        {
            var cameraPosition = view.transform.position;
            float area = NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel()) ? 1f :
                Mathf.Max(YardWetness(NeonDestinations.Meeting, cameraPosition), YardWetness(NeonDestinations.Drift, cameraPosition));
            // The glossy night pavement used to be permanent; now it needs water on the road.
            nightPavementWetness = (NeonGraphicsQuality.PremiumSurfacesActive ? .64f : .50f) * area *
                Mathf.Max(NightDryPavement, Mathf.Clamp01(SurfaceWetness / .35f));
        }
        Shader.SetGlobalFloat(NightPavementId, nightPavementWetness);
        ApplyFog();
        if (view == null || Time.timeScale <= 0) return;
        Vector3 p = view.transform.position;
        bool teleport = (p - previousCamera).sqrMagnitude > 80f * 80f;
        if (teleport) { rain.Clear(); splashes.Clear(); spray.Clear(); }
        if (teleport || Time.time >= nextShelter)
        {
            nextShelter = Time.time + .1f;
            CameraSheltered = HasRoof(p, car != null ? car.transform : null);
        }
        if (CurrentRain <= .001f)
        {
            rainRemainder = splashRemainder = 0; previousCamera = p; UpdateReflections(p); return;
        }
        Vector3 lead = teleport ? Vector3.zero :
            Vector3.ClampMagnitude(Vector3.ProjectOnPlane(p - previousCamera, Vector3.up) / Mathf.Max(.001f, dt) * .25f, 12);
        rainRemainder += CurrentRain * ParticleBudget * .78f * dt;
        int count = Mathf.Min(180, Mathf.FloorToInt(rainRemainder)); rainRemainder -= count;
        for (int n = 0; n < count; n++) EmitRain(p + lead);
        splashRemainder += CurrentRain * 75f * dt;
        int impacts = Mathf.Min(10, Mathf.FloorToInt(splashRemainder)); splashRemainder -= impacts;
        for (int n = 0; n < impacts; n++) EmitImpact(p);
        previousCamera = p;
        UpdateReflections(p);
    }
    void PublishNearbyCabins()
    {
        if(view==null){Shader.SetGlobalInt("_NeonWeatherCabinCount",0);return;}
        int count=0;Vector3 p=view.transform.position;
        foreach(var candidate in NeonVehicleWeather.LiveVehicles)
        {
            if(candidate==null||candidate.IsPlayerVehicle||string.IsNullOrEmpty(candidate.VehicleId))continue;
            float distance=(candidate.transform.position-p).sqrMagnitude;if(distance>40*40)continue;
            int index=count;
            if(count==8){index=7;if(distance>=cabinDistances[index])continue;}else count++;
            while(index>0&&distance<cabinDistances[index-1])
            {nearbyCabins[index]=nearbyCabins[index-1];cabinDistances[index]=cabinDistances[index-1];index--;}
            nearbyCabins[index]=candidate;cabinDistances[index]=distance;
        }
        for(int i=0;i<count;i++)
        {
            var candidate=nearbyCabins[i];cabinMatrices[i]=candidate.transform.worldToLocalMatrix;
            cabinShapes[i]=candidate.CabinShape;cabinBounds[i]=candidate.CabinBounds;
            cabinCenters[i]=new Vector4(candidate.transform.position.x,candidate.transform.position.y,candidate.transform.position.z,10);
        }
        Shader.SetGlobalInt("_NeonWeatherCabinCount",count);
        if(count>0)
        {
            Shader.SetGlobalMatrixArray("_NeonWeatherCabinMatrices",cabinMatrices);
            Shader.SetGlobalVectorArray("_NeonWeatherCabinShapes",cabinShapes);
            Shader.SetGlobalVectorArray("_NeonWeatherCabinBounds",cabinBounds);
            Shader.SetGlobalVectorArray("_NeonWeatherCabinCenters",cabinCenters);
        }
    }
    static float YardWetness(NeonDestinations.Site site, Vector3 position)
    {
        var yard = site.Yard;
        float x = position.x - site.Origin.x, z = position.z - site.Origin.z;
        float dx = x - Mathf.Clamp(x, yard.xMin, yard.xMax);
        float dz = z - Mathf.Clamp(z, yard.yMin, yard.yMax);
        return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(25f * 25f, 90f * 90f, dx * dx + dz * dz));
    }
    internal System.Collections.IEnumerator PrepareLoadedAreaReflection(Camera camera)
    {
        if (!camera || !isActiveAndEnabled || !wetProbe || !wetProbe.isActiveAndEnabled || !OutdoorNight ||
            (!NeonGraphicsQuality.IsIntegratedIntel && !NeonGraphicsQuality.Premium(QualitySettings.GetQualityLevel())) || !NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel()) ||
            Mathf.Max(SurfaceWetness, nightPavementWetness) < .02f) yield break;
        Vector3 p = camera.transform.position;
        float range = wetProbe.farClipPlane;
        if (ReflectionCaptures > 0 && (p - probePosition).sqrMagnitude <= range * range) yield break;
        if (HasRoof(p, car ? car.transform : null)) yield break;

        // The previous cubemap no longer covers this destination. Take the first
        // local capture behind the loading screen, with the real camera restored.
        double until = Time.realtimeSinceStartupAsDouble + 2;
        while (wetProbe && !FinishReflection() && Time.realtimeSinceStartupAsDouble < until) yield return null;
        if (!wetProbe || probeRequest >= 0) yield break;
        CameraSheltered = false;
        UpdateReflections(p, true);
        while (wetProbe && !FinishReflection() && Time.realtimeSinceStartupAsDouble < until) yield return null;
    }

    bool FinishReflection()
    {
        if (probeRequest < 0) return true;
        if (!wetProbe.IsFinishedRendering(probeRequest)) return false;
        wetEmitters.End();
        probeRequest = -1;
        Shader.SetGlobalTexture("_NeonWeatherReflection", wetProbe.texture);
        Shader.SetGlobalVector("_NeonWeatherReflection_HDR", wetProbe.textureHDRDecodeValues);
        Shader.SetGlobalFloat("_NeonWeatherReflectionStrength", 1);
        return true;
    }

    void UpdateReflections(Vector3 p, bool newArea = false)
    {
        if (!FinishReflection()) return;
        if (Mathf.Max(SurfaceWetness, nightPavementWetness) < .02f) { Shader.SetGlobalFloat("_NeonWeatherReflectionStrength", 0); return; }
        if (CameraSheltered) return;
        int level = QualitySettings.GetQualityLevel();
        int size = NeonGraphicsQuality.WetResolution(level, economyProbeSize);
        bool resized = size != wetProbe.resolution;
        if (!newArea && !resized && Time.time < nextProbe) return;
        float travel = size == 512 ? 3f : size == 256 ? 5f : 35f;
        float interval = size == 512 ? .35f : size == 256 ? .65f : 8f;
        if (!resized && !newArea && ReflectionCaptures > 0 && (p - probePosition).sqrMagnitude < travel * travel &&
            Time.time < nextProbe + 12f) return;
        if (resized) wetProbe.resolution = size;
        nextProbe = Time.time + interval; probePosition = p;
        wetProbe.transform.position = p + Vector3.up;
        if (OutdoorNight) wetEmitters.Begin(wetProbe);
        probeRequest = wetProbe.RenderProbe(); ReflectionCaptures++;
        if (probeRequest < 0) wetEmitters.End();
    }
    public static float AdvanceWetness(float wet, float amount, float dt)
    {
        amount = Mathf.Clamp01(amount); dt = Mathf.Max(0, dt);
        float target = amount > 0 ? Mathf.Lerp(.22f, 1, amount) : 0;
        return Mathf.MoveTowards(Mathf.Clamp01(wet), target, dt * (amount > 0 ? Mathf.Lerp(.2f, 1, amount) / SoakingSeconds : 1 / DryingSeconds));
    }
    public static float GripMultiplier(float wet) => Mathf.Lerp(1, .68f, Mathf.Clamp01(wet));
    // Player tyres call this at their actual contact point. Interior floors stay dry.
    public static float ContactWetness(Collider collider, Vector3 point)
    {
        if (Instance == null || collider == null) return 0;
        if (Instance.villa != null && Instance.villa.InVilla) return 0;
        var authored = collider.GetComponentInParent<NeonTyreSurface>();
        if (authored != null) return Mathf.Max(authored.wetness, Instance.PhysicalWetness);
        string name = collider.name;
        if (name == "Garage floor" || name == "Workshop floor" || name.Contains("Interior floor")) return 0;
        return Instance.PhysicalWetness;
    }
    // Spray follows what the road looks like, including the sunny wet state.
    public static float ContactSprayWetness(Collider collider, Vector3 point)
    {
        float wet = ContactWetness(collider, point);
        if (Instance == null || collider == null || Instance.AfterRainWetness <= wet) return wet;
        if (Instance.villa != null && Instance.villa.InVilla) return wet;
        string name = collider.name;
        if (name == "Garage floor" || name == "Workshop floor" || name.Contains("Interior floor")) return wet;
        return Instance.AfterRainWetness;
    }
    public bool HasRoof(Vector3 point, Transform ignore)
    {
        // Cast down so thin, single-sided roofs also stop rain.
        int count = Physics.RaycastNonAlloc(point + Vector3.up * SkyHeight, Vector3.down, hits,
            SkyHeight - .06f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        RoofQueries++;
        for (int i = 0; i < count; i++)
            if (ignore == null || !hits[i].collider.transform.IsChildOf(ignore)) return true;
        return false;
    }
    bool TracePrecipitation(Vector3 column, float depth, out RaycastHit hit)
    {
        RoofQueries++;
        return Physics.Raycast(column + Vector3.up * SkyHeight, Vector3.down, out hit,
            SkyHeight + depth, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }
    void EmitRain(Vector3 center)
    {
        float reach = random.NextDouble() < .7 ? 11f : 25f;
        Vector3 p = center + new Vector3(Range(-reach, reach), 0, Range(-reach, reach));
        // Use each drop's actual column. Its lifetime ends before the streak can
        // intersect the first roof, awning or ground surface along that column.
        float stop = TracePrecipitation(p, 18, out var hit) ? hit.point.y + .18f : center.y - 18;
        float bottom = Mathf.Max(stop, center.y - 13);
        float top = center.y + 19;
        if (bottom >= top) return;
        p.y = Range(bottom, top);
        if (playerWeather != null && playerWeather.IsInsideCabin(p)) return;
        float size = Range(.011f, .024f);
        float speed = Mathf.Lerp(14, 25, Mathf.InverseLerp(.011f, .024f, size));
        float lifetime = (p.y - stop) / speed;
        if (lifetime < .02f) return;
        var emit = new ParticleSystem.EmitParams { position = p, velocity = Vector3.down * speed,
            startLifetime = lifetime, startSize = size,
            startColor = new Color(.72f, .80f, .88f, Range(.15f, .36f)), randomSeed = (uint)random.Next(1, int.MaxValue) };
        rain.Emit(emit, 1);
    }
    public void EmitWiperRunoff(Vector3 point,Vector3 outward,Vector3 carVelocity)
    {
        if(rain==null||view==null||(point-view.transform.position).sqrMagnitude>30*30)return;
        for(int i=0;i<4;i++)
        {
            rain.Emit(new ParticleSystem.EmitParams {position=point+outward*Range(0,.025f),velocity=carVelocity+outward*Range(.6f,1.8f)+Vector3.down*Range(1.1f,2.5f),
                startSize=Range(.009f,.018f),startLifetime=Range(.18f,.38f),startColor=new Color(.69f,.79f,.86f,.42f)},1);
            WiperRunoffDrops++;
        }
    }
    void EmitImpact(Vector3 cameraPosition)
    {
        Vector3 column = cameraPosition + new Vector3(Range(-14, 14), 0, Range(-14, 14));
        if (!TracePrecipitation(column, 7, out var hit) || hit.normal.y < .65f || hit.point.y > cameraPosition.y + 1) return;
        splashes.Emit(new ParticleSystem.EmitParams { position = hit.point + hit.normal * .035f,
            velocity = Vector3.up * .1f, startSize = Range(.06f, .14f), startLifetime = .19f,
            startColor = new Color(.7f, .8f, .88f, .29f) }, 1);
    }
    public void EmitTyreSpray(Vector3 point, Vector3 normal, Vector3 velocity, float wetness, float dt, ref float remainder)
    {
        float speed = Vector3.ProjectOnPlane(velocity, normal).magnitude;
        // Standing water without rain: a light mist that sets in at about 40 km/h.
        if (AfterRainWetness > PhysicalWetness + .01f) wetness *= .8f * Mathf.InverseLerp(9f, 12.5f, speed);
        if (spray == null || wetness < .02f || speed < 2 || view == null || (point - view.transform.position).sqrMagnitude > 110 * 110) { remainder = 0; return; }
        float lod = (point - view.transform.position).sqrMagnitude < 35 * 35 ? 1 : .3f;
        remainder += Mathf.Min(85, speed * 2.3f) * wetness * lod * dt;
        int count = Mathf.Min(8, Mathf.FloorToInt(remainder)); remainder -= count;
        for (int n = 0; n < count; n++)
        {
            Vector3 jitter = new Vector3(Range(-.23f, .23f), Range(.45f, 1.5f), Range(-.23f, .23f));
            spray.Emit(new ParticleSystem.EmitParams { position = point + normal * .08f,
                velocity = -velocity * Range(.04f, .10f) + jitter, startLifetime = Range(.3f, .8f),
                startSize = Range(.09f, .26f), startColor = new Color(.72f, .79f, .83f, .15f * wetness) }, 1);
        }
    }
    float fogClipEnd;
    internal void ApplyFog()
    {
        // The lighting system still owns fog colour/time of day; weather owns enable + density.
        bool enabled = NeonWeatherSettings.FogEnabled && NeonWeatherSettings.FogPercent > 0;
        bool exterior = (villa == null || !villa.InVilla) && !NeonDestinationPresentation.ShowroomVisitor;
        float altitude = view ? Mathf.Max(0f,view.transform.position.y) : 0f;
        if (exterior && !OutdoorNight && !enabled)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            float end = Mathf.Lerp(NeonCityLighting.DayFogEnd, 2500f, Mathf.Clamp01(altitude / 125f)), start = NeonCityLighting.DayFogStart;
            // Grafik-Paket 1 (Forza aerial perspective): the haze ends just behind the view distance
            // (400-1600 m, or the adaptive budget clip), so the world fades out instead of ending in a hard line.
            if (NeonGrafikPaket1.On && view && !NeonDroneMode.IsActive)
            {
                float target = Mathf.Min(end, Mathf.Max(300f, view.farClipPlane * NeonGrafikPaket1.FogClipShare));
                fogClipEnd = fogClipEnd <= 0f ? target : Mathf.Lerp(fogClipEnd, target, 1f - Mathf.Exp(-1.5f * Time.unscaledDeltaTime));
                end = fogClipEnd;
                start = Mathf.Max(start, end * NeonGrafikPaket1.FogStartShare);
            }
            else fogClipEnd = 0f;
            // Grafik-Paket 3: rain haze hides the distance in daylight.
            NeonGrafikPaket3.RainFog(ref start, ref end, CurrentRain);
            RenderSettings.fogStartDistance = start;
            RenderSettings.fogEndDistance = end;
            return;
        }
        fogClipEnd = 0f;
        if (exterior && OutdoorNight && !enabled && NeonGrafikPaket2.NightHaze)
        {
            // Grafik-Paket 2: evening and night haze. The player has only the linear fog variants (exponential fog
            // is stripped), so the night fog below never rendered. It ends well behind the view distance, so the
            // lit skyline stays visible through the haze (about a third at the far clip).
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            float clip = view ? view.farClipPlane : 1000f;
            RenderSettings.fogStartDistance = NeonGrafikPaket2.NightHazeStart;
            RenderSettings.fogEndDistance = Mathf.Max(NeonGrafikPaket2.NightHazeStart + 200f, clip * NeonGrafikPaket2.NightHazeClipShare);
            return;
        }
        float baseDensity = !exterior ? 0f : OutdoorNight ? .0015f : Mathf.Lerp(.00088f,.00038f,Mathf.Clamp01(altitude/125f));
        RenderSettings.fog = enabled || baseDensity > 0f;
        if (RenderSettings.fog)
        {
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            float weatherDensity = enabled ? Mathf.Lerp(.00015f, .008f, Mathf.Pow(NeonWeatherSettings.FogPercent * .01f, 1.65f)) : 0f;
            RenderSettings.fogDensity = Mathf.Max(baseDensity, weatherDensity);
            // Grafik-Paket 2: the same fog as linear (exponential is stripped from the player): about the same
            // distance where the exponential fog would hide 95 %.
            if (exterior && NeonGrafikPaket2.LinearWeatherFog)
            {
                float end = 1.75f / RenderSettings.fogDensity;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogStartDistance = end * .04f;
                RenderSettings.fogEndDistance = end;
            }
        }
    }
    void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null; Shader.SetGlobalFloat(WetId, 0); Shader.SetGlobalFloat(RainId, 0);
        wetEmitters?.Dispose();
        Shader.SetGlobalFloat(NightPavementId, 0);
        Shader.SetGlobalFloat("_NeonWeatherReflectionStrength", 0);
        Shader.SetGlobalInt("_NeonWeatherCabinCount",0);
        RenderSettings.fog = initialFog; RenderSettings.fogMode = initialFogMode; RenderSettings.fogDensity = initialFogDensity;
        RenderSettings.fogColor = initialFogColor; RenderSettings.fogStartDistance = initialFogStart; RenderSettings.fogEndDistance = initialFogEnd;
        if (rainMaterial != null) Destroy(rainMaterial); if (sprayMaterial != null) Destroy(sprayMaterial); if (splashMaterial != null) Destroy(splashMaterial);
    }
}
