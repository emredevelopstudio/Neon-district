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
    public const float OutdoorReflectionStrength = .36f;
    public const float DaySunIntensity = 1.48f;
    private const float DayShadowStrength = .88f;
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
    private static bool currentNight;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetNight()
    {
        currentNight = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-night") >= 0;
        CourtyardLamps.Clear();
    }
    private Light sun;
    private readonly Light[] streetLights = new Light[2];
    private Transform player;
    private Material originalSkybox, localSkybox, daySkybox;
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
        var daylight = Resources.Load<Material>("NeonNature/DaySky");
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
        if (originalSkybox != null)
        {
            localSkybox = new Material(originalSkybox) { name = "Open World runtime sky" };
            RenderSettings.skybox = localSkybox;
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
        SetNight(currentNight);
        NeonGraphicsPresentation.LookChanged += OnLookChanged;
    }

    private void OnLookChanged() { if (lightingInitialized && !IsTransitioning) SetNight(currentNight); }

    private void Update()
    {
        var walker = player != null ? player.GetComponent<GarageFirstPerson>() : null;
        var tuning = player != null ? player.GetComponent<VehicleTuning>() : null;
        if (!NeonPauseMenu.IsPaused && !NeonWorldLoading.IsLoading && (tuning == null || !tuning.ShopOpen) && (walker == null || !walker.VehicleMenuOpen) && Input.GetKeyDown(KeyCode.F10)) SetNight(!currentNight);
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

    /// <summary>Switch between the daylight and subdued evening presets.</summary>
    public void SetNight(bool night)
    {
        CancelNightTransition();
        bool environmentChanged = !lightingInitialized || currentNight != night;
        lightingInitialized = true;
        currentNight = night;
        Shader.SetGlobalFloat("_NeonOutdoorNight", night ? 1f : 0f);
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientIntensity = (night ? .6f : 1f) * Look.ambientScale;
        RenderSettings.ambientSkyColor = night ? new Color(.185f, .22f, .32f) : new Color(.49f, .60f, .74f);
        RenderSettings.ambientEquatorColor = night ? new Color(.115f, .14f, .19f) : new Color(.30f, .34f, .39f);
        RenderSettings.ambientGroundColor = night ? new Color(.08f, .085f, .11f) : new Color(.18f, .17f, .15f);
        RenderSettings.fog = true;
        RenderSettings.fogColor = night ? new Color(.087f, .119f, .185f) : new Color(.62f, .70f, .77f);
        RenderSettings.fogStartDistance = night ? 230f : 430f;
        RenderSettings.fogEndDistance = night ? 930f : 1320f;
        RenderSettings.reflectionIntensity = OutdoorReflectionStrength * Look.reflectionScale;
        if (sun != null)
        {
            // Neutral midday illumination preserves the photographed albedo;
            // warmth belongs in the light, not in a screen-wide colour grade.
            sun.color = night ? new Color(.60f, .70f, .94f) : new Color(1f, .965f, .91f);
            sun.intensity = (night ? .28f : DaySunIntensity) * Look.sunScale;
            sun.transform.rotation = night ? Quaternion.Euler(27f, -55f, 0f) : Quaternion.Euler(40f, -35f, 0f);
            // Soft is a request to the active URP asset; the existing asset may
            // not support it. No global render-pipeline asset is changed here.
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = night ? .42f : DayShadow;
        }
        if (localSkybox != null)
        {
            if (localSkybox.HasProperty("_SkyTint")) localSkybox.SetColor("_SkyTint", night ? new Color(.18f, .24f, .39f) : new Color(.50f, .55f, .63f));
            if (localSkybox.HasProperty("_GroundColor")) localSkybox.SetColor("_GroundColor", night ? new Color(.10f, .12f, .18f) : new Color(.36f, .34f, .30f));
            if (localSkybox.HasProperty("_Exposure")) localSkybox.SetFloat("_Exposure", night ? .55f : 1.15f);
        }
        // One controller owns both the visible sky and its specular fallback.
        // Previously vegetation swapped the sky later, while the scene's
        // original reflection cubemap remained active over most roads.
        RenderSettings.skybox = !night && daySkybox != null ? daySkybox : localSkybox;
        appliedCloudCover = -1;
        ApplyRainLight(NeonWeatherSystem.Instance != null ? NeonWeatherSystem.Instance.CurrentRain : NeonWeatherSettings.RainAmount);
        if (environmentChanged)
        {
            reflectionRevision++;
            SkyReflectionReady = false;
            if (reflectionCapture == null && gameObject.activeInHierarchy)
                reflectionCapture = StartCoroutine(CaptureSkyReflection());
        }
        foreach (var pair in EmissiveMaterials) ApplyEmission(pair.Value, pair.Key.night, night);
        if (NeonGameSettings.Instance != null) NeonGameSettings.Instance.ApplySunShadows();
    }

    public void ApplyRainLight(float rain)
    {
        if (currentNight) return;
        float cloudCover = Mathf.Round(Mathf.Clamp01(rain) * 24) / 24f;
        if (cloudCover == appliedCloudCover) return;
        appliedCloudCover = cloudCover;
        if (daySkybox != null)
        {
            daySkybox.SetColor("_Tint", Color.Lerp(clearSkyTint, new Color(.41f, .43f, .46f, clearSkyTint.a), cloudCover));
            daySkybox.SetFloat("_Exposure", clearSkyExposure * Mathf.Lerp(1, .68f, cloudCover));
        }
        if (sun != null)
        {
            sun.intensity = DaySunIntensity * Look.sunScale * Mathf.Lerp(1, .57f, cloudCover);
            sun.shadowStrength = Mathf.Lerp(DayShadow, .45f, cloudCover);
        }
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
        if (RenderSettings.skybox == localSkybox || RenderSettings.skybox == daySkybox) RenderSettings.skybox = originalSkybox;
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
