using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Opt-in image/cost comparison for the graphics overhaul (-neon-grafik-suite).
// Fixed camera, timeScale=0 per view, so every variant renders the identical
// frame content. Each variant records GPU/CPU timings and a native 1080p image.
// Nothing is saved; the running mode is restored afterwards.
public sealed partial class NeonPerformanceQa
{
    sealed class GrafikVariant
    {
        public string name;
        public NeonGraphicsPresentation.Look look = new NeonGraphicsPresentation.Look();
        public int aa, msaa = 4, cascades = 4, shadowResolution = 2048;
        public float scale = 1f, shadowDistance = 110f, split2 = .12f;
        public bool interiorVehicleShadowsOff;
        public UpscalingFilterSelection upscaler = UpscalingFilterSelection.Auto;
    }

    static NeonGraphicsPresentation.Look NewLook(Action<NeonGraphicsPresentation.Look> change = null)
    {
        var look = NeonGraphicsQuality.LookFor(5);
        change?.Invoke(look);
        return look;
    }

    // "Ist" reproduces the previous Ultra profile; "Neu" is the shipped Ultra profile.
    static GrafikVariant Ist(string name) => new GrafikVariant { name = name, look = new NeonGraphicsPresentation.Look() };
    static GrafikVariant Neu(string name, Action<NeonGraphicsPresentation.Look> change = null, bool interior = false) => new GrafikVariant
    {
        name = name, look = NewLook(change), aa = NeonGraphicsQuality.ProfileAntialiasing(5), msaa = NeonGraphicsQuality.ProfileMsaa(5),
        cascades = 3, shadowResolution = 2048, shadowDistance = 110f, interiorVehicleShadowsOff = interior
    };

    static GrafikVariant Schatten(string name, int cascades, int resolution, float distance, float split2 = .12f)
    {
        var v = Neu(name); v.cascades = cascades; v.shadowResolution = resolution; v.shadowDistance = distance; v.split2 = split2; return v;
    }

    static List<GrafikVariant> GrafikVariants(string view)
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-grafik-schatten") >= 0)
        {
            if (view.StartsWith("Stadt", StringComparison.Ordinal)) return new List<GrafikVariant>
            {
                Schatten("S0-4x2048-110m", 4, 2048, 110), Schatten("S1-2x4096-110m", 2, 4096, 110), Schatten("S2-2x2048-110m", 2, 2048, 110),
                Schatten("S3-3x2048-110m", 3, 2048, 110), Schatten("S4-4x2048-110m-Kontrolle", 4, 2048, 110), Schatten("S5-2x4096-110m-Kontrolle", 2, 4096, 110),
                Schatten("S6-2x2048-80m", 2, 2048, 80, .16f),
            };
            return new List<GrafikVariant>
            {
                Schatten("S0-4x2048-110m", 4, 2048, 110), Schatten("S1-1x2048-40m", 1, 2048, 40), Schatten("S2-1x4096-40m", 1, 4096, 40),
                Schatten("S3-2x2048-110m", 2, 2048, 110), Schatten("S4-4x2048-110m-Kontrolle", 4, 2048, 110), Schatten("S5-1x2048-40m-Kontrolle", 1, 2048, 40),
                Schatten("S6-1x1024-25m", 1, 1024, 25),
            };
        }
        if (view == "Stadt-Tag") return new List<GrafikVariant>
        {
            Ist("00-Ist-Ultra"),
            Neu("01-Neu-Ultra"),
            Neu("02-Neu-ACES-dunkler", l => { l.exposure = .35f; l.saturation = 0f; }),
            Ist("03-Ist-Ultra-Kontrolle"),
            Neu("04-Neu-Ultra-Kontrolle"),
        };
        if (view == "Autohaus") return new List<GrafikVariant> { Ist("00-Ist-Ultra"), Neu("01-Neu-Ultra"), Ist("02-Ist-Ultra-Kontrolle") };
        if (view == "Stadt-Nacht" && Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-grafik-schatten") >= 0) return new List<GrafikVariant>();
        if (view == "Stadt-Nacht") return new List<GrafikVariant>
        {
            Ist("00-Ist-Ultra"), Neu("01-Neu-Ultra"), Neu("02-Neu-ohne-Nachtbloom", l => l.nightBloom = 0f),
        };
        return new List<GrafikVariant>
        {
            Ist("00-Ist-Ultra"), Neu("01-Neu-Ultra", null, true), Neu("02-Neu-mit-Auto-Sonnenschatten", null, false), Ist("03-Ist-Ultra-Kontrolle"),
            Neu("04-Neu-Ultra-Kontrolle", null, true), new Func<GrafikVariant>(() => { var v = Neu("05-Neu-MSAA4", null, true); v.aa = 0; v.msaa = 4; return v; })(),
        };
    }

