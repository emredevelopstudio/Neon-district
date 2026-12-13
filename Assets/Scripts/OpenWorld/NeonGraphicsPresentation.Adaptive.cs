using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Hoch on every device (13.12.2026): the preset holds a frame-time goal instead of a fixed
// cost. Weak GPUs (integrated, or under 2.5 GB VRAM) aim for ~42 FPS (30-60 band), all others
// for ~72 FPS (60-80 band). Over budget the render resolution drops first (FSR upscaled), then
// shadow range, vegetation density and LOD distance; with headroom it climbs back step by step.
public sealed partial class NeonGraphicsPresentation
{
    // Render scale per step (step 0 = the player's own choice, Hoch = 90 % STP).
    // 50 % looked broken in the probe photos (jagged car edges, grainy trees); 55 % is the floor.
    static readonly float[] AdaptiveScales = { 1f, .84f, .76f, .70f, .64f, .59f, .55f };
    internal static float WeakTargetFps = 42f, StrongTargetFps = 72f;
    internal static bool AdaptiveForced;
    internal static int AdaptiveStep { get; private set; } = -1;
    internal static float AdaptiveTargetMs { get; private set; }
    UniversalRenderPipelineAsset adaptivePipeline;
    float adaptiveUserScale = 1f, adaptiveLodBias = 1f, adaptiveShadowDistance, appliedLod = -1f;
    int adaptiveCascades, adaptiveSamples;
    double adaptiveTotal, adaptiveWindow, adaptiveCalmSince, reportStart, reportGpu;
    int reportFrames, reportGpuFrames;
    double lastClimb = -100, calmWait = 4;
    readonly FrameTiming[] adaptiveTiming = new FrameTiming[1];

    // ForceWeak: probes on the dev PC take the laptop path.
    internal static bool ForceWeak;
    internal static bool WeakGpu => ForceWeak || NeonGraphicsQuality.IsIntegratedIntel || SystemInfo.graphicsMemorySize > 0 && SystemInfo.graphicsMemorySize < 2500;

