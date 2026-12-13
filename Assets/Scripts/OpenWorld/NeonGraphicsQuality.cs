using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// URP owns MSAA, render scale and shadow cascades. The built-in quality
// settings alone do not change those, so every old preset rendered identically.
// Clone the authored pipeline: changing a preset never edits a project asset.
public static class NeonGraphicsQuality
{
    static readonly UniversalRenderPipelineAsset[] profiles = new UniversalRenderPipelineAsset[6];
    static UniversalRenderPipelineAsset source;
    static readonly float[] scales = { .65f, .72f, .80f, .90f, 1f, 1f };
    static readonly float[] shadowRanges = { 25f, 40f, 60f, 80f, 100f, 110f };
    // MSAA used when the menu's AA entry is "Profil" and the mode has no post AA.
    static readonly int[] profileMsaa = { 1, 1, 2, 2, 2, 4 };
    // Post AA of the "Profil" entry per mode: 0 = MSAA above, 3 = SMAA, 6 = TAA.
    static readonly int[] profileAa = { 0, 0, 0, 6, 0, 6 };
    public static int ProfileMsaa(int level)
    {
        level = Mathf.Clamp(level, 0, profileMsaa.Length - 1);
        return ProfileAntialiasing(level) != 0 ? 1 : profileMsaa[level];
    }
    public static int ProfileAntialiasing(int level) => LegacyProfile ? 0 : profileAa[Mathf.Clamp(level, 0, profileAa.Length - 1)];
    static int UltraCascades => PerformanceMode && !LegacyProfile ? 3 : 4;
    static bool QualityShadows(int level) => level == 5 && Premium(level);

