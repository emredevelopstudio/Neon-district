using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Grafik-Paket 1 (03.12.2026): Forza Horizon by day, Need for Speed at night, and the laptop (Mittel) finally
// sees the tuned look. Concept: Projektmaterial/Grafik20261203/Konzept-NFS-Forza.md.
//  - Mittel (quality level 2) gets the exposure meter, the time-of-day offsets and split toning (they were level 3+),
//    a cheap quarter-resolution night glow, the High grass reach on Intel iGPUs (pays for the rest).
//  - Forza day on every level: less darkening and contrast, the full photographed sky, a warm-white sun at the
//    photographed 19.1 degrees, neutral whites, olive instead of neon greens (NeonCinematicGrade), and haze that
//    ends at the view distance (NeonWeatherSystem) instead of a hard world edge.
//  - NFS night: a lower bloom threshold so windows and neon glow, horizontal light streaks (URP screen space lens
//    flare, streaks only) from High upwards, and lantern/sign halos at plain night too (NeonLightHalos).
// Always on in the game (no key switches it: the F11 A/B key of 03.12.2026 was removed at the owner's wish the same
// evening). Every 10 s one "GRAFIK-PAKET1" line with the measured GPU/CPU frame time goes to the player log.
// For diagnostics only, off from the start: -neon-paket1-aus; streaks alone: -neon-no-streaks. Tunables are
// internal static fields so the DayProbe photo harness can sweep them (bools as 0/1).
internal static class NeonGrafikPaket1
{
    internal static bool On = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-paket1-aus") < 0;
    internal static bool Streaks = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-streaks") < 0;

    // Mittel evenings/nights: extra exposure on top of meter + offset; quarter-resolution look glow.
    internal static float MediumNightOffset = 0f;
    internal static float MediumNightBloom = .24f, MediumBloomThreshold = .86f, MediumBloomScatter = .72f, MediumDirt = .18f;
    internal static float MediumDayGrass = .70f;
    // Night bloom threshold from High upwards (was 1.08, compared before the night exposure lift).
    internal static float NightBloomThreshold = .80f;
    // Day haze end as a share of the far clip, and its start as a share of the end.
    internal static float FogClipShare = 1.10f, FogStartShare = .25f;
    // Plain-night lantern and sign halos (share of the evening strength).
    internal static float NightHaloScale = .55f;
    // Light streaks (High and above, night only).
    internal static float StreakIntensity = .55f, StreakLength = .5f, StreakThreshold = .30f;

    // Written by NeonGraphicsPresentation for the log line and the streaks.
    internal static float AppliedExposure, AppliedBloom;

    internal static bool Medium => On && QualitySettings.GetQualityLevel() == 2 && !NeonGraphicsQuality.LegacyProfile;
    internal static bool MediumNight => Medium && NeonCityLighting.NightActive;

    static int lastFrame = -1, frames, gpuCount, cpuCount;
    static readonly FrameTiming[] timing = new FrameTiming[1];
    static double gpuSum, cpuSum, gpuMs = -1, cpuMs = -1;
    static float window = -1f, fps, nextLog;

    // Ticked from NeonGraphicsQuality.UpdateInteriorShadows (LateUpdate of NeonGraphicsPresentation).
    internal static void Tick()
    {
        if (Time.frameCount == lastFrame) return; // a QA path calls UpdateInteriorShadows twice per frame
        lastFrame = Time.frameCount;
        if (!captured) { Capture(); if (!On) { Swap(false); Reapply(); } }
        UpdateStreaks();
        NeonGrafikPaket2.Tick();
        NeonGrafikSsr.Tick();
        Measure();
    }

    // ---------- values that live in other owners (applied when the time of day is applied) ----------
    // The package values are the new defaults in those classes; the "alt" values are the 01.12.2026 tuning.
    static bool captured;
    static float pExposure, pContrast, pSkyExposure, pSunElevation;
    static Color pSplitHighlights, pSunColor, pSkyWarmth, pHorizon;
    static Vector4 pSkyGrade;

    static void Capture()
    {
        captured = true;
        pExposure = NeonGraphicsPresentation.DayExposureOffset;
        pContrast = NeonGraphicsPresentation.DayContrast;
        pSplitHighlights = NeonGraphicsPresentation.DaySplitHighlights;
        pSkyExposure = NeonCityLighting.DaySkyExposureScale;
        pSkyGrade = NeonCityLighting.DaySkyGrade;
        pSunElevation = NeonCityLighting.DaySunElevation;
        pSunColor = NeonCityLighting.DaySunColor;
        pSkyWarmth = NeonCityLighting.DaySkyWarmth;
        pHorizon = NeonCityLighting.DayHorizon;
    }

    static void Swap(bool on)
    {
        NeonGraphicsPresentation.DayExposureOffset = on ? pExposure : -.88f;
        NeonGraphicsPresentation.DayContrast = on ? pContrast : 9f;
        NeonGraphicsPresentation.DaySplitHighlights = on ? pSplitHighlights : new Color(.585f, .52f, .45f);
        NeonCityLighting.DaySkyExposureScale = on ? pSkyExposure : .80f;
        NeonCityLighting.DaySkyGrade = on ? pSkyGrade : new Vector4(.60f, .80f, .34f, 1.16f);
        NeonCityLighting.DaySunElevation = on ? pSunElevation : 16.5f;
        NeonCityLighting.DaySunColor = on ? pSunColor : new Color(1f, .775f, .535f);
        NeonCityLighting.DaySkyWarmth = on ? pSkyWarmth : new Color(1.05f, 1f, .93f, 1f);
        NeonCityLighting.DayHorizon = on ? pHorizon : new Color(.69f, .67f, .65f);
    }

