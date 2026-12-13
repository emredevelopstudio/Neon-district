using System;
using UnityEngine;
using UnityEngine.Rendering;
#if URP_SCREEN_SPACE_REFLECTION
using UnityEngine.Rendering.Universal;
#endif

// Grafik 04.12.2026, step 1 of the Forza/NFS plan (PC on "Ultra", laptop on "Mittel" untouched): Unity's screen space
// reflections. Shiny surfaces with Unity's lit shaders then mirror the actual street (other cars, lamps, facades)
// instead of only the sky probe. The renderer feature sits on the premium renderers (NeonSsrEinbau, quality 4 and 5);
// this volume switches it on for "Ultra" only and sets the city-scale ray length. On "Sehr hoch" it stays off
// (the feature then adds no pass). The road keeps its own puddle mirror (RoadAsphaltWorld): its depth-normals pass
// writes no smoothness, so SSR skips road pixels and nothing is reflected twice.
// Only the main game camera reflects: URP's SSR feature has no camera-type check and also ran for the realtime car
// reflection probe (NeonCarReflection) and the other helper cameras; there it produced NaN that the probe carried
// onto the car and everything around it (photo test SSR-B/Grafik-A, 04.12.2026: car, bins, benches all black, the
// light meter's exposure NaN). So the mode is set before every camera renders (URP evaluates the volumes after
// beginCameraRendering). While SSR runs the main camera also has URP's "Stop NaN" on, as a safety net.
// PARKED 04.12.2026: even on the main camera alone URP's SSR turned every lit surface NaN/black (default mode) or
// composited wrong colours ("after opaque"); NeonSsrEinbau.FeatureEntfernen took the feature and the define out
// again, so everything below the define is not compiled and Tick does nothing. Kept for a later URP version.
// Always on in the game (no key). Off from the start, for diagnostics: -neon-ssr-aus.
// Tunables are internal static fields for the DayProbe photo harness (bools as 0/1).
internal static class NeonGrafikSsr
{
    internal static bool On = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-ssr-aus") < 0;
    internal static float Strength = .9f, RayLength = 80f, MinSmoothness = .35f, FadeStart = .55f, EdgeFade = .18f;
    internal static int RaySteps = 64;
    internal static bool Temporal = true;
    // Diagnostics (SSR test 04.12.2026): rough-reflection filter 0 off / 1 box / 2 Gaussian, linear instead of
    // hierarchical ray marching, composite once after the opaques instead of in every material, clamp the colour.
    internal static int Filter = 2;
    internal static bool Linear, AfterOpaque, Clamp;

    internal static bool Active { get; private set; }

#if URP_SCREEN_SPACE_REFLECTION
    static Volume volume;
    static ScreenSpaceReflectionVolumeSettings ssr;
    static bool logged;

    // Ticked from NeonGrafikPaket1.Tick (once per frame).
    internal static void Tick()
    {
        bool want = On && QualitySettings.GetQualityLevel() >= 5 && NeonGraphicsQuality.Premium(5);
        if (volume == null)
        {
            var go = new GameObject("Neon screen space reflections (runtime only)") { hideFlags = HideFlags.DontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Neon screen space reflections";
            ssr = profile.Add<ScreenSpaceReflectionVolumeSettings>();
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true; volume.priority = 1170f; volume.sharedProfile = profile;
        }
        if (!hooked) { RenderPipelineManager.beginCameraRendering += BeforeCamera; hooked = true; }
        Active = want;
        SetMode(want);
        GuardNaN(want);
        if (!want) return;
        Set(ssr.reflectionStrength, Strength);
        Set(ssr.maxRayLength, RayLength);
        Set(ssr.minimumSmoothness, MinSmoothness);
        Set(ssr.smoothnessFadeStart, FadeStart);
        Set(ssr.screenEdgeFadeDistance, EdgeFade);
        if (ssr.maxRaySteps.value != RaySteps || !ssr.maxRaySteps.overrideState) ssr.maxRaySteps.Override(RaySteps);
        if (ssr.temporalFiltering.value != Temporal || !ssr.temporalFiltering.overrideState) ssr.temporalFiltering.Override(Temporal);
        if (ssr.reflectSky.value || !ssr.reflectSky.overrideState) ssr.reflectSky.Override(false);
        var filter = (ScreenSpaceReflectionVolumeSettings.RoughReflectionsQuality)Mathf.Clamp(Filter, 0, 2);
        if (ssr.roughnessFilter.value != filter || !ssr.roughnessFilter.overrideState) ssr.roughnessFilter.Override(filter);
        var marching = Linear ? ScreenSpaceReflectionVolumeSettings.MarchingMethod.Linear : ScreenSpaceReflectionVolumeSettings.MarchingMethod.Hierarchical;
        if (ssr.marchingMethod.value != marching || !ssr.marchingMethod.overrideState) ssr.marchingMethod.Override(marching);
        if (ssr.clampReflectedColor.value != Clamp || !ssr.clampReflectedColor.overrideState) ssr.clampReflectedColor.Override(Clamp);
        if (features == null) features = Resources.FindObjectsOfTypeAll<ScreenSpaceReflectionRendererFeature>();
        foreach (var feature in features) if (feature != null && feature.afterOpaque != AfterOpaque) feature.afterOpaque = AfterOpaque;
        if (!logged)
        {
            logged = true;
            Debug.Log("GRAFIK-SSR an (Ultra): Strahl " + RayLength + " m, Glanz ab " + MinSmoothness + ", zeitlich " + Temporal +
                ", Verfahren " + ssr.marchingMethod.value + ", Filter " + ssr.roughnessFilter.value + ", Features " + features.Length);
        }
    }

    static bool hooked;
    static ScreenSpaceReflectionRendererFeature[] features;
    static void BeforeCamera(ScriptableRenderContext context, Camera camera)
    {
        if (ssr == null) return;
        SetMode(Active && camera.cameraType == CameraType.Game && camera == Camera.main);
    }
    static void SetMode(bool on)
    {
        var mode = on ? ScreenSpaceReflectionVolumeSettings.ReflectionMode.OpaquesOnly : ScreenSpaceReflectionVolumeSettings.ReflectionMode.Disabled;
        if (ssr.mode.value != mode || !ssr.mode.overrideState) ssr.mode.Override(mode);
    }

    static Camera guarded; static bool guardedBefore;
    static void GuardNaN(bool want)
    {
        var camera = Camera.main;
        if (guarded != null && guarded != camera) { guarded.GetUniversalAdditionalCameraData().stopNaN = guardedBefore; guarded = null; }
        if (camera == null) return;
        if (want)
        {
            var data = camera.GetUniversalAdditionalCameraData();
            if (guarded != camera) { guarded = camera; guardedBefore = data.stopNaN; }
            if (!data.stopNaN) data.stopNaN = true;
        }
        else if (guarded == camera) { camera.GetUniversalAdditionalCameraData().stopNaN = guardedBefore; guarded = null; }
    }

    static void Set(VolumeParameter<float> parameter, float value)
    {
        if (parameter.value != value || !parameter.overrideState) parameter.Override(value);
    }
#else
    internal static void Tick() { }
#endif
}
