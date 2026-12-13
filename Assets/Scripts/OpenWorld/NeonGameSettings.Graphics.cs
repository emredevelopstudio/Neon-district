#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed partial class NeonGameSettings
{
    // Append IDs: existing UI, audio tools and preferences keep their IDs.
    private int brightness = 100, gamma = 100, textureQuality = 2, reflectionQuality = 2;
    private int antiAliasing, vegetationQuality = 2, bloom, renderResolution, shadowDetail = 2;
    // The planar mirror of the wet road draws the street a second time (Sehr hoch and
    // Ultra, at night and in rain). On by default; players on weak GPUs can turn it off.
    private int roadMirror = 1;
    private float inheritedRenderScale = 1f;
    private float CurrentRenderScale => renderResolution < 0 ? inheritedRenderScale : ResolutionScales[renderResolution];
    private NeonGraphicsPresentation graphicsPresentation;
    private bool adaptiveUltra;
    private static readonly int[] PresetLevels = { 1, 2, 3, 4, 5 };
    private static readonly string[] PresetNames = { "Niedrig", "Mittel", "Hoch", "Sehr hoch", "Ultra" };
    private static readonly string[] DetailNames = { "Niedrig", "Mittel", "Hoch", "Ultra" };
    private static readonly string[] AaNames = { "Profil", "Aus", "FXAA", "SMAA", "MSAA 2×", "MSAA 4×", "TAA" };
    private static readonly float[] ResolutionScales = { 1f, .85f, .75f, .67f, .90f };
    private static readonly float[] VegetationScales = { .65f, .85f, 1f, 1.25f };
    private static readonly string[] ResolutionNames = { "Nativ · 100 %", "FSR · 85 %", "FSR · 75 %", "FSR · 67 %", "90 %" };

    private void LoadGraphicsOptions()
    {
        shadowDetail = quality == 5 ? 3 : 2;
        adaptiveUltra = NeonSaveSystem.IsDiagnosticRun
            ? System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-ultra-60") >= 0
            : PlayerPrefs.GetInt(Prefix + "PerformanceRendering", 0) != 0;
        if (NeonSaveSystem.IsDiagnosticRun) return;
        brightness = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Brightness", 100), 50, 150);
        gamma = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Gamma", 100), 80, 120);
        textureQuality = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "TextureQuality", 2), 0, 2);
        reflectionQuality = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "ReflectionQuality", 2), 0, 3);
        roadMirror = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "RoadMirror", 1), 0, 1);
        antiAliasing = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "AntiAliasing", 0), 0, AaNames.Length - 1);
        vegetationQuality = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "VegetationQuality", 2), 0, 3);
        bloom = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Bloom", quality >= 3 ? 1 : 0), 0, 1);
        renderResolution = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "RenderResolution", 0), 0, ResolutionScales.Length - 1);
        // Keep the actual resolution of an existing v1 profile until the player
        // explicitly changes render resolution or chooses a new preset. This
        // prevents a hidden GPU cost increase for old Medium/High preferences.
        if (!PlayerPrefs.HasKey(Prefix + "RenderResolution") && PlayerPrefs.GetInt(Prefix + "Initialized", 0) != 0 &&
            NeonGraphicsQuality.LegacyRenderScale(quality) < 1f)
        {
            inheritedRenderScale = NeonGraphicsQuality.LegacyRenderScale(quality);
            renderResolution = -1;
        }
        shadowDetail = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "ShadowDetail", quality == 5 ? 3 : 2), 0, 3);
        // v1 stored the option index, not the rate. Index 3 must remain unlimited.
        if (PlayerPrefs.HasKey(Prefix + "FrameRateValue"))
        {
            int rate = PlayerPrefs.GetInt(Prefix + "FrameRateValue", 0);
            for (int i = 0; i < frameRates.Length; i++) if (frameRates[i] == rate) fps = i;
        }
        fullscreen = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Fullscreen", fullscreen), 0, 2);
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-ultra1080p60") >= 0)
        {
            quality = 5;
            adaptiveUltra = true;
            width = 1920;
            height = 1080;
            fps = System.Array.IndexOf(frameRates, 60);
        }
    }

    private void SaveGraphicsOptions()
    {
        PlayerPrefs.SetInt(Prefix + "Brightness", brightness);
        PlayerPrefs.SetInt(Prefix + "Gamma", gamma);
        PlayerPrefs.SetInt(Prefix + "TextureQuality", textureQuality);
        PlayerPrefs.SetInt(Prefix + "ReflectionQuality", reflectionQuality);
        PlayerPrefs.SetInt(Prefix + "RoadMirror", roadMirror);
        PlayerPrefs.SetInt(Prefix + "AntiAliasing", antiAliasing);
        PlayerPrefs.SetInt(Prefix + "VegetationQuality", vegetationQuality);
        PlayerPrefs.SetInt(Prefix + "Bloom", bloom);
        if (renderResolution >= 0) PlayerPrefs.SetInt(Prefix + "RenderResolution", renderResolution);
        PlayerPrefs.SetInt(Prefix + "ShadowDetail", shadowDetail);
        PlayerPrefs.SetInt(Prefix + "FrameRateValue", frameRates[fps]);
        PlayerPrefs.SetInt(Prefix + "PerformanceRendering", adaptiveUltra ? 1 : 0);
    }

    private void ApplyGraphicsOptions()
    {
        NeonGraphicsQuality.ApplyUserOptions(quality, antiAliasing, CurrentRenderScale, shadowDetail, reflectionQuality);
        NeonGraphicsQuality.RoadMirror = roadMirror != 0;
        int mipLimit = 2 - textureQuality;
        if (QualitySettings.globalTextureMipmapLimit != mipLimit) QualitySettings.globalTextureMipmapLimit = mipLimit;
        NeonInstancedGrass.DetailScale = VegetationScales[vegetationQuality];
        NeonNaturePresentation.DetailScale = VegetationScales[vegetationQuality];
        if (graphicsPresentation == null) graphicsPresentation = gameObject.AddComponent<NeonGraphicsPresentation>();
        graphicsPresentation.ConfigureSpeedEffects(car, speedFx * .01f, motionBlur);
        graphicsPresentation.Configure(brightness, gamma, bloom != 0, antiAliasing, reflectionQuality, motionBlur != 0);
        graphicsPresentation.ConfigureFrameBudget(quality == 5 && adaptiveUltra && !NeonGraphicsQuality.LegacyProfile);
        graphicsPresentation.ConfigureAdaptiveHigh(quality == 3, frameRates[fps]);
    }

    private static bool IsGraphicsSlider(int row) => row == 30 || row == 31;
    private int GraphicsSliderValue(int row) => row == 30 ? brightness : gamma;
    private void SetGraphicsSlider(int row, int value)
    {
        if (row == 30) brightness = Mathf.Clamp(value, 50, 150);
        else gamma = Mathf.Clamp(value, 80, 120);
        ApplyGraphicsOptions(); Save();
    }

    private void ChangePreset(int delta)
    {
        int index = Mathf.Max(0, System.Array.IndexOf(PresetLevels, quality));
        quality = PresetLevels[(index + delta + PresetLevels.Length) % PresetLevels.Length];
        bloom = quality >= 3 ? 1 : 0;
        SetPresetGraphicsDefaults();
    }

    private void SetPresetGraphicsDefaults()
    {
        // The visible mode is authoritative. Retain old preference IDs for
        // compatibility, but never let hidden legacy overrides change a mode.
        antiAliasing = 0;
        renderResolution = quality == 3 && !NeonGraphicsQuality.LegacyProfile ? 4 : 0;
        textureQuality = quality < 2 ? 0 : quality < 3 ? 1 : 2;
        // Ultra: interior/showroom probes at twice their authored resolution (captured on events only).
        reflectionQuality = quality < 2 ? 0 : quality < 3 ? 1 : quality == 5 && !NeonGraphicsQuality.LegacyProfile ? 3 : 2;
        vegetationQuality = quality < 2 ? 0 : quality < 3 ? 1 : quality == 5 ? 3 : 2;
        shadowDetail = quality < 2 ? 0 : quality < 3 ? 1 : quality == 5 ? 3 : 2;
        shadows = quality < 2 ? 1 : 2;
        viewDistance = quality < 2 ? 0 : quality < 3 ? 1 : 2;
        if (quality >= 4 && !adaptiveUltra && !NeonGraphicsQuality.LegacyProfile) bloom = 1;
        motionBlur = quality >= 3 && !NeonGraphicsQuality.LegacyProfile ? 1 : 0;
    }

    public void ApplyDiagnosticGraphicsPreset(int level)
    {
        if (!NeonSaveSystem.IsDiagnosticRun) throw new System.InvalidOperationException("Transient graphics presets require a protected diagnostic run");
        quality = Mathf.Clamp(level, 0, QualitySettings.names.Length - 1);
        SetPresetGraphicsDefaults();
        QualitySettings.SetQualityLevel(quality, true);
        NeonGraphicsQuality.PerformanceMode = adaptiveUltra;
        NeonGraphicsQuality.Apply(quality);
        ApplyGraphicsOptions();
    }

    public void SynchronizeDiagnosticDisplay()
    {
        if (!NeonSaveSystem.IsDiagnosticRun) throw new System.InvalidOperationException("Display synchronization is limited to protected diagnostics");
        width = Screen.width; height = Screen.height;
        fullscreen = Screen.fullScreenMode == FullScreenMode.Windowed ? 0 : Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen ? 1 : 2;
        int rate = Application.targetFrameRate > 0 ? Application.targetFrameRate : 0;
        int index = System.Array.IndexOf(frameRates, rate);
        if (index >= 0) fps = index;
        vsync = QualitySettings.vSyncCount > 0 ? 1 : 0;
        // The calibration uses transient runtime settings; reflect them in the
        // menu without applying or saving unrelated user preferences.
    }

    private bool ChangeGraphicsOption(int row, int delta)
    {
        switch (row)
        {
            case 39:
                if (quality < 4) return false;
                adaptiveUltra = !adaptiveUltra;
                break;
            case 40: roadMirror = 1 - roadMirror; break;
            case 30: brightness = Mathf.Clamp(brightness + delta * 5, 50, 150); break;
            case 31: gamma = Mathf.Clamp(gamma + delta * 2, 80, 120); break;
            case 32: textureQuality = (textureQuality + delta + 3) % 3; break;
            case 33: reflectionQuality = (reflectionQuality + delta + 4) % 4; break;
            case 34: antiAliasing = (antiAliasing + delta + AaNames.Length) % AaNames.Length; break;
            case 35: vegetationQuality = (vegetationQuality + delta + 4) % 4; break;
            case 36: bloom = 1 - bloom; break;
            case 37: renderResolution = renderResolution < 0 ? 0 : (renderResolution + delta + ResolutionScales.Length) % ResolutionScales.Length; break;
            case 38:
                int shadowLevel = shadows == 0 ? 0 : shadowDetail + 1;
                shadowLevel = (shadowLevel + delta + 5) % 5;
                if (shadowLevel == 0) shadows = 0;
                else { shadowDetail = shadowLevel - 1; shadows = shadowLevel == 1 ? 1 : 2; }
                break;
            default: return false;
        }
        return true;
    }

    private string GraphicsValue(int row)
    {
        switch (row)
        {
            case 39: return quality < 4 ? "Leistung (fest)" : adaptiveUltra ? "Leistung" : "Qualität";
            case 40: return roadMirror == 0 ? "Aus" : NeonGraphicsQuality.Premium(quality) ? "An" : "An (wirkt ab Sehr hoch)";
            case 30: return brightness + " %";
            case 31: return (gamma / 100f).ToString("F2");
            case 32: return textureQuality == 2 ? "Voll" : textureQuality == 1 ? "½ Auflösung" : "¼ Auflösung";
            case 33: return DetailNames[reflectionQuality];
            case 34:
                if (antiAliasing == 0)
                {
                    int post = NeonGraphicsQuality.ProfileAntialiasing(quality);
                    if (post != 0) return "Auto · " + AaNames[post];
                    var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
                    int samples = pipeline != null ? pipeline.msaaSampleCount : 1;
                    return samples > 1 ? "Auto · MSAA " + samples + "×" : "Auto · Aus";
                }
                if (antiAliasing == 6 && graphicsPresentation != null &&
                    graphicsPresentation.ActualAntiAliasing == AntialiasingMode.SubpixelMorphologicalAntiAliasing.ToString())
                    return "SMAA (TAA nicht verfügbar)";
                return AaNames[antiAliasing];
            case 35: return DetailNames[vegetationQuality];
            case 36: return bloom != 0 ? "An" : "Aus";
            case 37:
                if (renderResolution == 4 && QualitySettings.renderPipeline is UniversalRenderPipelineAsset active)
                    return (active.upscalingFilter == UpscalingFilterSelection.STP ? "STP" : "FSR") + " · 90 %";
                return renderResolution < 0 ? "FSR · " + Mathf.RoundToInt(inheritedRenderScale * 100) + " % (bisher)" : ResolutionNames[renderResolution];
            case 38: return shadows == 0 ? "Aus" : DetailNames[shadowDetail] + (shadows == 1 && shadowDetail > 0 ? " · hart" : "");
            default: return "";
        }
    }
}