    // Sun and sky are applied with the time of day: re-apply it through the public look event (-neon-paket1-aus at start).
    // (The sky reflection keeps its last capture until the next time-of-day change.)
    static void Reapply() => NeonGraphicsPresentation.SetProfile(NeonGraphicsPresentation.ActiveLook, NeonGraphicsPresentation.ProfileAntialiasing);

    // ---------- NFS light streaks ----------
    static Volume streakVolume; static ScreenSpaceLensFlare streaks;
    static void UpdateStreaks()
    {
        int level = QualitySettings.GetQualityLevel();
        bool want = On && Streaks && level >= 3 && NeonGraphicsPresentation.OutdoorNight && AppliedBloom > 0f && !NeonGraphicsQuality.LegacyProfile;
        if (streakVolume == null)
        {
            if (!want) return;
            var go = new GameObject("Neon night streaks (runtime only)") { hideFlags = HideFlags.DontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Neon night streaks";
            streaks = profile.Add<ScreenSpaceLensFlare>();
            // Streaks only: no ghosts, no warped flare, a slight colour fringe.
            streaks.firstFlareIntensity.Override(0f); streaks.secondaryFlareIntensity.Override(0f); streaks.warpedFlareIntensity.Override(0f);
            streaks.streaksOrientation.Override(0f); streaks.bloomMip.Override(1);
            streaks.chromaticAbberationIntensity.Override(.3f); streaks.tintColor.Override(new Color(1f, .9f, .96f));
            streakVolume = go.AddComponent<Volume>();
            streakVolume.isGlobal = true; streakVolume.priority = 1160f; streakVolume.sharedProfile = profile;
        }
        // URP forces bloom on while the lens flare is active, so it only runs together with the night bloom.
        float intensity = want ? 1f : 0f;
        if (streaks.intensity.value != intensity || !streaks.intensity.overrideState) streaks.intensity.Override(intensity);
        if (!want) return;
        float strength = StreakIntensity * (level >= 5 ? 1f : .8f);
        if (streaks.streaksIntensity.value != strength || !streaks.streaksIntensity.overrideState) streaks.streaksIntensity.Override(strength);
        if (streaks.streaksLength.value != StreakLength || !streaks.streaksLength.overrideState) streaks.streaksLength.Override(StreakLength);
        if (streaks.streaksThreshold.value != StreakThreshold || !streaks.streaksThreshold.overrideState) streaks.streaksThreshold.Override(StreakThreshold);
        var resolution = level >= 5 ? ScreenSpaceLensFlareResolution.Quarter : ScreenSpaceLensFlareResolution.Eighth;
        if (streaks.resolution.value != resolution || !streaks.resolution.overrideState) streaks.resolution.Override(resolution);
    }

    // ---------- measurement ----------
    static void Measure()
    {
        float now = Time.unscaledTime;
        if (NeonWorldLoading.IsLoading || Time.timeScale == 0f || !Application.isFocused)
        {
            window = -1f;
            return;
        }
        if (window < 0f) { window = now; frames = gpuCount = cpuCount = 0; gpuSum = cpuSum = 0; }
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
        {
            var t = timing[0];
            if (t.gpuFrameTime > 0) { gpuSum += Math.Min(100.0, t.gpuFrameTime); gpuCount++; }
            if (t.cpuFrameTime > 0) { cpuSum += Math.Min(100.0, t.cpuFrameTime); cpuCount++; }
        }
        frames++;
        if (now - window >= 1f)
        {
            fps = frames / (now - window);
            gpuMs = gpuCount > 0 ? gpuSum / gpuCount : -1;
            cpuMs = cpuCount > 0 ? cpuSum / cpuCount : -1;
            window = now; frames = gpuCount = cpuCount = 0; gpuSum = cpuSum = 0;
        }
        if (now >= nextLog)
        {
            nextLog = now + 10f;
            if (fps > 0f) Debug.Log("GRAFIK-PAKET1 an=" + (On ? 1 : 0) + Line());
        }
    }

    static string Ms(double value) => value < 0 ? "-" : value.ToString("0.0", CultureInfo.InvariantCulture);

    static string Line()
    {
        string time = NeonCityLighting.EveningActive ? "abend" : NeonCityLighting.NightActive ? "nacht" : "tag";
        return " stufe=" + QualitySettings.GetQualityLevel() + " zeit=" + time + " gpu=" + Ms(gpuMs) + "ms cpu=" + Ms(cpuMs) +
            "ms fps=" + fps.ToString("0", CultureInfo.InvariantCulture) +
            " belichtung=" + AppliedExposure.ToString("0.00", CultureInfo.InvariantCulture) +
            " bloom=" + AppliedBloom.ToString("0.00", CultureInfo.InvariantCulture) +
            " streifen=" + (streaks != null && streaks.intensity.value > 0f ? 1 : 0) +
            " nebel=" + RenderSettings.fogMode + " start=" + RenderSettings.fogStartDistance.ToString("0", CultureInfo.InvariantCulture) +
            " ende=" + RenderSettings.fogEndDistance.ToString("0", CultureInfo.InvariantCulture) +
            " sicht=" + (Camera.main ? Camera.main.farClipPlane.ToString("0", CultureInfo.InvariantCulture) : "-") +
            " paket2=" + NeonGrafikPaket2.State + " himmel=" + (RenderSettings.skybox ? RenderSettings.skybox.name : "-") +
            " baum=" + NeonGrafikJacaranda.State + " breit=" + NeonRoadsideDressing.VisibleWideTrees +
            " strassenbaeume=" + NeonGrafikStrassenbaeume.State;
    }
}