    IEnumerator GrafikSuite(VillaGarageTransition villa, GarageFirstPerson walker, NeonCityLighting lighting, Site city)
    {
        Require(NeonSaveSystem.IsDiagnosticRun && villa != null && walker != null && lighting != null, "Grafik suite dependencies missing");
        var presentation = NeonGameSettings.Instance.GetComponent<NeonGraphicsPresentation>();
        Require(presentation != null, "Graphics presentation unavailable");
        var original = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        Require(original != null, "URP unavailable");
        var pipeline = Instantiate(original); QualitySettings.renderPipeline = pipeline;
        var originalLook = NeonGraphicsPresentation.ActiveLook; int originalAa = NeonGraphicsPresentation.ProfileAntialiasing;
        report.method = "Graphics overhaul A/B: native 1920x1080 player window, Ultra mode, fixed camera per view and timeScale=0 so each variant renders identical content. " +
            "Variant 00 reproduces the previous Ultra profile (MSAA 4x, 4 cascades 2048, no post-processing, original light balance); 01 is the new Ultra profile. Diagnostic FPS here is a render-cost comparison, not gameplay FPS.";
        report.repeats = 1; repeat = 1;
        float originalTime = Time.timeScale;
        NeonGraphicsQuality.InteriorShadowsEnabled = false;
        try
        {
            bool interiorOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-grafik-innen") >= 0;
            // City by day: full matrix.
            if (!interiorOnly) {
            site = city; SetPose(city.stationaryPoint ?? city.start);
            yield return NeonWorldLoading.Prepare(city.stationaryPoint ?? city.start);
            Require(NeonWorldLoading.Succeeded, "City preparation failed");
            follow.enabled = false; SetPose(city.stationaryPoint ?? city.start);
            yield return SettleTraffic();
            yield return GrafikView("Stadt-Tag", pipeline, presentation, GrafikVariants("Stadt-Tag"));

            // City at night.
            lighting.SetNight(true);
            double deadline = Time.realtimeSinceStartupAsDouble + 30;
            Time.timeScale = 1;
            while ((!lighting.SkyReflectionReady || NeonCity50.Enabled && !NeonCity50.ProbeReady) && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            var lamps = car.GetComponent<NeonVehicleLightingSystem>();
            if (lamps != null) { lamps.ResetForVehicleSelection(); lamps.SetControls(false, false, false, true, false); lamps.RefreshLights(); }
            yield return GrafikView("Stadt-Nacht", pipeline, presentation, GrafikVariants("Stadt-Nacht"));
            lighting.SetNight(false);
            Time.timeScale = 1;
            deadline = Time.realtimeSinceStartupAsDouble + 30;
            while (!lighting.SkyReflectionReady && Time.realtimeSinceStartupAsDouble < deadline) yield return null;

            }
            // Showroom (Stadtblick dealer): exhibits cast no shadows; contact footprints A/B.
            if (!interiorOnly)
            {
                Time.timeScale = 1;
                var dealer = NeonDestinations.All[3];
                Vector3 eye = dealer.At(0, 57.5f, 1.7f), look = dealer.At(0, 80, 1.2f);
                site = new Site { name = "Autohaus", start = eye, forward = Vector3.forward, eyeOffset = Vector3.zero, lookOffset = look - eye };
                SetPose(eye);
                yield return NeonWorldLoading.Prepare(eye);
                follow.enabled = false;
                car.transform.position = eye + Vector3.down * 40;   // keep the player car out of the showroom image
                live.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                double showroomDeadline = Time.realtimeSinceStartupAsDouble + 30;
                var landmark = GameObject.Find(dealer.Name);
                var showroom = landmark != null ? landmark.GetComponent<NeonDestinationPresentation>() : null;
                while ((showroom == null || showroom.DisplayCount < dealer.Models.Length) && Time.realtimeSinceStartupAsDouble < showroomDeadline)
                { live.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye)); yield return null; }
                live.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                yield return GrafikView("Autohaus", pipeline, presentation, GrafikVariants("Autohaus"));
            }

            // Villa living room and garage (first-person walker camera).
            villa.enabled = true;
            Require(villa.EnterVillaForHouseStart(), "Villa entry failed");
            yield return NeonWorldLoading.PrepareCurrentArea();
            Require(NeonWorldLoading.Succeeded && walker.IsOnFoot, "Villa loading failed");
            site = new Site { name = "Villa", start = walker.PlayerTransform.position };
            anchor.transform.position = site.start;
            yield return GrafikView("Villa-Wohnen", pipeline, presentation, GrafikVariants("Innen"));
            Time.timeScale = 1;
            typeof(GarageFirstPerson).GetMethod("EnterCar", Hidden).Invoke(walker, null);
            Require(walker.TryStartInGarage(), "Villa garage entry failed");
            streamer.player = walker.PlayerTransform;
            yield return NeonWorldLoading.PrepareCurrentArea();
            Require(NeonWorldLoading.Succeeded && walker.IsOnFoot, "Villa garage loading failed");
            site = new Site { name = "Garage", start = walker.PlayerTransform.position };
            anchor.transform.position = site.start;
            yield return GrafikView("Villa-Garage", pipeline, presentation, GrafikVariants("Innen"));
        }
        finally
        {
            NeonGraphicsQuality.InteriorShadowsEnabled = true;
            NeonNaturePresentation.LowDetailTreeShadows = !NeonGraphicsQuality.LegacyProfile;
            NeonVehicleContactShadow.SetVisibleForDiagnostic(true);
            Time.timeScale = originalTime;
            presentation.ApplyLookForDiagnostic(originalLook, originalAa);
            QualitySettings.renderPipeline = original; Destroy(pipeline);
        }
    }

    IEnumerator GrafikView(string view, UniversalRenderPipelineAsset pipeline, NeonGraphicsPresentation presentation, List<GrafikVariant> variants)
    {
        site.name = view;
        // Let streaming, probes and traffic settle under normal time, then freeze.
        Time.timeScale = 1;
        double until = Time.realtimeSinceStartupAsDouble + 4;
        while (Time.realtimeSinceStartupAsDouble < until) yield return null;
        Time.timeScale = 0;
        foreach (var variant in variants)
        {
            pipeline.msaaSampleCount = variant.msaa;
            pipeline.renderScale = variant.scale;
            pipeline.upscalingFilter = variant.scale < 1f ? variant.upscaler : UpscalingFilterSelection.Auto;
            pipeline.shadowCascadeCount = variant.cascades;
            pipeline.mainLightShadowmapResolution = variant.shadowResolution;
            pipeline.shadowDistance = variant.shadowDistance;
            if (variant.cascades == 3) pipeline.cascade3Split = new Vector2(.1f, .3f);
            if (variant.cascades == 2) pipeline.cascade2Split = variant.split2;
            if (variant.cascades == 4) pipeline.cascade4Split = new Vector3(.067f, .2f, .467f);
            presentation.ApplyLookForDiagnostic(variant.look, variant.aa);
            NeonGraphicsQuality.InteriorShadowsEnabled = variant.interiorVehicleShadowsOff;
            NeonNaturePresentation.LowDetailTreeShadows = variant.look.tonemap != 0;
            NeonVehicleContactShadow.SetVisibleForDiagnostic(variant.look.tonemap != 0);
            NeonGraphicsQuality.ForceInteriorScan(); NeonGraphicsQuality.UpdateInteriorShadows();
            report.isolation = variant.name + " | " + variant.look + " | aa=" + variant.aa + " msaa=" + variant.msaa +
                " scale=" + variant.scale.ToString("F2") + " upscaler=" + pipeline.upscalingFilter + " cascades=" + variant.cascades + "x" + variant.shadowResolution + " vehicleShadowsOff=" + NeonGraphicsQuality.SuppressedVehicleShadowRenderers +
                " antialiasing=" + presentation.ActualAntiAliasing;
            Debug.Log("GRAFIK VARIANT " + view + " " + report.isolation);
            // Temporal AA/STP need a few frames of history before the image is representative.
            for (int frame = 0; frame < 40; frame++) yield return EndFrame;
            yield return Measure(variant.name, 6, false, false, true);
            report.probes[report.probes.Count - 1].antiAliasing = report.isolation;
        }
    }
}