    /// <summary>
    /// Diagnostic reference (-neon-grafik-alt): reproduces the pre-overhaul modes
    /// exactly (no tonemapping/light balance, MSAA 4x and four cascades on Ultra,
    /// no interior caster changes) so before/after use one identical harness.
    /// </summary>
    public static bool LegacyProfile { get; private set; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ReadLegacyFlag()
    {
        PerformanceMode = false;
        LegacyProfile = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-grafik-alt") >= 0;
        // The reference also restores full-detail tree shadows.
        if (LegacyProfile) NeonNaturePresentation.LowDetailTreeShadows = false;
    }

    /// <summary>Image look per mode (tonemapping, grade and light balance).</summary>
    internal static NeonGraphicsPresentation.Look LookFor(int level)
    {
        var look = new NeonGraphicsPresentation.Look();
        if (level < 2 || LegacyProfile) return look;
        // ACES won the A/B review: Neutral looked greyer than the untonemapped
        // original, ACES restores brick/paint saturation and readable shadows.
        look.tonemap = 2;
        // ACES darkens and desaturates bright surfaces; compensate so the
        // sunny midday read of the original stays while shadows gain depth.
        look.exposure = .28f; look.contrast = 5f; look.saturation = -5f;
        look.sunScale = 1f; look.ambientScale = 1f; look.shadowStrength = .93f; look.reflectionScale = 1.25f;
        look.nightBloom = level >= 4 ? .08f : 0f;
        look.nightExposure = .30f - look.exposure;
        look.nightContrast = 12f;
        look.nightSaturation = 2f;
        look.interiorTonemap = 1; look.interiorExposure = .15f;
        return look;
    }

    // Keep the daylight Forward light list, including on the full-resolution AO path.
    // Clustering is for exterior nights. Auxiliary cameras retain the pipeline default.
    internal static bool DetailedNight(int level) => level >= 3 && !LegacyProfile;
    // Laptop 13.12.2026: Mittel also lights exterior nights clustered (Forward+), otherwise the per-object light
    // limit of Forward leaves most street lamps without a light pool on the road. Measured +0..17 % GPU (PC).
    internal static bool ClusteredNight(int level) => DetailedNight(level) || level == 2 && !LegacyProfile;
    internal static bool PremiumSurfacesActive { get; private set; }
    internal static bool PerformanceMode { get; set; }
    internal static bool Premium(int level) => level >= 4 && !PerformanceMode && !LegacyProfile;
    internal static int WetResolution(int level, int economy) => Premium(level) ? (level == 5 ? 512 : 256) : economy;
    internal static int LocalShadowResolution(int level) =>
        Premium(level) && QualitySettings.shadows != UnityEngine.ShadowQuality.Disable ? (level == 5 ? 2048 : 1024) : 0;

    internal static void ConfigureLocalShadow(Light light, int resolution)
    {
        if (!light) return;
        if (resolution == 0)
        {
            if (light.shadows != LightShadows.None) light.shadows = LightShadows.None;
            return;
        }
        if (light.shadows == LightShadows.Soft) return;
        var data = light.GetUniversalAdditionalLightData();
        data.additionalLightsShadowResolutionTier = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh;
        data.usePipelineSettings = false;
        light.shadowStrength = .83f;
        light.shadowBias = .12f;
        light.shadowNormalBias = .14f;
        light.shadows = LightShadows.Soft;
    }

    internal static int WorldRenderer(int level, bool outdoorNight, bool indoors = false) =>
        !indoors && Premium(level) ? (outdoorNight ? 2 : 3) :
        outdoorNight && ClusteredNight(level) ? 0 :
        !indoors && !outdoorNight && level == 3 && !LegacyProfile && !PerformanceMode &&
        // Adaptive Hoch on a GPU over budget: the daylight contact occlusion pass goes first after resolution.
        NeonGraphicsPresentation.AdaptiveStep < 3 ? 4 : -1;

    internal static void SetCameraGrade(int level, bool night)
    {
        var pipeline = profiles[Mathf.Clamp(level,0,profiles.Length-1)];
        if (!pipeline || pipeline != QualitySettings.renderPipeline) return;
        bool hdrGrade = Premium(level) && (night || NeonGraphicsPresentation.MeterExterior);
        // The authored asset advertises HDR to the player-build shader stripper. The exterior
        // daylight LUT retains the photographed solar highlights before ACES.
        pipeline.colorGradingMode = hdrGrade ? ColorGradingMode.HighDynamicRange : ColorGradingMode.LowDynamicRange;
        pipeline.colorGradingLutSize = hdrGrade ? 48 : source.colorGradingLutSize;
    }

    // Interior vehicle shadows: inside the villas and garages the roof blocks
    // the sun, so the parked high-poly cars (up to 3 M triangles each) cast no
    // visible sun shadow, yet were still drawn into the shadow map. Garage
    // isolation measured 14 ms of 45 ms GPU for those casters. Roof, walls and
    // furniture keep casting, so window light and room shadows are unchanged.
    public static bool InteriorShadowsEnabled { get; set; } = true;
    public static bool InteriorShadowsActive { get; private set; }
    public static int SuppressedVehicleShadowRenderers => suppressed.Count;
    static VillaGarageTransition interiorOwner; static float nextOwnerSearch, nextVehicleScan;
    static readonly List<Renderer> suppressed = new List<Renderer>();
    static readonly List<Renderer> scan = new List<Renderer>(512);
    static FieldInfo parkedField;
    static Queue<GameObject> parkedShadowQueue;
    static GarageFirstPerson shadowWalker;
    static Plane[] garagePlanes;
    static GameObject contactShadowOwner;

    internal static float EnclosedGarageRange(Camera view,float range)
    {
        if (range <= 55f || interiorOwner == null || !interiorOwner.InVilla ||
            interiorOwner.InMeditation || interiorOwner.InFontanelles) return range;
        Vector3 p = VillaInteriorEnvironment.WorldToLocal(view.transform.position);
        if (Mathf.Abs(p.x)>=15.5f || Mathf.Abs(p.z)>=13.5f || p.y<.2f || p.y>5.2f) return range;
        // The Sa Cala garage has solid walls, ceiling and floor. Preserve the
        // exterior and house sightlines whenever either doorway is in view.
        if(garagePlanes==null)garagePlanes=new Plane[6];
        GeometryUtility.CalculateFrustumPlanes(view,garagePlanes);
        var entrance=new Bounds(VillaInteriorEnvironment.LocalToWorld(new Vector3(0,2.2f,-14)),new Vector3(1,5,9));
        var passage=new Bounds(VillaInteriorEnvironment.LocalToWorld(new Vector3(-8,1.5f,14)),new Vector3(1,3.4f,2.2f));
        if(GeometryUtility.TestPlanesAABB(garagePlanes,entrance))return range;
        if(!GeometryUtility.TestPlanesAABB(garagePlanes,passage))return 55f;
        // The open rear door leads to the lower lobby. Project a slightly
        // enlarged opening onto its uninterrupted 23.7 m return wall. When
        // every ray ends on that wall or the floor, no outside window is visible.
        float t=(26.45f-p.z)/(14f-p.z);
        float left=p.x+(-8.85f-p.x)*t;
        float right=p.x+(-7.15f-p.x)*t;
        float top=p.y+(2.7f-p.y)*t;
        return left>=-11.5f && right<=11.5f && top<=7f ? 55f : range;
    }
    static readonly List<GameObject> footprintOwners = new List<GameObject>();
    // The player car only receives a fixed floor footprint while parked (on foot).
    static bool InteriorDriving()
    {
        if(shadowWalker==null && interiorOwner!=null)shadowWalker=interiorOwner.GetComponent<GarageFirstPerson>();
        return shadowWalker == null || !shadowWalker.IsOnFoot;
    }
    // Daylight chase view. The player car is drawn into up to three sun cascades with
    // all of its ~300 parts (776 000 triangles on the M4). Parts smaller than half a
    // metre (trim, switches, brake hardware, badges) cannot be told apart in the car's
    // own shadow; body panels, glass, seats, tyres and everything larger keep casting.
    // The cockpit view, interiors and the night keep every caster.
    internal static float ChaseShadowPartSize = .5f;
    public static int TrimmedChaseShadowRenderers => trimmed.Count;
    static readonly List<Renderer> trimmed = new List<Renderer>();
    static PrototypeCarController chaseCar;
    static PrototypeFollowCamera chaseCamera;
    static float nextChaseScan, nextChaseSearch;
    static void RestoreChaseShadows()
    {
        if (trimmed.Count == 0) return;
        foreach (var renderer in trimmed)
            if (renderer != null && renderer.shadowCastingMode == ShadowCastingMode.Off) renderer.shadowCastingMode = ShadowCastingMode.On;
        trimmed.Clear();
    }
    static void UpdateChaseShadows()
    {
        bool wanted = ChaseShadowPartSize > 0f && !LegacyProfile && !InteriorShadowsActive && !NeonCityLighting.NightActive;
        if (wanted && (chaseCamera == null || chaseCar == null) && Time.unscaledTime >= nextChaseSearch)
        {
            nextChaseSearch = Time.unscaledTime + 2f;
            if (chaseCamera == null) chaseCamera = Object.FindAnyObjectByType<PrototypeFollowCamera>();
            if (chaseCar == null) chaseCar = Object.FindAnyObjectByType<PrototypeCarController>();
        }
        wanted &= chaseCamera != null && chaseCar != null && !chaseCamera.IsFirstPerson;
        if (!wanted) { NeonWheelMeshLod.Update(chaseCar, null, false); NeonCarShadowProxy.Suspend(); RestoreChaseShadows(); return; }
        NeonWheelMeshLod.Update(chaseCar, chaseCamera.transform, true);
        // A car with a finished shadow hull hands all of its casters to the hull; the
        // part trim below remains for cars without one and while a hull is being built.
        if (NeonCarShadowProxy.Update(chaseCar, chaseCamera.transform) || NeonCarShadowProxy.Pending) { RestoreChaseShadows(); return; }
        if (Time.unscaledTime < nextChaseScan) return;
        nextChaseScan = Time.unscaledTime + 1f;
        for (int i = trimmed.Count - 1; i >= 0; i--) if (trimmed[i] == null) trimmed.RemoveAt(i);
        chaseCar.GetComponentsInChildren(false, scan);
        foreach (var renderer in scan)
        {
            if (renderer.shadowCastingMode != ShadowCastingMode.On || !(renderer is MeshRenderer) ||
                !renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
            Vector3 size = Vector3.Scale(filter.sharedMesh.bounds.size, renderer.transform.lossyScale);
            if (Mathf.Max(Mathf.Abs(size.x), Mathf.Max(Mathf.Abs(size.y), Mathf.Abs(size.z))) >= ChaseShadowPartSize) continue;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            trimmed.Add(renderer);
        }
        scan.Clear();
    }

    internal static void UpdateInteriorShadows()
    {
        UpdateChaseShadows();
        // Per-frame entry of the roadside props and the evening light halos.
        NeonRoadsideDressing.Tick();
        NeonLightHalos.Tick();
        NeonActionFx.Tick();
        NeonEventGuide.Tick();
        // The lit city in the player car's paint, shop-front neon from dusk, a soft vignette.
        NeonCarReflection.Tick();
        NeonStorefrontNeon.Tick();
        NeonCinematicGrade.Tick();
        NeonRoadDecals.Tick();
        NeonShopfronts.Tick();
        NeonStreetProps.Tick();
        NeonNightAtmosphere.Tick();
        NeonSunShafts.Tick();
        NeonGrafikPaket1.Tick();
        NeonTownhouses.Tick();
        if (interiorOwner == null && Time.unscaledTime >= nextOwnerSearch)
        {
            nextOwnerSearch = Time.unscaledTime + 2f;
            interiorOwner = Object.FindFirstObjectByType<VillaGarageTransition>();
            shadowWalker=null;
        }
        bool interior = InteriorShadowsEnabled && !LegacyProfile && interiorOwner != null && interiorOwner.InVilla;
        if (!interior)
        {
            parkedShadowQueue?.Clear();
            if (contactShadowOwner != null) { NeonVehicleContactShadow.Detach(contactShadowOwner); contactShadowOwner = null; }
            foreach (var owner in footprintOwners) NeonVehicleContactShadow.Detach(owner);
            footprintOwners.Clear();
            if (suppressed.Count > 0)
            {
                foreach (var renderer in suppressed)
                    if (renderer != null && renderer.shadowCastingMode == ShadowCastingMode.Off) renderer.shadowCastingMode = ShadowCastingMode.On;
                suppressed.Clear();
            }
            InteriorShadowsActive = false;
            return;
        }
        InteriorShadowsActive = true;
        if (contactShadowOwner != null && InteriorDriving()) { NeonVehicleContactShadow.Detach(contactShadowOwner); contactShadowOwner = null; }
        if(parkedShadowQueue!=null && parkedShadowQueue.Count>0)
        {
            var root=parkedShadowQueue.Dequeue();
            if(root!=null)
            {
                Suppress(root);
                if(!footprintOwners.Contains(root) && NeonVehicleContactShadow.Attach(root))footprintOwners.Add(root);
            }
            return;
        }
        if (Time.unscaledTime < nextVehicleScan) return;
        nextVehicleScan = Time.unscaledTime + 1f;
        for(int i=suppressed.Count-1;i>=0;i--)if(suppressed[i]==null)suppressed.RemoveAt(i);
        Suppress(interiorOwner.gameObject);
        // Parked cars indoors get a soft floor contact shadow instead of sun shadows.
        if (contactShadowOwner == null && !InteriorDriving() && NeonVehicleContactShadow.Attach(interiorOwner.gameObject))
            contactShadowOwner = interiorOwner.gameObject;
        var selection = interiorOwner.GetComponent<VillaVehicleSelection>();
        if (selection == null) return;
        if (parkedField == null) parkedField = typeof(VillaVehicleSelection).GetField("parked", BindingFlags.Instance | BindingFlags.NonPublic);
        if (parkedField?.GetValue(selection) is IDictionary parked)
            foreach (DictionaryEntry entry in parked) if (entry.Value is GameObject root)
            {
                if(parkedShadowQueue==null)parkedShadowQueue=new Queue<GameObject>();
                parkedShadowQueue.Enqueue(root);
            }
        for(int i=footprintOwners.Count-1;i>=0;i--)if(footprintOwners[i]==null)footprintOwners.RemoveAt(i);
    }
    internal static void ForceInteriorScan() => nextVehicleScan = 0f;
    /// <summary>Menu switch "Bodenspiegelung": the planar wet-road mirror camera.</summary>
    internal static bool RoadMirror = true;
    static void Suppress(GameObject root)
    {
        if (root == null) return;
        root.GetComponentsInChildren(true, scan);
        foreach (var renderer in scan)
            if (renderer.shadowCastingMode == ShadowCastingMode.On && !(renderer is ParticleSystemRenderer))
            { renderer.shadowCastingMode = ShadowCastingMode.Off; suppressed.Add(renderer); }
        scan.Clear();
    }

    public static bool IsIntegratedIntel
    {
        get
        {
            string name = SystemInfo.graphicsDeviceName ?? "";
            return SystemInfo.graphicsDeviceVendorID == 0x8086 &&
                name.IndexOf("Arc", System.StringComparison.OrdinalIgnoreCase) < 0;
        }
    }

    // 13.12.2026: Hoch everywhere; on weak GPUs it lowers its own render resolution (NeonGraphicsPresentation.Adaptive).
    public static int RecommendedQuality => 3;
    internal static float LegacyRenderScale(int quality) => scales[Mathf.Clamp(quality, 0, scales.Length - 1)];

    internal static void ApplyFrameLimit(int fps, bool synchronize)
    {
        // Desktop Unity gives VSync precedence over targetFrameRate. Use the
        // monitor's refresh divisor so 30 FPS also works with VSync enabled.
        int interval = 0;
        if (synchronize)
        {
            double refresh = Screen.currentResolution.refreshRateRatio.value;
            interval = 1;
            if (fps > 0 && refresh > fps + .5)
            {
                int divisor = Mathf.RoundToInt((float)(refresh / fps));
                // A 144 Hz monitor cannot present 60 FPS at a fixed interval.
                // Let the frame limiter pace it instead of locking it to 48 FPS.
                interval = divisor <= 4 && System.Math.Abs(refresh / divisor - fps) <= .5 ? divisor : 0;
            }
        }
        QualitySettings.vSyncCount = interval;
        Application.targetFrameRate = fps > 0 ? fps : -1;
    }

    public static void Apply(int quality)
    {
        int level = Mathf.Clamp(quality, 0, profiles.Length - 1);
        if (source == null) source = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
        if (source == null) return;
        if (profiles[level] == null)
        {
            var pipeline = Object.Instantiate(source);
            pipeline.name = "Neon runtime graphics - " + level;
            pipeline.hideFlags = HideFlags.HideAndDontSave;
            pipeline.renderScale = scales[level];
            pipeline.msaaSampleCount = level < 2 ? 1 : level == 5 ? 4 : 2;
            pipeline.shadowDistance = QualityShadows(level) ? 165f : shadowRanges[level];
            // Reserve the 4K atlas for the quality preset; the adaptive mode owns its own budget.
            pipeline.shadowCascadeCount = level < 2 ? 1 : level == 5 ? UltraCascades : 2;
            pipeline.cascade4Split = new Vector3(.055f,.17f,.41f);
            pipeline.cascade3Split = (level>=3 ? new Vector2(.082f,.28f) : new Vector2(.1f,.3f));
            if (pipeline.shadowCascadeCount == 2)
            {
                // Give the near road, car and curbs more of the shadow atlas.
                pipeline.cascade2Split = level>=3 ? .16f : .18f;
                pipeline.cascadeBorder = .12f;
            }
            pipeline.shadowDepthBias = level>=3 ? .29f : .35f;
            pipeline.shadowNormalBias = level>=3 ? .19f : .25f;
            pipeline.mainLightShadowmapResolution = QualityShadows(level) ? 4096 : level < 2 ? 1024 : 2048;
            pipeline.additionalLightsShadowmapResolution = level < 4 ? 1024 : 2048;
            pipeline.maxAdditionalLightsCount = level < 2 ? 2 : 4;
            if (scales[level] < 1f)
            {
                pipeline.upscalingFilter = UpscalingFilterSelection.FSR;
                pipeline.fsrOverrideSharpness = true;
                pipeline.fsrSharpness = .35f;
            }
            profiles[level] = pipeline;
        }
        // A previous custom choice may have used this cached profile. Restore
        // its authored preset before applying new per-option overrides.
        PremiumSurfacesActive = Premium(level);
        Shader.SetGlobalFloat("_NeonPremiumSurfaces", PremiumSurfacesActive ? 1f : 0f);
        var active = profiles[level];
        NeonGraphicsPresentation.SetProfile(LookFor(level), ProfileAntialiasing(level));
        active.hdrColorBufferPrecision = PremiumSurfacesActive ? HDRColorBufferPrecision._64Bits : source.hdrColorBufferPrecision;
        active.renderScale = scales[level];
        active.upscalingFilter = Upscaler(level, 0, active.renderScale);
        active.msaaSampleCount = ProfileMsaa(level);
        active.shadowDistance = QualityShadows(level) ? 165f : shadowRanges[level];
        active.shadowCascadeCount = level < 2 ? 1 : level == 5 ? UltraCascades : 2;
        active.mainLightShadowmapResolution = QualityShadows(level) ? 4096 : level < 2 ? 1024 : 2048;
        // URP exposes the per-light tier sizes as read-only. Override this one
        // serialized field on the runtime clone, preserving the source and budget tiers.
        int localTier = level == 5 && Premium(level) ? 2048 : source.additionalLightsShadowResolutionTierHigh;
        if (active.additionalLightsShadowResolutionTierHigh != localTier)
            JsonUtility.FromJsonOverwrite("{\"m_AdditionalLightsShadowResolutionTierHigh\":" + localTier + "}", active);
        active.additionalLightsShadowmapResolution = Premium(level) && level == 5 ? 4096 : level < 4 ? 1024 : 2048;
        StoreSunFrame(active);
        HalveDayOcclusion();
        QualitySettings.renderPipeline = active;
        SetCameraGrade(level, NeonGraphicsPresentation.OutdoorNight);
        // These probes capture the sky only, on explicit day/night changes.
        // The built-in Medium preset otherwise disables their RenderProbe
        // requests, leaving the asynchronous preparation waiting for 25 seconds.
        QualitySettings.realtimeReflectionProbes = true;
        // Keep road markings and asphalt sharp at oblique driving angles.
        QualitySettings.anisotropicFiltering = level >= 2 ? AnisotropicFiltering.ForceEnable : AnisotropicFiltering.Enable;
        // Laptop 13.12.2026: the Medium preset's LOD bias 0.7 swapped nearby street trees to a dark, flat crown;
        // 1.0 (as High) shows the real crown at no measurable GPU cost.
        if (level == 2 && !LegacyProfile) QualitySettings.lodBias = 1f;
    }

    static UpscalingFilterSelection Upscaler(int level, int aa, float scale)
    {
        if (scale >= 1f) return UpscalingFilterSelection.Linear;
        if (level == 3 && !LegacyProfile && (aa == 0 || aa == 6) && Mathf.Approximately(scale, .90f))
            return UpscalingFilterSelection.STP;
        return UpscalingFilterSelection.FSR;
    }

    public static void ApplyUserOptions(int quality, int aa, float renderScale, int shadowDetail, int reflections)
    {
        var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        if (pipeline == null) return;
        int level = Mathf.Clamp(quality, 0, profiles.Length - 1);
        pipeline.renderScale = Mathf.Clamp(renderScale, .5f, 1f);
        pipeline.upscalingFilter = Upscaler(level, aa, pipeline.renderScale);
        pipeline.fsrOverrideSharpness = true; pipeline.fsrSharpness = .35f;
        pipeline.msaaSampleCount = aa == 0 ? ProfileMsaa(level) : aa == 4 ? 2 : aa == 5 ? 4 : 1;
        pipeline.shadowDistance = QualityShadows(level) && shadowDetail == 3 ? 165f : Mathf.Min(shadowRanges[level], shadowDetail == 0 ? 45f : shadowDetail == 1 ? 75f : 110f);
        pipeline.shadowCascadeCount = shadowDetail == 0 ? 1 : shadowDetail == 3 && level == 5 ? UltraCascades : 2;
        pipeline.cascade4Split = new Vector3(.055f,.17f,.41f);
            pipeline.cascade3Split = (level>=3 ? new Vector2(.082f,.28f) : new Vector2(.1f,.3f));
        pipeline.mainLightShadowmapResolution = QualityShadows(level) && shadowDetail == 3 ? 4096 : shadowDetail >= 2 ? 2048 : 1024;
        pipeline.additionalLightsShadowmapResolution = Premium(level) && shadowDetail >= 2 ? (level == 5 ? 4096 : 2048) : shadowDetail == 3 ? 2048 : shadowDetail >= 2 ? 1024 : 512;
        StoreSunFrame(pipeline);
    }

    // The Ultra sun frame in daylight. The night keeps the preset (165 m, four cascades,
    // 4096) exactly; the limits only ever apply while the sun is up.
    // Measured on the forest road (Intel, 1080p): the fourth cascade alone cost 10 ms.
    // Three cascades keep the 4096 atlas (2048 per cascade) and the 165 m range.
    internal static float DaySunShadowDistance = 165f;
    internal static int DaySunCascades = 3, DaySunAtlas = 4096;
    static UniversalRenderPipelineAsset framed;
    static float presetDistance;
    static int presetCascades, presetAtlas;
    // Ultra daylight contact occlusion at half resolution with the bilateral blur
    // (PremiumDayRenderer, renderer 3). The renderer asset carries the same value;
    // this also covers player data exported before the asset changed. Night
    // renderers are separate assets and stay as they are.
    static bool dayOcclusionHalved;
    static void HalveDayOcclusion()
    {
        if (dayOcclusionHalved || source == null) return;
        dayOcclusionHalved = true;
        try
        {
            const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var list = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", Hidden)?.GetValue(source) as ScriptableRendererData[];
            if (list == null || list.Length <= 3 || list[3] == null || !list[3].name.StartsWith("PremiumDay")) return;
            foreach (var feature in list[3].rendererFeatures)
            {
                if (!(feature is ScreenSpaceAmbientOcclusion)) continue;
                object settings = typeof(ScreenSpaceAmbientOcclusion).GetField("m_Settings", Hidden)?.GetValue(feature);
                settings?.GetType().GetField("Downsample", Hidden)?.SetValue(settings, true);
            }
        }
        catch (System.Exception e) { Debug.LogWarning("Daylight occlusion resolution unchanged: " + e.Message); }
    }
    static void StoreSunFrame(UniversalRenderPipelineAsset pipeline)
    {
        framed = pipeline;
        presetDistance = pipeline.shadowDistance;
        presetCascades = pipeline.shadowCascadeCount;
        presetAtlas = pipeline.mainLightShadowmapResolution;
        FrameSunShadows();
    }
    internal static void FrameSunShadows()
    {
        if (!framed) return;
        bool day = presetAtlas == 4096 && !NeonCityLighting.NightActive;
        float distance = day ? Mathf.Min(presetDistance, DaySunShadowDistance) : presetDistance;
        int cascades = day ? Mathf.Min(presetCascades, DaySunCascades) : presetCascades;
        int atlas = day ? Mathf.Min(presetAtlas, DaySunAtlas) : presetAtlas;
        if (framed.shadowDistance != distance) framed.shadowDistance = distance;
        if (framed.shadowCascadeCount != cascades) framed.shadowCascadeCount = cascades;
        if (framed.mainLightShadowmapResolution != atlas) framed.mainLightShadowmapResolution = atlas;
    }
}
