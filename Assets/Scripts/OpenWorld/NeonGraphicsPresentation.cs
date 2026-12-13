using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Display calibration operates in URP's colour grading, independently of light
// intensities and saved vehicles. Neutral values leave exposure and gamma alone.
public sealed partial class NeonGraphicsPresentation : MonoBehaviour
{
    private Volume volume;
    private VolumeProfile profile;
    private LiftGammaGain grading;
    private Bloom bloomOverride;
    private Camera view;
    private Vector3 historyEye, historyForward;
    private UniversalAdditionalCameraData cameraData;
    private bool originalPost, originalDither, ownsPost, needPost;
    private int currentWorldRenderer = -1, cameraGradeLevel = -1;
    private int aa, reflection = 2;
    private UniversalRenderPipelineAsset budgetPipeline;
    private readonly FrameTiming[] budgetTiming = new FrameTiming[1];
    private ulong lastBudgetStamp;
    private int budgetStep, budgetSamples;
    internal static int NativeBudgetLevel = -1;
    private double gpuTotal, budgetWindow;
    private float nativeLodBias, nativeMeshThreshold;
    private Camera budgetView;
    private float nativeClip, appliedClip;
    private Light budgetSun;
    private UniversalRenderPipelineAsset limitedLights;
    private int originalLightLimit, appliedLightLimit;
    private UniversalAdditionalLightData budgetLightData;
    private SoftShadowQuality nativeSoftShadows;
    private readonly Dictionary<ReflectionProbe, int> probeResolutions = new Dictionary<ReflectionProbe, int>();
    private readonly List<ReflectionProbe> staleProbes = new List<ReflectionProbe>();
    public string ActualAntiAliasing { get; private set; } = "Profil";
    internal static float TaaHistory = .86f;
    // While the camera moves the history share falls from TaaHistory to TaaHistoryMoving between TaaCalmSpeed and
    // TaaMovingSpeed (m/s, smoothed camera speed): see ApplyCamera (04.12.2026).
    internal static float TaaHistoryMoving = .3f, TaaCalmSpeed = 5.5f, TaaMovingSpeed = 15f;
    private float taaSpeed;
    private float brightnessGain = 1f;
    public float ExposureEV => Mathf.Log(brightnessGain, 2f);
    public float Gamma => grading != null ? grading.gamma.value.w + 1f : 1f;

