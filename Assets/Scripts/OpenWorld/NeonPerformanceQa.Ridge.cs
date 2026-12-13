using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Opt-in render-cost isolation on Neon Ridge (-neon-ridge-suite). Fixed driver
// camera on the track, timeScale=0, one category removed per probe and
// restored afterwards; the unchanged control is measured first and last.
public sealed partial class NeonPerformanceQa
{
    static readonly string[] RidgeModes =
    {
        "none", "full-detail-tree-shadows", "dense-lod0-70pct", "dense-lod0-50pct", "vegetation", "grass", "tree-shadows",
        "all-shadows", "vehicle", "vehicle-shadows", "ridge-geometry", "none"
    };
    static readonly string[] RidgeInvestigationModes =
    {
        "none", "grass-order", "none", "canopy-fast", "none", "both-grass",
        "shadow-batches", "shadow-lod", "depth-priming", "soft-shadows-low", "combined", "none"
    };

    static UniversalRendererData FirstUniversalRenderer(UniversalRenderPipelineAsset asset)
    {
        foreach (var data in asset.rendererDataList) if (data is UniversalRendererData universal) return universal;
        return null;
    }

    IEnumerator RidgeSuite(Site city)
    {
        Require(NeonSaveSystem.IsDiagnosticRun, "Ridge isolation requires protected diagnostics");
        var ridgeSession = car.GetComponent<NeonRidgeSession>();
        site = city; SetPose(city.start);
        yield return NeonWorldLoading.Prepare(city.start);
        Require(NeonWorldLoading.Succeeded, "Ridge exterior return area could not be prepared.");
        Require(ridgeSession != null && (bool)typeof(NeonRidgeSession).GetMethod("EnsureTrack", Hidden).Invoke(ridgeSession, null), "Ridge construction failed.");
        var ridge = FindFirstObjectByType<NeonRidgeCircuit>();
        Require(ridge != null, "Ridge circuit missing.");
        var lane = new NeonDistrict.LivingCity.CityWorldTraffic.Lane("ridge probe", RidgeSection(ridge), false);
        Vector3 Route(float distance) => lane.Sample(distance) + Vector3.up * .82f;
        var exteriorAnchor = new GameObject("Ridge isolation exterior anchor");
        exteriorAnchor.transform.position = city.start;
        streamer.player = exteriorAnchor.transform;
        var meadow = ridge.GetComponentInChildren<NeonInstancedGrass>(true);
        Require(meadow != null, "Ridge meadow missing.");
        var exteriorGrass = grass; grass = meadow;
        site = new Site { name = "Neon-Ridge-Isolation", speed = 0, route = Route, start = Route(0) };
        SetRoutePose(0);
        yield return NeonWorldLoading.PrepareLocal(meadow, site.start);
        Require(NeonWorldLoading.Succeeded, "Ridge preload failed: " + NeonWorldLoading.Error);
        follow.enabled = false;

        bool investigation = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-ridge-investigation") >= 0;
        var modes = investigation ? RidgeInvestigationModes : RidgeModes;
        NeonF82ShadowBatch exactShadows = investigation ? NeonF82ShadowBatch.Prepare(car.transform) : null;
        NeonVehicleShadowProxyQa shadowLod = null;
        if (investigation)
        {
            Require(exactShadows != null && exactShadows.SourceCount > 0, "Exact shadow batches unavailable");
            shadowLod = NeonVehicleShadowProxyQa.Create(car.transform);
            var model = car.transform.Find("Selected car - bmw_m4_f82");
            Require(model != null, "F82 missing");
            yield return shadowLod.Prepare(model);
            Require(shadowLod.RendererCount > 0, "Native shadow LOD bank unavailable");
        }

        var original = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        var pipeline = Instantiate(original); QualitySettings.renderPipeline = pipeline;
        float shadowDistance = pipeline.shadowDistance;
        var cameraData = live.GetUniversalAdditionalCameraData();
        var vehicleRenderers = car.GetComponentsInChildren<Renderer>();
        var vehicleShadows = new ShadowCastingMode[vehicleRenderers.Length];
        for (int k = 0; k < vehicleRenderers.Length; k++) vehicleShadows[k] = vehicleRenderers[k].shadowCastingMode;
        var ridgeRenderers = new List<Renderer>(ridge.GetComponentsInChildren<MeshRenderer>(true));
        UniversalRendererData rendererData = FirstUniversalRenderer(original);
        var originalPriming = rendererData != null ? rendererData.depthPrimingMode : DepthPrimingMode.Disabled;
        var sunData = RenderSettings.sun != null ? RenderSettings.sun.GetUniversalAdditionalLightData() : null;
        var originalSoft = sunData != null ? sunData.softShadowQuality : SoftShadowQuality.UsePipelineSettings;
        report.method = "Neon Ridge render-cost isolation: native 1920x1080 Ultra, fixed driver camera on the circuit, timeScale=0. " +
            "One category is removed per probe and restored; controls first and last. Diagnostic FPS, not gameplay FPS.";
        if (investigation) report.method = "Neon Ridge controlled optimization candidates: native 1920x1080 Ultra, " +
            "fixed camera and frozen simulation, unchanged controls between the grass candidates and at both ends. " +
            "Grass order/canopy specialization and exact shadow batches retain geometry, population and lighting equations. " +
            "Native shadow LOD is a separately labelled quality candidate. Diagnostic FPS, not gameplay FPS.";
        report.repeats = 1; repeat = 1;
        float originalTime = Time.timeScale;
        try
        {
            foreach (float position in new[] { 40f, 140f })
            {
                Time.timeScale = 1;
                SetRoutePose(position);
                double until = Time.realtimeSinceStartupAsDouble + 4;
                while (Time.realtimeSinceStartupAsDouble < until) yield return null;
                Time.timeScale = 0;
                for (int index = 0; index < modes.Length; index++)
                {
                    string mode = modes[index];
                    SortGrassPatches = mode == "grass-order" || mode == "both-grass" || mode == "combined";
                    NeonInstancedGrass.SetCanopySpecialization(mode == "canopy-fast" || mode == "both-grass" || mode == "combined");
                    HideVegetation = mode == "vegetation";
                    NeonInstancedGrass.DiagnosticHidden = mode == "grass";
                    NeonInstancedGrass.DiagnosticNoShadows = mode == "grass-shadows";
                    NeonNaturePresentation.DiagnosticNoTreeShadows = mode == "tree-shadows";
                    NeonNaturePresentation.UseReferenceRidgeLodsForProbe = mode == "reference-tree-lods";
                    NeonNaturePresentation.LowDetailTreeShadows = mode != "full-detail-tree-shadows";
                    NeonNaturePresentation.DenseMidScale = mode == "dense-lod1-70pct" ? .7f : mode == "dense-lod1-85pct" ? .85f : 1f;
                    NeonNaturePresentation.DenseNearScale = mode == "dense-lod0-70pct" ? .7f : mode == "dense-lod0-50pct" ? .5f : 1f;
                    for (int k = 0; k < vehicleRenderers.Length; k++) if (vehicleRenderers[k] != null)
                        vehicleRenderers[k].shadowCastingMode = mode == "vehicle-shadows" ? ShadowCastingMode.Off : vehicleShadows[k];
                    // Both systems retain original renderer flags. Restore first,
                    // then activate just one variant; never stack their ownership.
                    exactShadows?.SetBatching(false);
                    shadowLod?.SetActive(false);
                    if (mode == "shadow-batches" || mode == "combined") exactShadows?.SetBatching(true);
                    if (mode == "shadow-lod") shadowLod?.SetActive(true);
                    if (rendererData != null) rendererData.depthPrimingMode = mode == "depth-priming" ? DepthPrimingMode.Forced : originalPriming;
                    if (sunData != null) sunData.softShadowQuality = mode == "soft-shadows-low" ? SoftShadowQuality.Low : originalSoft;
                    pipeline.shadowDistance = mode == "all-shadows" ? 0 : shadowDistance;
                    foreach (var r in vehicleRenderers) if (r != null) r.forceRenderingOff = mode == "vehicle";
                    foreach (var r in ridgeRenderers) if (r != null) r.forceRenderingOff = mode == "ridge-geometry";
                    if (mode == "post") cameraData.renderPostProcessing = false;
                    report.isolation = mode;
                    for (int frame = 0; frame < 20; frame++) yield return EndFrame;
                    yield return Measure("P" + position.ToString("000") + "-" + index.ToString("D2") + "-" + mode, 6, false, true, true);
                    if (mode == "post") cameraData.renderPostProcessing = true;
                }
            }
        }
        finally
        {
            SortGrassPatches = false;
            NeonInstancedGrass.SetCanopySpecialization(false);
            exactShadows?.SetBatching(false);
            shadowLod?.SetActive(false);
            if (exactShadows != null) Destroy(exactShadows.gameObject);
            if (shadowLod != null) Destroy(shadowLod.gameObject);
            HideVegetation = false;
            NeonInstancedGrass.DiagnosticHidden = NeonInstancedGrass.DiagnosticNoShadows = false;
            NeonNaturePresentation.DiagnosticNoTreeShadows = false;
            NeonNaturePresentation.UseReferenceRidgeLodsForProbe = false;
            NeonNaturePresentation.LowDetailTreeShadows = true; NeonNaturePresentation.DenseMidScale = 1f; NeonNaturePresentation.DenseNearScale = 1f;
            if (rendererData != null) rendererData.depthPrimingMode = originalPriming;
            if (sunData != null) sunData.softShadowQuality = originalSoft;
            foreach (var r in vehicleRenderers) if (r != null) r.forceRenderingOff = false;
            for (int k = 0; k < vehicleRenderers.Length; k++) if (vehicleRenderers[k] != null) vehicleRenderers[k].shadowCastingMode = vehicleShadows[k];
            foreach (var r in ridgeRenderers) if (r != null) r.forceRenderingOff = false;
            QualitySettings.renderPipeline = original; Destroy(pipeline);
            Time.timeScale = originalTime;
            grass = exteriorGrass;
            streamer.player = anchor.transform; Destroy(exteriorAnchor);
        }
    }
}
