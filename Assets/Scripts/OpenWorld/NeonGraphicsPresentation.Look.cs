using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Per-mode image pipeline. The open world previously rendered HDR lighting
// with post-processing off, i.e. without any tonemapping: bright facades and
// car paint clipped, and the flat ambient fill hid every sun shadow. The look
// adds Neutral tonemapping plus a light balance that tonemapping makes
// possible (stronger sun, slightly lower ambient, full shadow density).
// Measured cost on the target Intel iGPU: about 0.2 ms per frame.
// Everything here is runtime-only; no project asset is modified while playing.
public sealed partial class NeonGraphicsPresentation
{
    public sealed class Look
    {
        public int tonemap;              // 0 off, 1 neutral, 2 ACES
        public float exposure, contrast, saturation;
        public float sunScale = 1f, ambientScale = 1f, shadowStrength = -1f, reflectionScale = 1f;
        public float nightBloom;         // bloom intensity at night (0 = off); daytime bloom stays the user option
        public float nightExposure;      // Offset from the daylight exposure.
        public float nightContrast, nightSaturation;
        // Interiors (villa, garage, showroom): ACES' toe crushed their dim lamp-lit tones
        // (showroom mean brightness 44.7 -> 27.8). Indoors use this curve and exposure instead.
        public int interiorTonemap;
        public float interiorExposure;
        public bool NeedsPost => tonemap != 0 || exposure != 0 || contrast != 0 || saturation != 0 || nightBloom > 0;
        public Look Copy() => (Look)MemberwiseClone();
        public override string ToString() => FormattableString.Invariant(
            $"tonemap={tonemap} exposure={exposure:F2} contrast={contrast:F0} saturation={saturation:F0} sun={sunScale:F2} ambient={ambientScale:F2} shadow={shadowStrength:F2} reflection={reflectionScale:F2} nightBloom={nightBloom:F2}");
    }

    /// <summary>Active look, chosen per quality mode by NeonGraphicsQuality.</summary>
    public static Look ActiveLook { get; private set; } = new Look();
    /// <summary>AA used by the "Profil" menu entry: 0 = pipeline MSAA, 2 FXAA, 3 SMAA, 6 TAA.</summary>
    public static int ProfileAntialiasing { get; private set; }
    /// <summary>Raised whenever the look changes, so lighting owners can re-apply it.</summary>
    public static event Action LookChanged;

    private bool displayNeedsPost, userBloom;
    private Volume lookVolume;
    private VolumeProfile lookProfile;
    private Tonemapping lookTonemapping;
    private ColorAdjustments lookAdjustments;
    private SplitToning split;
    private MotionBlur speedBlur;
    private ChromaticAberration speedFringe;
    private PrototypeCarController driver;
    private VehicleNitro nitro;
    private GarageFirstPerson walker;
    private FilmGrain grain;
    private Vignette vignette;
    private float adaptedEV;
    // Exterior exposure by time of day, in stops on top of the look exposure and the
    // meter. Day was -.82 until 2026-11-30; the night (0) is the reference and stays.
    // Grafik-Paket 1 (03.12.2026, Forza-Tag): -.40; NeonGrafikPaket1 restores -.88 with -neon-paket1-aus.
    internal static float DayExposureOffset = -.40f;    // [-.88, -1.13]
    internal static float EveningExposureOffset = .95f;   // [.50]
    internal static float NightExposureOffset = .70f;
    internal static float EveningContrast = 8f;
    // Extra daylight contrast on top of the look (was the literal 9 until 03.12.2026).
    internal static float DayContrast = 4f;
    // Daylight bloom: x = intensity share of the previous value, y = threshold (was 1.32).
    internal static Vector2 DayBloom = new Vector2(.74f,1.62f);
    // Soft, wide daylight glow around the low sun and lamps (scatter was .72).
    internal static float DayBloomScatter = .78f;
    // Daylight grade: cool, open shadows under warm highlights; x/y of the speed range
    // in km/h over which the motion blur comes in by day (the night keeps 90..190).
    // Shadows stay close to neutral: shaded asphalt must read grey, not navy.
    // Highlights near neutral since Grafik-Paket 1 so white stays white (was .585/.52/.45).
    internal static Color DaySplitShadows = new Color(.492f,.50f,.512f), DaySplitHighlights = new Color(.55f,.52f,.49f);
    internal static float DaySplitBalance = -10f, DaySaturation = 6f;
    internal static Vector2 DaySpeedBlur = new Vector2(70f,170f);
    private Color nightSplitShadows, nightSplitHighlights;
    private int gradeApplied = -1;
    // Grafik-Paket 1: Mittel (laptop) gets the meter and the time-of-day offsets too.
    internal static bool MeterExterior => !Indoors && ActiveLook.tonemap != 0 &&
        (QualitySettings.GetQualityLevel() >= 3 || NeonGrafikPaket1.Medium) &&
        UnityEngine.SceneManagement.SceneManager.GetActiveScene().path == "Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    private float speedScale, speedAmount, nextDriverCheck;
    private int blurSetting;