    internal void ConfigureAdaptiveHigh(bool enabledForPreset, int capFps)
    {
        var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        // Diagnostics measure the fixed preset cost unless a probe asks for the adaptive one.
        bool enabled = enabledForPreset && pipeline != null && !NeonGraphicsQuality.LegacyProfile &&
            (!NeonSaveSystem.IsDiagnosticRun || AdaptiveForced ||
             System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-adaptiv") >= 0);
        if (!enabled)
        {
            if (adaptivePipeline != null && AdaptiveStep > 0) SetAdaptiveStep(0);
            adaptivePipeline = null; AdaptiveStep = -1;
            return;
        }
        float targetMs = 1000f / (WeakGpu ? WeakTargetFps : StrongTargetFps);
        // A lower frame cap needs no more than its own frame time.
        if (capFps > 0) targetMs = Mathf.Max(targetMs, 920f / capFps);
        AdaptiveTargetMs = targetMs;
        // ApplyUserOptions has just written the preset values: they are step 0.
        adaptivePipeline = pipeline;
        adaptiveUserScale = pipeline.renderScale;
        adaptiveShadowDistance = pipeline.shadowDistance;
        adaptiveCascades = pipeline.shadowCascadeCount;
        // A settings change without a new quality level keeps the step's reduced LOD bias: never adopt it as native.
        if (!Mathf.Approximately(QualitySettings.lodBias, appliedLod)) adaptiveLodBias = QualitySettings.lodBias;
        // Weak GPUs start a few steps down and climb; a strong GPU starts at the preset.
        int start = AdaptiveStep >= 0 ? AdaptiveStep : WeakGpu ? 3 : 0;
        SetAdaptiveStep(start);
        Debug.Log($"NEON ADAPTIV Hoch target={1000f / targetMs:F0} FPS weak={WeakGpu} gpu={SystemInfo.graphicsDeviceName} step={start}");
        adaptiveSamples = 0; adaptiveTotal = 0; adaptiveWindow = adaptiveCalmSince = Time.unscaledTimeAsDouble;
    }

    void UpdateAdaptiveHigh()
    {
        if (adaptivePipeline == null || adaptivePipeline != QualitySettings.renderPipeline) return;
        // Day/night switches rewrite the shadow frame; keep the step's values.
        EnforceAdaptiveStep();
        double now = Time.unscaledTimeAsDouble;
        if (!Application.isFocused || NeonWorldLoading.IsLoading || Time.timeScale == 0)
        {
            adaptiveWindow = adaptiveCalmSince = now; adaptiveSamples = 0; adaptiveTotal = 0;
            reportStart = 0; reportFrames = reportGpuFrames = 0; reportGpu = 0;
            return;
        }
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, adaptiveTiming) == 0) return;
        var timing = adaptiveTiming[0];
        // GPU time is what resolution buys back; without a GPU timer use the main-thread work time.
        double ms = timing.gpuFrameTime > 0 ? timing.gpuFrameTime : timing.cpuMainThreadFrameTime;
        if (!(ms > 0)) return;
        adaptiveTotal += System.Math.Min(80, ms);
        adaptiveSamples++;
        // Every 30 s one line in Player.log, so real FPS from the laptop can be read back.
        reportFrames++; if (timing.gpuFrameTime > 0) { reportGpu += timing.gpuFrameTime; reportGpuFrames++; }
        if (reportStart <= 0) reportStart = now;
        else if (now - reportStart >= 30)
        {
            Debug.Log($"NEON LEISTUNG fps={reportFrames / (now - reportStart):F0} gpuMs={(reportGpuFrames > 0 ? reportGpu / reportGpuFrames : -1):F1} " +
                $"step={AdaptiveStep} scale={adaptivePipeline.renderScale:F2} ramMB={UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20}");
            reportStart = now; reportFrames = reportGpuFrames = 0; reportGpu = 0;
        }
        if (now - adaptiveWindow < 1.0 || adaptiveSamples < 12) return;
        double mean = adaptiveTotal / adaptiveSamples;
        adaptiveTotal = 0; adaptiveSamples = 0; adaptiveWindow = now;
        int last = AdaptiveScales.Length - 1;
        if (mean > AdaptiveTargetMs)
        {
            adaptiveCalmSince = now;
            // A drop right after a climb: that step does not fit, wait longer before trying it again.
            if (now - lastClimb < 8) calmWait = System.Math.Min(calmWait * 2, 64);
            if (AdaptiveStep < last) SetAdaptiveStep(Mathf.Min(last, AdaptiveStep + (mean > AdaptiveTargetMs * 1.5 ? 2 : 1)));
        }
        // Climb only after 4 s (more after a failed climb) with clear headroom, so a step never oscillates.
        else if (mean < AdaptiveTargetMs * .72 && AdaptiveStep > 0)
        {
            if (now - adaptiveCalmSince < calmWait) return;
            adaptiveCalmSince = lastClimb = now;
            SetAdaptiveStep(AdaptiveStep - 1);
        }
        else adaptiveCalmSince = now;
    }

    void SetAdaptiveStep(int step)
    {
        AdaptiveStep = step;
        EnforceAdaptiveStep();
        float dense = step >= 5 ? .6f : step >= 3 ? .8f : 1f;
        if (!Mathf.Approximately(NeonNaturePresentation.DenseNearScale, dense)) NeonNaturePresentation.DenseNearScale = dense;
        if (!Mathf.Approximately(NeonNaturePresentation.DenseMidScale, dense)) NeonNaturePresentation.DenseMidScale = dense;
        if (NeonSaveSystem.IsDiagnosticRun || step > 0)
            Debug.Log($"NEON ADAPTIV step={step} scale={adaptivePipeline.renderScale:F2} shadow={adaptivePipeline.shadowDistance:F0}");
    }

    void EnforceAdaptiveStep()
    {
        var p = adaptivePipeline; int step = Mathf.Max(0, AdaptiveStep);
        float scale = Mathf.Min(adaptiveUserScale, AdaptiveScales[step]);
        if (!Mathf.Approximately(p.renderScale, scale))
        {
            p.renderScale = scale;
            // STP stays on the preset's own 90 %; lower steps use the cheaper spatial FSR.
            if (step > 0) { p.upscalingFilter = UpscalingFilterSelection.FSR; p.fsrOverrideSharpness = true; p.fsrSharpness = .5f; }
            else p.upscalingFilter = scale >= 1f ? UpscalingFilterSelection.Linear : Mathf.Approximately(scale, .9f) ? UpscalingFilterSelection.STP : UpscalingFilterSelection.FSR;
        }
        float shadow = step >= 5 ? Mathf.Min(adaptiveShadowDistance, 40f) : step >= 3 ? Mathf.Min(adaptiveShadowDistance, 60f) : adaptiveShadowDistance;
        if (!Mathf.Approximately(p.shadowDistance, shadow)) p.shadowDistance = shadow;
        int cascades = step >= 5 ? 1 : adaptiveCascades;
        if (p.shadowCascadeCount != cascades) p.shadowCascadeCount = cascades;
        float lod = step >= 4 ? Mathf.Min(adaptiveLodBias, .8f) : adaptiveLodBias;
        if (!Mathf.Approximately(QualitySettings.lodBias, lod)) QualitySettings.lodBias = lod;
        appliedLod = lod < adaptiveLodBias ? lod : -1f;
    }
}