    public void Configure(int brightness, int gamma, bool bloom, int antialiasing, int reflections, bool motionBlur)
    {
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Neon display calibration (runtime only)";
            grading = profile.Add<LiftGammaGain>();
            bloomOverride = profile.Add<Bloom>();
            bloomOverride.dirtTexture.Override(Resources.Load<Texture2D>("NeonGraphics/LensScatter"));
            volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true; volume.priority = 1100f; volume.sharedProfile = profile;
        }
        // A neutral RGB gain preserves the authored ColorAdjustments exposure
        // of showrooms/interiors instead of replacing it with a global value.
        brightnessGain = Mathf.Clamp(brightness, 50, 150) / 100f;
        grading.gain.Override(new Vector4(1, 1, 1, brightnessGain - 1f));
        grading.gain.overrideState = brightness != 100;
        grading.gamma.Override(new Vector4(1, 1, 1, Mathf.Clamp(gamma, 80, 120) / 100f - 1f));
        grading.gamma.overrideState = gamma != 100;
        // Override intensity even when off: local bloom must obey the toggle.
        userBloom = bloom;
        bloomOverride.intensity.Override(bloom ? .13f : 0f);
        // Limit only bloom's input. Road lighting and emissive materials keep
        // their original radiance, while HDR peaks cannot flood the image.
        bloomOverride.clamp.Override(8f);
        bloomOverride.highQualityFiltering.Override(false);
        aa = antialiasing; reflection = reflections;
        if (aa == 0) aa = ProfileAntialiasing;
        ApplyLook();
        displayNeedsPost = brightness != 100 || gamma != 100 || bloom || motionBlur;
        needPost = displayNeedsPost || aa == 2 || aa == 3 || aa == 6 || ActiveLook.NeedsPost;
        ApplyCamera();
    }

    private void LateUpdate()
    {
        UpdateSpeedGrade();
        UpdateFrameBudget();
        UpdateAdaptiveHigh();
        NeonGraphicsQuality.UpdateInteriorShadows();
        ApplyCamera();
        if (budgetPipeline != null) ApplyBudgetSceneDetail();
        ApplyBloom();
        UpdateSceneExposure();
    }

    internal void ConfigureFrameBudget(bool enabledForPreset)
    {
        var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        if (!enabledForPreset || pipeline == null)
        {
            ReleaseBudget();
            budgetPipeline = null;
            budgetStep = 0;
            return;
        }
        if (pipeline != budgetPipeline)
        {
            budgetPipeline = pipeline;
            nativeLodBias = QualitySettings.lodBias;
            nativeMeshThreshold = QualitySettings.meshLodThreshold;
            budgetStep = 0;
        }
        SetBudgetStep(budgetStep);
        budgetSamples = 0;
        gpuTotal = 0;
        budgetWindow = Time.unscaledTimeAsDouble;
    }

    private void UpdateFrameBudget()
    {
        if (budgetPipeline == null || budgetPipeline != QualitySettings.renderPipeline) return;
        double now = Time.unscaledTimeAsDouble;
        if (!Application.isFocused || NeonWorldLoading.IsLoading || Time.timeScale == 0)
        {
            budgetWindow = now;
            budgetSamples = 0;
            gpuTotal = 0;
            return;
        }
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, budgetTiming) == 0) return;
        var timing = budgetTiming[0];
        if (!(timing.gpuFrameTime > 0) ||
            (timing.frameStartTimestamp != 0 && timing.frameStartTimestamp == lastBudgetStamp)) return;
        lastBudgetStamp = timing.frameStartTimestamp;
        gpuTotal += System.Math.Min(50, timing.gpuFrameTime);
        budgetSamples++;
        if (now - budgetWindow < .8 || budgetSamples < 14) return;
        double mean = gpuTotal / budgetSamples;
        // Leave headroom before increasing detail. Isolated stalls and time spent
        // waiting for VSync never trigger a reduction in rendering quality.
        if (mean > 16.9 && budgetStep < 7)
            SetBudgetStep(Mathf.Min(7,budgetStep+(mean>23.0?3:mean>19.0?2:1)));
        else if (mean < 11.0 && budgetStep > 0)
        {
            if(now-budgetWindow<2.5)return;
            SetBudgetStep(budgetStep-1);
        }
        gpuTotal = 0;
        budgetSamples = 0;
        budgetWindow = now;
    }

    private void SetBudgetStep(int step)
    {
        budgetStep = step;
        NativeBudgetLevel = step;
        NeonNaturePresentation.DenseNearScale = step >= 4 ? .50f : step >= 2 ? .75f : 1f;
        NeonNaturePresentation.DenseMidScale = step >= 4 ? .60f : step >= 2 ? .80f : 1f;
        budgetPipeline.renderScale = 1f;
        budgetPipeline.upscalingFilter = UpscalingFilterSelection.Linear;
        budgetPipeline.shadowDistance = step switch { 0 => 110f, 1 => 85f, 2 => 65f, 3 => 48f, 4 => 36f, _ => 28f };
        budgetPipeline.shadowCascadeCount = step == 0 ? 3 : step < 3 ? 2 : 1;
        if (budgetPipeline.shadowCascadeCount == 2) budgetPipeline.cascade2Split = .18f;
        budgetPipeline.mainLightShadowmapResolution = step >= 4 ? 1024 : 2048;
        QualitySettings.lodBias = Mathf.Min(nativeLodBias, step switch { 0 => nativeLodBias, 1 => 1.5f, 2 => 1.2f, 3 => 1f, 4 => .85f, 5 => .7f, 6 => .55f, _ => .45f });
        QualitySettings.meshLodThreshold = nativeMeshThreshold * (1f + .5f * step);
        if (NeonSaveSystem.IsDiagnosticRun)
            Debug.Log($"ULTRA 60 frame={Time.frameCount} step={step} native=100% cascades={budgetPipeline.shadowCascadeCount}");
    }

    private void SetInteriorLightLimit(UniversalRenderPipelineAsset pipeline,int limit)
    {
        if(limitedLights!=null && (limitedLights!=pipeline || limit<0))
        {
            if(limitedLights.maxAdditionalLightsCount==appliedLightLimit)
                limitedLights.maxAdditionalLightsCount=originalLightLimit;
            limitedLights=null;
        }
        if(pipeline==null || limit<0)return;
        int current=pipeline.maxAdditionalLightsCount;
        if(limitedLights!=pipeline || current!=appliedLightLimit)
            originalLightLimit=current;
        limitedLights=pipeline;
        appliedLightLimit=Mathf.Min(originalLightLimit,limit);
        if(current!=appliedLightLimit)pipeline.maxAdditionalLightsCount=appliedLightLimit;
    }

    private void ApplyBudgetSceneDetail()
    {
        // Overlapping bay lights are selected per object by URP's forward pass.
        // Keep the strongest local highlights when an interior exceeds budget.
        int limit=NeonGraphicsQuality.InteriorShadowsActive && budgetStep>=6 ? (budgetStep==7?2:3) : -1;
        SetInteriorLightLimit(budgetPipeline,limit);
        if (budgetView != view)
        {
            if (budgetView != null && Mathf.Approximately(budgetView.farClipPlane, appliedClip))
                budgetView.farClipPlane = nativeClip;
            budgetView = view;
            if (view != null) appliedClip = nativeClip = view.farClipPlane;
        }
        if (budgetView != null)
        {
            float current = budgetView.farClipPlane;
            if (!Mathf.Approximately(current, appliedClip)) nativeClip = current;
            appliedClip = Mathf.Min(nativeClip, budgetStep switch { 0 => nativeClip, 1 => 850f, 2 => 650f, 3 => 500f, 4 => 400f, _ => 320f });
            if(budgetStep>=2)appliedClip=NeonGraphicsQuality.EnclosedGarageRange(budgetView,appliedClip);
            if (!Mathf.Approximately(current, appliedClip)) budgetView.farClipPlane = appliedClip;
        }
        var sun = RenderSettings.sun;
        if (budgetSun != sun)
        {
            if (budgetLightData != null) budgetLightData.softShadowQuality = nativeSoftShadows;
            budgetSun = sun;
            budgetLightData = sun != null ? sun.GetUniversalAdditionalLightData() : null;
            if (budgetLightData != null) nativeSoftShadows = budgetLightData.softShadowQuality;
        }
        if (budgetLightData != null)
            budgetLightData.softShadowQuality = budgetStep >= 3 ? SoftShadowQuality.Low : nativeSoftShadows;
    }

    private void ReleaseBudget()
    {
        SetInteriorLightLimit(null,-1);
        if (budgetPipeline != null)
        {
            NativeBudgetLevel = -1;
            NeonNaturePresentation.DenseNearScale = 1f;
            NeonNaturePresentation.DenseMidScale = 1f;
        }
        if (budgetView != null && Mathf.Approximately(budgetView.farClipPlane, appliedClip))
            budgetView.farClipPlane = nativeClip;
        budgetView = null;
        if (budgetLightData != null) budgetLightData.softShadowQuality = nativeSoftShadows;
        budgetSun = null;
        budgetLightData = null;
        if (budgetPipeline != null && budgetPipeline == QualitySettings.renderPipeline)
        {
            QualitySettings.lodBias = nativeLodBias;
            QualitySettings.meshLodThreshold = nativeMeshThreshold;
        }
    }

    private int ProbeResolution(int authored) => reflection == 0 ? Mathf.Min(authored, 64) :
        reflection == 1 ? Mathf.Min(authored, 128) : reflection == 3 ? Mathf.Min(512, authored * 2) : authored;

    public static int ResolveAuthoredProbeResolution(ReflectionProbe probe, int authored)
    {
        var settings = NeonGameSettings.Instance;
        var presentation = settings != null ? settings.GetComponent<NeonGraphicsPresentation>() : null;
        if (presentation == null || probe == null) return authored;
        // Entry-triggered room captures must respect the chosen option rather
        // than resetting its resolution and making the option recapture later.
        presentation.probeResolutions[probe] = authored;
        return presentation.ProbeResolution(authored);
    }

    public void SetBloomClampForDiagnostic(float value)
    {
        if (!NeonSaveSystem.IsDiagnosticRun || bloomOverride == null)
            throw new System.InvalidOperationException("Bloom reference requires a protected diagnostic run");
        bloomOverride.clamp.Override(Mathf.Clamp(value, 1f, 65472f));
    }

    private void ApplyCamera()
    {
        Camera active = Camera.main;
        if (active == null || active.cameraType != CameraType.Game) return;
        if (active != view)
        {
            ReleaseCamera(); view = active;
            cameraData = view.GetUniversalAdditionalCameraData();
            originalPost = cameraData.renderPostProcessing;
            originalDither = cameraData.dithering;
        }
        int level = QualitySettings.GetQualityLevel();
        int renderer = NeonGraphicsQuality.WorldRenderer(level, OutdoorNight, Indoors);
        if (cameraData.renderType == CameraRenderType.Base && (currentWorldRenderer != renderer || cameraGradeLevel != level))
        {
            NeonGraphicsQuality.SetCameraGrade(level, renderer == 2);
            cameraData.dithering = originalDither || renderer == 2;
            cameraData.SetRenderer(renderer);
            currentWorldRenderer = renderer;
            cameraGradeLevel = level;
        }
        if (needPost) { cameraData.renderPostProcessing = true; ownsPost = true; }
        else if (ownsPost) { cameraData.renderPostProcessing = originalPost; ownsPost = false; }
        var desired = aa == 2 ? AntialiasingMode.FastApproximateAntialiasing :
            aa == 3 ? AntialiasingMode.SubpixelMorphologicalAntiAliasing :
            aa == 6 ? AntialiasingMode.TemporalAntiAliasing : AntialiasingMode.None;
        // URP TAA cannot render camera stacks or dynamic resolution. SMAA is
        // an explicit safe fallback; never silently drop antialiasing entirely.
        if (desired == AntialiasingMode.TemporalAntiAliasing &&
            (view.allowDynamicResolution || cameraData.renderType != CameraRenderType.Base || (cameraData.cameraStack != null && cameraData.cameraStack.Count > 0)))
            desired = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        var eye = view.transform.position;
        var forward = view.transform.forward;
        float frame = Time.unscaledDeltaTime;
        if (frame > 0f)
        {
            // Smoothed camera speed; a jump (teleport, camera cut) counts as standing.
            float step = (eye - historyEye).magnitude;
            float raw = step > 10f ? 0f : Mathf.Min(step / frame, 120f);
            taaSpeed = Mathf.Lerp(taaSpeed, raw, 1f - Mathf.Exp(-frame * 8f));
        }
        if (desired == AntialiasingMode.TemporalAntiAliasing &&
            (cameraData.antialiasing != desired || (eye - historyEye).sqrMagnitude > 100f ||
             Vector3.Dot(historyForward, forward) < .80f))
            cameraData.resetHistory = true;
        historyEye = eye;
        historyForward = forward;
        cameraData.antialiasing = desired;
        cameraData.antialiasingQuality = budgetPipeline != null && budgetStep >= 6
            ? (budgetStep==7 && NeonGraphicsQuality.InteriorShadowsActive ? AntialiasingQuality.Low : AntialiasingQuality.Medium)
            : AntialiasingQuality.High;
        if (desired == AntialiasingMode.TemporalAntiAliasing)
        {
            cameraData.taaSettings.quality = TemporalAAQuality.High;
            cameraData.taaSettings.contrastAdaptiveSharpening = .16f;
            // Share of the accumulated history (URP default .875). At .16 each frame was 84 % the
            // sub-pixel-jittered current image: the whole picture trembled with a standing camera.
            // While driving, the road behind the car is uncovered every frame and the long history left a faint,
            // offset copy of the dark bumper and exhaust on it (dark on dark asphalt slips through the variance
            // clamp). So from about 20 km/h the share falls, down to TaaHistoryMoving at about 54 km/h (04.12.2026).
            float moving = Mathf.InverseLerp(TaaCalmSpeed, TaaMovingSpeed, taaSpeed);
            cameraData.taaSettings.baseBlendFactor = Mathf.Lerp(TaaHistory, TaaHistoryMoving, moving);
            cameraData.taaSettings.varianceClampScale = .85f;
        }
        ActualAntiAliasing = desired == AntialiasingMode.None ? "MSAA / aus laut URP-Profil" : desired.ToString();
    }

    private IEnumerator Start()
    {
        while (true)
        {
            // High preserves authored probe resolutions. Lower/Ultra choices
            // affect newly streamed interiors as well as already loaded ones.
            if (reflection != 2 || probeResolutions.Count > 0)
            {
                foreach (var probe in FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None))
                {
                    if (probe == null || probe.name == "Day-night sky-only reflection" || probe.name == NeonWeatherSystem.WetProbeName) continue;
                    if (!probeResolutions.TryGetValue(probe, out int authored))
                        probeResolutions.Add(probe, authored = probe.resolution);
                    int target = ProbeResolution(authored);
                    if (target == probe.resolution) continue;
                    probe.resolution = target;
                    if (probe.mode == ReflectionProbeMode.Realtime && probe.isActiveAndEnabled) probe.RenderProbe();
                    // Separate allocation/capture requests over rendered frames.
                    yield return null;
                }
                staleProbes.Clear();
                foreach (var entry in probeResolutions) if (entry.Key == null) staleProbes.Add(entry.Key);
                foreach (var key in staleProbes) probeResolutions.Remove(key);
            }
            yield return new WaitForSecondsRealtime(2f);
        }
    }

    private void ReleaseCamera()
    {
        if (cameraData != null) cameraData.dithering = originalDither;
        if (cameraData != null && ownsPost) cameraData.renderPostProcessing = originalPost;
        if (cameraData != null && currentWorldRenderer != -1) cameraData.SetRenderer(-1);
        currentWorldRenderer = cameraGradeLevel = -1;
        ownsPost = false;
    }
    private void OnDestroy()
    {
        ReleaseBudget();
        ReleaseCamera();
        CoreUtils.Destroy(lookProfile);
        CoreUtils.Destroy(profile);
    }
}