    internal void ConfigureSpeedEffects(PrototypeCarController player, float scale, int blur)
    {
        if (driver != player)
        {
            driver = player;
            nitro = player ? player.GetComponent<VehicleNitro>() : null;
            walker = player ? player.GetComponent<GarageFirstPerson>() : null;
        }
        speedScale = scale;
        blurSetting = blur;
    }

    private void UpdateSpeedGrade()
    {
        if (!speedBlur || !NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel())) return;
        if (!driver && Time.unscaledTime >= nextDriverCheck)
        {
            nextDriverCheck = Time.unscaledTime + 1f;
            ConfigureSpeedEffects(FindFirstObjectByType<PrototypeCarController>(), speedScale, blurSetting);
        }
        float target = 0;
        if (driver && (!nitro || !walker) && Time.unscaledTime >= nextDriverCheck)
        {
            nextDriverCheck = Time.unscaledTime + 1f;
            if (!nitro) nitro = driver.GetComponent<VehicleNitro>();
            if (!walker) walker = driver.GetComponent<GarageFirstPerson>();
        }
        if (driver && driver.isActiveAndEnabled && (!walker || !walker.IsOnFoot) && !Indoors && Time.timeScale > 0)
        {
            bool sunny = !NeonCityLighting.NightActive;
            target = Mathf.InverseLerp(sunny ? DaySpeedBlur.x : 90f, sunny ? DaySpeedBlur.y : 190f, driver.SpeedKmh);
            if (nitro && nitro.IsBoosting) target = Mathf.Max(target,.72f);
            target *= speedScale;
        }
        speedAmount = Mathf.MoveTowards(speedAmount, target, Time.unscaledDeltaTime * 4f);
        speedBlur.active = blurSetting > 0 && speedAmount > .005f;
        speedFringe.active = speedAmount > .005f;
        bool dayBlur = !NeonCityLighting.NightActive;
        speedBlur.intensity.Override(speedAmount * Mathf.Min(dayBlur ? .24f : .18f,blurSetting * (dayBlur ? .11f : .08f)));
        speedFringe.intensity.Override(speedAmount * .045f);
    }

    public static void SetProfile(Look look, int profileAntialiasing)
    {
        ActiveLook = ApplyDiagnosticOverrides(look ?? new Look());
        ProfileAntialiasing = profileAntialiasing;
        LookChanged?.Invoke();
    }

    /// <summary>Diagnostics may replace the look of the running player without saving anything.</summary>
    public void ApplyLookForDiagnostic(Look look, int profileAntialiasing)
    {
        if (!NeonSaveSystem.IsDiagnosticRun) throw new InvalidOperationException("Look experiments require a protected diagnostic run");
        ActiveLook = look ?? new Look(); ProfileAntialiasing = profileAntialiasing;
        aa = profileAntialiasing;
        ApplyLook();
        needPost = displayNeedsPost || aa == 2 || aa == 3 || aa == 6 || ActiveLook.NeedsPost;
        ApplyCamera();
        LookChanged?.Invoke();
    }

    private void ApplyLook()
    {
        Look look = ActiveLook;
        if (lookProfile == null)
        {
            lookProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            lookProfile.name = "Neon image look (runtime only)";
            lookTonemapping = lookProfile.Add<Tonemapping>();
            lookAdjustments = lookProfile.Add<ColorAdjustments>();
            split = lookProfile.Add<SplitToning>();
            grain = lookProfile.Add<FilmGrain>();
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.response.Override(.82f);
            vignette = lookProfile.Add<Vignette>();
            vignette.smoothness.Override(.62f);
            speedBlur = lookProfile.Add<MotionBlur>();
            speedBlur.mode.Override(MotionBlurMode.CameraOnly);
            speedBlur.clamp.Override(.025f);
            speedBlur.active = false;
            speedFringe = lookProfile.Add<ChromaticAberration>();
            speedFringe.active = false;
            // Below display calibration (1100) and the workshop exposure (1100):
            // those keep overriding their own parameters as before.
            lookVolume = gameObject.AddComponent<Volume>();
            lookVolume.isGlobal = true; lookVolume.priority = 40f; lookVolume.sharedProfile = lookProfile;
        }
        bool premium = NeonGraphicsQuality.Premium(QualitySettings.GetQualityLevel());
        if (!NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel()))
        {
            speedAmount = 0f;
            speedBlur.active = speedFringe.active = false;
        }
        speedBlur.quality.Override(premium ? MotionBlurQuality.High : MotionBlurQuality.Medium);
        nightSplitShadows = premium ? new Color(.435f,.49f,.565f) : new Color(.45f,.49f,.55f);
        nightSplitHighlights = premium ? new Color(.62f,.52f,.415f) : new Color(.565f,.51f,.46f);
        split.shadows.Override(nightSplitShadows);
        split.highlights.Override(nightSplitHighlights);
        split.balance.Override(-8f);
        split.active = false;
        gradeApplied = 0;
        lookTonemapping.active = look.tonemap != 0;
        lookTonemapping.mode.Override(SceneTonemap(look));
        lookAdjustments.active = look.exposure != 0 || look.contrast != 0 || look.saturation != 0;
        lookAdjustments.postExposure.Override(SceneExposure(look));
        UpdateSceneExposure();
        ApplyBloom();
    }

    private static bool Indoors => NeonGraphicsQuality.InteriorShadowsActive || NeonDestinationPresentation.ShowroomVisitor;
    internal static bool OutdoorNight => NeonCityLighting.NightActive && !Indoors;
    private static TonemappingMode SceneTonemap(Look look)
    {
        int mode = Indoors && look.interiorTonemap != 0 ? look.interiorTonemap : look.tonemap;
        return mode == 2 ? TonemappingMode.ACES : TonemappingMode.Neutral;
    }
    private static float SceneExposure(Look look) => Indoors && look.interiorTonemap != 0 ? look.interiorExposure :
        look.exposure + (NeonCityLighting.NightActive ? look.nightExposure : 0f);

    // Night and interiors change at runtime; keep the exposure in step.
    private void UpdateSceneExposure()
    {
        if (lookAdjustments == null || !lookAdjustments.active) return;
        bool exterior = MeterExterior;
        float target = exterior ? NeonExposureMeter.TargetEV : 0f;
        // A NaN once kept every later frame black (SSR-B, 04.12.2026): start the adaptation again from the target.
        if (float.IsNaN(target) || float.IsInfinity(target)) target = 0f;
        if (float.IsNaN(adaptedEV) || float.IsInfinity(adaptedEV)) adaptedEV = target;
        adaptedEV = exterior ? Mathf.Lerp(adaptedEV,target,1f-Mathf.Exp(-Time.unscaledDeltaTime*(target<adaptedEV?2.4f:.9f))) : 0f;
        bool daylight = exterior && !NeonCityLighting.NightActive;
        bool evening = exterior && NeonCityLighting.EveningActive;
        float exposure = SceneExposure(ActiveLook) + adaptedEV + (daylight ? DayExposureOffset : evening ? EveningExposureOffset :
            exterior && NeonCityLighting.NightActive ? NightExposureOffset : 0f) +
            (exterior && NeonGrafikPaket1.MediumNight ? NeonGrafikPaket1.MediumNightOffset : 0f);
        NeonGrafikPaket1.AppliedExposure = exposure;
        // Film grain stays a level 3+ effect: the laptop's post warm-up has no grain variant.
        grain.active = exterior && NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel());
        vignette.active = exterior;
        if(exterior)
        {
            grain.intensity.Override(OutdoorNight ? .105f : .065f);
            vignette.intensity.Override(OutdoorNight ? .145f : .085f);
        }
        if (!Mathf.Approximately(lookAdjustments.postExposure.value, exposure)) lookAdjustments.postExposure.Override(exposure);
        bool night = OutdoorNight && ActiveLook.tonemap != 0;
        // Split toning is a LUT parameter (no shader keyword), so Mittel gets it at no cost.
        bool detailed = NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel()) || NeonGrafikPaket1.Medium;
        bool dayGrade = daylight && detailed && ActiveLook.tonemap != 0;
        // The night keeps its split toning value for value; daylight has its own
        // (re-applied when Grafik-Paket 1 is switched, which swaps the day colours).
        int grade = dayGrade ? (NeonGrafikPaket1.On ? 2 : 1) : 0;
        if (grade != gradeApplied)
        {
            gradeApplied = grade;
            split.shadows.Override(dayGrade ? DaySplitShadows : nightSplitShadows);
            split.highlights.Override(dayGrade ? DaySplitHighlights : nightSplitHighlights);
            split.balance.Override(dayGrade ? DaySplitBalance : -8f);
        }
        split.active = (night && detailed) || dayGrade;
        float contrast = night ? (evening ? EveningContrast : ActiveLook.nightContrast) : ActiveLook.contrast + (daylight ? DayContrast : 0f);
        float saturation = night ? ActiveLook.nightSaturation : ActiveLook.saturation + (dayGrade ? DaySaturation : 0f);
        if (lookAdjustments.contrast.value != contrast || !lookAdjustments.contrast.overrideState)
            lookAdjustments.contrast.Override(contrast);
        if (lookAdjustments.saturation.value != saturation || !lookAdjustments.saturation.overrideState)
            lookAdjustments.saturation.Override(saturation);
        var mode = SceneTonemap(ActiveLook);
        if (lookTonemapping != null && lookTonemapping.mode.value != mode) lookTonemapping.mode.Override(mode);
    }

    // The menu bloom toggle keeps priority; the look only adds a restrained
    // night bloom so headlights, lamps and signs glow after dark.
    private void ApplyBloom()
    {
        if (bloomOverride == null) return;
        float night = NeonCityLighting.NightActive ? ActiveLook.nightBloom : 0f;
        int level = QualitySettings.GetQualityLevel();
        bool cinematic = OutdoorNight && NeonGraphicsQuality.DetailedNight(level);
        float intensity = userBloom ? .13f : night;
        if (cinematic) intensity = userBloom ? (level >= 5 ? .58f : level == 4 ? .52f : .45f) : level == 5 ? .12f : night;
        bool premium = NeonGraphicsQuality.Premium(level);
        // Grafik-Paket 1: a cheap quarter-resolution night glow on Mittel (laptop), where bloom was off.
        bool mediumNight = NeonGrafikPaket1.MediumNight && OutdoorNight;
        bloomOverride.dirtIntensity.Override(mediumNight ? NeonGrafikPaket1.MediumDirt : cinematic && userBloom ? (premium ? .78f : .36f) : 0f);
        bloomOverride.highQualityFiltering.Override(cinematic && premium);
        if (MeterExterior && !cinematic && userBloom) intensity = premium ? .21f : .16f;
        bool lowSun = MeterExterior && !NeonCityLighting.NightActive && userBloom && level >= 3;
        if (lowSun) intensity = (premium ? .255f : .185f) * DayBloom.x;
        // The night threshold is compared before the +1.6 EV night exposure: at 1.08 lit windows and
        // neon never reached it. Grafik-Paket 1 lowers it so they glow (NFS night).
        float threshold = cinematic ? (NeonGrafikPaket1.On ? NeonGrafikPaket1.NightBloomThreshold : 1.08f) : lowSun ? DayBloom.y : 1.32f;
        float scatter = cinematic ? .76f : lowSun ? DayBloomScatter : .68f;
        if (mediumNight)
        {
            intensity = Mathf.Max(intensity, NeonGrafikPaket1.MediumNightBloom * (userBloom ? 1.4f : 1f));
            threshold = NeonGrafikPaket1.MediumBloomThreshold;
            scatter = NeonGrafikPaket1.MediumBloomScatter;
        }
        // Mittel and below: quarter-resolution start and one iteration less (URP defaults above).
        bool cheap = level <= 2 && NeonGrafikPaket1.On;
        var downscale = cheap ? BloomDownscaleMode.Quarter : BloomDownscaleMode.Half;
        if (!bloomOverride.downscale.overrideState || bloomOverride.downscale.value != downscale) bloomOverride.downscale.Override(downscale);
        int iterations = cheap ? 5 : 6;
        if (!bloomOverride.maxIterations.overrideState || bloomOverride.maxIterations.value != iterations) bloomOverride.maxIterations.Override(iterations);
        NeonGrafikPaket1.AppliedBloom = intensity;
        if (!bloomOverride.intensity.overrideState || bloomOverride.intensity.value != intensity)
            bloomOverride.intensity.Override(intensity);
        if (!bloomOverride.threshold.overrideState || bloomOverride.threshold.value != threshold)
            bloomOverride.threshold.Override(threshold);
        if (!bloomOverride.scatter.overrideState || bloomOverride.scatter.value != scatter)
            bloomOverride.scatter.Override(scatter);
    }

    // Opt-in command line overrides for protected diagnostic runs only.
    private static Look ApplyDiagnosticOverrides(Look look)
    {
        if (!NeonSaveSystem.IsDiagnosticRun) return look;
        string[] args = Environment.GetCommandLineArgs();
        look = look.Copy();
        look.tonemap = (int)Read(args, "-neon-look-tonemap", look.tonemap);
        look.exposure = Read(args, "-neon-look-exposure", look.exposure);
        look.contrast = Read(args, "-neon-look-contrast", look.contrast);
        look.saturation = Read(args, "-neon-look-saturation", look.saturation);
        look.sunScale = Read(args, "-neon-look-sun", look.sunScale);
        look.ambientScale = Read(args, "-neon-look-ambient", look.ambientScale);
        return look;
    }

    private static float Read(string[] args, string flag, float fallback)
    {
        int i = Array.IndexOf(args, flag);
        return i >= 0 && i + 1 < args.Length && float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;
    }
}
