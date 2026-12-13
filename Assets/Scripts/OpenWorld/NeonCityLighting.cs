using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Open-world-only day/night appearance. It changes no project asset and uses
/// a few shared emissive materials instead of a light for every window.
/// </summary>
public sealed partial class NeonCityLighting : MonoBehaviour
{
    // Sky fallback for open roads. Bounded street and interior probes provide
    // their own local reflections where matching geometry is available.
    public const float OutdoorReflectionStrength = 1.0f;
    // Daylight share of the look's reflection scale. 1.25 x .68 = .85: the sky no
    // longer outshines the paint underneath it (was the full 1.25).
    internal static float DayReflectionGain = .58f;   // [.68] calmer paint and glass reflections
    // The photographed afternoon sky is exposed for its clouds instead of the ground.
    // Grafik-Paket 1 (Forza day, 03.12.2026): the full photo brightness and a bluer sky
    // (were .80 and w 1.16; NeonGrafikPaket1 restores them with -neon-paket1-aus).
    internal static float DaySkyExposureScale = 1f;
    // x: scattered cloud light in stops per stop of the photo, y: start of the highlight
    // shoulder, z: its strength, w: colour saturation of the sky.
    internal static Vector4 DaySkyGrade = new Vector4(.60f,.80f,.34f,1.28f);
    // The world is authored in relative scene-linear radiance. Normalise daylight
    // illuminance by the exposure reference rather than clipping legacy emissives.
    const float ReferenceLux = 28000f;
    public const float DaySunIntensity = 78000f / ReferenceLux;
    // Measured brightest texel in the authored 8192x4096 latitude/longitude HDRI.
    // Golden hour: the sun keeps the bearing of the photographed sky (.763/-.557) and
    // stands a little lower than its 19.1 degrees there: long shadows, yet the warm light
    // still reaches the forest floor and the street (12 degrees left both in shade).
    // Grafik-Paket 1: back at the photographed 19.1 degrees (afternoon instead of golden hour; was 16.5).
    internal static float DaySunElevation = 19.1f;
    internal static float DaySunScale = .94f;
    static Quaternion DayDirection
    {
        get
        {
            float elevation = DaySunElevation * Mathf.Deg2Rad, level = Mathf.Cos(elevation);
            return Quaternion.LookRotation(-new Vector3(.807722f * level, Mathf.Sin(elevation), -.589498f * level));
        }
    }
    // Shared by immediate switches and the dawn transition, in scene authoring colour space.
    // Cool sky bounce. Shaded roads, cars and walls used to be filled by the
    // overdriven sky reflection; with that reduced, the diffuse skylight carries the
    // shade (was .52/.625/.75, .445/.515/.605 and .28/.275/.27).
    internal static Color DaySkyFill = new Color(.88f,.97f,1.08f);
    internal static Color DayEquator = new Color(.68f,.74f,.83f);
    internal static Color DayGround = new Color(.34f,.34f,.35f);
    // Warm low sun over a calm, slightly warm sky (was .62/.68/.73 and 1/.845/.665).
    // Grafik-Paket 1: day haze a light blue-grey like the photographed horizon (was .69/.67/.65 warm grey).
    internal static Color DayHorizon = new Color(.71f,.73f,.77f);
    // Grafik-Paket 1: warm-white afternoon sun and an unfiltered sky (were 1/.775/.535 and 1.05/1/.93).
    internal static Color DaySunColor = new Color(1f,.87f,.72f);
    internal static Color DaySkyWarmth = new Color(1f,1f,1f,1f);
    internal const float DayFogStart = 145f, DayFogEnd = 1780f;
    private const float DayShadowStrength = .88f;
    private static readonly Color NightHorizon = new Color(.183f, .228f, .312f);
    // Graphics-mode light balance (tonemapped modes use a stronger sun and a
    // lower ambient fill so shadows read); 1/1 reproduces the original values.
    private static NeonGraphicsPresentation.Look Look => NeonGraphicsPresentation.ActiveLook;
    private static float DayShadow => Look.shadowStrength >= 0f ? Look.shadowStrength : DayShadowStrength;
    private const string OpenWorldScene = "Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    private struct MaterialKey : IEquatable<MaterialKey>
    {
        public Color day, night;
        public bool Equals(MaterialKey other) => day.Equals(other.day) && night.Equals(other.night);
        public override bool Equals(object other) => other is MaterialKey key && Equals(key);
        public override int GetHashCode() => (day.GetHashCode() * 397) ^ night.GetHashCode();
    }
    private static readonly Dictionary<MaterialKey, Material> EmissiveMaterials = new Dictionary<MaterialKey, Material>();
    private static readonly List<Transform> CourtyardLamps = new List<Transform>();
    private static bool currentNight, currentEvening;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetNight()
    {
        currentNight = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-night") >= 0;
        currentEvening = false;
        CourtyardLamps.Clear();
    }
    private Light sun;
    private readonly Light[] streetLights = new Light[2];
    private Transform player;
    private Material originalSkybox, localSkybox, daySkybox, eveningSkybox;
    private float clearSkyExposure, appliedCloudCover = -1f;
    private Color clearSkyTint;
    private ReflectionProbe skyReflection;
    private Texture originalReflection, appliedReflection;
    private DefaultReflectionMode originalReflectionMode;
    private Coroutine reflectionCapture;
    private int reflectionRevision;
    private bool lightingInitialized;
    private AmbientMode originalAmbient;
    private Color originalSky, originalEquator, originalGround, originalFog, originalSunColor;
    private bool originalFogEnabled;
    private float originalAmbientIntensity, originalFogStart, originalFogEnd, originalSunIntensity, originalShadowStrength, originalReflectionIntensity;
    private Quaternion originalSunRotation;
    private LightShadows originalShadows;
    public bool IsNight => currentNight;
    public static bool NightActive => currentNight;
    /// <summary>Blue hour: every night system is on, under a brighter sky and exposure.</summary>
    public static bool EveningActive => currentNight && currentEvening;
    public bool IsEvening => EveningActive;
    public int EnvironmentRevision => reflectionRevision;
    public bool SkyReflectionReady { get; private set; }
    public int SkyReflectionCaptures { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void SubscribeSceneLoads()
    {
        SceneManager.sceneLoaded -= InstallOnOpenWorld;
        SceneManager.sceneLoaded += InstallOnOpenWorld;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallInitial() => InstallOnOpenWorld(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    private static void InstallOnOpenWorld(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != OpenWorldScene) return;
        foreach (var root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<NeonCityLighting>(true) != null) return;
        var owner = new GameObject("Open World Day and Night");
        SceneManager.MoveGameObjectToScene(owner, scene);
        owner.AddComponent<NeonCityLighting>();
    }

    private void Awake()
    {
        Shader.SetGlobalTexture("_NeonDayRoadDirections", Resources.Load<Texture2D>("NeonRoads/DayRoadDirections"));
        originalAmbient = RenderSettings.ambientMode;
        originalSky = RenderSettings.ambientSkyColor;
        originalEquator = RenderSettings.ambientEquatorColor;
        originalGround = RenderSettings.ambientGroundColor;
        originalAmbientIntensity = RenderSettings.ambientIntensity;
        originalFog = RenderSettings.fogColor;
        originalFogEnabled = RenderSettings.fog;
        originalFogStart = RenderSettings.fogStartDistance;
        originalFogEnd = RenderSettings.fogEndDistance;
        originalSkybox = RenderSettings.skybox;
        originalReflection = RenderSettings.customReflectionTexture;
        originalReflectionMode = RenderSettings.defaultReflectionMode;
        originalReflectionIntensity = RenderSettings.reflectionIntensity;
        var daylight = Resources.Load<Material>("ExteriorPack/Sky/LateAfternoon");
        if (daylight != null)
        {
            daySkybox = new Material(daylight) { name = "Open World weather sky" };
            // Opt-in A/B first: same 8K panorama, HDR decoding and weather
            // properties, with periodic derivatives at the longitude seam.
            // Select before the initial sky reflection is captured as well.
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-panorama-candidate") >= 0 &&
                daylight.shader.name == "Skybox/Panoramic" && daylight.GetFloat("_Mapping") == 1 &&
                daylight.GetFloat("_ImageType") == 0 && daylight.GetFloat("_Layout") == 0)
            {
                var seamless = Resources.Load<Shader>("NeonGraphics/PanoramicSeamless");
                if (seamless != null && seamless.isSupported) daySkybox.shader = seamless;
            }
            clearSkyTint = daylight.GetColor("_Tint");
            clearSkyExposure = daylight.GetFloat("_Exposure");
        }
        var nightShader = Resources.Load<Shader>("NeonGraphics/NightSky");
        if (nightShader)
        {
            localSkybox = new Material(nightShader) { name = "Open World night sky" };
            localSkybox.SetColor("_HorizonColor", NightHorizon);
            var nightClouds = Resources.Load<Material>("NeonNature/DaySky");
            if (nightClouds) localSkybox.SetTexture("_CloudPanorama", nightClouds.GetTexture("_MainTex"));
        }
        sun = RenderSettings.sun;
        if (sun == null)
        {
            var candidate = GameObject.Find("Sun");
            if (candidate != null) sun = candidate.GetComponent<Light>();
        }
        if (sun != null)
        {
            originalSunColor = sun.color;
            originalSunIntensity = sun.intensity;
            originalSunRotation = sun.transform.rotation;
            originalShadows = sun.shadows;
            originalShadowStrength = sun.shadowStrength;
        }
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null) player = car.transform;
        for (int i = 0; i < streetLights.Length; i++)
        {
            var obj = new GameObject("Pooled showcase night light " + (i + 1));
            obj.transform.SetParent(transform, false);
            var light = obj.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, .72f, .42f);
            light.intensity = 12f;
            light.range = 18f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            streetLights[i] = light;
        }
        if(NeonDowntownPlan.Enabled)NeonCityRoadDetails.WarmupDowntownLampHeads();
        // Retain the chosen time of day when the world scene reloads.
        gameObject.AddComponent<NeonDistrictSurroundings>();
        gameObject.AddComponent<NeonExteriorPlaces>();
        SetNight(currentNight);
        NeonGraphicsPresentation.LookChanged += OnLookChanged;
    }

    private void OnLookChanged() { if (lightingInitialized && !IsTransitioning) ApplyTime(currentNight, currentEvening); }

    private void Update()
    {
        var walker = player != null ? player.GetComponent<GarageFirstPerson>() : null;
        var tuning = player != null ? player.GetComponent<VehicleTuning>() : null;
        if (!NeonPauseMenu.IsPaused && !NeonWorldLoading.IsLoading && (tuning == null || !tuning.ShopOpen) && (walker == null || !walker.VehicleMenuOpen) && Input.GetKeyDown(KeyCode.F10)) CycleTime();
        UpdateStreetLights();
    }

    private void UpdateStreetLights()
    {
        // Native fixtures own their bounded pool; preserve all day/night/sun logic.
        if(NeonMapRebuildMode.Enabled)
        {foreach(var light in streetLights)if(light!=null)light.enabled=false;return;}
        if (currentNight && player != null && LightNearestCourtyard()) return;
        if (currentNight && player != null &&
            NeonCityRoadDetails.TryCentralLampPair(player.position, out Vector3 near, out Vector3 far))
        {
            for (int i = 0; i < streetLights.Length; i++)
            {
                var lamp = streetLights[i];
                lamp.type = LightType.Spot;
                lamp.intensity = 66f;
                lamp.range = 22f;
                lamp.spotAngle = 124f;
                lamp.innerSpotAngle = 68f;
                lamp.transform.SetPositionAndRotation(i == 0 ? near : far, Quaternion.Euler(90, 0, 0));
                lamp.enabled = true;
            }
            return;
        }
        if(currentNight && player!=null && NeonDowntownPlan.Enabled && TryDowntownStreetLights())return;
        bool nearby = currentNight && player != null && player.position.x >= -25f && player.position.x <= 525f &&
                      player.position.z >= -25f && player.position.z <= 525f;
        if (!nearby)
        {
            foreach (var light in streetLights) if (light != null) light.enabled = false;
            return;
        }
        Vector3 p = player.position;
        int nearest = 0;
        float distance = Mathf.Abs(p.x - 250f);
        float candidate = Mathf.Abs(p.x - 500f);
        if (candidate < distance) { nearest = 1; distance = candidate; }
        candidate = Mathf.Abs(p.z - 250f);
        if (candidate < distance) { nearest = 2; distance = candidate; }
        candidate = Mathf.Abs(p.z - 500f);
        if (candidate < distance) { nearest = 3; distance = candidate; }
        if (distance > 55f)
        {
            foreach (var light in streetLights) if (light != null) light.enabled = false;
            return;
        }
        bool vertical = nearest < 2;
        float axis = (nearest == 0 || nearest == 2) ? 250f : 500f;
        float along = vertical ? p.z : p.x;
        float nearestPole = Mathf.Clamp(Mathf.Round((along - 40f) / 80f) * 80f + 40f, 40f, 440f);
        // Horizontal streetlights skip the short-road junction near x=375.
        if (!vertical && Mathf.Approximately(nearestPole, 360f)) nearestPole = along < 360f ? 280f : 440f;
        float offset = axis == 500f ? 13f : 8f;
        for (int i = 0; i < streetLights.Length; i++)
        {
            if (streetLights[i] == null) continue;
            streetLights[i].type = LightType.Point;
            streetLights[i].intensity = 12f;
            streetLights[i].range = 18f;
            float side = i == 0 || axis == 500f ? -1f : 1f;
            float t = i == 1 && axis == 500f ? Mathf.Clamp(nearestPole + (along < nearestPole ? -80f : 80f), 40f, 440f) : nearestPole;
            if (!vertical && Mathf.Approximately(t, 360f)) t = 280f;
            streetLights[i].transform.position = vertical ? new Vector3(axis + side * offset, 4.9f, t) : new Vector3(t, 4.9f, axis + side * offset);
            streetLights[i].enabled = true;
        }
    }

    public static void RegisterCourtyardLamp(Transform lamp)
    {
        CourtyardLamps.RemoveAll(item => item == null);
        CourtyardLamps.Add(lamp);
    }

    private bool LightNearestCourtyard()
    {
        Transform nearest = null;
        float best = 26f * 26f;
        foreach (var lamp in CourtyardLamps)
        {
            if (lamp == null || !lamp.gameObject.activeInHierarchy) continue;
            float distance = (lamp.position - player.position).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            nearest = lamp;
        }
        if (nearest == null) return false;

        Light light = streetLights[0];
        light.type = LightType.Spot;
        light.intensity = 52f;
        light.range = 14f;
        light.spotAngle = 106f;
        light.innerSpotAngle = 48f;
        light.transform.SetPositionAndRotation(nearest.position + Vector3.up * 3.33f, Quaternion.Euler(90f, 0f, 0f));
        light.enabled = true;
        streetLights[1].enabled = false;
        return true;
    }

    private static void SetDaySurface(float amount)
    {
        const string dayRoadKeyword = "NEON_DAY_ROAD";
        Shader.SetGlobalFloat("_NeonDaySurface", amount);
        if (amount > .5f) Shader.EnableKeyword(dayRoadKeyword);
        else Shader.DisableKeyword(dayRoadKeyword);
    }

    /// <summary>Switch between the daylight and the night preset.</summary>
    public void SetNight(bool night) => ApplyTime(night, false);
    /// <summary>Blue hour between day and night; the night preset itself is unchanged.</summary>
    public void SetEvening() => ApplyTime(true, true);
    /// <summary>Day, evening, night, day.</summary>
    public void CycleTime()
    {
        if (!currentNight) SetEvening();
        else SetNight(currentEvening);
    }

    // Blue hour, 2026-11-30. Night values for comparison in brackets.
    // Night: clear city night light instead of near black (values before 2026-12-01 in brackets).
    internal static float NightAmbient = 1.45f;                                   // [.6]
    internal static Color NightSkyFill = new Color(.25f,.31f,.47f);               // [.185,.22,.32]
    internal static Color NightEquator = new Color(.20f,.23f,.315f);              // [.145,.16,.205]
    internal static Color NightGround = new Color(.125f,.115f,.115f);             // [.105,.093,.087]
    internal static float NightFogStart = 250f, NightFogEnd = 1150f;              // [230, 930]
    internal static Color NightSkyLight = new Color(.60f,.70f,.94f);
    internal static float NightSkyLightIntensity = .40f;                          // [.28]
    internal static float NightShadow = .40f;                                     // [.42]
    internal static float NightReflection = .48f;
    internal static float EveningAmbient = 1.70f;                                 // [.6 night before, 1.2 until 2026-12-01]
    internal static Color EveningSkyFill = new Color(.27f,.35f,.56f);             // [.185,.22,.32]
    internal static Color EveningEquator = new Color(.215f,.26f,.385f);           // [.145,.16,.205]
    internal static Color EveningGround = new Color(.125f,.12f,.13f);             // [.105,.093,.087]
    internal static Color EveningHorizon = new Color(.34f,.385f,.53f);            // [.183,.228,.312]
    internal static Color EveningZenith = new Color(.17f,.25f,.45f);              // [.130,.177,.268]
    internal static float EveningFogStart = 260f, EveningFogEnd = 1250f;          // [230, 930]
    internal static Color EveningSkyLight = new Color(.66f,.74f,.98f);            // [.60,.70,.94]
    internal static float EveningSkyLightIntensity = .44f;                        // [.28]
    internal static float EveningShadow = .34f;                                   // [.42]
    internal static float EveningReflection = .56f;                               // [.48]

    // Cool skylight scattered into shade, added to the baked daylight probes of the
    // three districts (rgb, scene-linear irradiance) and their gain (a). The sky no
    // longer fills shaded streets through an overdriven reflection; this replaces it
    // as diffuse light. The authored probe texture itself is never modified and the
    // night keeps reading the original.
    internal static Vector4 DayBounce = new Vector4(.10f,.14f,.215f,1.10f);
    private Texture2D dayBounceProbes;
    private Vector4 dayBounceApplied;
    private Texture DayBounceProbes(Texture2D authored)
    {
        if (!authored || DayBounce == new Vector4(0,0,0,1)) return authored;
        if (dayBounceProbes && dayBounceApplied == DayBounce) return dayBounceProbes;
        var copy = RenderTexture.GetTemporary(authored.width, authored.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var previous = RenderTexture.active;
        Graphics.Blit(authored, copy);
        RenderTexture.active = copy;
        if (!dayBounceProbes)
            dayBounceProbes = new Texture2D(authored.width, authored.height, TextureFormat.RGBA32, false, true)
                { name = "Daylight district probes with sky bounce", filterMode = authored.filterMode, wrapMode = authored.wrapMode, anisoLevel = 0 };
        dayBounceProbes.ReadPixels(new Rect(0, 0, authored.width, authored.height), 0, 0, false);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(copy);
        // Probes are stored as the square root of irradiance.
        var texels = dayBounceProbes.GetPixels32();
        var table = new byte[3 * 256];
        for (int channel = 0; channel < 3; channel++)
            for (int value = 0; value < 256; value++)
            {
                float stored = value / 255f;
                table[channel * 256 + value] = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(stored * stored * DayBounce.w + DayBounce[channel]) * 255f), 0, 255);
            }
        for (int i = 0; i < texels.Length; i++)
        {
            var t = texels[i];
            texels[i] = new Color32(table[t.r], table[256 + t.g], table[512 + t.b], t.a);
        }
        dayBounceProbes.SetPixels32(texels);
        dayBounceProbes.Apply(false, false);
        dayBounceApplied = DayBounce;
        return dayBounceProbes;
    }

    private void ApplyTime(bool night, bool evening)
    {
        evening &= night;
        CancelNightTransition();
        bool environmentChanged = !lightingInitialized || currentNight != night || currentEvening != evening;
        lightingInitialized = true;
        currentNight = night;
        currentEvening = evening;
        SetDaySurface(night ? 0f : 1f);
        NeonDayLandscape.SetDay(sun,!night);
        NeonDistrict.LivingCity.CityVehiclePresentation.SetDayGlazing(!night);
        NeonExteriorPlaces.SetDayEdges(!night);
        NeonQuartierArt.SetBoulevardNight(night);
        Shader.SetGlobalFloat("_NeonOutdoorNight", night ? 1f : 0f);
        if (environmentChanged)
        {
            var dayProbes = Resources.Load<Texture2D>("NeonMapFacade/Irradiance/Day");
            var nightProbes = Resources.Load<Texture2D>("NeonMapFacade/Irradiance/Night");
            Shader.SetGlobalTexture("_NeonDistrictIrradiance", night ? dayProbes : DayBounceProbes(dayProbes));
            Shader.SetGlobalTexture("_NeonDistrictNightIrradiance", nightProbes);
            Shader.SetGlobalFloat("_NeonIrradianceReady", dayProbes && nightProbes ? 1f : 0f);
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientIntensity = (night ? NightAmbient : 1f) * Look.ambientScale;
        RenderSettings.ambientSkyColor = night ? NightSkyFill : DaySkyFill;
        RenderSettings.ambientEquatorColor = night ? NightEquator : DayEquator;
        RenderSettings.ambientGroundColor = night ? NightGround : DayGround;
        RenderSettings.fog = true;
        RenderSettings.fogColor = night ? NightHorizon : DayHorizon;
        RenderSettings.fogStartDistance = night ? NightFogStart : DayFogStart;
        RenderSettings.fogEndDistance = night ? NightFogEnd : DayFogEnd;
        RenderSettings.reflectionIntensity = (night ? NightReflection : OutdoorReflectionStrength * DayReflectionGain) * Look.reflectionScale;
        if (sun != null)
        {
            sun.color = night ? NightSkyLight : DaySunColor;
            sun.intensity = (night ? NightSkyLightIntensity : DaySunIntensity * DaySunScale) * Look.sunScale;
            sun.transform.rotation = night ? Quaternion.Euler(27f, -55f, 0f) : DayDirection;
            // Soft is a request to the active URP asset; the existing asset may
            // not support it. No global render-pipeline asset is changed here.
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = night ? NightShadow : DayShadow;
        }
        if (evening)
        {
            // The same lamps, windows and headlights as at night under the last skylight.
            RenderSettings.ambientIntensity = EveningAmbient * Look.ambientScale;
            RenderSettings.ambientSkyColor = EveningSkyFill;
            RenderSettings.ambientEquatorColor = EveningEquator;
            RenderSettings.ambientGroundColor = EveningGround;
            RenderSettings.fogColor = EveningHorizon;
            RenderSettings.fogStartDistance = EveningFogStart;
            RenderSettings.fogEndDistance = EveningFogEnd;
            RenderSettings.reflectionIntensity = EveningReflection * Look.reflectionScale;
            if (sun != null)
            {
                sun.color = EveningSkyLight;
                sun.intensity = EveningSkyLightIntensity * Look.sunScale;
                sun.shadowStrength = EveningShadow;
            }
            if (eveningSkybox == null && localSkybox != null) eveningSkybox = new Material(localSkybox) { name = "Open World evening sky" };
            if (eveningSkybox != null)
            {
                eveningSkybox.SetColor("_HorizonColor", EveningHorizon);
                eveningSkybox.SetColor("_ZenithColor", EveningZenith);
            }
        }
        // One controller owns both the visible sky and its specular fallback.
        // Previously vegetation swapped the sky later, while the scene's
        // original reflection cubemap remained active over most roads.
        RenderSettings.skybox = SkyFor(night, evening);
        appliedCloudCover = -1;
        ApplyRainLight(NeonWeatherSystem.Instance != null ? NeonWeatherSystem.Instance.CurrentRain : NeonWeatherSettings.RainAmount);
        // Grafik-Paket 2: a new sky material (bundle ready) also needs a new sky reflection.
        if (NeonGrafikPaket2.ConsumeSkyChanged() || environmentChanged)
        {
            if (NeonWeatherSystem.Instance) NeonWeatherSystem.Instance.ApplyFog();
            reflectionRevision++;
            SkyReflectionReady = false;
            if (reflectionCapture == null && gameObject.activeInHierarchy)
                reflectionCapture = StartCoroutine(CaptureSkyReflection());
        }
        // Grafik-Paket 1/2: the clip-tied day haze and the evening/night haze belong to the weather fog; the fog
        // distances set above would otherwise stay until the next time-of-day change.
        else if (NeonGrafikPaket1.On && NeonWeatherSystem.Instance) NeonWeatherSystem.Instance.ApplyFog();
        foreach (var pair in EmissiveMaterials) ApplyEmission(pair.Value, pair.Key.night, night);
        if (NeonGameSettings.Instance != null) NeonGameSettings.Instance.ApplySunShadows();
        NeonGraphicsQuality.FrameSunShadows();
    }

    private Material SkyFor(bool night, bool evening = false)
    {
        // Grafik-Paket 2: photographed evening and night skies once their bundle is loaded.
        var photographed = NeonGrafikPaket2.SkyFor(night, evening);
        if (photographed != null) return photographed;
        var sky = night ? (evening && eveningSkybox ? eveningSkybox : localSkybox) : daySkybox;
        return sky ? sky : originalSkybox;
    }

    public void ApplyRainLight(float rain)
    {
        if (currentNight) return;
        // Grafik-Paket 3: the rain sky changed (cloud cover, sky shader): capture the sky reflection again.
        if (NeonGrafikPaket3.ConsumeRainSkyChanged())
        {
            reflectionRevision++;
            SkyReflectionReady = false;
            if (reflectionCapture == null && gameObject.activeInHierarchy) reflectionCapture = StartCoroutine(CaptureSkyReflection());
        }
        float cloudCover = Mathf.Round(Mathf.Clamp01(rain) * 24) / 24f;
        if (cloudCover == appliedCloudCover) return;
        appliedCloudCover = cloudCover;
        if (daySkybox != null)
        {
            daySkybox.SetColor("_Tint", Color.Lerp(clearSkyTint * DaySkyWarmth, new Color(.41f, .43f, .46f, clearSkyTint.a), cloudCover));
            daySkybox.SetFloat("_Exposure", clearSkyExposure * DaySkyExposureScale * Mathf.Lerp(1, .68f, cloudCover));
            daySkybox.SetVector("_DayGrade", DaySkyGrade);
        }
        if (sun != null)
        {
            sun.intensity = DaySunIntensity * DaySunScale * Look.sunScale * Mathf.Lerp(1, .57f, cloudCover);
            sun.shadowStrength = Mathf.Lerp(DayShadow, .45f, cloudCover);
        }
        // Grafik-Paket 3: a grey overcast sky without sun glow, soft daylight and a grey sky light in the rain.
        NeonGrafikPaket3.RainDay(cloudCover, daySkybox, sun, DaySkyGrade, Look.ambientScale);
    }

    private IEnumerator CaptureSkyReflection()
    {
        if (skyReflection == null)
        {
            var owner = new GameObject("Day-night sky-only reflection");
            owner.transform.SetParent(transform, false);
            // Keep the tiny local influence volume away from the playable map.
            owner.transform.position = new Vector3(0f, -10000f, 0f);
            skyReflection = owner.AddComponent<ReflectionProbe>();
            skyReflection.mode = ReflectionProbeMode.Realtime;
            skyReflection.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            skyReflection.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            // Sharper sky in car paint and glass on Ultra; captured on day/night changes only.
            skyReflection.resolution = QualitySettings.GetQualityLevel() >= 5 && !NeonGraphicsQuality.LegacyProfile ? 256 : 128;
            skyReflection.hdr = true;
            skyReflection.size = Vector3.one;
            skyReflection.cullingMask = 0;
            skyReflection.shadowDistance = 0f;
            skyReflection.clearFlags = ReflectionProbeClearFlags.Skybox;
        }
        int capturedRevision;
        do
        {
            capturedRevision = reflectionRevision;
            yield return null;
            int renderId = NeonReflectionCaptureTelemetry.Request(skyReflection, NeonReflectionCaptureTelemetry.Owner.Sky);
            double deadline = Time.realtimeSinceStartupAsDouble + 20d;
            while (!skyReflection.IsFinishedRendering(renderId) && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            if (!skyReflection.IsFinishedRendering(renderId))
            {
                Debug.LogWarning("NEON SKY REFLECTION: timed out; retaining the previous environment reflection.");
                break;
            }
            // A switch during time slicing may mix day and night faces. Never
            // publish that capture; render the latest stable sky once more.
            if (capturedRevision != reflectionRevision) continue;
            appliedReflection = skyReflection.texture;
            RenderSettings.customReflectionTexture = appliedReflection;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            SkyReflectionReady = true;
            SkyReflectionCaptures++;
            Debug.Log($"NEON SKY REFLECTION: ready; night={currentNight}; resolution={skyReflection.resolution}; captures={SkyReflectionCaptures}; sky only, no world geometry");
        } while (capturedRevision != reflectionRevision);
        reflectionCapture = null;
    }

    /// <summary>
    /// Assign a cached material for a batched window/sign renderer. dayColor is
    /// the visible unlit base tint; nightColor is its emission. Safe before the
    /// controller exists and for independently unloaded/reloaded chunks.
    /// </summary>
    public static void RegisterEmissive(Renderer renderer, Color dayColor, Color nightColor)
    {
        if (renderer == null) return;
        var key = new MaterialKey { day = dayColor, night = nightColor };
        if (!EmissiveMaterials.TryGetValue(key, out Material material) || material == null)
        {
            // The serialized resource ensures Unity includes the emission shader
            // variant in player builds, not just during editor play mode.
            var template = Resources.Load<Material>("NeonPhase2Glow");
            Shader shader = template != null ? template.shader : Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) { Debug.LogWarning("No shader available for district emissive details."); return; }
            material = template != null ? new Material(template) : new Material(shader);
            material.name = "District shared emissive";
            material.enableInstancing = true;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", dayColor);
            if (material.HasProperty("_Color")) material.SetColor("_Color", dayColor);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .25f);
            material.EnableKeyword("_EMISSION");
            EmissiveMaterials[key] = material;
        }
        ApplyEmission(material, nightColor, currentNight);
        renderer.sharedMaterial = material;
    }

    private static void ApplyEmission(Material material, Color color, bool night)
    {
        if (material != null && material.HasProperty("_EmissionColor"))
            material.SetColor("_EmissionColor", night ? color : Color.black);
    }

    private void OnDestroy()
    {
        Shader.SetGlobalFloat("_NeonIrradianceReady", 0f);
        SetDaySurface(0f);
        NeonDayLandscape.SetDay(sun,false);
        NeonDistrict.LivingCity.CityVehiclePresentation.SetDayGlazing(false);
        NeonGraphicsPresentation.LookChanged -= OnLookChanged;
        CancelNightTransition();
        RenderSettings.ambientMode = originalAmbient;
        RenderSettings.ambientSkyColor = originalSky;
        RenderSettings.ambientEquatorColor = originalEquator;
        RenderSettings.ambientGroundColor = originalGround;
        RenderSettings.ambientIntensity = originalAmbientIntensity;
        RenderSettings.reflectionIntensity = originalReflectionIntensity;
        RenderSettings.fog = originalFogEnabled;
        RenderSettings.fogColor = originalFog;
        RenderSettings.fogStartDistance = originalFogStart;
        RenderSettings.fogEndDistance = originalFogEnd;
        if (RenderSettings.skybox == localSkybox || RenderSettings.skybox == daySkybox || RenderSettings.skybox == eveningSkybox) RenderSettings.skybox = originalSkybox;
        if (eveningSkybox != null) Destroy(eveningSkybox);
        if (dayBounceProbes != null) Destroy(dayBounceProbes);
        if (RenderSettings.customReflectionTexture == appliedReflection)
        {
            RenderSettings.customReflectionTexture = originalReflection;
            RenderSettings.defaultReflectionMode = originalReflectionMode;
        }
        if (localSkybox != null) Destroy(localSkybox);
        if (daySkybox != null) Destroy(daySkybox);
        if (sun != null)
        {
            sun.color = originalSunColor; sun.intensity = originalSunIntensity;
            sun.transform.rotation = originalSunRotation; sun.shadows = originalShadows;
            sun.shadowStrength = originalShadowStrength;
        }
        foreach (var pair in EmissiveMaterials) if (pair.Value != null) Destroy(pair.Value);
        EmissiveMaterials.Clear();
    }
}
